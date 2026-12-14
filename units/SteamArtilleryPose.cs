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
    public const float Stride = .57f;
    private const float HullDrop = .55f;
    private const float SiegeRecoilDepth = .7f;
    private readonly List<Leg> _legs = new();
    public Node3D MobileMuzzle { get; }
    public Node3D SiegeMuzzle { get; }
    private static readonly (int From, int To)[] Links = { (0, 1), (0, 2), (1, 3), (2, 3), (3, 4), (2, 4), (4, 5), (2, 5) };
    private static readonly string[] LinkNames = { "AB", "AC", "BD", "CD", "DE", "CE", "EF", "CF" };

    private sealed class Leg
    {
        public Node3D Root, Foot, Web;
        public readonly Node3D[] Links = new Node3D[8], Joints = new Node3D[6];
        public readonly Vector3[] Points = new Vector3[6];
        public Vector3 Rest;
        public int Side, Index;
    }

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
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 4; i++)
            {
                var root = rig.GetNode<Node3D>($"Legs/{(side < 0 ? "Left" : "Right")}{i}");
                var leg = new Leg { Root = root, Web = root.GetNode<Node3D>("Web"), Foot = root.GetNode<Node3D>("Foot"), Rest = root.Position, Side = side, Index = i };
                for (int link = 0; link < LinkNames.Length; link++) leg.Links[link] = root.GetNode<Node3D>("Link" + LinkNames[link]);
                for (int joint = 0; joint < 6; joint++) leg.Joints[joint] = root.GetNode<Node3D>("Joint" + (char)('A' + joint));
                _legs.Add(leg);
            }
    }

    private static float Ease(float value) => Mathf.SmoothStep(0, 1, Mathf.Clamp(value, 0, 1));

    public void Apply(float deployment, float gait, float walk, float recoil, bool siegeShot, float siegeTravel, float dt, bool returnAim,
        bool mobileAttacking, Vector3? target)
    {
        // Tuck the legs, then lower the hull while keeping the underside vents clear. Equal ticks reproduce the same pose.
        float fold = Ease(deployment / .72f), settle = Ease((deployment - .15f) / .85f);
        float gun = Ease((deployment - .28f) / .72f);
        float bob = Mathf.Sin(gait * 2) * .025f * walk * (1 - fold);
        _hull.Position = _hullRest + Vector3.Down * (HullDrop * settle) + Vector3.Up * bob;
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
        foreach (Leg leg in _legs) ApplyLeg(leg, gait, fold, settle, bob);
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

    private static void ApplyLeg(Leg leg, float gait, float fold, float settle, float bob)
    {
        float phase = gait + (leg.Index % 2) * Mathf.Pi + (leg.Side < 0 ? 0 : Mathf.Pi);
        // Alternating groups of four. A planted foot travels backwards at ground speed.
        float t = Mathf.PosMod(phase, Mathf.Tau) / Mathf.Tau;
        float swing = Mathf.Max(0, (t - .56f) / .44f);
        float stride = (t - .28f - Ease(swing)) * Stride * (1 - fold);
        float lift = Mathf.Pow(Mathf.Sin(swing * Mathf.Pi), 2) * .175f * (1 - fold);
        float crank = Mathf.Sin(phase) * .074f * (1 - fold);
        int s = leg.Side;
        var p = leg.Points;
        // Corner pairs spread out as stabilisers. The two inner pairs tuck under the body.
        bool corner = leg.Index is 0 or 3;
        float spread = (corner ? .234f : -.165f) * fold;
        float reach = (leg.Index == 0 ? -.45f : leg.Index == 3 ? .45f : 0) * fold + stride;
        leg.Root.Position = leg.Rest - Vector3.Up * (HullDrop * settle);
        p[0] = Vector3.Up * bob;
        p[1] = new Vector3(s * (.23f + spread * .4f), .085f + crank, -.14f + reach * .36f);
        p[2] = new Vector3(s * .22f, -.23f + settle * .09f, .14f + reach * .21f);
        p[3] = new Vector3(s * (.56f + spread), -.37f + lift * .48f + settle * .21f, -.13f + reach * .73f);
        p[4] = new Vector3(s * (.39f + spread), -.63f + lift * .66f + settle * .294f, .14f + reach * .8f);
        p[5] = new Vector3(s * (.48f + spread), .075f + lift - leg.Root.Position.Y, reach);
        for (int i = 0; i < leg.Links.Length; i++)
        {
            Vector3 from = p[Links[i].From], to = p[Links[i].To], direction = to - from;
            Vector3 y = direction.Normalized();
            Vector3 x = y.Cross(Vector3.Forward).Normalized(), z = x.Cross(y).Normalized();
            leg.Links[i].Transform = new Transform3D(new Basis(x, direction, z), (from + to) * .5f);
        }
        Vector3 cd = p[3] - p[2], ce = p[4] - p[2];
        leg.Web.Transform = new Transform3D(new Basis(cd, ce, cd.Cross(ce).Normalized()), p[2]);
        for (int i = 0; i < leg.Joints.Length; i++) leg.Joints[i].Position = p[i];
        leg.Foot.Position = p[5];
    }
}
