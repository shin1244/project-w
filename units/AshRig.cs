using Godot;
using static SteamWalker;

// ASH(units/models/SteamAsh.glb, tools/models/build_steam_ash.py)의 자세 계산. 서버를 모르고, AshAnimation이 알려 준
// 전환 시각·이동 거리·고치는 아군의 자리만으로 다리·상체·수리 팔·크레인을 맞춘다. 좌표는 모델 단위이고 앞이 -Z다.
//  - 이동 모드는 멈춰 선 채 큰 톱니 위의 상체만 아군 쪽으로 돌리고, 전선을 감은 구리관 팔을 뻗어 붙들고 고친다.
//  - 현장 모드는 네 발에 받침판을 내리고 크레인을 세운다. 붐이 돌고 늘고 줄며 갈고리가 고치는 아군 머리 위를 따라간다.
public sealed class AshRig
{
    private const float MobileHeight = 1.25f, SiteHeight = .92f, Spread = .42f;
    // 수리 팔 마디 길이.
    private const float Upper = 1.05f, Fore = 1, Tool = .6f;
    // 붐: 접은 길이, 세 단이 저마다 더 뻗는 길이, 접어 눕힌 각.
    private const float BoomRest = 1.8f, BoomSlide = 1.56f, BoomFolded = 2.44f;
    private const int HoseRibs = 84, BoomStages = 3;
    private const float RibLength = .15f;

    private static readonly Vector3 BodyRest = new(0, MobileHeight, 0), Shoulder = new(.74f, 1.12f, -.4f);
    private static readonly Vector3 Mast = new(0, 0, .95f), Hinge = new(0, .36f, 0), Tank = new(-.86f, 1.2f, .42f);
    private static readonly Vector3 ArmCarried = new(.42f, .62f, -1.95f), ArmStowed = new(.95f, 1, -1.05f);
    // 고치는 동안 부리가 옮겨 다니는 자리(가로, 높이 비율).
    private static readonly Vector2[] Welds = { new(-.42f, .5f), new(.4f, .66f), new(.05f, .36f), new(-.2f, .78f) };

    // 고치는 아군(모델 좌표): 발밑, 반지름, 키.
    public readonly record struct Patient(Vector3 Foot, float Radius, float Height);

    // 전환 시각 하나에서 정해지는 값들(0..1).
    private readonly record struct Stage(float Pads, float Raise, float Unfold, float Follow, float ArmAway, float Strain);

    private readonly Node3D _root, _body, _hull, _topGear, _sideGear, _armBase, _armUpper, _armFore, _armTool;
    private readonly Node3D _mastMid, _mastTop, _head, _boomGear, _boom1, _boom2, _boom3, _boom4, _hook, _cable;
    private readonly SteamLegs _legs;
    private readonly AshEffects _effects;
    private readonly StandardMaterial3D _ember;
    private readonly MultiMesh _hose;
    private readonly MultiMeshInstance3D _hoseView;
    private float _time, _lastClock = -1, _sink, _sinkSpeed, _chuff, _heat, _jolt, _joltAge = 9, _strain, _tremble, _gears;
    private float _yaw, _reach, _weldClock, _contact;
    private float _boomYaw, _boomOut = 2.6f, _hookDrop = .4f, _craneMoving;
    private Vector3 _tool = ArmCarried, _hookAt, _hookSpeed, _tip;
    private bool _padsDown, _raised, _unfolded, _hookKnown;
    private Patient? _patient;
    private readonly IdleMotion _idle = new(4.4f, 1.5f);
    // 마지막으로 고치던 쪽. 크레인은 여기를 가운데로 둘러본다.
    private float _boomRest;

    public AshRig(Node3D root)
    {
        _root = root;
        _body = root.GetNode<Node3D>("Body");
        _hull = root.GetNode<Node3D>("Hull");
        Node3D Part(string name)
        {
            var part = root.GetNode<Node3D>(name);
            root.RemoveChild(part);
            _body.AddChild(part);
            return part;
        }
        _topGear = Part("TopGear"); _sideGear = Part("SideGear");
        _topGear.Position -= BodyRest;
        _sideGear.Position -= BodyRest;
        _armBase = Part("ArmBase"); _armUpper = Part("ArmUpper"); _armFore = Part("ArmFore"); _armTool = Part("ArmTool");
        _mastMid = Part("MastMid"); _mastTop = Part("MastTop"); _head = Part("Head"); _boomGear = Part("BoomGear");
        _boom1 = Part("Boom1"); _boom2 = Part("Boom2"); _boom3 = Part("Boom3"); _boom4 = Part("Boom4");
        _hook = root.GetNode<Node3D>("Hook"); _cable = root.GetNode<Node3D>("Cable");
        _ember = Paint(root);
        (_hose, _hoseView) = CreateHose();
        _legs = new SteamLegs(root, BodyRest, "Pad", 1.95f);
        _legs.Landed += walking =>
        {
            if (!walking)
            {
                Jolt(.5f);
                return;
            }
            _sinkSpeed -= .85f;
            _chuff = .13f;
        };
        _effects = new AshEffects(root, _body);
    }

    private (MultiMesh, MultiMeshInstance3D) CreateHose()
    {
        var template = _root.GetNode<Node3D>("Rib");
        var source = (MeshInstance3D)template.GetChild(0);
        var ribs = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = source.Mesh, InstanceCount = HoseRibs,
            // 매 프레임 옮기므로 경계 상자를 다시 재지 않게 넉넉히 정해 둔다.
            CustomAabb = new Aabb(new Vector3(-7, -1, -7), new Vector3(14, 9, 14))
        };
        var view = new MultiMeshInstance3D
        {
            Name = "Hose", Multimesh = ribs, MaterialOverride = source.GetActiveMaterial(0), Layers = 1 | Unit.RimLightLayer
        };
        _root.AddChild(view);
        _root.RemoveChild(template);
        template.QueueFree();
        return (ribs, view);
    }

    // ── 바깥에서 부르는 것 ──

    public void Walk(float distance, float dt) => _legs.Walk(distance, dt);

    public void Mend(Patient? patient) => _patient = patient;

    // 가려져 있다가 다시 보이면 그사이의 변화를 충격으로 치지 않는다.
    public void Resume()
    {
        _lastClock = -1;
        _hookKnown = false;
    }

    public void Stop()
    {
        _patient = null;
        _effects.Stop();
        _legs.Stop();
        _hoseView.Visible = false;
    }

    // clock: 전환을 시작한 뒤 흐른 시간. 음수면 이동 모드로 서 있고, TransitionSeconds를 넘으면 도착한 모드로 서 있다.
    // packing: 현장 모드를 접는 중이거나 접고 난 뒤.
    public void Pose(float clock, bool packing, float dt)
    {
        _time = (_time + dt) % 3600;
        _joltAge += dt;
        // 화면이 끊겨도 용수철 계산이 튀지 않게 한다.
        dt = Mathf.Min(dt, .05f);

        Stage stage = packing ? Packing(clock) : Deploying(clock);
        _idle.Advance(_legs.Walking < .01f && _patient == null && !Between(0, TransitionSeconds, clock), dt);
        _strain = Mathf.Clamp(Mathf.Max(stage.Strain, _legs.Walking * .4f), 0, 1.1f);
        _tremble = _strain * .018f;
        float lowered = _legs.Step(clock, packing, Spread, Spread, out Vector3 lean);
        // 볼 수 없던 사이에 끝난 일은 충격으로 치지 않는다.
        bool seen = _lastClock >= 0 && !packing;
        if (Arrived(stage.Pads, ref _padsDown) && seen)
        {
            Jolt(1.2f);
            SteamEffects.Burst(_effects.Skirt);
            _legs.Stamp();
        }
        if (Arrived(stage.Raise, ref _raised) && seen) Jolt(.7f);
        if (Arrived(stage.Unfold, ref _unfolded) && seen) Jolt(1);
        PoseBody(clock, packing, stage, lowered, lean, dt);
        PoseArm(stage, dt);
        PoseCrane(stage, dt);
        LayHose();
        TurnGears(clock, stage, dt);
        float knee = Mathf.DegToRad(Mathf.Lerp(33, 28, lowered));
        _legs.Solve(_hull.Transform, knee, knee, _time, _tremble);
        _legs.SlidePads(stage.Pads);
        Repair(stage, dt);
        Vent(clock, packing, dt);
        _lastClock = clock;
    }

    private static bool Arrived(float value, ref bool before)
    {
        bool now = value > .985f, arrived = now && !before;
        before = now;
        return arrived;
    }

    // ── 전환의 순서 ──

    // 펴기: 압력을 채우며 팔을 거두고 → 다리를 하나씩 벌려 디디고 → 받침판이 쿵 내려앉고 → 기둥이 걸리며 솟고 →
    // 등에 눕힌 붐이 위로 넘어와 서고 → 붐이 뻗으며 갈고리가 내려온다.
    private static Stage Deploying(float t) => new(
        Pads: Cubic(1.08f, 1.24f, t), Raise: Hitch(1.18f, 1.72f, t, 2), Unfold: Hitch(1.42f, 2.16f, t, 3), Follow: Smooth(2.04f, 2.45f, t),
        ArmAway: Smooth(.05f, .5f, t),
        Strain: Smooth(0, .3f, t) * .5f + Smooth(1.15f, 1.5f, t) * .5f - Smooth(2.2f, 2.8f, t) * .9f);

    // 접기: 갈고리를 감아올리고 붐을 줄여 뒤로 눕힌 뒤, 기둥을 내리고 받침판을 뽑고 다리를 하나씩 모은다.
    private static Stage Packing(float t) => new(
        Pads: 1 - Smooth(1.04f, 1.22f, t), Raise: 1 - Smooth(.68f, 1.08f, t), Unfold: 1 - Hitch(.28f, .96f, t, 3), Follow: 1 - Smooth(0, .3f, t),
        ArmAway: 1 - Smooth(1.9f, 2.45f, t),
        Strain: .1f + Smooth(0, .25f, t) * .4f + Smooth(1.1f, 1.35f, t) * .5f - Smooth(2.3f, 2.8f, t) * 1);

    // ── 몸통 ──

    private void Jolt(float power)
    {
        _jolt = Mathf.Max(power, _jolt * Mathf.Exp(-_joltAge * 6));
        _joltAge = 0;
    }

    private void PoseBody(float clock, bool packing, in Stage stage, float lowered, Vector3 lean, float dt)
    {
        float walk = _legs.Walking, cycle = _legs.Cycle;
        float dip = _jolt * Mathf.Exp(-_joltAge * 7) * Mathf.Cos(_joltAge * 24) * .085f;
        float shakeX = Mathf.Sin(_time * 63 + .6f) + .6f * Mathf.Sin(_time * 87);
        float shakeY = Mathf.Sin(_time * 71) + .7f * Mathf.Sin(_time * 53 + 1.3f);
        float shakeZ = Mathf.Sin(_time * 59 + 2.1f) + .6f * Mathf.Sin(_time * 79 + .4f);
        float crouch = clock > 0 && !packing ? .07f * Smooth(0, .2f, clock) * (1 - Smooth(.2f, .45f, clock)) : 0;

        // 상체는 큰 톱니 위에서 고치는 아군 쪽으로 무겁게 돈다. 현장 모드에서는 앞을 보고 크레인만 돈다.
        bool mending = _patient != null && stage.ArmAway < .01f && walk < .5f;
        float want = _idle.Look * .32f * (1 - stage.ArmAway);
        if (mending) want = Mathf.Atan2(-_patient.Value.Foot.X, -_patient.Value.Foot.Z);
        float turn = Mathf.AngleDifference(_yaw, want) * (1 - Mathf.Exp(-dt * 8)), limit = 3.4f * dt;
        _yaw = Mathf.Wrap(_yaw + Mathf.Clamp(turn, -limit, limit), -Mathf.Pi, Mathf.Pi);

        _sinkSpeed += (-_sink * 210 - _sinkSpeed * 17) * dt;
        _sink += _sinkSpeed * dt;
        float sway = Mathf.Sin(cycle - .4f) * walk;
        // 팔을 뻗으면 그 무게만큼 앞으로 숙는다.
        Vector3 ahead = new Basis(Vector3.Up, _yaw) * Vector3.Forward;
        var at = new Vector3(lean.X * .28f + shakeX * _tremble * .7f + sway * .05f,
            Mathf.Lerp(MobileHeight, SiteHeight, lowered) - crouch - Mathf.Abs(dip) + shakeY * _tremble + _sink * 1.4f - .05f * walk - .06f * _reach,
            lean.Z * .28f + shakeZ * _tremble * .6f + Mathf.Cos(cycle * 2 - .9f) * .06f * walk) + ahead * (.12f * _reach);
        var tilt = new Vector3(lean.Z * .1f + shakeZ * _tremble * .22f - dip * .35f - .045f * walk + _sink * .5f, 0,
            -lean.X * .12f + shakeX * _tremble * .3f - sway * .042f) + new Vector3(ahead.Z, 0, -ahead.X) * (.085f * _reach);
        // 서 있을 때: 체중을 이쪽저쪽 다리에 번갈아 싣는다. 받침판을 내린 뒤에는 조금만 움직인다.
        float loose = Mathf.Lerp(1, .3f, stage.Pads);
        at += new Vector3(_idle.Shift * .12f, -Mathf.Abs(_idle.Shift) * .05f, _idle.Breath * .03f) * loose;
        tilt += new Vector3(_idle.Breath * .012f, 0, -_idle.Shift * .048f) * loose;
        // 크레인이 뻗은 쪽으로 온몸이 조금 끌려간다.
        Vector3 load = new Basis(Vector3.Up, _boomYaw) * Vector3.Forward * (.022f * stage.Follow * Mathf.Min(3, Mathf.Max(0, _boomOut - 1.6f)));
        tilt += new Vector3(load.Z, 0, -load.X);
        Basis basis = Basis.FromEuler(tilt);
        _hull.Transform = new Transform3D(basis, at);
        _body.Transform = new Transform3D(basis * new Basis(Vector3.Up, _yaw + Mathf.Sin(cycle - .9f) * .05f * walk), at);
    }

    // ── 수리 팔 ──

    private void PoseArm(in Stage stage, float dt)
    {
        Vector3 goal = ArmCarried + new Vector3(Mathf.Sin(_legs.Cycle) * .05f, Mathf.Sin(_legs.Cycle * 2) * .05f, 0) * _legs.Walking;
        Vector3 along = new Vector3(-.12f, -.55f, -1).Normalized();
        bool reaching = _patient != null && stage.ArmAway < .01f && _legs.Walking < .5f;
        _reach = Mathf.MoveToward(_reach, reaching ? 1 : 0, dt * 2.6f);
        bool holding = false;
        if (reaching)
        {
            Transform3D into = _body.Transform.AffineInverse();
            // 한 자리를 붙들고 고치다가 다음 자리로 크게 옮긴다.
            const float hold = .95f;
            _weldClock += dt;
            int step = (int)(_weldClock / hold);
            Vector2 weld = Welds[step % Welds.Length];
            holding = _weldClock - step * hold > .3f;
            Vector3 foot = into * _patient.Value.Foot, out_ = (foot * new Vector3(1, 0, 1)).Normalized(), side = out_.Cross(Vector3.Up);
            float across = weld.X * _patient.Value.Radius;
            float depth = Mathf.Sqrt(Mathf.Max(.1f, _patient.Value.Radius * _patient.Value.Radius - across * across)) * .9f;
            goal = foot - out_ * depth + side * across + Vector3.Up * (_patient.Value.Height * weld.Y);
            along = (out_ + Vector3.Down * .45f).Normalized();
        }
        else _weldClock = 0;
        if (stage.ArmAway > 0)
        {
            goal = goal.Lerp(ArmStowed, stage.ArmAway);
            along = along.Lerp(new Vector3(-.2f, -1, -.35f), stage.ArmAway).Normalized();
        }
        // 무거운 팔이라 늦게 따라간다.
        _tool = _tool.Lerp(goal, 1 - Mathf.Exp(-dt * (reaching ? 9 : 6)));

        Vector3 wrist = _tool - along * Tool, span = wrist - Shoulder;
        float distance = Mathf.Clamp(span.Length(), .45f, Upper + Fore - .02f);
        Vector3 straight = span.Normalized(), flat = (span * new Vector3(1, 0, 1)).Normalized();
        Vector3 right = flat.Cross(Vector3.Up).Normalized(), lift = right.Cross(straight).Normalized();
        float cos = Mathf.Clamp((Upper * Upper + distance * distance - Fore * Fore) / (2 * Upper * distance), -1, 1);
        Vector3 elbow = Shoulder + straight * (Upper * cos) + lift * (Upper * Mathf.Sqrt(1 - cos * cos));
        wrist = Shoulder + straight * distance;
        _armBase.Transform = new Transform3D(Basis.LookingAt(flat, Vector3.Up), Shoulder);
        _armUpper.Transform = new Transform3D(Basis.LookingAt(elbow - Shoulder, lift), Shoulder);
        _armFore.Transform = new Transform3D(Basis.LookingAt(wrist - elbow, lift), elbow);
        // 손목은 꺾이는 데 한계가 있다.
        Vector3 fore = (wrist - elbow).Normalized();
        Vector3 aim = reaching ? _tool - wrist : along;
        aim = aim.LengthSquared() < .01f ? fore : aim.Normalized();
        _armTool.Transform = new Transform3D(Basis.LookingAt(fore.Slerp(aim, .75f), lift), wrist);
        bool touching = reaching && holding && _tool.DistanceTo(goal) < .16f;
        if (stage.Follow <= 0) _contact = Mathf.MoveToward(_contact, touching ? 1 : 0, dt * 9);
    }

    // ── 크레인 ──

    private void PoseCrane(in Stage stage, float dt)
    {
        float middle = Mathf.Lerp(1.24f, 2.02f, Smooth(0, .62f, stage.Raise)), top = Mathf.Lerp(1.3f, 2.82f, stage.Raise);
        top = Mathf.Max(top, middle + .04f);
        _mastMid.Position = Mast + Vector3.Up * middle;
        _mastTop.Position = Mast + Vector3.Up * top;

        // 고치는 아군이 있으면 붐이 돌고 뻗어 그 머리 위로 간다. 없으면 고치던 쪽에서 천천히 좌우를 살핀다.
        Vector3 head = Mast + Vector3.Up * top, hinge = head + Hinge;
        float wantYaw = _boomRest + _idle.Look * .5f, wantOut = 2.9f + _idle.Breath * .25f, tall = 0;
        if (_patient is { } patient)
        {
            Vector3 foot = _body.Transform.AffineInverse() * patient.Foot - head;
            wantYaw = _boomRest = Mathf.Atan2(-foot.X, -foot.Z);
            wantOut = new Vector2(foot.X, foot.Z).Length();
            tall = patient.Height;
        }
        if (stage.Follow < .02f)
        {
            wantYaw = _boomRest = 0;
            wantOut = 1.7f;
        }
        float follow = stage.Follow < .02f ? 1 : stage.Follow;
        float turned = Mathf.AngleDifference(_boomYaw, wantYaw), turn = 2.7f * dt * follow;
        float before = _boomYaw, beforeOut = _boomOut;
        _boomYaw = Mathf.Wrap(_boomYaw + Mathf.Clamp(turned * (1 - Mathf.Exp(-dt * 9)), -turn, turn), -Mathf.Pi, Mathf.Pi);
        const float longest = BoomRest + BoomStages * BoomSlide;
        wantOut = Mathf.Clamp(wantOut, .75f, longest * .985f);
        _boomOut += Mathf.Clamp((wantOut - _boomOut) * (1 - Mathf.Exp(-dt * 9)), -5 * dt, 5 * dt);
        _craneMoving = Mathf.Lerp(_craneMoving, Mathf.Min(1, (Mathf.Abs(Mathf.AngleDifference(before, _boomYaw)) * 2 + Mathf.Abs(_boomOut - beforeOut)) / dt / 2.4f),
            1 - Mathf.Exp(-dt * 8));

        // 보통은 비스듬히 든 채 길이로 맞추고, 너무 가깝거나 멀 때만 각을 바꾼다.
        float length = Mathf.Clamp(_boomOut / Mathf.Cos(.42f), BoomRest, longest);
        float raised = Mathf.Acos(Mathf.Clamp(_boomOut / length, 0, 1));
        length = Mathf.Lerp(BoomRest, length, stage.Follow);
        raised = Mathf.Lerp(BoomFolded, raised, stage.Unfold);
        raised += _jolt * Mathf.Exp(-_joltAge * 8) * Mathf.Sin(_joltAge * 21) * .035f * stage.Unfold;
        if (Between(.03f, .97f, stage.Unfold)) raised += Mathf.Sin(_time * 57) * _tremble * .5f;
        Basis level = new Basis(Vector3.Up, _boomYaw), boom = level * new Basis(Vector3.Right, raised);
        Vector3 along = boom * Vector3.Forward;
        float slide = (length - BoomRest) / BoomStages;
        _head.Transform = new Transform3D(level, head);
        _boom1.Transform = new Transform3D(boom, hinge);
        _boom2.Transform = new Transform3D(boom, hinge + along * slide);
        _boom3.Transform = new Transform3D(boom, hinge + along * (slide * 2));
        _boom4.Transform = new Transform3D(boom, hinge + along * (slide * 3));
        _boomGear.Transform = new Transform3D(boom, hinge + level.X * .47f);
        _tip = _body.Transform * (hinge + along * length);
        HangHook(stage, tall, dt);
    }

    // 갈고리는 붐 끝에 매달려 늦게 따라오며 흔들린다. 아군 위에 다 왔을 때만 내려간다.
    private void HangHook(in Stage stage, float tall, float dt)
    {
        Vector3 tip = _tip * new Vector3(1, 0, 1), foot = (_patient?.Foot ?? tip) * new Vector3(1, 0, 1);
        if (!_hookKnown)
        {
            _hookKnown = true;
            _hookAt = tip;
            _hookSpeed = Vector3.Zero;
        }
        _hookSpeed += ((tip - _hookAt) * 70 - _hookSpeed * 9) * dt;
        _hookAt += _hookSpeed * dt;
        // 줄 길이보다 크게 벌어지지는 않는다.
        _hookAt = tip + (_hookAt - tip).LimitLength(_hookDrop * .55f);
        float away = foot.DistanceTo(tip), above = tall + 1.05f + Mathf.Min(.9f, away * .5f);
        bool over = _patient != null && stage.Follow > .8f;
        float want = over ? _tip.Y - above : Mathf.Lerp(.32f, 1.2f, stage.Follow);
        want = Mathf.Max(.3f, want);
        _hookDrop += Mathf.Clamp((want - _hookDrop) * (1 - Mathf.Exp(-dt * 6)), -3 * dt, 3 * dt);
        Vector3 at = new(_hookAt.X, _tip.Y - _hookDrop, _hookAt.Z), rope = _tip - at;
        Basis hang = new Basis(new Quaternion(Vector3.Up, rope.Normalized()));
        _hook.Transform = new Transform3D(hang * new Basis(Vector3.Up, _boomYaw), at);
        _cable.Transform = new Transform3D(_hook.Basis * Basis.FromScale(new Vector3(1, rope.Length(), 1)), _tip);
        if (stage.Follow <= 0) return;
        bool working = over && foot.DistanceTo(_hookAt) < _patient.Value.Radius + .9f && Mathf.Abs(want - _hookDrop) < .5f;
        _contact = Mathf.MoveToward(_contact, working ? 1 : 0, dt * 6);
    }

    // 약품통에서 기둥을 타고 올라가 붐 밑에 늘어지며 갈고리까지 이어진 호스.
    private void LayHose()
    {
        Transform3D body = _body.Transform, boom = body * _boom1.Transform, head = body * _head.Transform;
        float length = (_tip - boom.Origin).Length(), slack = Mathf.Lerp(.42f, .14f, Mathf.Clamp((length - BoomRest) / (BoomStages * BoomSlide), 0, 1));
        System.Span<Vector3> path = stackalloc Vector3[11];
        path[0] = body * Tank;
        path[1] = body * (Tank + new Vector3(.05f, .3f, .22f));
        path[2] = head * new Vector3(-.42f, -.32f, .1f);
        path[3] = head * new Vector3(-.46f, .3f, .12f);
        for (int i = 0; i < 5; i++)
        {
            Vector3 on = boom.Origin + (_tip - boom.Origin) * ((i + .6f) / 5) - body.Basis.X.Rotated(Vector3.Up, _boomYaw) * .2f;
            path[4 + i] = on + Vector3.Down * (i % 2 == 0 ? slack : .1f);
        }
        path[9] = _tip + Vector3.Down * .1f - _hook.Basis.X * .2f;
        path[10] = _hook.Transform * new Vector3(-.16f, -.12f, 0);
        int spans = path.Length - 1;
        Vector3 from = path[0];
        for (int i = 0; i < HoseRibs; i++)
        {
            float t = (i + 1f) / HoseRibs * spans;
            int k = Mathf.Min(spans - 1, (int)t);
            Vector3 to = path[k].CubicInterpolate(path[k + 1], path[Mathf.Max(0, k - 1)], path[Mathf.Min(spans, k + 2)], t - k), step = to - from;
            float size = Mathf.Max(.001f, step.Length());
            Vector3 way = step / size;
            Basis turn = Basis.LookingAt(way, Mathf.Abs(way.Y) > .95f ? Vector3.Right : Vector3.Up);
            // 마디를 조금씩 겹쳐 꺾인 곳이 벌어지지 않게 한다.
            _hose.SetInstanceTransform(i, new Transform3D(turn * Basis.FromScale(new Vector3(1, 1, size * 1.12f / RibLength)), (from + to) * .5f));
            from = to;
        }
    }

    private void TurnGears(float clock, in Stage stage, float dt)
    {
        bool moving = Between(0, TransitionSeconds, clock);
        _gears = Mathf.PosMod(_gears + dt * (.5f + _legs.Walking * 1.6f + _reach * 1.6f + (moving ? 3 : 0) + _craneMoving * 3), Mathf.Tau * 8);
        _topGear.Rotation = new Vector3(0, _gears, 0);
        _sideGear.Rotation = new Vector3(0, -_gears * 2.25f, 0);
    }

    // ── 수리와 증기 ──

    private void Repair(in Stage stage, float dt)
    {
        if (_patient is not { } patient)
        {
            _contact = Mathf.MoveToward(_contact, 0, dt * 8);
            _effects.Rest();
            return;
        }
        bool site = stage.Follow > 0;
        Transform3D root = _root.GlobalTransform;
        Vector3 from, at;
        if (site)
        {
            from = _hook.Transform * new Vector3(0, -.62f, 0);
            Vector3 crown = patient.Foot + Vector3.Up * (patient.Height * .86f);
            at = crown + ((from - crown) * new Vector3(1, 0, 1)).LimitLength(patient.Radius * .5f);
        }
        else at = from = _body.Transform * (_armTool.Transform * new Vector3(0, 0, -Tool));
        _effects.Repair(root * from, root * at, root * patient.Foot, patient.Radius * root.Basis.X.Length(), root.Basis.X.Length(), _contact, site, _time);
    }

    private void Vent(float clock, bool packing, float dt)
    {
        bool moving = Between(0, TransitionSeconds, clock);
        float walk = _legs.Walking;
        _chuff -= dt;
        // 걸을 때는 디딜 때마다 한 번씩 칙칙거린다.
        bool hard = moving || walk > .3f;
        _effects.Stack.Emitting = moving || walk < .1f || _chuff > 0;
        _effects.Stack.InitialVelocityMin = hard ? 2.4f : 1;
        _effects.Stack.InitialVelocityMax = hard ? 3.4f : 1.6f;
        _effects.LeftValve.Emitting = _effects.RightValve.Emitting = packing
            ? Between(.02f, .3f, clock) || Between(1.04f, 1.28f, clock) || Between(2.2f, 2.46f, clock)
            : Between(.04f, .4f, clock) || Between(1.12f, 1.4f, clock) || Between(2.14f, 2.36f, clock);
        _legs.Vent(clock, packing, 1.2f, 1.42f);
        _heat = Mathf.MoveToward(_heat, moving || _contact > .5f ? 1 : 0, dt * 3);
        _ember.EmissionEnergyMultiplier = .75f + _heat * (.5f + .18f * Mathf.Sin(_time * 23));
    }
}
