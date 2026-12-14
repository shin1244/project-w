using Godot;
using System.Collections.Generic;

// A presentation rig, not a simulation: deployment comes from the server and walking from rendered distance.
internal sealed class SteamArtilleryPose
{
    private readonly Node3D _aim, _hull, _mobileTurret, _mainTurret, _mobileBarrel, _mainBarrel;
    private readonly Node3D _elevationGear, _traversePinion, _sleeve, _tube, _blade;
    private readonly Node3D[] _arms;
    private readonly List<(Node3D Ram, Node3D Shoe, Vector3 Stowed, Vector3 Anchor)> _jacks = new();
    private readonly Vector3 _sleeveRest, _tubeRest, _bladeRest;
    private readonly Vector3 _hullRest, _mobileBarrelRest, _mainBarrelRest, _pinionRest;
    private float _mobileAimYaw, _mainAimYaw;
    // Must match tools/build_workshop_units.gd (LEG_SCALE, LEG_PAD): Jansen units to rig units, pad sole below the foot pin.
    private const float LegScale = .013f, LegPad = .09f;
    // Deployed, every crank parks with its pin straight down, so both legs of a pair are mirror images.
    private const float StanceCrank = 3 * Mathf.Pi / 2;
    private readonly Vector2[] _pins = new Vector2[JansenLinkage.PinCount];
    /// <summary>Rig units a grounded foot slides back per crank radian; the walker turns its cranks by distance over this.</summary>
    public float StanceTravelPerRadian { get; }
    // The mixer drum turns all the time: walking, deployed or idle.
    private readonly Node3D _drum;
    private readonly float _drumTilt;
    private float _drumAngle;
    private const float DrumSpeed = 1.3f;
    private const float HullDrop = .55f;
    private const float SiegeRecoilDepth = .7f;
    private readonly List<Leg> _legs = new();
    public Node3D MobileMuzzle { get; }
    public Node3D SiegeMuzzle { get; }
    private sealed class Leg
    {
        public Node3D Root, Crank, Upper, Lower, Foot;
        public Node3D[] Rods;
        public Vector3 Rest;
        public int Side;
        public bool Mirrored;
        public float Phase;
    }
    // Rod nodes baked by the build script, each from its first pin toward its second.
    private static readonly (string Name, int From, int To)[] Rods =
    {
        ("LinkJ", JansenLinkage.Crank, JansenLinkage.Upper), ("LinkK", JansenLinkage.Crank, JansenLinkage.Lower),
        ("LinkC", JansenLinkage.Fixed, JansenLinkage.Lower), ("LinkF", JansenLinkage.Back, JansenLinkage.Knee),
    };

    private void PlaceBlade(float deployment)
    {
        float lower = Ease((deployment - .38f) / .62f);
        _blade.Position = _bladeRest.Lerp(new Vector3(0, -_hullRest.Y + HullDrop, -2.32f), lower);
        for (int i = 0; i < _arms.Length; i++)
        {
            float x = i == 0 ? -.46f : .46f;
            Vector3 from = new(x, .092f, -1.72f);
            Vector3 to = _blade.Position + new Vector3(x, .233f, 0);
            Vector3 span = to - from;
            _arms[i].Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Atan2(span.Z, span.Y)) * Basis.FromScale(new Vector3(1, span.Length(), 1)), (from + to) * .5f);
        }
    }

    public SteamArtilleryPose(Node3D rig)
    {
        _aim = rig.GetNode<Node3D>("Aim");
        _hull = rig.GetNode<Node3D>("Hull");
        _mobileTurret = _hull.GetNode<Node3D>("MobileTurret");
        _mainTurret = _hull.GetNode<Node3D>("MainTurret");
        _mobileBarrel = _mobileTurret.GetNode<Node3D>("Barrel");
        _mainBarrel = _mainTurret.GetNode<Node3D>("Barrel");
        var mainTube = _mainBarrel.GetNode<Node3D>("Tube");
        MobileMuzzle = _mobileBarrel.GetNode<Node3D>("Tube/Muzzle");
        SiegeMuzzle = mainTube.GetNode<Node3D>("Muzzle");
        _elevationGear = _mainTurret.GetNode<Node3D>("LeftGear");
        _tube = mainTube;
        _sleeve = _mainBarrel.GetNode<Node3D>("Sleeve");
        _blade = _hull.GetNode<Node3D>("Blade");
        _arms = new[] { _hull.GetNode<Node3D>("BladeArmLeft"), _hull.GetNode<Node3D>("BladeArmRight") };
        foreach (string name in new[] { "LFront", "RFront", "LRear", "RRear" })
        {
            var jack = _hull.GetNode<Node3D>("Jack" + name);
            var shoe = jack.GetNode<Node3D>("Shoe");
            _jacks.Add((jack.GetNode<Node3D>("Ram"), shoe, shoe.Position, jack.Position));
        }
        _sleeveRest = _sleeve.Position;
        _tubeRest = _tube.Position;
        _bladeRest = _blade.Position;
        _traversePinion = _hull.GetNode<Node3D>("TraversePinion");
        _hullRest = _hull.Position; _mobileBarrelRest = _mobileBarrel.Position;
        _mainBarrelRest = _mainBarrel.Position;
        _pinionRest = _traversePinion.Rotation;
        _drum = _mainTurret.GetNode<Node3D>("Drum");
        _drumTilt = _drum.Rotation.X;
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 4; i++)
            {
                var root = rig.GetNode<Node3D>($"Legs/{(side < 0 ? "Left" : "Right")}{i}");
                var leg = new Leg
                {
                    Root = root, Rest = root.Position, Side = side, Mirrored = i % 2 == 1,
                    Crank = root.GetNode<Node3D>("Crank"), Upper = root.GetNode<Node3D>("UpperTriangle"),
                    Lower = root.GetNode<Node3D>("LowerTriangle"), Foot = root.GetNode<Node3D>("Foot"),
                    // Front and rear cranks half a turn apart, the two sides a quarter turn apart.
                    Phase = (i < 2 ? 0 : Mathf.Pi) + (side < 0 ? 0 : Mathf.Pi / 2),
                    Rods = new Node3D[Rods.Length],
                };
                for (int rod = 0; rod < Rods.Length; rod++) leg.Rods[rod] = root.GetNode<Node3D>(Rods[rod].Name);
                _legs.Add(leg);
            }
        StanceTravelPerRadian = MeasureStanceTravel();
    }

    // Foot speed at the bottom of its flat stroke, so walking cranks keep planted feet from sliding.
    private float MeasureStanceTravel()
    {
        float lowest = float.MaxValue, angle = 0;
        for (int step = 0; step < 360; step++)
        {
            JansenLinkage.Solve(step * Mathf.Tau / 360, _pins);
            if (_pins[JansenLinkage.Foot].Y < lowest) { lowest = _pins[JansenLinkage.Foot].Y; angle = step * Mathf.Tau / 360; }
        }
        const float delta = .01f;
        JansenLinkage.Solve(angle + delta, _pins);
        float ahead = _pins[JansenLinkage.Foot].X;
        JansenLinkage.Solve(angle - delta, _pins);
        return Mathf.Abs(ahead - _pins[JansenLinkage.Foot].X) / (2 * delta) * LegScale;
    }

    private static float Ease(float value) => Mathf.SmoothStep(0, 1, Mathf.Clamp(value, 0, 1));

    public void Apply(float deployment, float gait, float walk, float recoil, bool siegeShot, float siegeTravel, float dt, bool returnAim,
        bool mobileAttacking, Vector3? target)
    {
        // Tuck the legs, then lower the hull while keeping the underside vents clear. Equal ticks reproduce the same pose.
        float fold = Ease(deployment / .72f), settle = Ease((deployment - .15f) / .85f);
        float gun = Ease((deployment - .28f) / .72f);
        // Jansen feet run a flat stroke, so the hull glides without bobbing.
        _hull.Position = _hullRest + Vector3.Down * (HullDrop * settle);
        _drumAngle = Mathf.PosMod(_drumAngle + dt * DrumSpeed, Mathf.Tau);
        _drum.Basis = new Basis(Vector3.Right, _drumTilt) * new Basis(Vector3.Back, _drumAngle);
        if (returnAim) _aim.Rotation = new Vector3(0, Mathf.LerpAngle(_aim.Rotation.Y, 0, Mathf.Min(1, dt * 8)), 0);
        if (target is Vector3 point)
        {
            // The guns have different pivots, offset from Unit/Aim. Aim each horizontal bore through the actual target.
            _mobileAimYaw = mobileAttacking ? YawTo(_mobileTurret, point, _mobileAimYaw) : 0;
            _mainAimYaw = YawTo(_mainTurret, point, _mainAimYaw);
        }
        else
        {
            _mobileAimYaw = 0;
            if (returnAim) _mainAimYaw = _aim.Rotation.Y;
        }
        _mobileTurret.Rotation = new Vector3(0, _mobileAimYaw, 0);
        float mainYaw = Mathf.LerpAngle(0, _mainAimYaw, gun);
        _mainTurret.Rotation = new Vector3(0, mainYaw, 0);
        // Preserve the existing horizontal traverse animation.
        _traversePinion.Rotation = _pinionRest + Vector3.Up * (-mainYaw * 4);
        _mobileBarrel.Position = _mobileBarrelRest + Vector3.Back * (siegeShot ? 0 : recoil * .11f);
        _mobileBarrel.Rotation = Vector3.Left * (1.15f * Ease(deployment / .42f));
        float elevation = Mathf.Lerp(.035f, .64f, gun);
        _mainBarrel.Rotation = Vector3.Right * elevation;
        _elevationGear.Rotation = Vector3.Right * elevation;
        _mainBarrel.Position = _mainBarrelRest + _mainBarrel.Basis.Z * (siegeTravel * SiegeRecoilDepth);
        float extend = Ease((deployment - .45f) / .55f);
        _sleeve.Position = _sleeveRest + Vector3.Forward * (.417f * extend);
        _tube.Position = _tubeRest + Vector3.Forward * (1.035f * extend);
        foreach (Leg leg in _legs) ApplyLeg(leg, gait, fold, settle);
        PlaceBlade(deployment);
        // Swing clear of the folded links before lowering the horizontal pads.
        float spread = Ease((deployment - .22f) / .53f);
        float lower = Ease((deployment - .65f) / .35f);
        foreach (var (ram, shoe, rest, anchor) in _jacks)
        {
            Vector3 pad = rest + new Vector3(Mathf.Sign(anchor.X) * .68f, 0, Mathf.Sign(anchor.Z) * .32f) * spread;
            pad.Y = Mathf.Lerp(rest.Y, -_hull.Position.Y - anchor.Y, lower);
            shoe.Position = pad;
            Vector3 span = pad + Vector3.Up * .13f;
            var axis = new Basis(new Quaternion(Vector3.Up, span.Normalized()));
            ram.Transform = new Transform3D(axis * Basis.FromScale(new Vector3(1, span.Length(), 1)), span * .5f);
        }
    }

    private static float YawTo(Node3D turret, Vector3 target, float fallback)
    {
        Vector3 direction = turret.GetParent<Node3D>().ToLocal(target) - turret.Position;
        direction.Y = 0;
        return direction.LengthSquared() > .000001f ? Mathf.Atan2(-direction.X, -direction.Z) : fallback;
    }

    private void ApplyLeg(Leg leg, float gait, float fold, float settle)
    {
        // One crank angle per pair; the mirrored leg sees it from the other side (pi - angle).
        float crank = Mathf.LerpAngle(gait + leg.Phase, StanceCrank, fold);
        JansenLinkage.Solve(leg.Mirrored ? Mathf.Pi - crank : crank, _pins);
        float mirror = leg.Mirrored ? -1 : 1;
        Vector3 Pin(int pin) => new(0, _pins[pin].Y * LegScale, mirror * _pins[pin].X * LegScale);
        leg.Crank.Rotation = new Vector3(RodAngle(Vector3.Zero, Pin(JansenLinkage.Crank)), 0, 0);
        for (int i = 0; i < Rods.Length; i++) Place(leg.Rods[i], Pin(Rods[i].From), Pin(Rods[i].To));
        Place(leg.Upper, Pin(JansenLinkage.Fixed), Pin(JansenLinkage.Upper));
        Place(leg.Lower, Pin(JansenLinkage.Lower), Pin(JansenLinkage.Knee));
        Vector3 foot = Pin(JansenLinkage.Foot);
        leg.Foot.Position = foot;

        leg.Root.Position = leg.Rest + Vector3.Down * (HullDrop * settle);
        // The linkage is rigid, so a settling hull splays each leg sideways about its crank axle just enough to keep
        // the pad on the ground. Zero while the pad already clears the ground, so walking legs never splay.
        float splay = Mathf.Acos(Mathf.Clamp((leg.Root.Position.Y - LegPad) / -foot.Y, 0, 1));
        leg.Root.Rotation = new Vector3(0, 0, leg.Side * splay);
        // Pads stay level however the leg leans.
        leg.Foot.Rotation = -leg.Root.Rotation;
    }

    // The build script bakes every rod along +Z from its first pin; turning about X lays it onto the pins.
    private static float RodAngle(Vector3 from, Vector3 to) => Mathf.Atan2(-(to.Y - from.Y), to.Z - from.Z);
    private static void Place(Node3D rod, Vector3 from, Vector3 to)
    {
        rod.Position = from;
        rod.Rotation = new Vector3(RodAngle(from, to), 0, 0);
    }
}
