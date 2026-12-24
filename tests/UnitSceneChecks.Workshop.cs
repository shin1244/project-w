using Godot;
using System.Linq;
using System.Threading.Tasks;

public partial class UnitSceneChecks
{
    private async Task CheckWorkshopSnapshots()
    {
        Receive("UNIT 5 9501 7 -7 3 1");
        Receive("UNIT 1 9502 8 -6 3 2");
        Units.TryGetUnit(9501, out Unit cannon);
        Units.TryGetUnit(9502, out Unit target);
        var motion = cannon.GetNode<WorkshopMachineVisual>("WorkshopMachineVisual");
        var fire = motion.GetNode<Node3D>("MuzzleFire");
        var rig = cannon.GetNode<Node3D>("Visual/Rig");
        var hull = rig.GetNode<Node3D>("Hull");
        var house = rig.GetNode<Node3D>("House");
        var muzzle = house.GetNode<Node3D>("Tube/Muzzle");
        Node3D[] pads = Enumerable.Range(0, 8).Select(i => rig.GetNode<Node3D>($"Leg{i}/Pad")).ToArray();
        Node3D[] shoes = Enumerable.Range(0, 4).Select(i => rig.GetNode<Node3D>($"Jack{i}/JackShoe")).ToArray();
        cannon.SetProcess(false);
        motion.SetProcess(false);
        void Run(float seconds) { for (float t = 0; t < seconds; t += 1 / 30f) { cannon._Process(1 / 30f); motion._Process(1 / 30f); } }
        int Shells() => cannon.GetChildren().OfType<WorkshopShellFlight>().Count(shell => !shell.IsQueuedForDeletion());
        void PlaceTarget(float x, float z) => target.ApplyServerPosition(cannon.GlobalPosition.X + x, cannon.GlobalPosition.Z + z);
        // 포구가 표적을 똑바로 지나는 정도(1이 정확).
        float Bore()
        {
            Vector3 to = (target.GlobalPosition - muzzle.GlobalPosition).Slide(Vector3.Up), along = (-muzzle.GlobalBasis.Z).Slide(Vector3.Up);
            return along.Normalized().Dot(to.Normalized());
        }

        // 이동 모드로 처음 보인 자세.
        Run(.1f);
        float mobileHeight = hull.Position.Y, stowed = shoes.Min(shoe => shoe.GlobalPosition.Y), level = pads.Min(pad => pad.GlobalPosition.Y);
        float gunLength = house.GetNode<Node3D>("Tube").Position.DistanceTo(house.GetNode<Node3D>("Barrel").Position);

        // 이미 펴진 채로 보이면 전환을 되풀이하지 않고 바로 그 자세다.
        PlaceTarget(3, -8);
        Receive("SIEGE_STATE 9501 DEPLOYED 0 0");
        Receive("STATE 9501 ATTACK 0 9502 80");
        Run(1);
        float siteHeight = hull.Position.Y;
        Check(siteHeight < mobileHeight && shoes.All(shoe => shoe.GlobalPosition.Y < stowed)
            && pads.All(pad => Mathf.Abs(pad.GlobalPosition.Y - level) < .02f), "A deployed pour cannon squats with all legs and jacks on the ground");
        Check(-muzzle.GlobalBasis.Z.Normalized().Y > .5f
            && house.GetNode<Node3D>("Tube").Position.DistanceTo(house.GetNode<Node3D>("Barrel").Position) > gunLength, "The deployed gun is raised and run out");
        Check(!fire.Visible && Shells() == 0, "Initial machine snapshots do not replay historical artillery shots");
        Receive("STATE 9501 ATTACK 0 9502 81");
        Check(fire.Visible && Shells() == 1
            && cannon.GetChildren().OfType<WorkshopShellFlight>().Single().GlobalPosition.IsEqualApprox(fire.GlobalPosition), "A new swing number fires one shell from the muzzle flash");
        Receive("STATE 9501 ATTACK 0 9502 81");
        Check(Shells() == 1, "Duplicate artillery snapshots do not duplicate a projectile");

        // 하체는 디딘 자리에 두고 상체만 표적을 따라 한 바퀴 돈다.
        Run(1.5f);
        Transform3D[] planted = pads.Concat(shoes).Append(hull).Select(part => part.GlobalTransform).ToArray();
        foreach (var (x, z) in new[] { (-8f, -2f), (-3f, 8f), (8f, 2f) })
        {
            PlaceTarget(x, z);
            Run(1.5f);
            Check(Bore() > .999f, "The gun bore tracks a target all the way round");
            Check(pads.Concat(shoes).Append(hull).Select((part, i) => part.GlobalTransform.Origin.DistanceTo(planted[i].Origin) < .02f).All(same => same),
                "Turning the engine house leaves the hull, legs and jacks planted");
        }

        // 전환: 서버 틱만 따른다. 늦게 온 공격으로는 쏘지 않고, 어느 순간에도 발이 땅을 뚫지 않는다.
        bool clear = true;
        void Play(string mode, uint begin)
        {
            // 동작을 짠 길이(SteamWalker.TransitionSeconds)와 다른 서버 시간으로 확인한다.
            const uint length = 60;
            cannon.EffectTick = begin;
            Receive($"SIEGE_STATE 9501 {mode} {begin} {begin + length}");
            for (uint tick = begin; tick <= begin + length; tick++)
            {
                cannon.EffectTick = tick;
                Run(1 / 30f);
                clear &= pads.All(pad => pad.GlobalPosition.Y > level - .02f);
            }
        }
        int before = Shells();
        cannon.EffectTick = 100;
        Receive("SIEGE_STATE 9501 PACKING 100 160");
        Receive("STATE 9501 ATTACK 0 9502 82");
        Run(.1f);
        Check(!fire.Visible && Shells() <= before, "A delayed attack state cannot fire while the artillery changes mode");
        Play("PACKING", 100);
        Receive("SIEGE_STATE 9501 MOBILE 0 0");
        Receive("STATE 9501 IDLE 0 0 82");
        Run(3);
        Check(Mathf.Abs(hull.Position.Y - mobileHeight) < .02f && shoes.All(shoe => shoe.GlobalPosition.Y > stowed - .02f), "Packing restores the raised hull and retracts every jack");
        Play("DEPLOYING", 300);
        Receive("SIEGE_STATE 9501 DEPLOYED 0 0");
        Run(3);
        Check(Mathf.Abs(hull.Position.Y - siteHeight) < .02f, "Deploying ends in the same pose as a deployed snapshot");
        Check(clear, "No foot sinks into the ground at any point of a mode change");
        Receive("SIEGE_STATE 9501 MOBILE 0 0");
        Run(1);

        // 이동 모드: 하체는 걷던 쪽을 보고, 상체가 표적 쪽으로 돈 다음에 쏜다.
        cannon.ApplyServerPosition(cannon.GlobalPosition.X, cannon.GlobalPosition.Z - .1f);
        Run(.5f);
        Vector3 forward = -hull.GlobalBasis.Z;
        PlaceTarget(8, 0);
        before = Shells();
        Receive("STATE 9501 ATTACK 0 9502 83");
        Check(Shells() == before, "The gun does not fire sideways before the engine house has turned");
        Run(.8f);
        Check(Shells() == before + 1, "The shot leaves once the engine house has turned");
        Run(1);
        Check(Bore() > .999f && forward.Normalized().Dot(-hull.GlobalBasis.Z.Normalized()) > .99f,
            "A standing pour cannon turns only its engine house toward the target");

        // 걷기: 걸은 거리만큼 크랭크가 돌고, 디딘 발은 미끄러지지 않는다.
        Receive("STATE 9501 IDLE 0 0 83");
        void Step(float distance) { cannon.ApplyServerPosition(cannon.GlobalPosition.X, cannon.GlobalPosition.Z - distance); motion._Process(1 / 30f); }
        for (int i = 0; i < 40; i++) Step(.1f);
        Node3D standing = pads.OrderBy(pad => pad.GlobalPosition.Y).ThenBy(pad => pad.GlobalPosition.Z).First();
        const float stride = .04f;
        int slid = 0;
        for (int i = 0; i < 60; i++)
        {
            Vector3[] from = pads.Select(pad => pad.GlobalPosition).ToArray();
            Step(stride);
            float least = pads.Select((pad, k) => Mathf.Abs(pad.GlobalPosition.Z - from[k].Z)).Min();
            if (least > stride * .4f) slid++;
        }
        Check(slid == 0, "Some Jansen foot always stays planted while the walker moves forward");
        Run(1);
        Vector3 resting = standing.Position;
        Run(.5f);
        Check(standing.Position.IsEqualApprox(resting), "The legs stop cycling when the unit stops");
        var pins = new Vector2[JansenLinkage.PinCount];
        bool rigid = true;
        for (int step = 0; step < 72; step++)
        {
            JansenLinkage.Solve(step * Mathf.Tau / 72, pins);
            foreach (var (from, to, length) in JansenLinkage.Bars)
                rigid &= Mathf.Abs(pins[from].DistanceTo(pins[to]) - length) < .01f;
        }
        Check(rigid, "The Jansen linkage keeps every bar at its own length through a whole crank turn");

        cannon.SetProcess(true);
        motion.SetProcess(true);
        Receive("HIDE 9502");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(!fire.Visible && Shells() == 0, "Hidden targets stop the muzzle flash and discard cosmetic shells");
        cannon.BeginDeath();
        motion._Process(1 / 30f);
        Check(cannon.FindChildren("*", nameof(CpuParticles3D), true, false).Cast<CpuParticles3D>().Where(smoke => !smoke.OneShot).All(smoke => !smoke.Emitting),
            "Death stops the exhaust smoke");
        Receive("HIDE 9501");
        Receive("SIEGE_STATE 9501 MOBILE 0 0");
        Check(!Units.TryGetUnit(9501, out _), "Late siege state cannot resurrect a hidden machine");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
