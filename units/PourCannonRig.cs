using Godot;
using System;
using static SteamWalker;

// 타설포(units/models/DieselPourCannon.glb, tools/build_diesel_pour_cannon.py)의 자세 계산. 서버를 모르고,
// WorkshopMachineVisual이 알려 준 전환 시각·이동 거리·겨눌 자리·발사만으로 맞춘다. 좌표는 모델 단위이고 앞이 -Z다.
//  - 하체는 얀센 링크 여덟 다리로 걷고, 상체(포·드럼·엔진·탑승석)는 회전대 위에서 따로 돈다. 걸으면서도 표적을 겨눈다.
//  - 이동 모드는 짧게 접은 주포를 눕혀 곧게 쏜다.
//  - 현장 모드는 유압 받침으로 몸을 떠받친 채 다리를 벌려 주저앉고, 포신을 두 번에 걸쳐 뽑아 세운다.
public sealed class PourCannonRig
{
    // 모델과 함께 바꿔야 하는 값(build_diesel_pour_cannon.py의 S, 발바닥 두께, 다리와 크랭크의 자리).
    private const float LinkScale = .0145f, Sole = .12f, CrankSide = .86f, CrankSpan = .95f;
    private const float InnerLane = .25f, OuterLane = .65f, GunSide = .3f, LiftSleeveSide = .57f;
    private static readonly Vector3 HouseOffset = new(0, .5f, 0);
    private static readonly Vector3 LiftFoot = new(0, .12f, -.94f), LiftHead = new(0, 0, -.8f), FunnelMouth = new(.1f, .62f, .3f);
    private static readonly Vector3 ChuteMouth = new(1.2f, .86f, .6f), ChuteBend = new(1.08f, .72f, .1f);
    private static readonly float WalkSplay = Mathf.DegToRad(17), SiteSplay = Mathf.DegToRad(46);
    // 걸을 때와 주저앉았을 때 크랭크 축의 높이. 세운 크랭크에서는 발이 90눈금, 걸을 때는 가장 낮을 때 92눈금 아래에 있다.
    private static readonly float WalkHeight = 92 * LinkScale * Mathf.Cos(WalkSplay) + Sole;
    private static readonly float SiteHeight = 90 * LinkScale * Mathf.Cos(SiteSplay) + Sole;
    // 세워 둘 때 크랭크 핀은 곧장 아래를 본다. 그러면 앞뒤 다리가 거울처럼 벌어진다.
    private const float ParkedCrank = 1.5f * Mathf.Pi;
    // 쏘고 나서 포신이 제자리로 돌아올 때까지. 공격 간격이 더 짧으면 그만큼 빨리 움직인다.
    public const float ShotSeconds = .6f, SiteShotSeconds = 1.3f;
    private const float Reach = .95f, FirePatience = .6f;
    private const float LevelGun = .05f, LowLob = .72f, HighLob = .98f;

    private sealed class Leg
    {
        public Node3D Root, Upper, Lower, RodJ, RodK, RodC, RodF, Pad;
        public int Side, Pair;
        public bool Mirrored, Down = true;
        public float Lane;
    }

    private sealed class Crank
    {
        public Node3D Wheel;
        public int Side;
        // Start는 걸음의 어긋남, DeployStart·PackStart는 전환 때 이 쌍이 움직이기 시작하는 시각.
        public float Z, Start, DeployStart, PackStart, Splay, Angle;
        public Transform3D Frame;
        public bool Planted = true;
    }

    private sealed class Jack
    {
        public Node3D Root, Sleeve, Ram, Shoe;
        public Vector3 Foot, Out;
        public CpuParticles3D Dust;
    }

    // 전환 시각 하나에서 정해지는 값들(0..1).
    private readonly record struct Stage(float JackOut, float JackDown, float Settle, float Raise, float Lift, float Extend, float Strain);

    private readonly Node3D _root, _hull, _house, _drum, _flywheel, _barrel, _tube, _chuteTip;
    private readonly Node3D[] _pistons = new Node3D[3], _lumps = new Node3D[7];
    private readonly (Node3D Sleeve, Node3D Rod, float Side)[] _lifts;
    private readonly Leg[] _legs = new Leg[8];
    private readonly Crank[] _cranks = new Crank[4];
    private readonly Jack[] _jacks = new Jack[4];
    private readonly Vector3 _drumRest, _flywheelRest, _barrelRest;
    private readonly Vector3[] _pistonRest = new Vector3[3];
    private readonly Vector2[] _pins = new Vector2[JansenLinkage.PinCount];
    private readonly PourCannonEffects _effects;
    private readonly float _stancePerRadian;

    private float _time, _lastClock = -1, _gait, _walking, _sink, _sinkSpeed, _beat, _jolt, _joltAge = 9;
    private float _rev = .2f, _enginePhase, _drumAngle, _pour, _yaw, _pitch = .85f;
    private float _shotAge = 9, _shotRate = 1, _waiting = -1, _recoil;
    private bool _siteShot, _jacksDown, _settled, _extended, _site;
    private Vector3 _aim;
    private bool _aimed;

    // 포구(앞이 -Z). 섬광과 포탄이 여기서 나온다.
    public Node3D Muzzle { get; }
    // 상체가 표적을 향해 실제로 쏘는 순간. true면 현장 모드 포격.
    public event Action<bool> Fired;
    // 발이 땅을 디딘 자리(세계 좌표).
    public event Action<Vector3> Stepped;

    public PourCannonRig(Node3D root)
    {
        _root = root;
        Paint(root);
        _hull = Part("Hull");
        _house = Part("House");
        Vector3 center = _house.Position;
        Node3D Upper(string name)
        {
            Node3D part = Part(name);
            root.RemoveChild(part);
            _house.AddChild(part);
            part.Position -= center;
            return part;
        }
        _drum = Upper("Drum"); _flywheel = Upper("Flywheel"); _barrel = Upper("Barrel"); _tube = Upper("Tube");
        for (int i = 0; i < _pistons.Length; i++) _pistonRest[i] = (_pistons[i] = Upper("Piston" + i)).Position;
        (_drumRest, _flywheelRest, _barrelRest) = (_drum.Position, _flywheel.Position, _barrel.Position);
        Muzzle = new Marker3D { Name = "Muzzle", Position = new Vector3(0, 0, -1.98f) };
        _tube.AddChild(Muzzle);

        for (int i = 0; i < _cranks.Length; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            bool front = i < 2;
            _cranks[i] = new Crank
            {
                Side = side, Z = front ? -CrankSpan : CrankSpan, Wheel = Copy(front ? "CrankFront" : "CrankRear", root, "Crank" + i),
                Start = (front ? 0 : Mathf.Pi) + (side < 0 ? 0 : Mathf.Pi / 2),
                DeployStart = .66f + .13f * (front ? i : 5 - i), PackStart = 1.4f + .12f * (front ? 3 - i : i - 2)
            };
            for (int k = 0; k < 2; k++)
            {
                var leg = new Node3D { Name = "Leg" + (i * 2 + k) };
                root.AddChild(leg);
                _legs[i * 2 + k] = new Leg
                {
                    Root = leg, Side = side, Pair = i, Mirrored = k == 1, Lane = k == 1 ? OuterLane : InnerLane,
                    Upper = Copy("UpperPlate", leg), Lower = Copy("LowerPlate", leg), RodJ = Copy("RodJ", leg), RodK = Copy("RodK", leg),
                    RodC = Copy("RodC", leg), RodF = Copy("RodF", leg), Pad = Copy("Pad", leg)
                };
            }
            var jack = new Node3D { Name = "Jack" + i };
            root.AddChild(jack);
            Vector3 way = new Vector3(side * .5f, 0, front ? -1.1f : 1.1f).Normalized();
            _jacks[i] = new Jack
            {
                Root = jack, Foot = new Vector3(side * .62f, -.1f, front ? -1.3f : 1.3f), Out = way,
                Sleeve = Copy("JackSleeve", jack), Ram = Copy("JackRam", jack), Shoe = Copy("JackShoe", jack), Dust = SteamEffects.Dust(root, 24, .7f)
            };
        }
        _lifts = new[]
        {
            (Copy("LiftSleeve", _house, "LiftSleeveL"), Copy("LiftRod", _house, "LiftRodL"), GunSide - LiftSleeveSide),
            (Copy("LiftSleeve", _house, "LiftSleeveR"), Copy("LiftRod", _house, "LiftRodR"), GunSide + LiftSleeveSide)
        };
        _chuteTip = Copy("ChuteTip", _house);
        for (int i = 0; i < _lumps.Length; i++) _lumps[i] = Copy("Lump", _house, "Concrete" + i);
        foreach (string name in new[] { "UpperPlate", "LowerPlate", "RodJ", "RodK", "RodC", "RodF", "Pad", "CrankFront", "CrankRear",
            "JackSleeve", "JackRam", "JackShoe", "ChuteTip", "Lump", "LiftSleeve", "LiftRod" })
        {
            Node3D template = Part(name);
            root.RemoveChild(template);
            template.QueueFree();
        }
        _effects = new PourCannonEffects(root, _hull, _house, _tube);
        _stancePerRadian = MeasureStance();
    }

    private Node3D Part(string name) => _root.GetNode<Node3D>(name);

    // 모델에 하나만 들어 있는 부품을 메시를 나눠 쓰며 늘린다.
    private Node3D Copy(string part, Node3D parent, string name = null)
    {
        var copy = (Node3D)Part(part).Duplicate();
        parent.AddChild(copy);
        copy.Name = name ?? part;
        return copy;
    }

    // 디딘 발이 크랭크 1라디안에 뒤로 밀리는 거리. 걸은 거리를 이 값으로 나누면 발이 미끄러지지 않는다.
    private float MeasureStance()
    {
        float lowest = float.MaxValue, angle = 0;
        for (int step = 0; step < 360; step++)
        {
            JansenLinkage.Solve(step * Mathf.Tau / 360, _pins);
            if (_pins[JansenLinkage.Foot].Y >= lowest) continue;
            (lowest, angle) = (_pins[JansenLinkage.Foot].Y, step * Mathf.Tau / 360);
        }
        JansenLinkage.Solve(angle + .01f, _pins);
        float ahead = _pins[JansenLinkage.Foot].X;
        JansenLinkage.Solve(angle - .01f, _pins);
        return Mathf.Abs(ahead - _pins[JansenLinkage.Foot].X) / .02f * LinkScale;
    }

    // ── 바깥에서 부르는 것 ──

    // 걸은 거리(모델 단위)만큼 크랭크를 돌린다.
    public void Walk(float distance, float dt)
    {
        bool moving = distance > .0001f;
        _walking = Mathf.MoveToward(_walking, moving ? 1 : 0, dt * (moving ? 5 : 3.2f));
        _gait = Mathf.PosMod(_gait + distance / _stancePerRadian, Mathf.Tau);
    }

    // 겨눌 자리(모델 기준)와 사거리.
    public void AimAt(Vector3 point, float reach)
    {
        _aim = point;
        _aimed = true;
        _pitch = Mathf.Lerp(HighLob, LowLob, Smooth(.25f, 1, (point * new Vector3(1, 0, 1)).Length() / Mathf.Max(1, reach)));
    }

    public void AimAhead() => _aimed = false;

    // 서버는 공격 순간에 맞은 것으로 치므로 준비 동작 없이 쏜다. 상체가 아직 도는 중일 때만 잠깐 기다린다.
    public void Shoot(bool site, float rate)
    {
        _siteShot = site;
        _shotRate = rate;
        _waiting = 0;
        if (Mathf.Abs(YawError()) < .22f) Fire();
    }

    // 전환이 시작되면 하던 공격을 거둔다.
    public void CancelAttack()
    {
        _shotAge = 9;
        _waiting = -1;
    }

    // 가려져 있다가 다시 보이면 그사이의 변화를 충격으로 치지 않는다.
    public void Resume()
    {
        _lastClock = -1;
        _yaw = WantedYaw();
    }

    public void Stop()
    {
        CancelAttack();
        _effects.Stop();
        foreach (Node3D lump in _lumps) lump.Visible = false;
    }

    // clock: 전환을 시작한 뒤 흐른 시간. 음수면 이동 모드로 서 있고, TransitionSeconds를 넘으면 도착한 모드로 서 있다.
    // packing: 현장 모드를 접는 중이거나 접고 난 뒤.
    public void Pose(float clock, bool packing, float dt)
    {
        _time = (_time + dt) % 3600;
        _joltAge += dt;
        _shotAge += dt * _shotRate;
        // 화면이 끊겨도 용수철 계산이 튀지 않게 한다.
        dt = Mathf.Min(dt, .05f);
        _site = packing ? clock < .4f : clock > 1.5f;

        Stage stage = packing ? Packing(clock) : Deploying(clock);
        // 볼 수 없던 사이에 끝난 일은 충격으로 치지 않는다.
        bool seen = _lastClock >= 0 && dt > 0;
        if (Arrived(stage.JackDown, ref _jacksDown) && seen) PlantJacks();
        if (Arrived(stage.Settle, ref _settled) && seen) Slam(!packing);
        if (Arrived(stage.Extend, ref _extended) && seen) Jolt(.7f);

        PoseHull(clock, packing, stage, dt);
        PoseLegs(clock, packing, dt);
        PoseJacks(stage);
        PoseHouse(clock, packing, stage, dt);
        RunEngine(clock, stage, dt);
        _lastClock = clock;
        if (_waiting < 0) return;
        _waiting += dt;
        if (Mathf.Abs(YawError()) < .22f || _waiting > FirePatience) Fire();
    }

    private static bool Arrived(float value, ref bool before)
    {
        bool now = value > .985f, arrived = now && !before;
        before = now;
        return arrived;
    }

    // ── 전환의 순서 ──

    // 펴기: 엔진을 올리며 받침 넷을 뻗어 찍고 → 받침이 몸을 들고 → 다리를 한 쌍씩 바깥으로 벌리고 → 몸이 떨어져 주저앉고 →
    // 유압 기둥이 포를 걸리며 세우고 → 포신이 두 번에 걸쳐 밀려 나와 잠긴다.
    private static Stage Deploying(float t) => new(
        JackOut: Smooth(.06f, .36f, t), JackDown: Cubic(.34f, .5f, t), Settle: Cubic(1.36f, 1.54f, t),
        Raise: Hitch(.52f, .84f, t, 2) * (1 - Cubic(1.36f, 1.54f, t)),
        Lift: Hitch(1.56f, 2.16f, t, 3), Extend: Hitch(1.78f, 2.38f, t, 2),
        Strain: Smooth(.45f, .7f, t) * .9f - Smooth(1.3f, 1.36f, t) * .4f + Smooth(1.54f, 1.7f, t) * .3f - Smooth(2.3f, 2.6f, t) * .8f);

    // 접기: 포신을 밀어 넣고 눕힌 뒤, 받침이 몸을 걸리며 들어 올리고, 다리를 한 쌍씩 모아 디디고, 받침을 거둔다.
    private static Stage Packing(float t) => new(
        JackOut: 1 - Smooth(2.16f, 2.46f, t), JackDown: 1 - Smooth(2.06f, 2.24f, t),
        Settle: 1 - Hitch(.78f, 1.4f, t, 2), Raise: Hitch(.78f, 1.4f, t, 2) * (1 - Cubic(1.98f, 2.1f, t)),
        Lift: 1 - Hitch(.32f, .86f, t, 2), Extend: 1 - Smooth(.04f, .5f, t),
        Strain: .1f + Smooth(.7f, .85f, t) * .85f - Smooth(1.95f, 2.1f, t) * .95f);

    private void PlantJacks()
    {
        Jolt(.9f);
        foreach (Jack jack in _jacks)
        {
            Vector3 at = JackPad(jack, 1, 1);
            jack.Dust.Position = new Vector3(at.X, .06f, at.Z);
            SteamEffects.Burst(jack.Dust);
        }
    }

    private void Slam(bool heavy)
    {
        if (!heavy) return;
        Jolt(2);
        SteamEffects.Burst(_effects.Skirt);
        foreach (Leg leg in _legs) Stepped?.Invoke(_root.GlobalTransform * PadAt(leg));
    }

    private void Jolt(float power)
    {
        _jolt = Mathf.Max(power, _jolt * Mathf.Exp(-_joltAge * 6));
        _joltAge = 0;
    }

    // ── 하체 ──

    private static float Shake(float time, float a, float b, float phase) => Mathf.Sin(time * a + phase) + .6f * Mathf.Sin(time * b + phase * 2);

    private void PoseHull(float clock, bool packing, in Stage stage, float dt)
    {
        // 받침이 몸을 살짝 들었다가, 다리를 벌린 채로 떨어뜨린다.
        float height = Mathf.Lerp(WalkHeight, SiteHeight, stage.Settle) + .07f * stage.Raise;
        float tremble = Mathf.Clamp(stage.Strain, 0, 1) * .014f;
        float dip = _jolt * Mathf.Exp(-_joltAge * 7) * Mathf.Cos(_joltAge * 24) * .06f;
        // 걸음: 디딜 때마다 꺼졌다가 천천히 돌아오고, 좌우로 무겁게 흔들린다.
        _sinkSpeed += (-_sink * 190 - _sinkSpeed * 16) * dt;
        _sink += _sinkSpeed * dt;
        float sway = Mathf.Sin(_gait - .5f) * _walking;
        // 반동: 이동 모드는 차체가 들썩 밀리고, 현장 모드는 받침 위에서 눌린다.
        float kick = Smooth(0, .05f, _shotAge) * (1 - Smooth(.1f, _siteShot ? .8f : .5f, _shotAge));
        Vector3 back = new Basis(Vector3.Up, _yaw) * Vector3.Back;
        float push = kick * (_siteShot ? .07f : .13f);
        _hull.Position = new Vector3(
            sway * .035f + Shake(_time, 63, 87, .6f) * tremble,
            height - Mathf.Abs(dip) + _sink - .03f * _walking - (_siteShot ? .1f : .03f) * kick + Shake(_time, 71, 53, 1.3f) * tremble,
            0) + back * push;
        _hull.Rotation = new Vector3(back.Z, 0, -back.X) * (kick * (_siteShot ? .035f : .055f))
            + new Vector3(-.018f * _walking + _sink * .25f + dip * .2f, 0, -sway * .022f + Shake(_time, 59, 79, 2.1f) * tremble * .4f);
    }

    private void PoseLegs(float clock, bool packing, float dt)
    {
        _beat -= dt;
        foreach (Crank crank in _cranks)
        {
            float outward = clock < 0 ? 0 : packing ? 1 - Smooth(crank.PackStart, crank.PackStart + .3f, clock) : Smooth(crank.DeployStart, crank.DeployStart + .32f, clock);
            // 몸을 받침에 맡긴 다리는 목표보다 조금 더 벌렸다가 떨어지며 자리를 잡는다.
            float over = packing || clock < 0 ? 0 : outward * (1 - Smooth(1.36f, 1.5f, clock)) * .1f;
            crank.Splay = Mathf.Lerp(WalkSplay, SiteSplay, outward) + over;
            crank.Angle = Mathf.LerpAngle(_gait + crank.Start, ParkedCrank, Smooth(0, .7f, outward));
            // 크랭크 축은 늘 수평이고, 다리는 저마다 축에 걸린 자리에서 벌어진다. 함께 기울이면 바깥 다리가 땅에서 뜬다.
            crank.Frame = _hull.Transform * new Transform3D(Basis.Identity, new Vector3(crank.Side * CrankSide, 0, crank.Z));
            Basis outside = crank.Side > 0 ? Basis.Identity : new Basis(Vector3.Up, Mathf.Pi);
            float turn = Mathf.Atan2(Mathf.Sin(crank.Angle), -crank.Side * Mathf.Cos(crank.Angle));
            crank.Wheel.Transform = crank.Frame * new Transform3D(outside * new Basis(Vector3.Right, turn), Vector3.Zero);
            // 접을 때 모은 다리가 땅에 닿는 순간.
            bool planted = !packing || outward < .02f;
            if (planted && !crank.Planted && dt > 0) Jolt(.45f);
            crank.Planted = planted;
        }
        foreach (Leg leg in _legs) SolveLeg(leg, dt);
    }

    private void SolveLeg(Leg leg, float dt)
    {
        Crank crank = _cranks[leg.Pair];
        JansenLinkage.Solve(leg.Mirrored ? Mathf.Pi - crank.Angle : crank.Angle, _pins);
        // 몸이 낮아 발이 땅을 뚫을 만하면 그만큼 다리를 더 벌린다. 링크는 굽혀지지 않는 쇠막대다.
        float foot = -_pins[JansenLinkage.Foot].Y * LinkScale;
        float least = Mathf.Acos(Mathf.Clamp((_hull.Position.Y - Sole) / foot, 0, 1));
        Basis lean = new(Vector3.Back, leg.Side * Mathf.Max(crank.Splay, least));
        Transform3D frame = crank.Frame * new Transform3D(leg.Mirrored ? lean * new Basis(Vector3.Up, Mathf.Pi) : lean, new Vector3(leg.Side * leg.Lane, 0, 0));
        leg.Root.Transform = frame;
        Lay(leg.Upper, JansenLinkage.Fixed, JansenLinkage.Upper);
        Lay(leg.Lower, JansenLinkage.Lower, JansenLinkage.Knee);
        Lay(leg.RodJ, JansenLinkage.Crank, JansenLinkage.Upper);
        Lay(leg.RodK, JansenLinkage.Crank, JansenLinkage.Lower);
        Lay(leg.RodC, JansenLinkage.Fixed, JansenLinkage.Lower);
        Lay(leg.RodF, JansenLinkage.Back, JansenLinkage.Knee);
        // 발판은 다리가 기울어도 땅과 나란하고, 땅 아래로 내려가지 않는다.
        Vector3 toe = frame * Pin(JansenLinkage.Foot);
        toe.Y = Mathf.Max(toe.Y, Sole);
        leg.Pad.Transform = frame.AffineInverse() * new Transform3D(Basis.Identity, toe);

        bool down = toe.Y < Sole + .03f, landed = down && !leg.Down;
        leg.Down = down;
        if (!landed || _walking < .4f || _beat > 0) return;
        // 여덟 발을 모두 울리면 잘게 떨기만 하니 무거운 박자로 솎는다.
        _beat = .2f;
        _sinkSpeed -= .75f;
        Stepped?.Invoke(_root.GlobalTransform * toe);
    }

    private Vector3 PadAt(Leg leg) => leg.Root.Transform * leg.Pad.Position;
    private Vector3 Pin(int pin) => new(0, _pins[pin].Y * LinkScale, _pins[pin].X * LinkScale);

    private void Lay(Node3D part, int from, int to)
    {
        Vector3 start = Pin(from), along = Pin(to) - start;
        part.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Atan2(along.Y, -along.Z)), start);
    }

    private static Vector3 JackPad(Jack jack, float reach, float down)
    {
        Vector3 foot = jack.Foot + Vector3.Up * SiteHeight;
        Vector3 folded = foot + jack.Out * .52f + Vector3.Up * (WalkHeight - SiteHeight + .2f), spread = foot + jack.Out * 1.38f;
        spread.Y = .95f;
        Vector3 at = folded.Lerp(spread, reach);
        at.Y = Mathf.Lerp(at.Y, .34f, down);
        return at;
    }

    private void PoseJacks(in Stage stage)
    {
        foreach (Jack jack in _jacks)
        {
            Vector3 foot = _hull.Transform * jack.Foot, pad = JackPad(jack, stage.JackOut, stage.JackDown), along = pad - foot;
            Basis aim = Basis.LookingAt(along, Vector3.Up);
            jack.Sleeve.Transform = new Transform3D(aim, foot);
            jack.Ram.Transform = new Transform3D(aim, pad);
            // 접은 신은 바깥을 보고, 뻗으면서 땅과 나란해진다.
            Vector3 up = (-jack.Out).Lerp(Vector3.Up, stage.JackOut).Normalized();
            Vector3 side = jack.Out.Cross(Vector3.Up).Normalized();
            jack.Shoe.Transform = new Transform3D(new Basis(side, up, side.Cross(up)), pad);
        }
    }

    // ── 상체와 포 ──

    // 포가 상체 가운데에서 오른쪽으로 비켜 있어, 포구가 표적을 지나도록 그만큼 더 돈다.
    private float WantedYaw()
    {
        if (!_aimed) return _site ? _yaw : 0;
        Vector3 to = _aim - _house.Position;
        float distance = new Vector2(to.X, to.Z).Length();
        return distance < .5f ? _yaw : Mathf.Atan2(-to.X, -to.Z) + Mathf.Asin(Mathf.Min(1, GunSide / distance));
    }

    private float YawError() => Mathf.AngleDifference(_yaw, WantedYaw());

    private void PoseHouse(float clock, bool packing, in Stage stage, float dt)
    {
        // 다리를 벌리고 모으는 동안에는 상체를 묶어 둔다.
        bool locked = Between(.3f, 1.5f, clock) && !packing || Between(.3f, 2.1f, clock) && packing;
        if (!locked)
        {
            float limit = 5.5f * dt;
            _yaw = Mathf.Wrap(_yaw + Mathf.Clamp(YawError() * (1 - Mathf.Exp(-dt * 12)), -limit, limit), -Mathf.Pi, Mathf.Pi);
        }
        float kick = Smooth(0, .04f, _shotAge) * (1 - Smooth(.08f, _siteShot ? .75f : .45f, _shotAge));
        var turn = new Basis(Vector3.Up, _yaw);
        _house.Transform = _hull.Transform * new Transform3D(turn * new Basis(Vector3.Right, kick * (_siteShot ? .05f : .035f)),
            HouseOffset + turn * Vector3.Back * (kick * .06f));

        float pitch = Mathf.Lerp(LevelGun, _pitch, stage.Lift);
        // 큰 포는 쏘는 순간 포구가 들썩인다.
        pitch += kick * (_siteShot ? .05f : .03f) - _jolt * Mathf.Exp(-_joltAge * 8) * Mathf.Sin(_joltAge * 22) * .02f;
        var tilt = new Basis(Vector3.Right, pitch);
        // 포신은 한 번에 밀려 들어갔다가 유압에 걸리며 천천히 돌아온다.
        _recoil = _siteShot
            ? .82f * Smooth(0, .05f, _shotAge) * (1 - Hitch(.26f, 1.25f, _shotAge, 3))
            : .3f * Smooth(0, .035f, _shotAge) * (1 - Smooth(.1f, .55f, _shotAge));
        _barrel.Transform = new Transform3D(tilt, _barrelRest);
        _tube.Transform = new Transform3D(tilt, _barrelRest + tilt * Vector3.Forward * (Reach * stage.Extend - _recoil));
        foreach (var (sleeve, rod, side) in _lifts)
        {
            Vector3 foot = LiftFoot + Vector3.Right * side, head = _barrelRest + tilt * LiftHead;
            head.X = side;
            Basis aim = Basis.LookingAt(head - foot, Vector3.Back);
            sleeve.Transform = new Transform3D(aim, foot);
            rod.Transform = new Transform3D(aim, head);
        }
        // 슈트 아래 끝은 포가 서도 깔때기를 따라간다.
        Vector3 funnel = _barrelRest + tilt * FunnelMouth, slope = funnel - ChuteBend;
        _chuteTip.Transform = new Transform3D(Basis.LookingAt(slope, Vector3.Up) * Basis.FromScale(new Vector3(1, 1, slope.Length())), ChuteBend);
        // 쏘고 나면 다음 발만큼 콘크리트가 쏟아진다.
        float hurry = Smooth(.2f, .4f, _shotAge) * (1 - Smooth(1, 1.5f, _shotAge));
        _pour = Mathf.PosMod(_pour + dt * (.3f + 1.1f * hurry), 1);
        for (int i = 0; i < _lumps.Length; i++)
        {
            float t = Mathf.PosMod(_pour + i / (float)_lumps.Length, 1) * 2;
            Vector3 at = t < 1 ? ChuteMouth.Lerp(ChuteBend, t) : ChuteBend.Lerp(funnel, t - 1);
            _lumps[i].Position = at + Vector3.Up * .1f;
        }
    }

    private void Fire()
    {
        _waiting = -1;
        _shotAge = 0;
        Jolt(_siteShot ? 1.6f : .6f);
        _effects.Fire(_siteShot);
        if (_siteShot)
            foreach (Jack jack in _jacks) SteamEffects.Burst(jack.Dust);
        Fired?.Invoke(_siteShot);
    }

    // ── 엔진 ──

    // 디젤은 서 있어도 돈다. 걷고 힘을 쓸 때 빨라지고 매연이 짙어진다.
    private void RunEngine(float clock, in Stage stage, float dt)
    {
        bool moving = Between(0, TransitionSeconds, clock);
        float shot = _siteShot && _shotAge < 1.2f ? .8f : 0;
        _rev = Mathf.MoveToward(_rev, Mathf.Max(moving ? 1 : _walking * .65f, Mathf.Max(shot, .2f)), dt * 3);
        _enginePhase = Mathf.PosMod(_enginePhase + dt * Mathf.Lerp(3, 17, _rev), Mathf.Tau);
        for (int i = 0; i < _pistons.Length; i++)
            _pistons[i].Position = _pistonRest[i] + Vector3.Up * (.22f + .2f * Mathf.Sin(_enginePhase + i * Mathf.Tau / 3));
        // 플라이휠(톱니 12)이 드럼 톱니(14)를 맞물려 돌린다.
        _drumAngle = Mathf.PosMod(_drumAngle + dt * Mathf.Lerp(.9f, 1.7f, _rev), Mathf.Tau * 6);
        _drum.Transform = new Transform3D(new Basis(Vector3.Right, _drumAngle), _drumRest);
        _flywheel.Transform = new Transform3D(new Basis(Vector3.Right, -_drumAngle * 14 / 12), _flywheelRest);
        _effects.Run(_rev, Between(.02f, .4f, clock) || Between(.75f, 1.5f, clock) || Between(1.95f, 2.3f, clock));
    }
}
