using Godot;
using System.Linq;

public partial class UnitSceneChecks
{
    // 이동 모드 한 발(shooter가 방금 쏜 상태)부터 현장 모드 사격, 접기까지. 사거리와 간격은 여기서 넣은 값이다.
    private void CheckTakaShots(Unit shooter)
    {
        var animation = shooter.GetNode<TakaAnimation>("TakaAnimation");
        var visual = shooter.GetNode<Node3D>("Visual");
        var rig = visual.GetNode<Node3D>("Rig");
        var gun = rig.GetNode<Node3D>("Body/Gun");
        var spike = rig.GetNode<Node3D>("Body/Spike");
        var launcher = rig.GetNode<Node3D>("Box");
        TakaRebar[] Rebars() => shooter.GetChildren().OfType<TakaRebar>().ToArray();
        Vector3[] Feet() => new[] { "FootLF", "FootRF", "FootLB", "FootRB" }.Select(foot => rig.GetNode<Node3D>(foot).GlobalPosition).ToArray();
        bool SameFeet(Vector3[] before) => Feet().Zip(before).All(pair => pair.First.DistanceTo(pair.Second) < .01f);
        // 화면이 여러 번 그려진 것처럼 잘게 나눠 흘린다.
        void Pass(float seconds)
        {
            for (float t = 0; t < seconds; t += .04f) animation._Process(.04);
        }
        void Swing() => shooter.ApplyServerState(shooter.State with { SwingSequence = shooter.State.SwingSequence + 1 });

        Check(Rebars().Single().GlobalPosition.DistanceTo(gun.ToGlobal(new Vector3(0, 0, -1.5f))) < .01f,
            "A mobile swing starts one rebar at the displayed gun muzzle");
        const float interval = .6f;
        shooter.Stats = new StatsSnapshot(shooter.UnitId, 10, 8, interval, 3, 10);
        Swing();
        animation._Process(.04);
        Check(Rebars().Length == 2 && !spike.Visible, "The fired rebar leaves the gun");
        Pass(interval);
        Check(spike.Visible, "The next rebar is loaded before the next server interval");

        Vector3[] standing = Feet();
        Pass(3);
        Check(SameFeet(standing) && Rebars().Length == 2, "Attacking alone never deploys the Taka and time alone never fires");
        shooter.ApplySiege(new SiegeSnapshot(shooter.UnitId, SiegeMode.Deploying, 0, 100));
        Swing();
        Check(Rebars().Length == 2, "A swing that arrives during a mode change does not fire");
        shooter.ApplySiege(new SiegeSnapshot(shooter.UnitId, SiegeMode.Deployed, 0, 0));
        Pass(2);
        Check(!SameFeet(standing) && launcher.GlobalPosition.Y > gun.GlobalPosition.Y, "Site mode spreads the feet and raises the launcher");

        Vector3[] planted = Feet();
        Swing();
        TakaRebar[] volley = Rebars()[2..];
        Check(volley.Length > 1 && spike.Visible && volley.All(rebar => rebar.GlobalPosition.DistanceTo(launcher.GlobalPosition) < 2),
            "A site mode swing fires a row from the launcher and leaves the gun loaded");
        float height = volley[0].GlobalPosition.Y;
        volley[0]._Process(.1);
        Check(volley[0].GlobalPosition.Y > height, "The launched rebar climbs first");

        Node3D aimed = shooter.ActionTarget;
        Vector3 home = aimed.GlobalPosition, facing = visual.Rotation;
        Vector3 Around(float turn, float distance) => shooter.GlobalPosition
            + (home - shooter.GlobalPosition).Normalized().Rotated(Vector3.Up, turn) * distance;
        float Climb() => (-launcher.GlobalBasis.Z).Normalized().Y;
        aimed.GlobalPosition = Around(Mathf.Pi * .9f, 8);
        visual.RotateY(Mathf.Pi * .9f);
        int shots = Rebars().Length;
        Swing();
        Check(Rebars().Length == shots, "The launcher turns toward a target behind it before firing");
        Pass(1.6f);
        Check(Rebars().Length == shots + volley.Length, "The delayed volley fires exactly once");
        Check(SameFeet(planted), "Only the launcher traverses while planted, even when the unit faces its target");
        Vector3 bearing = (aimed.GlobalPosition - shooter.GlobalPosition).Slide(Vector3.Up).Normalized();
        Check((-launcher.GlobalBasis.Z).Slide(Vector3.Up).Normalized().Dot(bearing) > .95f, "The launcher turns to the target's bearing");
        float far = Climb();
        aimed.GlobalPosition = Around(Mathf.Pi * .9f, 2);
        Pass(1.6f);
        Check(Climb() < far - .2f, "A close target gets a flatter launch than a far one");

        aimed.GlobalPosition = home;
        visual.Rotation = facing;
        shooter.ApplyServerState(shooter.State with { Activity = UnitActivity.Idle, FocusId = 0 });
        shooter.ApplySiege(new SiegeSnapshot(shooter.UnitId, SiegeMode.Mobile, 0, 0));
        Pass(1);
        Check(SameFeet(standing), "Back in mobile mode the legs follow the unit again");
    }

    // PilotRanger still uses the human arms, pressure button and pellet.
    private void CheckHunterReload(Unit target)
    {
        var pilot = GD.Load<PackedScene>("res://units/HeroRanger.tscn").Instantiate<Unit>();
        pilot.Initialize(9412, 7, 1);
        pilot.ResolveFocus = _ => target;
        AddChild(pilot);
        pilot.Stats = new StatsSnapshot(pilot.UnitId, 10, 8, 1, 3, 10);
        pilot.ApplyServerState(new UnitState(UnitActivity.Attack, 0, target.UnitId, 0));
        pilot.ApplyServerState(pilot.State with { SwingSequence = 1 });
        var shot = pilot.GetChildren().OfType<PneumaticPelletFlight>().Single();
        var animation = pilot.GetNode<PneumaticRifleAnimation>("PneumaticRifleAnimation");
        animation._Process(.27f);
        var hand = pilot.GetNode<Node3D>("Visual/Rig/LeftArm/Elbow/Hand");
        var valve = pilot.GetNode<Node3D>("Visual/Rig/Body/PumpButton");
        Check(shot.HasNode("Pellet") && hand.GlobalPosition.DistanceTo(valve.GlobalPosition) < .10f,
            "The bounty hunter keeps its pellet and human reload animation");
        CheckHoseEndpoints(pilot);
        pilot.QueueFree();
    }

    private void CheckHoseEndpoints(Unit shooter)
    {
        var rig = shooter.GetNode<Node3D>("Visual/Rig");
        var hose = rig.GetNode<Node3D>("Hose");
        var first = (Node3D)hose.GetChild(0);
        var last = (Node3D)hose.GetChild(hose.GetChildCount() - 1);
        Vector3 start = first.ToGlobal(Vector3.Down * .5f);
        Vector3 end = last.ToGlobal(Vector3.Up * .5f);
        Check(start.DistanceTo(rig.GetNode<Node3D>("Body/HoseTankExit").GlobalPosition) < .002f &&
            end.DistanceTo(rig.GetNode<Node3D>("Rifle/HoseGunInlet").GlobalPosition) < .002f,
            "The pressure hose remains attached to tank and rifle during recoil and reload");
    }
}
