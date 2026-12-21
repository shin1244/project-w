using Godot;
using System.Linq;

public partial class UnitSceneChecks
{
    private void CheckPneumaticReload(Unit shooter)
    {
        var animation = shooter.GetNode<PneumaticRifleAnimation>("PneumaticRifleAnimation");
        var rifle = shooter.GetNode<Node3D>("Visual/Rig/Rifle");
        var muzzle = rifle.GetNode<Node3D>("Muzzle");
        var leftHand = shooter.GetNode<Node3D>("Visual/Rig/LeftArm/Elbow/Hand");
        var rightHand = shooter.GetNode<Node3D>("Visual/Rig/RightArm/Elbow/Hand");
        var loaded = rifle.GetNode<MeshInstance3D>("Rebar/Mesh");
        var wheel = rifle.GetNode<Node3D>("LeftWheel");
        var leftGrip = rifle.GetNode<Node3D>("LeftGrip");
        var rightGrip = rifle.GetNode<Node3D>("RightGrip");
        bool HoldingRail() =>
            rightHand.GlobalPosition.DistanceTo(rightGrip.GlobalPosition) < .006f;
        var burst = animation.GetNode<Node3D>("PneumaticAirBurst");
        var pellet = shooter.GetChildren().OfType<PneumaticPelletFlight>().Single();
        Check(pellet.GlobalPosition.DistanceTo(muzzle.GlobalPosition) < .001f && burst.Visible,
            "A new rifle swing starts its rebar and pressure burst at the displayed muzzle");
        Check(!loaded.Visible && pellet.GetNode<MeshInstance3D>("Rebar").Mesh == loaded.Mesh,
            "A launched bar takes the place of the loaded bar");
        int before = shooter.GetChildren().OfType<PneumaticPelletFlight>().Count();
        foreach (float interval in new[] { .25f, 1.15f })
        {
            shooter.Stats = new StatsSnapshot(shooter.UnitId, 10, 8, interval, 3, 10);
            uint sequence = shooter.State.SwingSequence + 1;
            shooter.ApplyServerState(shooter.State with { SwingSequence = sequence });
            float reload = interval * .52f;
            animation._Process(reload * .10f);
            Check(HoldingRail() && !loaded.Visible && !wheel.Basis.IsEqualApprox(Basis.Identity),
                "The wheels spin and the right hand stays on the rail during recoil");
            CheckHoseEndpoints(shooter);
            animation._Process(reload * .42f);
            Check(HoldingRail() && loaded.Visible && loaded.Position.Z > 0,
                "The next bar slides into view at the received cadence");
            animation._Process(reload * .60f);
            Check(HoldingRail() && loaded.Position.IsZeroApprox() && loaded.Visible,
                "The bar returns to the muzzle before the next server interval");
            CheckHoseEndpoints(shooter);
        }
        int after = shooter.GetChildren().OfType<PneumaticPelletFlight>().Count();
        var rack = shooter.GetNode<Node3D>("Visual/Rig/Mortar");
        var stowedRack = rack.Transform;
        animation._Process(5);
        Check(rack.Transform.IsEqualApprox(stowedRack), "Attacking alone never deploys the Taka; only the server's site mode does");
        shooter.ApplySiege(new SiegeSnapshot(shooter.UnitId, SiegeMode.Deployed, 0, 0));
        animation._Process(2);
        Check(after == before + 2 && shooter.GetChildren().OfType<PneumaticPelletFlight>().Count() == after && !burst.Visible,
            "Reload time cannot invent another shot and muzzle pressure expires without another state update");
        var rig = rifle.GetParent<Node3D>();
        float Height(string path) => rig.ToLocal(rig.GetNode<Node3D>(path).GlobalPosition).Y;
        foreach (string leg in new[] { "LeftLeg", "RightLeg" })
        {
            Check(Mathf.Abs(Height(leg + "/Shin/Foot") - .16f) < .005f &&
                Mathf.Abs(Height("Rear" + leg + "/Shin/Foot") - .16f) < .005f &&
                Height(leg + "/Shin") < .24f && Height("Rear" + leg + "/Shin") > .5f,
                "Only the front knees fold and all four soles stay planted");
        }
        Check(Height("Mortar/Muzzle") > Height("Head") && Height("RightArm/Elbow") < Height("RightArm"),
            "The rack rises above the cab while the gun arm stays down");
        var palm = rig.ToLocal(leftHand.GlobalPosition);
        Check(Mathf.Abs(palm.Y - .133f) < .006f && palm.Z < -1 &&
            leftHand.GlobalPosition.DistanceTo(leftGrip.GlobalPosition) > 1 && HoldingRail(),
            "The original barrel hand extends to the ground while the gun arm holds the rail");
        Vector3 facing = -shooter.GetNode<Node3D>("Visual").GlobalBasis.Z.Normalized();
        Vector3 Barrel() => (muzzle.GlobalPosition - rifle.GlobalPosition).Normalized();
        var mouth = rig.GetNode<Node3D>("Mortar/Muzzle");
        var round = rig.GetNode<MeshInstance3D>("Mortar/Round/Mesh");
        Vector3 exit = mouth.GlobalPosition;
        Vector3 bearing = (shooter.ActionTarget.GlobalPosition - shooter.GlobalPosition).Slide(Vector3.Up).Normalized();
        Check(Mathf.Abs(Barrel().Dot(facing)) < .2f && -mouth.GlobalBasis.Z.Normalized().Dot(bearing) > .5f,
            "The rack tilts toward the target while the rail stays across the chassis");
        shooter.ApplyServerState(shooter.State with { SwingSequence = shooter.State.SwingSequence + 1 });
        var lob = shooter.GetChildren().OfType<PneumaticPelletFlight>().Last();
        Check(lob.GlobalPosition.DistanceTo(exit) < .001f && !round.Visible && loaded.Visible,
            "The deployed shot leaves the rack without unloading the rail");
        lob._Process(.08);
        Check(lob.GlobalPosition.Y > exit.Y, "The mortar round climbs after launch");
        animation._Process(1);
        Check(round.Visible && round.Position.IsZeroApprox(), "The rack reloads");
        var visual = rig.GetParent<Node3D>();
        var original = visual.Rotation;
        var braced = leftHand.GlobalPosition;
        var cab = rig.GetNode<Node3D>("Head").GlobalTransform;
        var forward = mouth.GlobalBasis.Z;
        var aimed = shooter.ActionTarget;
        Vector3 home = aimed.GlobalPosition;
        Vector3 Around(float turn, float scale) => shooter.GlobalPosition
            + (home - shooter.GlobalPosition).Rotated(Vector3.Up, turn) * scale;
        aimed.GlobalPosition = Around(Mathf.Pi / 2, 1);
        visual.RotateY(Mathf.Pi / 2);
        animation._Process(1);
        Check(leftHand.GlobalPosition.IsEqualApprox(braced) &&
            rig.GetNode<Node3D>("Head").GlobalTransform.IsEqualApprox(cab) &&
            !mouth.GlobalBasis.Z.IsEqualApprox(forward), "Only the launcher traverses while planted");
        Vector3 flat = (aimed.GlobalPosition - shooter.GlobalPosition).Slide(Vector3.Up).Normalized();
        Check((-mouth.GlobalBasis.Z).Slide(Vector3.Up).Normalized().Dot(flat) > .95f,
            "The launcher turns to the target's bearing");
        float Climb() => (-mouth.GlobalBasis.Z).Normalized().Y;
        float far = Climb();
        aimed.GlobalPosition = Around(Mathf.Pi / 2, .15f);
        animation._Process(1.5f);
        Check(Climb() < far - .2f, "A close target gets a flatter launch than a far one");
        aimed.GlobalPosition = home;
        visual.Rotation = original;
        shooter.ApplyServerState(shooter.State with { Activity = UnitActivity.Idle, FocusId = 0 });
        shooter.ApplySiege(new SiegeSnapshot(shooter.UnitId, SiegeMode.Mobile, 0, 0));
        animation._Process(.5f);
        var carryGrip = rifle.GetNode<Node3D>("CarryGrip");
        Check(!burst.Visible && loaded.Visible && Mathf.Abs(Barrel().Dot(facing)) < .2f &&
            leftHand.GlobalPosition.DistanceTo(carryGrip.GlobalPosition) < .006f &&
            rightHand.GlobalPosition.DistanceTo(rightGrip.GlobalPosition) < .006f,
            "Out of combat the walker carries the rail across its front with both hands on it");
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
