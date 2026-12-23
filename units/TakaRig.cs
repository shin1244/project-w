using Godot;
using System;
using System.Collections.Generic;
using static SteamWalker;

// 타카(units/models/SteamTaka.glb, tools/build_steam_taka.py)의 자세 계산. 서버를 모르고, TakaAnimation이 알려 준
// 전환 시각·이동 거리·겨눌 자리·발사만으로 다리·몸통·철근총·사출기를 맞춘다. 좌표는 모델 단위이고 앞이 -Z다.
//  - 이동 모드는 오른쪽 어깨 철근총으로 굵은 철근 하나를 곧게 쏜다.
//  - 현장 모드는 몸을 앞으로 숙여 네 발을 박고, 등 뒤 사출기만 360도 돌려 철근 한 줄(넷)을 박격포처럼 쏜다.
//  - 서버는 공격하는 순간 맞은 것으로 치므로 준비 동작 없이 바로 쏘고, 무게는 반동과 재장전으로 보인다.
public sealed class TakaRig
{
    public const float ShotSeconds = 1.1f, VolleySeconds = 1;
    // 발이 앞뒤로 움직이는 반폭과, 한 주기에서 발을 드는 비율.
    private const float StrideHalf = .92f, LiftPart = .38f;
    private const float MobileHeight = 1.25f, SiteHeight = .92f;
    // 현장 모드에서 앞으로 숙인 각(라디안).
    private const float Tip = .54f;
    // 정강이 피스톤이 늘어나는 한계.
    private const float ShinReach = 1.99f;
    private const int RowLength = 4, RowCount = 3, HoseRibs = 24;
    // 표적이 뒤에 있으면 사출기가 도는 동안 이만큼까지 발사를 늦춘다.
    private const float VolleyPatience = .4f;

    private static readonly Vector3 BodyRest = new(0, MobileHeight, 0), Shoulder = new(1.1f, 1.5f, -.1f);
    private static readonly Vector3 MastFoot = new(.04f, .6f, 1.02f), HoseOutlet = new(.62f, 1.22f, .6f);
    private static readonly string[] LegNames = { "LF", "RF", "LB", "RB" };
    private static readonly string[] GunParts = { "Gun", "GunGear", "Barrel", "Spike" };
    // 걸을 때는 대각선 두 다리가 아주 조금 어긋나게 디딘다. 전환 때는 하나씩 옮긴다.
    private static readonly float[] LegBeats = { 0, .5f, .56f, .06f };
    private static readonly float[] LegDeployStarts = { .2f, .4f, .62f, .8f }, LegPackStarts = { 1.72f, 1.92f, 1.34f, 1.52f };

    private sealed class Leg
    {
        public Node3D Thigh, Knee, Shin, Rod, Foot, Pins;
        public CpuParticles3D Jet, Dust;
        // Out은 몸에서 바깥으로 향하는 방향, Hip은 몸통 기준.
        public Vector3 Out, Side, Hip, FootRest, PinOffset;
        public Basis ThighRest, ShinRest;
        public float ThighLength, Beat, DeployStart, PackStart;
        public bool Front, Down = true;
    }

    // 전환 시각 하나에서 정해지는 값들(0..1). Strain은 힘에 겨운 정도, GunStowed는 총을 앞으로 밀어 비켜 둔 정도.
    private readonly record struct Stage(float Tipped, float Pins, float Lift, float Swing, float Ready, float Strain, float GunStowed);

    private readonly Node3D _root, _body, _gun, _gear, _barrel, _spike, _table, _mastLow, _mastHigh, _box;
    private readonly MultiMesh _rack, _hose;
    private readonly MultiMeshInstance3D _hoseView;
    private readonly List<Leg> _legs = new();
    private readonly TakaEffects _effects;
    private readonly StandardMaterial3D _ember;
    private readonly float[] _loaded = new float[RowLength * RowCount];
    private float _time, _lastClock = -1, _gait, _walk, _sink, _sinkSpeed, _chuff, _heat, _jolt, _joltAge = 9, _strain, _tremble;
    private float _shotAge = 9, _volleyAge = 9, _shotRate = 1, _volleyRate = 1, _waiting = -1;
    private float _yaw, _pitch = Mathf.DegToRad(62), _gearTurn;
    private bool _pinsIn, _tipped, _racked;
    private int _row;
    private Vector3 _gunAim, _siteAim;
    private bool _gunAimed, _siteAimed;

    // 날아가는 철근이 나눠 쓰는 메시(끝이 원점, 앞이 -Z).
    public Mesh Rebar { get; }
    // 발사구를 떠난 철근의 끝(세계 좌표), 박격포인지, 몇 번째 철근인지.
    public event Action<Vector3, bool, int> Fired;
    // 표적이 사거리의 어디쯤인지(0 가까움, 1 멂). 사출기 각도와 포물선 높이를 함께 정한다.
    public float Loft { get; private set; } = 1;

    public TakaRig(Node3D root)
    {
        _root = root;
        Node3D Part(string name) => root.GetNode<Node3D>(name);
        _body = Part("Body");
        foreach (string name in GunParts)
        {
            Node3D part = Part(name);
            Vector3 at = part.Position - BodyRest;
            root.RemoveChild(part);
            _body.AddChild(part);
            part.Position = at;
        }
        _gun = _body.GetNode<Node3D>("Gun"); _gear = _body.GetNode<Node3D>("GunGear");
        _barrel = _body.GetNode<Node3D>("Barrel"); _spike = _body.GetNode<Node3D>("Spike");
        _table = Part("Turntable"); _mastLow = Part("MastLow"); _mastHigh = Part("MastHigh"); _box = Part("Box");
        for (int i = 0; i < LegNames.Length; i++) _legs.Add(CreateLeg(LegNames[i], i));
        _ember = Paint(root);
        (_rack, _) = Repeat("Rebar", _box, "Rebars", _loaded.Length);
        (_hose, _hoseView) = Repeat("Rib", root, "Hose", HoseRibs);
        Rebar = _rack.Mesh;
        Array.Fill(_loaded, 1);
        _effects = new TakaEffects(root, _body, _box);
    }

    private Leg CreateLeg(string name, int order)
    {
        Node3D Part(string part) => _root.GetNode<Node3D>(part + name);
        var leg = new Leg
        {
            Thigh = Part("Thigh"), Knee = Part("Knee"), Shin = Part("Shin"), Rod = Part("Rod"), Foot = Part("Foot"), Pins = Part("Pins"),
            Beat = LegBeats[order], DeployStart = LegDeployStarts[order], PackStart = LegPackStarts[order], Front = order < 2
        };
        Vector3 hip = leg.Thigh.Position, knee = leg.Knee.Position, foot = leg.Foot.Position;
        leg.Out = (foot * new Vector3(1, 0, 1)).Normalized();
        leg.Side = leg.Out.Cross(Vector3.Up).Normalized();
        leg.Hip = hip - BodyRest;
        leg.FootRest = foot;
        leg.PinOffset = leg.Pins.Position - foot;
        leg.ThighLength = hip.DistanceTo(knee);
        leg.ThighRest = BoneBasis(knee - hip, leg.Side).Inverse();
        leg.ShinRest = BoneBasis(foot - knee, leg.Side).Inverse();
        leg.Jet = SteamEffects.Steam(leg.Knee, leg.Out * .25f, leg.Out + Vector3.Up * .3f, 17, .42f, 4, 6.5f);
        leg.Dust = SteamEffects.Dust(_root, 22, .55f);
        return leg;
    }

    // 모델에 한 개만 들어 있는 부품을 여러 개로 늘려 그린다. 원본은 지운다.
    private (MultiMesh, MultiMeshInstance3D) Repeat(string part, Node3D parent, string name, int count)
    {
        Node3D template = _root.GetNode<Node3D>(part);
        var source = (MeshInstance3D)template.GetChild(0);
        var copies = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = source.Mesh, InstanceCount = count,
            // 매 프레임 옮기므로 경계 상자를 다시 재지 않게 넉넉히 정해 둔다.
            CustomAabb = new Aabb(new Vector3(-4, -2, -4), new Vector3(8, 8, 8))
        };
        var view = new MultiMeshInstance3D
        {
            Name = name, Multimesh = copies, MaterialOverride = source.GetActiveMaterial(0), Layers = 1 | Unit.RimLightLayer
        };
        parent.AddChild(view);
        _root.RemoveChild(template);
        template.QueueFree();
        return (copies, view);
    }

    // ── 바깥에서 부르는 것 ──

    // 걸은 거리(모델 단위)만큼 걸음을 넘긴다.
    public void Walk(float distance, float dt)
    {
        bool moving = distance > .0001f;
        _walk = Mathf.MoveToward(_walk, moving ? 1 : 0, dt * (moving ? 5 : 3.2f));
        _gait = Mathf.PosMod(_gait + distance * (1 - LiftPart) / (2 * StrideHalf), 1);
    }

    // 총과 사출기가 겨눌 자리(모델 기준)와 사거리.
    public void AimAt(Vector3 gun, Vector3 site, float reach)
    {
        _gunAim = gun;
        _siteAim = site;
        _gunAimed = _siteAimed = true;
        Loft = Smooth(.3f, 1.05f, (site * new Vector3(1, 0, 1)).Length() / Mathf.Max(1, reach));
    }

    // 표적이 없으면 총은 앞을 보고, 사출기는 마지막에 향한 쪽에 그대로 둔다.
    public void AimAhead() => _gunAimed = false;

    // rate는 재생 속도. 공격 간격이 동작보다 짧을 때만 1보다 크다.
    public void Shoot(float rate)
    {
        _shotAge = 0;
        _shotRate = rate;
        TurnGun(1, false, 0);
        _effects.FireGun();
        Fired?.Invoke(_root.GlobalTransform * (_body.Transform * (Shoulder + _gun.Basis * new Vector3(0, 0, -1.5f))), false, 0);
    }

    public void Volley(float rate)
    {
        _volleyRate = rate;
        _waiting = 0;
        if (Mathf.Abs(YawError()) < .4f) FireVolley();
    }

    // 전환이 시작되면 하던 공격을 거둔다.
    public void CancelAttack()
    {
        _shotAge = _volleyAge = 9;
        _waiting = -1;
    }

    // 철근이 맞은 자리(세계 좌표)와 그 땅의 높이.
    public void Land(Vector3 at, float ground, bool lob) => _effects.Land(at, ground, _root.GlobalBasis.X.Length(), lob);

    // 가려져 있다가 다시 보이면 그사이의 변화를 충격으로 치지 않는다.
    public void Resume() => _lastClock = -1;

    public void Stop()
    {
        CancelAttack();
        _effects.Stop();
        foreach (Leg leg in _legs) leg.Jet.Emitting = false;
        _hoseView.Visible = false;
    }

    // clock: 전환을 시작한 뒤 흐른 시간. 음수면 이동 모드로 서 있고, TransitionSeconds를 넘으면 도착한 모드로 서 있다.
    // packing: 현장 모드를 접는 중이거나 접고 난 뒤.
    public void Pose(float clock, bool packing, float dt)
    {
        _effects.Hit.Advance(dt);
        _time = (_time + dt) % 3600;
        _joltAge += dt;
        _shotAge += dt * _shotRate;
        _volleyAge += dt * _volleyRate;
        // 화면이 끊겨도 용수철 계산이 튀지 않게 한다.
        dt = Mathf.Min(dt, .05f);

        Stage stage = packing ? Packing(clock) : Deploying(clock);
        // 재장전할 때 톱니가 굵은 철근을 밀어 넣느라 힘을 쓴다.
        float crank = Smooth(.4f, .55f, _shotAge) * (1 - Smooth(.8f, .95f, _shotAge));
        _strain = Mathf.Clamp(Mathf.Max(Mathf.Max(stage.Strain, _walk * .4f), crank * .5f), 0, 1.1f);
        _tremble = _strain * .02f;

        float lowered = StepLegs(clock, packing, out Vector3 lean);
        // 볼 수 없던 사이에 끝난 일은 충격으로 치지 않는다.
        bool seen = _lastClock >= 0 && !packing;
        if (Arrived(stage.Pins, ref _pinsIn) && seen) DrivePins();
        if (Arrived(stage.Tipped, ref _tipped) && seen) Jolt(1.5f);
        if (Arrived(stage.Swing, ref _racked) && seen) Jolt(.8f);
        PoseBody(clock, packing, stage, lowered, lean, dt);
        PoseGun(stage, dt);
        PoseLauncher(stage, dt);
        LayHose();
        SolveLegs(clock, packing, stage);
        Vent(clock, packing, dt);
        _lastClock = clock;
        if (_waiting < 0) return;
        _waiting += dt;
        if (Mathf.Abs(YawError()) < .4f || _waiting > VolleyPatience) FireVolley();
    }

    private static bool Arrived(float value, ref bool before)
    {
        bool now = value > .985f, arrived = now && !before;
        before = now;
        return arrived;
    }

    // ── 전환의 순서 ──

    // 펴기: 압력을 채우고 → 다리를 하나씩 벌려 디디고 → 몸이 앞으로 쓰러지듯 숙고 → 발마다 철근이 박히고 →
    // 사출기 기둥이 걸리며 올라가 등 뒤에서 넘어와 서고 → 철근이 밀려 나온다.
    private static Stage Deploying(float t) => new(
        Tipped: .22f * Smooth(.45f, .75f, t) + .78f * Cubic(1, 1.32f, t), Pins: Cubic(1.38f, 1.5f, t),
        Lift: Hitch(1.42f, 1.86f, t, 2), Swing: Hitch(1.58f, 2.24f, t, 3), Ready: Cubic(2.24f, 2.36f, t),
        Strain: Smooth(0, .3f, t) * .5f + Smooth(1.4f, 1.8f, t) * .5f - Smooth(2.3f, 2.8f, t) * .85f,
        GunStowed: Smooth(.1f, .5f, t));

    // 접기: 사출기를 눕혀 내리고 철근을 뽑은 뒤, 몸을 걸리며 일으키고 다리를 하나씩 모은다.
    private static Stage Packing(float t) => new(
        Tipped: 1 - Hitch(1.16f, 1.8f, t, 2), Pins: 1 - Smooth(.98f, 1.14f, t),
        Lift: 1 - Smooth(.55f, .98f, t), Swing: 1 - Hitch(.2f, .88f, t, 3), Ready: 1 - Smooth(.02f, .2f, t),
        Strain: .15f + Smooth(0, .25f, t) * .3f + Smooth(1.15f, 1.35f, t) * .6f - Smooth(2.3f, 2.8f, t) * 1.05f,
        GunStowed: 1 - Smooth(1.9f, 2.4f, t));

    // ── 다리 ──

    // 발을 놓고, 몸이 얼마나 내려앉았는지(0..1)와 든 다리 반대쪽으로 기우는 정도를 돌려준다.
    private float StepLegs(float clock, bool packing, out Vector3 lean)
    {
        const float span = .3f;
        float lowered = 0;
        lean = Vector3.Zero;
        foreach (Leg leg in _legs)
        {
            float start = packing ? leg.PackStart : leg.DeployStart;
            float k = Mathf.Clamp((clock - start) / span, 0, 1), moved = Smooth(0, 1, k), spread = packing ? 1 - moved : moved;
            float lift = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.Pi * Mathf.Pow(k, .8f))), .8f) * .34f;
            bool down = k <= 0 || k >= 1;
            Vector3 stride = _walk > .001f ? Stride(leg, ref down) * _walk : Vector3.Zero;
            Vector3 foot = leg.FootRest + leg.Out * ((leg.Front ? .55f : .3f) * spread) + stride;
            if (down && !leg.Down)
            {
                if (_walk > .3f)
                {
                    _sinkSpeed -= .85f;
                    _chuff = .13f;
                }
                else Jolt(.5f);
                leg.Dust.Position = foot;
                SteamEffects.Burst(leg.Dust);
            }
            leg.Down = down;
            // 몸은 발이 디딘 만큼만 내려앉는다.
            float settle = Mathf.Clamp((clock - start - .25f) / .16f, 0, 1);
            settle *= settle;
            lowered += (packing ? 1 - settle : settle) * .25f;
            lean -= leg.Out * lift;
            leg.Foot.Position = foot + Vector3.Up * lift;
        }
        return lowered;
    }

    // 걷는 발의 자리. 천천히 들어 올렸다가 빠르게 내려 박는다.
    private Vector3 Stride(Leg leg, ref bool down)
    {
        float phase = Mathf.PosMod(_gait + leg.Beat, 1);
        if (phase >= LiftPart)
            return new Vector3(0, 0, Mathf.Lerp(-StrideHalf, StrideHalf, (phase - LiftPart) / (1 - LiftPart)));
        float q = phase / LiftPart;
        if (_walk > .4f) down = false;
        float height = q < .62f ? Mathf.Sin(q / .62f * Mathf.Pi / 2) : 1 - Mathf.Pow((q - .62f) / .38f, 2);
        return new Vector3(0, height * .42f, Mathf.Lerp(StrideHalf, -StrideHalf, Smooth(.08f, .9f, q)));
    }

    private void DrivePins()
    {
        Jolt(1);
        SteamEffects.Burst(_effects.Skirt);
        foreach (Leg leg in _legs)
        {
            leg.Dust.Position = leg.Foot.Position + leg.Out * .4f;
            SteamEffects.Burst(leg.Dust);
        }
    }

    private void SolveLegs(float clock, bool packing, in Stage stage)
    {
        Transform3D body = _body.Transform;
        // 박기 직전에 철근을 한 번 더 들어 올린다.
        float cocked = packing ? 0 : Smooth(1.2f, 1.36f, clock) * .14f, raised = (1 - stage.Pins) * (.62f + cocked);
        foreach (Leg leg in _legs)
        {
            Vector3 hip = body * leg.Hip, foot = leg.Foot.Position;
            Vector3 toward = ((foot - hip) * new Vector3(1, 0, 1)).Normalized(), outward = (leg.Out + toward).Normalized();
            // 정강이가 늘어나는 피스톤이라 무릎은 총과 탑승석보다 낮게 묶어 두고, 모자란 길이는 막대가 채운다.
            float angle = Mathf.DegToRad(Mathf.Lerp(33, leg.Front ? 10 : 30, stage.Tipped));
            Vector3 KneeAt(float up) => hip + (outward * Mathf.Cos(up) + Vector3.Up * Mathf.Sin(up)) * leg.ThighLength;
            if (KneeAt(angle).DistanceTo(foot) > ShinReach)
            {
                // 막대로도 모자라면 닿을 때까지 무릎을 낮춘다.
                float low = -.7f, high = angle;
                for (int i = 0; i < 14; i++)
                {
                    float middle = (low + high) * .5f;
                    if (KneeAt(middle).DistanceTo(foot) > ShinReach) high = middle;
                    else low = middle;
                }
                angle = low;
            }
            Vector3 knee = KneeAt(angle) + leg.Side * (Mathf.Sin(_time * 67 + leg.Out.X * 5) * _tremble * 1.1f);
            Basis shin = BoneBasis(foot - knee, leg.Side) * leg.ShinRest;
            leg.Thigh.Transform = new Transform3D(BoneBasis(knee - hip, leg.Side) * leg.ThighRest, hip);
            leg.Knee.Position = knee;
            leg.Shin.Transform = new Transform3D(shin, knee);
            leg.Rod.Transform = new Transform3D(shin, foot);
            leg.Pins.Position = foot + leg.PinOffset + Vector3.Up * raised;
        }
    }

    // ── 몸통 ──

    private void Jolt(float power)
    {
        _jolt = Mathf.Max(power, _jolt * Mathf.Exp(-_joltAge * 6));
        _joltAge = 0;
    }

    private void PoseBody(float clock, bool packing, in Stage stage, float lowered, Vector3 lean, float dt)
    {
        float dip = _jolt * Mathf.Exp(-_joltAge * 7) * Mathf.Cos(_joltAge * 24) * .085f;
        float shakeX = Mathf.Sin(_time * 63 + .6f) + .6f * Mathf.Sin(_time * 87);
        float shakeY = Mathf.Sin(_time * 71) + .7f * Mathf.Sin(_time * 53 + 1.3f);
        float shakeZ = Mathf.Sin(_time * 59 + 2.1f) + .6f * Mathf.Sin(_time * 79 + .4f);
        bool deploying = clock > 0 && !packing;
        float crouch = deploying ? .07f * Smooth(0, .2f, clock) * (1 - Smooth(.2f, .45f, clock)) : 0;
        // 앞으로 쓰러지기 직전에 살짝 뒤로 젖힌다.
        float rear = deploying ? Smooth(.8f, .98f, clock) * (1 - Smooth(.98f, 1.1f, clock)) * .09f : 0;
        var at = new Vector3(
            lean.X * .28f + shakeX * _tremble * .7f,
            Mathf.Lerp(MobileHeight, SiteHeight, Mathf.Max(lowered * .55f, stage.Tipped)) - crouch - Mathf.Abs(dip) + shakeY * _tremble,
            lean.Z * .28f + shakeZ * _tremble * .6f - .1f * stage.Tipped);
        var turn = new Vector3(
            -Tip * stage.Tipped + rear + lean.Z * .1f + shakeZ * _tremble * .22f - dip * .35f, 0,
            -lean.X * .12f + shakeX * _tremble * .3f);

        // 걸음: 디딜 때마다 꺼졌다가 천천히 돌아오고, 디딘 다리 쪽으로 기운다.
        _sinkSpeed += (-_sink * 210 - _sinkSpeed * 17) * dt;
        _sink += _sinkSpeed * dt;
        float cycle = _gait * Mathf.Tau, sway = Mathf.Sin(cycle - .4f) * _walk;
        at += new Vector3(sway * .05f, _sink * 1.4f - .05f * _walk, Mathf.Cos(cycle * 2 - .9f) * .06f * _walk);
        turn += new Vector3(-.045f * _walk + _sink * .5f, Mathf.Sin(cycle - .9f) * .05f * _walk, -sway * .042f);

        // 반동: 온몸이 뒤로 밀렸다가 천천히 돌아온다.
        float shot = Kick(_shotAge, .62f), volley = Kick(_volleyAge, .55f);
        at += new Vector3(-.05f, -.05f, .36f) * shot;
        turn += new Vector3(.13f, -.17f, -.05f) * shot;
        Vector3 back = new Basis(Vector3.Up, _yaw) * Vector3.Back;
        at += (back * .16f + Vector3.Down * .17f) * volley;
        turn += new Vector3(back.Z, 0, -back.X) * (.07f * volley);
        _body.Position = at;
        _body.Rotation = turn;
    }

    private static float Kick(float age, float settled) => Smooth(0, .05f, age) * (1 - Smooth(.1f, settled, age));

    // ── 철근총 ──

    // 비켜 둔 총은 숙인 몸 위에서도 땅과 나란하다.
    private void TurnGun(float follow, bool stowed, float tipped)
    {
        float yaw = 0, pitch = (Tip + .06f) * tipped;
        if (_gunAimed && !stowed)
        {
            Vector3 aim = _body.Transform.AffineInverse() * _gunAim - Shoulder;
            yaw = Mathf.Clamp(Mathf.Atan2(-aim.X, -aim.Z), -.35f, .35f);
            pitch = Mathf.Clamp(Mathf.Atan2(aim.Y, new Vector2(aim.X, aim.Z).Length()), -.3f, .2f);
        }
        Basis want = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, pitch);
        _gun.Basis = _gun.Basis.Slerp(want, follow).Orthonormalized();
    }

    private void PoseGun(in Stage stage, float dt)
    {
        TurnGun(1 - Mathf.Exp(-dt * 12), stage.GunStowed > .5f, stage.Tipped);
        float recoil = .5f * Smooth(0, .035f, _shotAge) * (1 - Hitch(.18f, .75f, _shotAge, 2));
        // 쏜 철근은 없어지고, 큰 톱니가 돌며 다음 철근을 약실에서 밀어 낸다.
        float next = Hitch(.42f, .98f, _shotAge, 2), stowed = stage.GunStowed;
        Vector3 forward = _gun.Basis * Vector3.Forward;
        _gun.Position = Shoulder + forward * (.55f * stowed);
        _barrel.Transform = new Transform3D(_gun.Basis, Shoulder - forward * (recoil - .05f * stowed));
        _spike.Transform = new Transform3D(_gun.Basis, Shoulder - forward * (recoil + .3f * stowed + 1.35f * (1 - next)));
        _spike.Visible = next > .02f;
        float speed = .35f + _walk * 1.6f;
        if (Between(.01f, .99f, next)) speed += 7.5f;
        if (Between(.01f, .99f, stowed)) speed += 6;
        _gearTurn = Mathf.PosMod(_gearTurn + speed * dt, Mathf.Tau);
        _gear.Transform = new Transform3D(_gun.Basis * new Basis(Vector3.Right, _gearTurn), Shoulder + _gun.Basis * new Vector3(.3f, 0, 0));
    }

    // ── 사출기 ──

    private static Vector3 Slot(int index) => new(-.27f + .18f * (index % RowLength), -.2f + .2f * (index / RowLength), 0);

    private float YawError()
    {
        Vector3 to = _siteAim - _mastHigh.Position;
        return _siteAimed ? Mathf.AngleDifference(_yaw, Mathf.Atan2(-to.X, -to.Z)) : 0;
    }

    private void PoseLauncher(in Stage stage, float dt)
    {
        Transform3D body = _body.Transform;
        Vector3 foot = body * MastFoot, up = body.Basis.Y.Lerp(Vector3.Up, stage.Lift * .9f).Normalized();
        float kick = Smooth(0, .035f, _volleyAge) * (1 - Hitch(.16f, .62f, _volleyAge, 2));
        float height = Mathf.Lerp(.42f, 1.5f, stage.Lift) - .2f * kick
            + _jolt * Mathf.Exp(-_joltAge * 8) * Mathf.Sin(_joltAge * 21) * .05f;
        Vector3 pivot = foot + up * height;

        // 다 세워지기 전에는 등과 나란히 있고, 그 뒤로는 무겁게 표적을 따라 돈다.
        float hold = Smooth(.9f, 1, stage.Swing), limit = 3.4f * dt * hold;
        if (hold < .01f)
        {
            _yaw = Mathf.LerpAngle(_yaw, 0, 1 - Mathf.Exp(-dt * 9));
            _siteAimed = false;
        }
        else _yaw = Mathf.Wrap(_yaw + Mathf.Clamp(YawError() * (1 - Mathf.Exp(-dt * 11)), -limit, limit), -Mathf.Pi, Mathf.Pi);
        _pitch = Mathf.Lerp(_pitch, Mathf.DegToRad(Mathf.Lerp(28, 62, Loft)), 1 - Mathf.Exp(-dt * 7));

        // 접으면 등에 누워 철근 끝이 뒤를 보고, 거기서 위로 넘어와 선다.
        float raised = Mathf.Lerp(Mathf.DegToRad(162), _pitch, stage.Swing);
        if (Between(.05f, .95f, stage.Lift)) raised += Mathf.Sin(_time * 57) * _tremble * .8f;
        Basis level = new Basis(new Quaternion(Vector3.Up, up)) * new Basis(Vector3.Up, _yaw), tilt = level * new Basis(Vector3.Right, raised);
        _table.Transform = new Transform3D(body.Basis * new Basis(Vector3.Up, _yaw), foot);
        _mastLow.Transform = new Transform3D(level, foot);
        _mastHigh.Transform = new Transform3D(level, pivot);
        _box.Transform = new Transform3D(tilt, pivot + tilt * Vector3.Back * (.42f * kick));

        for (int i = 0; i < _loaded.Length; i++)
        {
            _loaded[i] = Mathf.Min(1, _loaded[i] + dt * _volleyRate / .75f);
            float shown = Smooth(.35f, 1, _loaded[i]), reach = Mathf.Lerp(-.25f, .8f + .05f * (i * 5 % 3), shown) + .4f * stage.Ready;
            // 빈 자리의 철근은 크기 0으로 숨긴다.
            _rack.SetInstanceTransform(i, new Transform3D(shown > .01f ? Basis.Identity : new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero),
                Slot(i) + Vector3.Forward * reach));
        }
    }

    // 보일러에서 사출기 뒤로 이어진 증기 호스. 사출기가 어디로 돌아도 곡선 하나로 따라간다.
    private void LayHose()
    {
        Vector3 from = _body.Transform * HoseOutlet, to = _box.Transform * new Vector3(.1f, 0, 1);
        Vector3 leave = from + _body.Basis * new Vector3(.05f, .8f, .3f), enter = to + _box.Basis * Vector3.Back * .7f, before = from;
        for (int i = 0; i < HoseRibs; i++)
        {
            float t = (i + .5f) / HoseRibs;
            Vector3 at = from.BezierInterpolate(leave, enter, to, t);
            at += new Vector3(Mathf.Sin(_time * 31 + i), Mathf.Cos(_time * 37 + i), 0) * (.03f * _strain * Mathf.Sin(t * Mathf.Pi));
            Vector3 along = at.IsEqualApprox(before) ? Vector3.Up : (at - before).Normalized();
            _hose.SetInstanceTransform(i, new Transform3D(Basis.LookingAt(along, Mathf.Abs(along.Y) > .95f ? Vector3.Right : Vector3.Up), at));
            before = at;
        }
    }

    private void FireVolley()
    {
        _waiting = -1;
        _volleyAge = 0;
        Jolt(1.1f);
        _effects.FireVolley();
        Transform3D box = _root.GlobalTransform * _box.Transform;
        for (int i = 0; i < RowLength; i++)
        {
            int slot = _row * RowLength + i;
            _loaded[slot] = 0;
            Fired?.Invoke(box * (Slot(slot) + Vector3.Forward * 1.1f), true, i);
        }
        _row = (_row + 1) % RowCount;
    }

    // ── 증기 ──

    private void Vent(float clock, bool packing, float dt)
    {
        bool moving = Between(0, TransitionSeconds, clock);
        _chuff -= dt;
        // 걸을 때는 디딜 때마다 한 번씩 칙칙거린다.
        bool hard = moving || _walk > .3f;
        _effects.Stack.Emitting = moving || _walk < .1f || _chuff > 0;
        _effects.Stack.InitialVelocityMin = hard ? 2.4f : 1;
        _effects.Stack.InitialVelocityMax = hard ? 3.4f : 1.6f;
        _effects.LeftValve.Emitting = _effects.RightValve.Emitting = packing
            ? Between(.02f, .36f, clock) || Between(.98f, 1.24f, clock) || Between(2.2f, 2.46f, clock)
            : Between(.04f, .4f, clock) || Between(1.02f, 1.36f, clock) || Between(2.22f, 2.46f, clock);
        foreach (Leg leg in _legs)
        {
            float start = packing ? leg.PackStart : leg.DeployStart;
            leg.Jet.Emitting = Between(start - .06f, start + .16f, clock)
                || (packing ? Between(.96f, 1.12f, clock) : Between(1.46f, 1.7f, clock));
        }
        _heat = Mathf.MoveToward(_heat, moving ? 1 : 0, dt * 3);
        _ember.EmissionEnergyMultiplier = .75f + _heat * (.5f + .18f * Mathf.Sin(_time * 23));
    }
}
