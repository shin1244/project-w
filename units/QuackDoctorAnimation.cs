using Godot;
using System.Collections.Generic;

// ASH (After-Sales Heavy, units/models/AshWalker.glb) animation controller.
// The server selects the patient and site mode; only move the hardware and operator locally.
//  - Mobile Mode: 4-legged spider-crane diagonal walk, rear-folded jib, close-range repair arm.
//  - Site Mode: 4 outrigger legs splayed wide, chassis lowered, tall truss crane erected & yawed toward patient.
public partial class QuackDoctorAnimation : Node
{
    private const float ThighLength = .58f, ShinLength = .68f;
    private const float BodyMoveY = .96f, BodySiteY = .56f;
    private const float Stride = 1.9f;
    private static readonly string[] LegNames = { "LegFL", "LegFR", "LegRL", "LegRR" };

    private sealed class Leg
    {
        public Node3D Thigh, Knee, Foot;
        public Vector3 HipOffset;
        public bool Front, Right, Landed = true;
    }

    private Unit _unit;
    private QuackDoctorRig _rig;
    private Node3D _body, _basket, _pilot, _wrench, _torch, _elbow, _clamp, _sparks;
    private Node3D _turret, _mast, _slide, _headstock, _lift, _jib, _hook, _cable;
    private Node3D _gearL, _gearR, _topGearL, _topGearR, _winchGear;
    private CpuParticles3D _steam;
    private readonly List<Leg> _legs = new();
    private Vector3 _last, _seat;
    private float _phase, _walk, _reach, _time, _jab = 1, _turretYaw, _gearSpin, _winchSpin, _lastDeploy;
    private bool _known;
    private SiegeMode _lastMode = SiegeMode.Mobile;
    public bool PreviewSite { get; set; }
    private float _previewDeployment;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<QuackDoctorRig>("Visual/Rig");
        _body = _rig.GetNode<Node3D>("Body");
        _basket = _body.GetNode<Node3D>("Basket");
        _seat = _basket.Position;
        _pilot = _basket.GetNode<Node3D>("Pilot");
        _wrench = _pilot.GetNode<Node3D>("Wrench");
        _torch = _body.GetNode<Node3D>("RightArm");
        _elbow = _torch.GetNode<Node3D>("Forearm");
        _clamp = _body.GetNode<Node3D>("LeftArm");
        _sparks = _elbow.GetNode<Node3D>("Tool/BeamOrigin/Sparks");
        _turret = _body.GetNode<Node3D>("CraneTurret");
        _mast = _turret.GetNode<Node3D>("CraneMast");
        _slide = _mast.GetNode<Node3D>("Slide");
        _headstock = _mast.GetNode<Node3D>("Headstock");
        _lift = _mast.GetNode<Node3D>("Lift");
        _jib = _mast.GetNode<Node3D>("CraneJib");
        _cable = _jib.GetNode<Node3D>("Cable");
        _hook = _jib.GetNode<Node3D>("Hook");
        _gearL = _body.GetNodeOrNull<Node3D>("SteamGearL");
        _gearR = _body.GetNodeOrNull<Node3D>("SteamGearR");
        _topGearL = _body.GetNodeOrNull<Node3D>("TopGearL");
        _topGearR = _body.GetNodeOrNull<Node3D>("TopGearR");
        _winchGear = _turret.GetNodeOrNull<Node3D>("WinchGear");
        BuildSteamPlume();

        foreach (string name in LegNames)
        {
            Node3D leg = _body.GetNode<Node3D>(name);
            _legs.Add(new Leg
            {
                Thigh = leg.GetNode<Node3D>(name + "Thigh"),
                Knee = leg.GetNode<Node3D>($"{name}Thigh/{name}Knee"),
                Foot = leg.GetNode<Node3D>($"{name}Thigh/{name}Knee/{name}Foot"),
                HipOffset = leg.Position,
                Front = leg.Position.Z < 0,
                Right = leg.Position.X > 0
            });
        }
        _unit.StateChanged += OnStateChanged;
        Pose(0);
    }

    public override void _Process(double delta)
    {
        if (_unit.IsDying)
        {
            _sparks.Hide();
            if (_steam != null) _steam.Emitting = false;
            SetProcess(false);
            return;
        }
        Pose((float)delta);
    }

    private void Pose(float dt)
    {
        float distance = _known ? _unit.GlobalPosition.DistanceTo(_last) : 0;
        _last = _unit.GlobalPosition;
        _known = true;
        _time += dt;

        SiegeSnapshot? siege = _unit.Siege;
        SiegeMode mode = siege?.Mode ?? SiegeMode.Mobile;
        if (mode == SiegeMode.Deploying && _lastMode != SiegeMode.Deploying && _unit.IsVisibleInTree())
            Sfx.At("ash-deploy", _unit.GlobalPosition);
        _lastMode = mode;
        _previewDeployment = Mathf.MoveToward(_previewDeployment, PreviewSite ? 1 : 0, dt);
        float deploy = siege?.DeploymentAt(_unit.RenderTick) ?? _previewDeployment;
        float deployDelta = Mathf.Abs(deploy - _lastDeploy);
        _lastDeploy = deploy;
        float site = Mathf.SmoothStep(0, 1, deploy);
        bool deployed = mode == SiegeMode.Deployed;

        if (distance >= 1) distance = 0;
        float rigScale = Mathf.Max(.01f, _rig.GlobalBasis.Z.Length());
        _phase = Mathf.PosMod(_phase + distance / (Stride * rigScale), 1);
        _walk = Mathf.MoveToward(_walk, distance > .0001f && site < .1f ? 1 : 0, dt * 9);

        float roll = Mathf.Sin(_phase * Mathf.Tau) * _walk;
        bool working = _unit.HealingTargetId != 0;
        _reach = Mathf.MoveToward(_reach, working ? 1 : 0, dt * 2);
        float work = Mathf.SmoothStep(0, 1, _reach);
        _jab = Mathf.Min(1, _jab + dt / .36f);
        float jab = Mathf.Sin(_jab * Mathf.Pi);
        float turn = Mathf.Sin(_time * 7) * work;

        // Body drops onto planted feet while walking and lowers firmly when entering Site Mode.
        float fall = Mathf.PosMod(_phase * 2, 1);
        float impact = (fall < .12f ? Mathf.SmoothStep(0, 1, fall / .12f) : 1 - Mathf.SmoothStep(0, 1, (fall - .12f) / .6f)) * _walk;
        float bodyY = Mathf.Lerp(BodyMoveY, BodySiteY, site) - .07f * impact;
        _body.Position = new Vector3(0, bodyY, 0);
        _body.Rotation = new Vector3((-.09f * work * (1 - site)) - .025f * impact, .03f * roll, -.045f * roll);

        // Continuous external-combustion flywheel, top-deck turbine gear, crane winch, and chimney steam.
        float load = _walk * 2.8f + work * 2.6f + (deployDelta > .0001f ? 3.2f : 0f) + site * .65f;
        _gearSpin = Mathf.PosMod(_gearSpin + dt * (1.25f + load), Mathf.Tau);
        if (_gearL != null) _gearL.Rotation = new Vector3(_gearSpin, 0, 0);
        if (_gearR != null) _gearR.Rotation = new Vector3(_gearSpin, 0, 0);
        if (_topGearL != null) _topGearL.Rotation = new Vector3(0, _gearSpin * 1.2f, 0);
        if (_topGearR != null) _topGearR.Rotation = new Vector3(0, -_gearSpin * 1.2f, 0);
        float winchRate = (deployDelta > .0001f ? 7.5f : 0f) + (deployed && working ? 2.4f : .45f);
        _winchSpin = Mathf.PosMod(_winchSpin + dt * winchRate, Mathf.Tau);
        if (_winchGear != null) _winchGear.Rotation = new Vector3(_winchSpin, 0, 0);
        if (_steam != null)
        {
            _steam.Emitting = _unit.IsVisibleInTree();
            _steam.SpeedScale = 1f + .35f * _walk + .45f * work + (deployDelta > .0001f ? .7f : 0f);
        }

        // 4-legged spider-crane 2-joint IK (diagonal trot in Mobile Mode, wide outriggers in Site Mode).
        MachineWeight weight = _unit.GetNodeOrNull<MachineWeight>("MachineWeight");
        if (weight != null) weight.FootfallDriven = true;
        for (int i = 0; i < _legs.Count; i++)
        {
            Leg leg = _legs[i];
            float sx = leg.Right ? 1 : -1, sz = leg.Front ? -1 : 1;
            Vector3 moveFoot = new(sx * .72f, 0, sz * .64f);
            Vector3 siteFoot = new(sx * 1.18f, 0, sz * 1.04f);
            Vector3 foot = moveFoot.Lerp(siteFoot, site);

            // Diagonal pairs (FL+RR vs FR+RL) alternate swing phase while walking.
            float pairPhase = Mathf.PosMod(_phase + (leg.Front == leg.Right ? .5f : 0f), 1);
            float swing = Mathf.Clamp((pairPhase - .55f) / .45f, 0, 1);
            float lift = Mathf.Sin(Mathf.Pi * Mathf.Pow(swing, .8f)) * .22f * _walk;
            float strideZ = (pairPhase - .275f - Mathf.SmoothStep(0, 1, swing)) * (Stride * .45f) * _walk;
            foot += new Vector3(0, lift, strideZ);

            bool landed = lift < .015f;
            if (landed && !leg.Landed && _walk > .5f && distance > 0 && weight != null)
                weight.Stomp(leg.Foot.GlobalPosition);
            leg.Landed = landed;

            PlaceLeg(leg, _body.Position + leg.HipOffset, foot, new Vector3(sx, 0, -sz * .6f));
        }

        // Slide the rigid stages inside one another. Only the hanging cable changes length.
        // Fold the mast behind the hull. Counter-rotate the jib so its tip stays
        // above the rear hinge until the pivot clears the deck.
        float raise = Mathf.SmoothStep(0, .72f, site);
        float unfold = Mathf.SmoothStep(.16f, .82f, site);
        float mastAngle = 101f * (1 - raise);
        float boomAngle = 90f * (1 - unfold);
        _mast.Rotation = Vector3.Right * Mathf.DegToRad(mastAngle);
        float travel = Mathf.Lerp(.20f, .44f, Mathf.SmoothStep(.5f, .88f, site));
        _slide.Position = Vector3.Up * (-.14f + travel);
        _lift.Position = Vector3.Up * (-.14f + 2 * travel);
        _headstock.Position = _jib.Position = Vector3.Up * (.36f + 2 * travel);
        _jib.Rotation = Vector3.Right * Mathf.DegToRad(boomAngle - mastAngle);
        _hook.Visible = _cable.Visible = site > .87f;
        if (_hook.Visible)
        {
            float hookScale = Mathf.Clamp((site - .87f) / .13f, .05f, 1f);
            _cable.Scale = new Vector3(1, hookScale, 1);
            _hook.Position = _cable.Position + Vector3.Up * (.62f * (1 - hookScale));
            _hook.Rotation = new Vector3(.08f * work * Mathf.Sin(_time * 2.5f), 0, .05f * Mathf.Cos(_time * 2.1f));
        }

        // Rotate deployed crane turret smoothly toward the patient when healing in Site Mode.
        float targetYaw = 0;
        if (deployed && _unit.HealingTarget is Node3D patient)
        {
            Vector3 local = _body.ToLocal(patient.GlobalPosition);
            targetYaw = Mathf.Atan2(-local.X, -local.Z);
        }
        _turretYaw = Mathf.LerpAngle(_turretYaw, targetYaw, Mathf.Min(1, dt * 6));
        _turret.Rotation = new Vector3(0, _turretYaw * site, 0);

        // Front operator basket & close-range repair arm.
        _basket.Position = _seat + Vector3.Forward * (.24f * work);
        _basket.Rotation = new Vector3(.11f * work * (1 - site), 0, 0);
        _pilot.Rotation = new Vector3(-.32f * work + .04f * turn, 0, 0);
        _wrench.Rotation = new Vector3(-.60f * work, 0, -.40f * turn + (_rig.Overtime ? .56f : 0));
        _torch.Rotation = new Vector3(.38f * work + .28f * jab - .10f * roll, -.16f * work, 0);
        _elbow.Rotation = new Vector3(.16f * work + .045f * turn, 0, 0);
        _clamp.Rotation = new Vector3(.42f * work + .10f * roll, .18f * work, 0);
        _sparks.Visible = working && !deployed && work > .78f && Mathf.Sin(_time * 33) > -.18f;
        _sparks.Rotation = new Vector3(0, 0, _time * 5);
    }

    private void BuildSteamPlume()
    {
        Node3D stack = _body.GetNodeOrNull<Node3D>("SteamStack");
        Vector3 origin = stack?.Position ?? new Vector3(.36f, 1.16f, .43f);
        _steam = SteampunkHardware.CreateSteamPlume("BoilerSteam", origin);
        _body.AddChild(_steam);
    }

    private void PlaceLeg(Leg leg, Vector3 hipRig, Vector3 footRig, Vector3 outward)
    {
        Vector3 d = footRig - hipRig;
        float dist = Mathf.Clamp(d.Length(), .05f, ThighLength + ShinLength - .02f);
        Vector3 dir = d / Mathf.Max(d.Length(), .0001f);
        Vector3 hint = (Vector3.Up * 1.4f + outward.Normalized() * .7f).Normalized();
        Vector3 bend = hint - dir * hint.Dot(dir);
        bend = bend.LengthSquared() < 1e-6f ? Vector3.Up : bend.Normalized();
        float cosA = Mathf.Clamp((ThighLength * ThighLength + dist * dist - ShinLength * ShinLength) / (2 * ThighLength * dist), -1, 1);
        float sinA = Mathf.Sqrt(Mathf.Max(0, 1 - cosA * cosA));
        Vector3 kneeRig = hipRig + dir * (ThighLength * cosA) + bend * (ThighLength * sinA);

        // Aim Thigh (-Z) from hip -> knee and Knee (-Z) from knee -> foot in rig-local space.
        Transform3D rigGlobal = _rig.GlobalTransform;
        Vector3 hipG = rigGlobal * hipRig;
        Vector3 kneeG = rigGlobal * kneeRig;
        Vector3 footG = rigGlobal * footRig;
        leg.Thigh.GlobalPosition = hipG;
        if (hipG.DistanceSquaredTo(kneeG) > 1e-6f) leg.Thigh.LookAt(kneeG, Vector3.Up);
        leg.Knee.GlobalPosition = kneeG;
        if (kneeG.DistanceSquaredTo(footG) > 1e-6f) leg.Knee.LookAt(footG, Vector3.Up);
        leg.Foot.GlobalPosition = footG;
        leg.Foot.GlobalBasis = _rig.GlobalBasis;
    }

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (swung) _jab = 0;
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_unit)) _unit.StateChanged -= OnStateChanged;
    }
}
