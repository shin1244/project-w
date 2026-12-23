using Godot;
using System;
using System.Collections.Generic;

// 램머(units/models/SteamRammer.glb, tools/build_steam_rammer.py)의 자세 계산. 서버를 모르고, RammerAnimation이 알려 준
// 전환 시각·이동 거리·공격 시작만으로 다리·몸통·붐·쇠공을 맞춘다. 좌표는 모델 단위이고 앞이 -Z다.
//  - 무게: 발이 땅에 닿아야 몸이 내려앉고, 힘을 쓸 때 몸과 무릎이 조금 떨린다.
//  - 이동 모드 공격은 쇠공을 뒤로 끌어올렸다가 휘두르고, 현장 모드 공격은 표적 바로 위에서 떨어뜨린다.
public sealed class RammerRig
{
    // 모드 전환 동작의 길이. 실제 시간은 서버가 정하고 RammerAnimation이 진행률을 이 눈금에 맞춘다.
    public const float TransitionSeconds = 2.5f;
    public const float SwingSeconds = 1.15f, DropSeconds = 1.32f;
    // 발이 앞뒤로 움직이는 반폭과, 한 주기에서 발을 드는 비율.
    private const float StrideHalf = 1, LiftPart = .38f;
    // 휘두르기: 준비가 끝나는 때, 맞는 때, 거두기 시작하는 때(전체 길이에 대한 비율).
    private const float WindEnd = .33f, SwingHit = .42f, SwingBack = .55f;
    // 떨어뜨리기(초): 살짝 감아올림, 브레이크를 놓음, 닿음, 감아올리기 시작, 끝. 닿는 순간 HitStop만큼 멈춘다.
    private const float Hoist = .1f, Release = .13f, Slam = .35f, Haul = .74f, Hauled = 1.16f, DropEnd = 1.215f, HitStop = .1f;
    private const float MobileHeight = 1.3f, SiteHeight = .98f;
    private const float UpperLength = .886f, ForeLength = .96f, BallRadius = .66f, GroundedBall = .52f;

    private static readonly Vector3 BodyRest = new(0, MobileHeight, 0), Shoulder = new(1.28f, 1.18f, -.1f);
    private static readonly Vector3 GearAxis = new Vector3(-.559f, .829f, 0), FireRingAxis = new Vector3(0, .47f, -.88f).Normalized();
    private static readonly Vector3 GroundAim = new(.25f, GroundedBall, -3.35f), GroundSiteAim = new(1.28f, GroundedBall, -3.7f);
    // 다리를 옮기는 순서. 걸을 때는 대각선 두 다리가 아주 조금 어긋나게 디딘다.
    private static readonly string[] LegNames = { "RB", "LF", "LB", "RF" };
    private static readonly float[] LegBeats = { 0, .06f, .56f, .5f };
    private static readonly string[] BodyParts =
    {
        "GearA", "GearB", "FireRing", "Winch", "UpperOut", "UpperIn", "Elbow", "ForeOut", "ForeMid", "ForeTip", "Pulley", "RamOut", "RamIn"
    };
    private static readonly Dictionary<string, StandardMaterial3D> Finishes = new();

    private sealed class Leg
    {
        public Node3D Thigh, Knee, Cog, Shin, Foot, Pile;
        public CpuParticles3D Jet, Dust;
        // Out은 몸에서 바깥으로 향하는 방향, Hip은 몸통 기준.
        public Vector3 Out, Side, Hip, FootRest, PileOffset;
        public Basis ThighRest, ShinRest;
        public float ThighLength, ShinLength, Beat, DeployStart, PackStart;
        public bool Down = true;
    }

    // 전환 시각 하나에서 정해지는 값들(0..1). Strain은 힘에 겨운 정도.
    private readonly record struct Stage(float Rise, float Extend, float BallOut, float Pile, float Strain, float Crouch);

    // 붐의 두 마디. 몸통 기준이고 Turn은 어깨에서 좌우로 돌린 각이다.
    private struct Boom
    {
        public Basis Turn;
        public Vector3 UpperDirection, ForeDirection;
        public float Upper, Fore;
        public readonly Vector3 Elbow => Shoulder + UpperDirection * Upper;
        public readonly Vector3 Hand => Elbow + ForeDirection * Fore;
    }

    private readonly Node3D _root, _body, _gearA, _gearB, _fireRing, _winch, _upperOut, _upperIn, _elbow, _foreOut, _foreMid, _foreTip,
        _pulley, _ramOut, _ramIn, _ball;
    private readonly List<Leg> _legs = new();
    private readonly RammerChain _chain;
    private readonly RammerEffects _effects;
    private readonly ProjectileTrail _trail;
    private readonly StandardMaterial3D _ember;
    private float _time, _lastClock = -1, _gait, _walk, _sink, _sinkSpeed, _chuff, _heat;
    private float _swingAge = 9, _dropAge = 9, _swingRate = 1, _dropRate = 1, _freeze, _slack, _jolt, _joltAge = 9, _strain, _tremble;
    private bool _struck = true, _pilesIn, _ballOut, _carry;
    private Vector3 _aim = GroundAim, _aimGoal = GroundAim, _siteAim = GroundSiteAim, _siteGoal = GroundSiteAim;
    private Vector3 _pendulum, _pendulumSpeed, _lastTip, _plumb, _landed, _lastBall, _carried;

    // 쇠공이 닿은 순간의 자리(모델 기준)와 현장 모드 낙하인지.
    public event Action<Vector3, bool> Struck;

    private bool Swinging => _swingAge < SwingSeconds;
    private bool Dropping => _dropAge < DropEnd;

    public RammerRig(Node3D root)
    {
        _root = root;
        Node3D Part(string name) => root.GetNode<Node3D>(name);
        _body = Part("Body");
        foreach (string name in BodyParts)
        {
            Node3D part = Part(name);
            // 원점에서 만든 붐 마디는 자세가 자리를 정하고, 나머지는 몸통 기준으로 옮긴다.
            Vector3 at = part.Position == Vector3.Zero ? Vector3.Zero : part.Position - BodyRest;
            root.RemoveChild(part);
            _body.AddChild(part);
            part.Position = at;
        }
        Node3D OnBody(string name) => _body.GetNode<Node3D>(name);
        _gearA = OnBody("GearA"); _gearB = OnBody("GearB"); _fireRing = OnBody("FireRing"); _winch = OnBody("Winch");
        _upperOut = OnBody("UpperOut"); _upperIn = OnBody("UpperIn"); _elbow = OnBody("Elbow");
        _foreOut = OnBody("ForeOut"); _foreMid = OnBody("ForeMid"); _foreTip = OnBody("ForeTip");
        _pulley = OnBody("Pulley"); _ramOut = OnBody("RamOut"); _ramIn = OnBody("RamIn");
        _ball = Part("Ball");
        for (int i = 0; i < LegNames.Length; i++) _legs.Add(CreateLeg(LegNames[i], i));
        _ember = Paint();
        _effects = new RammerEffects(root, _body);
        _chain = new RammerChain(_body);
        _trail = new ProjectileTrail { Name = "BallTrail", Life = .16f, Width = .6f, HeadColor = new Color(1, .82f, .5f, .55f), Recording = false };
        _ball.AddChild(_trail);
    }

    private Leg CreateLeg(string name, int order)
    {
        Node3D Part(string part) => _root.GetNode<Node3D>(part + name);
        var leg = new Leg
        {
            Thigh = Part("Thigh"), Knee = Part("Knee"), Cog = Part("Cog"), Shin = Part("Shin"), Foot = Part("Foot"), Pile = Part("Pile"),
            Beat = LegBeats[order], DeployStart = .22f + .22f * order, PackStart = 1.28f + .22f * order
        };
        Vector3 hip = leg.Thigh.Position, knee = leg.Knee.Position, foot = leg.Foot.Position;
        leg.Out = (foot * new Vector3(1, 0, 1)).Normalized();
        leg.Side = leg.Out.Cross(Vector3.Up).Normalized();
        leg.Hip = hip - BodyRest;
        leg.FootRest = foot;
        leg.PileOffset = leg.Pile.Position - foot;
        leg.ThighLength = hip.DistanceTo(knee);
        leg.ShinLength = knee.DistanceTo(foot);
        leg.ThighRest = BoneBasis(knee - hip, leg.Side).Inverse();
        leg.ShinRest = BoneBasis(foot - knee, leg.Side).Inverse();
        leg.Jet = RammerEffects.Steam(leg.Knee, leg.Out * .25f, leg.Out + Vector3.Up * .3f, 29, .55f, 4.4f, 7);
        leg.Dust = RammerEffects.Dust(_root, 26, .62f);
        return leg;
    }

    // 녹·그을음 질감을 입힌 재질은 모든 램머가 나눠 쓴다. 진영색은 TeamMaterials가 team_enamel 이름을 보고 칠한다.
    // 화실 불빛만 기체마다 따로 밝아지므로 복제해 돌려준다.
    private StandardMaterial3D Paint()
    {
        StandardMaterial3D ember = null;
        foreach (Node node in _root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = (MeshInstance3D)node;
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(surface) is not StandardMaterial3D source) continue;
                if (source.ResourceName == "ember")
                    mesh.SetSurfaceOverrideMaterial(surface, ember ??= (StandardMaterial3D)source.Duplicate());
                else if (Finish(source, mesh.GetParent() == _ball) is { } finish)
                    mesh.SetSurfaceOverrideMaterial(surface, finish);
            }
        }
        return ember;
    }

    private static StandardMaterial3D Finish(StandardMaterial3D source, bool ball)
    {
        string name = source.ResourceName;
        if (name is "suit" or "skin" or "canvas" or "coal" or "leather" or "gauge") return null;
        // 검은 쇠공은 검은 헤비 위에서 묻혀 밝은 강철색으로 둔다.
        bool bright = ball && name == "dark";
        string key = bright ? "ball" : name;
        if (Finishes.TryGetValue(key, out StandardMaterial3D finish)) return finish;
        finish = (StandardMaterial3D)source.Duplicate();
        finish.ResourceName = name;
        finish.AlbedoTexture = GD.Load<Texture2D>("res://units/models/WinchRammer_Oxidation.png");
        finish.Uv1Triplanar = true;
        finish.Uv1Scale = Vector3.One * .55f;
        finish.AlbedoColor = bright ? new Color("80878c") : finish.AlbedoColor * new Color(1.15f, 1.15f, 1.15f);
        if (name == "team_enamel") TeamMaterials.FinishUpperEnamel(finish);
        return Finishes[key] = finish;
    }

    // ── 바깥에서 부르는 것 ──

    // 걸은 거리(모델 단위)만큼 걸음을 넘긴다.
    public void Walk(float distance, float dt)
    {
        bool moving = distance > .0001f;
        _walk = Mathf.MoveToward(_walk, moving ? 1 : 0, dt * (moving ? 5 : 3.2f));
        _gait = Mathf.PosMod(_gait + distance * (1 - LiftPart) / (2 * StrideHalf), 1);
    }

    // rate는 재생 속도. 공격 간격이 동작보다 짧을 때만 1보다 크다.
    public void Swing(float rate) { _swingAge = 0; _swingRate = rate; _struck = false; }
    public void Drop(float rate) { _dropAge = 0; _dropRate = rate; _struck = false; }

    // 전환이 시작되면 하던 공격을 거두고, 쇠공을 지금 자리에서 부드럽게 이어 준다.
    public void CancelAttack()
    {
        if (!Swinging && !Dropping) return;
        _swingAge = _dropAge = 9;
        _struck = _carry = true;
    }

    // target은 표적의 발밑(모델 기준), top은 표적의 키. 키 큰 표적은 앞면이나 지붕을, 작은 표적은 그 자리 바닥을 친다.
    public void AimAt(Vector3 target, float top)
    {
        float tall = Smooth(1.6f, 3, top);
        _aimGoal = new Vector3(
            Mathf.Clamp(target.X, -.6f, .6f) + Mathf.Lerp(.25f, .8f, tall),
            Mathf.Lerp(GroundedBall, Mathf.Clamp(top * .55f, .9f, 2.25f), tall),
            Mathf.Clamp(target.Z + 1.62f * tall, Mathf.Lerp(-3.6f, -2.5f, tall), -2.05f));
        _siteGoal = new Vector3(
            Mathf.Clamp(target.X, -1.6f, 2.4f) + .1f,
            Mathf.Lerp(GroundedBall, Mathf.Min(top * .79f, 3.32f), tall),
            Mathf.Clamp(target.Z + .48f * tall, Mathf.Lerp(-5, -4.4f, tall), -2.6f));
    }

    // 표적이 없을 때. 이미 시작한 공격은 마지막으로 겨눈 자리를 친다.
    public void AimAhead()
    {
        if (Swinging || Dropping) return;
        _aimGoal = GroundAim;
        _siteGoal = GroundSiteAim;
    }

    // 가려져 있다가 다시 보이면 그사이의 변화를 충격이나 사슬의 움직임으로 치지 않는다.
    public void Resume()
    {
        _lastClock = -1;
        _lastTip = Vector3.Zero;
        _chain.Reset();
    }

    public void Stop()
    {
        _trail.Recording = false;
        _effects.Stop();
        foreach (Leg leg in _legs) leg.Jet.Emitting = false;
        _chain.Snap();
    }

    // clock: 전환을 시작한 뒤 흐른 시간. 음수면 이동 모드로 서 있고, TransitionSeconds를 넘으면 도착한 모드로 서 있다.
    // packing: 현장 모드를 접는 중이거나 접고 난 뒤.
    public void Pose(float clock, bool packing, float dt)
    {
        _effects.Advance(dt);
        if (_freeze > 0) { _freeze -= dt; dt *= .1f; }
        _time = (_time + dt) % 3600;
        _joltAge += dt;
        _swingAge += dt * _swingRate;
        _dropAge += dt * _dropRate;
        // 화면이 끊겨도 용수철 계산이 튀지 않게 한다.
        dt = Mathf.Min(dt, .05f);
        FollowAim(dt);

        Stage stage = packing ? Packing(clock) : Deploying(clock);
        _strain = stage.Strain;
        if (Swinging)
        {
            float swing = _swingAge / SwingSeconds;
            _strain = Mathf.Max(_strain, .9f * Smooth(0, .25f, swing) * (1 - Smooth(.3f, .4f, swing)));
            _strain = Mathf.Max(_strain, .75f * Smooth(.5f, .6f, swing) * (1 - Smooth(.8f, 1, swing)));
        }
        if (Dropping) _strain = Mathf.Max(_strain, Smooth(.42f, .5f, _dropAge) * (1 - Smooth(.95f, 1.1f, _dropAge)));
        else _slack = 0;
        _strain = Mathf.Clamp(Mathf.Max(_strain, _walk * .4f), 0, 1.1f);
        _tremble = _strain * .022f;

        float lowered = StepLegs(clock, packing, out Vector3 lean);
        DrivePiles(stage.Pile);
        PoseBody(clock, packing, stage, lowered, lean, dt);
        Boom boom = Swinging ? SwingBoom(out Vector3 ballWant, out float ballFree) : RestBoom(stage, out ballWant, out ballFree);
        SolveLegs(clock, packing, stage.Pile);
        PlaceBoom(boom);
        Vector3 tip = _body.Transform * (boom.Hand + boom.Turn * new Vector3(0, -.02f, -.34f));
        PlaceBall(clock, stage, boom, tip, ballWant, ballFree, dt);
        TurnGears(clock, packing, boom);
        Vent(clock, packing, dt);
        _lastClock = clock;
    }

    // ── 전환의 순서 ──

    // 펴기: 압력을 채우고 → 다리를 하나씩 벌려 디디고 → 말뚝 넷이 박히고 → 붐이 걸리며 올라가 늘어나고 → 쇠공이 떨어져 사슬을 챈다.
    private static Stage Deploying(float t) => new(
        Rise: Hitch(1.22f, 1.95f, t, 3), Extend: Hitch(1.5f, 2.12f, t, 2), BallOut: Cubic(2.06f, 2.26f, t), Pile: Cubic(1.16f, 1.3f, t),
        Strain: Smooth(0, .3f, t) * .55f + Smooth(1.25f, 1.7f, t) * .6f - Smooth(2.25f, 2.75f, t) * .95f,
        Crouch: -.06f * Smooth(0, .2f, t) * (1 - Smooth(.2f, .4f, t)));

    // 접기: 쇠공을 감고 붐을 거둔 뒤 말뚝을 뽑고, 다리를 하나씩 모으며 몸을 들어 올린다.
    private static Stage Packing(float t) => new(
        Rise: 1 - Smooth(.55f, 1.12f, t), Extend: 1 - Hitch(.32f, .92f, t, 2), BallOut: 1 - Smooth(.12f, .5f, t), Pile: 1 - Smooth(1.06f, 1.24f, t),
        Strain: .2f + Smooth(0, .25f, t) * .3f + Smooth(1.2f, 1.45f, t) * .55f - Smooth(2.3f, 2.8f, t) * 1.05f,
        Crouch: 0);

    private static bool Between(float from, float to, float t) => t > from && t < to;
    private static bool Moving(float clock) => clock > 0 && clock < TransitionSeconds;

    // ── 다리 ──

    // 발을 놓고, 몸이 얼마나 내려앉았는지(0..1)와 든 다리 반대쪽으로 기우는 정도를 돌려준다.
    private float StepLegs(float clock, bool packing, out Vector3 lean)
    {
        float lowered = 0, span = packing ? .3f : .32f;
        lean = Vector3.Zero;
        foreach (Leg leg in _legs)
        {
            float start = packing ? leg.PackStart : leg.DeployStart;
            float k = Mathf.Clamp((clock - start) / span, 0, 1), moved = Smooth(0, 1, k), spread = packing ? 1 - moved : moved;
            float lift = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.Pi * Mathf.Pow(k, .8f))), .8f) * .34f;
            bool down = k <= 0 || k >= 1;
            Vector3 stride = _walk > .001f ? Stride(leg, ref down) * _walk : Vector3.Zero;
            Vector3 foot = leg.FootRest + leg.Out * (.5f * spread) + stride;
            if (down && !leg.Down)
            {
                if (_walk > .3f)
                {
                    _sinkSpeed -= .95f;
                    _chuff = .13f;
                    _chain.Rattle(.55f);
                }
                else Jolt(.55f);
                leg.Dust.Position = foot;
                RammerEffects.Burst(leg.Dust);
            }
            leg.Down = down;
            // 몸은 발이 디딘 만큼만 내려앉는다.
            float settle = Mathf.Clamp((clock - start - span * .82f) / .16f, 0, 1);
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

    private void DrivePiles(float pile)
    {
        bool driven = pile > .98f;
        if (driven && !_pilesIn && _lastClock >= 0)
        {
            Jolt(1.1f);
            RammerEffects.Burst(_effects.Skirt);
            foreach (Leg leg in _legs)
            {
                leg.Dust.Position = leg.Foot.Position + leg.Out * .5f;
                RammerEffects.Burst(leg.Dust);
            }
        }
        _pilesIn = driven;
    }

    // 두 관절 IK. 몸 높이가 정해진 뒤 무릎을 맞춘다.
    private void SolveLegs(float clock, bool packing, float pile)
    {
        Transform3D body = _body.Transform;
        // 말뚝은 박기 직전에 한 번 더 들린다.
        float raised = (1 - pile) * .62f + (Moving(clock) && !packing ? Smooth(1, 1.14f, clock) * (1 - pile) * .16f : 0);
        foreach (Leg leg in _legs)
        {
            Vector3 hip = body * leg.Hip, foot = leg.Foot.Position, reach = foot - hip;
            float distance = Mathf.Clamp(reach.Length(), .8f, leg.ThighLength + leg.ShinLength - .01f);
            float along = (leg.ThighLength * leg.ThighLength - leg.ShinLength * leg.ShinLength + distance * distance) / (2 * distance);
            Vector3 direction = reach.Normalized(), up = (Vector3.Up - direction * direction.Y).Normalized();
            Vector3 knee = hip + direction * along + up * Mathf.Sqrt(Mathf.Max(0, leg.ThighLength * leg.ThighLength - along * along));
            knee += leg.Side * (Mathf.Sin(_time * 67 + leg.Out.X * 5) * _tremble * 1.1f);
            leg.Thigh.Transform = new Transform3D(BoneBasis(knee - hip, leg.Side) * leg.ThighRest, hip);
            leg.Shin.Transform = new Transform3D(BoneBasis(foot - knee, leg.Side) * leg.ShinRest, knee);
            leg.Knee.Position = knee;
            leg.Cog.Transform = new Transform3D(new Basis(leg.Side, (knee - hip).AngleTo(foot - knee) * 3.2f), knee);
            leg.Pile.Position = foot + leg.PileOffset + Vector3.Up * raised;
        }
    }

    // ── 몸통 ──

    private void PoseBody(float clock, bool packing, in Stage stage, float lowered, Vector3 lean, float dt)
    {
        float ring = _jolt * Mathf.Exp(-_joltAge * 7), dip = ring * Mathf.Cos(_joltAge * 24) * .085f;
        float shakeX = Mathf.Sin(_time * 63 + .6f) + .6f * Mathf.Sin(_time * 87);
        float shakeZ = Mathf.Sin(_time * 59 + 2.1f) + .6f * Mathf.Sin(_time * 79 + .4f);
        float height = Mathf.Lerp(MobileHeight, SiteHeight, lowered) + stage.Crouch - Mathf.Abs(dip)
            + Shiver * _tremble + _strain * .01f * Mathf.Sin(_time * 31);
        // 붐을 들어 올리기 직전에 몸을 뒤로 버틴다.
        float brace = Moving(clock) && !packing ? Smooth(1.2f, 1.45f, clock) * (1 - Smooth(1.5f, 1.9f, clock)) * .07f : 0;
        float forward = stage.Rise * .055f + stage.Extend * .045f - brace;
        var position = new Vector3(lean.X * .28f + shakeX * _tremble * .7f, height, lean.Z * .28f + shakeZ * _tremble * .6f);
        var rotation = new Vector3(-forward + lean.Z * .1f + shakeZ * _tremble * .22f - dip * .3f, 0,
            -lean.X * .12f - stage.Extend * .035f + shakeX * _tremble * .3f);

        // 걸음: 디딜 때 꺼졌다가 천천히 돌아오고, 디딘 쪽으로 기운다.
        _sinkSpeed += (-_sink * 210 - _sinkSpeed * 17) * dt;
        _sink += _sinkSpeed * dt;
        float cycle = _gait * Mathf.Tau, sway = Mathf.Sin(cycle - .4f) * _walk;
        position += new Vector3(sway * .05f, _sink * 1.5f - .05f * _walk, Mathf.Cos(cycle * 2 - .9f) * .06f * _walk);
        rotation += new Vector3(-.035f * _walk + _sink * .5f + Mathf.Cos(cycle * 2 - .4f) * .014f * _walk,
            Mathf.Sin(cycle - .9f) * .05f * _walk, -sway * .042f);

        if (Swinging)
        {
            float t = _swingAge / SwingSeconds, wind = Smooth(0, WindEnd, t), strike = SwingStrike(t), hold = 1 - Smooth(SwingBack, 1, t);
            float recoil = t < SwingHit ? 0 : .05f * Mathf.Sin(Mathf.Clamp((t - SwingBack) / .3f, 0, 1) * Mathf.Pi);
            rotation += new Vector3(Mathf.Lerp(.1f * wind, -.15f, strike) * (1 - Smooth(SwingBack, .85f, t)) + recoil,
                Mathf.Lerp(-.42f * wind, .3f, strike) * hold, Mathf.Lerp(-.07f * wind, .02f, strike) * hold);
            position += new Vector3(0, Mathf.Lerp(-.1f * wind, -.16f, strike), Mathf.Lerp(.2f * wind, -.34f, strike)) * hold;
        }
        (float light, float tense) = DropLoad();
        rotation.X += light * .05f - tense * .055f;
        position += new Vector3(0, light * .13f - tense * .05f, light * .05f - tense * .05f);
        _body.Position = position;
        _body.Rotation = rotation;
    }

    private float Shiver => Mathf.Sin(_time * 71) + .7f * Mathf.Sin(_time * 53 + 1.3f);

    // 쇠공을 놓으면 몸이 들리고(light), 사슬이 팽팽할 때는 끌려 내려간다(tense).
    private (float Light, float Tense) DropLoad()
    {
        if (!Dropping) return (0, 0);
        float light = Smooth(Release, Release + .1f, _dropAge) * (1 - Smooth(Slam, Slam + .06f, _dropAge));
        float tense = Smooth(0, Hoist, _dropAge) * (1 - Smooth(Release, Release + .05f, _dropAge))
            + .7f * Smooth(Haul - .05f, Haul + .1f, _dropAge) * (1 - Smooth(Hauled - .1f, Hauled, _dropAge));
        return (light, tense);
    }

    private void Jolt(float power)
    {
        _jolt = Mathf.Max(power, _jolt * Mathf.Exp(-_joltAge * 6));
        _joltAge = 0;
    }

    // ── 붐 ──

    // 이동 모드로 접어 둔 붐과, 들어 올려 표적 위로 돌린 현장 모드의 붐.
    private Boom RestBoom(in Stage stage, out Vector3 ballWant, out float ballFree)
    {
        ballWant = Vector3.Zero;
        ballFree = 0;
        float bounce = _jolt * Mathf.Exp(-_joltAge * 7) * Mathf.Sin(_joltAge * 19) * .05f * (.4f + stage.Extend)
            + Shiver * _tremble * .5f * (1 + stage.Extend);
        float upper = Mathf.DegToRad(Mathf.Lerp(16.4f, 53, stage.Rise)) + bounce * .6f;
        float fore = Mathf.DegToRad(Mathf.Lerp(-33.5f, 31.5f, stage.Rise)) + bounce;
        var boom = new Boom
        {
            Turn = Basis.Identity, UpperDirection = Pitched(upper), ForeDirection = Pitched(fore),
            Upper = Mathf.Lerp(UpperLength, 1.75f, stage.Extend), Fore = Mathf.Lerp(ForeLength, 2.58f, stage.Extend)
        };
        if (stage.Rise <= .5f) return boom;

        Vector3 offset = _body.Transform.AffineInverse() * _siteAim - Shoulder;
        float over = Smooth(.75f, 1, stage.Rise) * stage.Extend;
        boom.Turn = new Basis(Vector3.Up, Mathf.Clamp(Mathf.Atan2(-offset.X, -offset.Z), -.35f, .5f) * Smooth(.5f, 1, stage.Rise));
        (float light, float tense) = DropLoad();
        upper += over * .06f;
        fore += over * .13f;
        // 쇠공이 표적 바로 위에 오도록 앞마디 길이를 맞춘다.
        float reach = new Vector2(offset.X, offset.Z).Length() - .1f - boom.Upper * Mathf.Cos(upper) - .34f;
        boom.Fore = Mathf.Lerp(boom.Fore, Mathf.Clamp(reach / Mathf.Cos(fore), 1.7f, 3.7f), over);
        boom.UpperDirection = boom.Turn * Pitched(upper + light * .03f - tense * .04f);
        boom.ForeDirection = boom.Turn * Pitched(fore + light * .06f - tense * .09f);
        return boom;
    }

    private static float SwingStrike(float t) => Mathf.Pow(Mathf.Clamp((t - WindEnd) / (SwingHit - WindEnd), 0, 1), 1.7f);

    // 이동 모드 휘두르기: 쇠공을 뒤로 끌어올리고 → 짧게 휘둘러 치고 → 무겁게 거둔다. 손은 쇠공을 따라가도록 두 관절로 맞춘다.
    private Boom SwingBoom(out Vector3 ballWant, out float ballFree)
    {
        float t = _swingAge / SwingSeconds, wind = Smooth(0, WindEnd, t), strike = SwingStrike(t), back = Smooth(SwingBack, 1, t);
        Vector3 handRest = Shoulder + Pitched(Mathf.DegToRad(16.4f)) * UpperLength + Pitched(Mathf.DegToRad(-33.5f)) * ForeLength;
        Vector3 ballRest = handRest + new Vector3(0, -.3f, -.45f), raised = new(1.75f, 3.75f, .55f);
        Vector3 hit = _body.Transform.AffineInverse() * _aim;
        bool solid = _aim.Y > 1;
        if (t < WindEnd) ballWant = ballRest.Lerp(raised, wind) + new Vector3(.5f, 0, .1f) * Mathf.Sin(wind * Mathf.Pi);
        else if (t < SwingHit) ballWant = raised.Lerp(hit, strike) + new Vector3(.55f, .75f, -.5f) * Mathf.Sin(strike * Mathf.Pi);
        else if (t < SwingBack)
        {
            // 단단한 표적에서는 크게, 땅에서는 조금 튕긴다.
            float rebound = Mathf.Sin((t - SwingHit) / (SwingBack - SwingHit) * Mathf.Pi) * (solid ? 1 : .35f);
            ballWant = hit + new Vector3(.12f, .3f, .55f) * rebound;
        }
        else ballWant = hit.Lerp(ballRest, Hitch(SwingBack, .97f, t, 3)) + Vector3.Up * (Mathf.Sin(back * Mathf.Pi) * .3f);
        ballFree = Mathf.Min(wind, 1 - Smooth(.85f, 1, t));

        Vector3 hand = Shoulder + (ballWant - Shoulder - new Vector3(0, .1f, 0)) * .74f
            + Vector3.Up * (Mathf.Lerp(.25f, .85f, strike) * (1 - back * .6f));
        hand = handRest.Lerp(hand, Mathf.Min(1, wind * 1.4f) * (1 - Smooth(.8f, 1, t)));
        if (t >= SwingHit && !_struck)
        {
            _struck = true;
            Hit(solid ? _aim + new Vector3(0, .1f, -.55f) : _aim with { Y = .05f }, false);
        }

        Vector3 reach = hand - Shoulder;
        float distance = reach.Length(), stretch = Mathf.Max(1, distance * 1.06f / (UpperLength + ForeLength));
        var boom = new Boom { Upper = UpperLength * Mathf.Min(stretch, 1.95f), Fore = ForeLength * Mathf.Min(stretch, 2.6f) };
        distance = Mathf.Min(distance, boom.Upper + boom.Fore - .02f);
        // 손이 어깨 가까이나 뒤로 가면 팔이 등 뒤로 뒤집히지 않게 좌우 각을 묶는다.
        boom.Turn = new Basis(Vector3.Up, Mathf.Clamp(Mathf.Atan2(-reach.X, -reach.Z), -1, .75f));
        float pitch = Mathf.Atan2(reach.Y, -(boom.Turn.Inverse() * reach).Z);
        boom.UpperDirection = boom.Turn * Pitched(pitch + Corner(boom.Upper, distance, boom.Fore));
        boom.ForeDirection = boom.Turn * Pitched(pitch - Corner(boom.Fore, distance, boom.Upper));
        return boom;
    }

    // 두 변 a, b 사이의 각(마주 보는 변은 c).
    private static float Corner(float a, float b, float c) => Mathf.Acos(Mathf.Clamp((a * a + b * b - c * c) / (2 * a * b), -1, 1));

    private void PlaceBoom(in Boom boom)
    {
        Vector3 across = boom.Turn.X, elbow = boom.Elbow, hand = boom.Hand, fore = boom.ForeDirection;
        _upperOut.Transform = Along(Shoulder, boom.UpperDirection, across);
        _upperIn.Transform = _elbow.Transform = Along(elbow, boom.UpperDirection, across);
        _foreOut.Transform = Along(elbow, fore, across);
        _foreMid.Transform = Along(elbow + fore * (.95f + (boom.Fore - ForeLength) * .52f), fore, across);
        _foreTip.Transform = Along(hand, fore, across);
        Vector3 ramFrom = Shoulder + new Vector3(-.36f, -.5f, -.3f), ramTo = elbow + fore * .35f + new Vector3(-.3f, -.12f, 0);
        _ramOut.Transform = Along(ramFrom, ramTo - ramFrom, across);
        _ramIn.Transform = Along(ramTo, ramTo - ramFrom, across);
    }

    // ── 쇠공 ──

    private void PlaceBall(float clock, in Stage stage, in Boom boom, Vector3 tip, Vector3 ballWant, float ballFree, float dt)
    {
        Transform3D body = _body.Transform;
        // 걸을 때는 팔에 물려 있고, 붐이 들어 올리면 진자처럼 매달린다. 표적 위에서는 높이 든다.
        float free = Smooth(.04f, .3f, stage.Rise), over = Smooth(.75f, 1, stage.Rise) * stage.Extend;
        float low = Mathf.Lerp(1.75f, .92f, over), hang = Mathf.Lerp(.85f, low, stage.BallOut);
        if (Dropping) hang = DropHang(tip, low);
        SwingPendulum(tip, dt);

        float yank = _ballOut ? Mathf.Exp(-_joltAge * 6) * Mathf.Abs(Mathf.Sin(_joltAge * 17)) * .2f : 0;
        Vector3 clamped = body * (boom.Hand + new Vector3(0, -.3f, -.45f));
        Vector3 ball = clamped.Lerp(tip + _pendulum * (.34f * free) + Vector3.Down * (hang - yank), free);
        if (Swinging)
        {
            float t = _swingAge / SwingSeconds;
            ball = clamped.Lerp(body * ballWant, Mathf.Max(ballFree, Smooth(0, .12f, t) * (1 - Smooth(.9f, 1, t))));
            free = ballFree;
            _pendulum = _pendulumSpeed = Vector3.Zero;
        }
        if (Dropping)
        {
            // 붐이 어떻게 흔들려도 쇠공은 곧게 떨어진다.
            if (_dropAge < Release) _plumb = ball;
            float hold = Smooth(Release, Release + .02f, _dropAge) * (1 - Smooth(Haul, Haul + .2f, _dropAge));
            Vector3 under = _plumb.Lerp(_siteAim, Mathf.Clamp((_dropAge - Release) / (Slam - Release), 0, 1));
            ball = ball.Lerp(new Vector3(under.X, ball.Y, under.Z), hold);
        }
        if (_carry) { _carried = _lastBall - ball; _carry = false; }
        ball += _carried;
        _carried *= Mathf.Exp(-dt * 9);
        _lastBall = ball;

        bool ballOut = stage.BallOut > .97f;
        if (ballOut && !_ballOut && _lastClock >= 0 && Between(0, 3, clock)) Jolt(1.25f);
        _ballOut = ballOut;

        Vector3 up = (tip - ball).Normalized();
        _ball.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, Vector3.Up.Lerp(up, free * .9f).Normalized()))
            * new Basis(Vector3.Up, _pendulum.X * .5f), ball);
        _trail.Recording = Dropping && Between(Release, Slam + .02f, _dropAge) || Swinging && Between(.3f, .43f, _swingAge / SwingSeconds);

        Transform3D toBody = body.AffineInverse();
        float shiver = _strain * .012f + _jolt * Mathf.Exp(-_joltAge * 9) * .05f;
        _chain.Lay(new RammerChain.Route(Shoulder, boom.Elbow, boom.Hand, boom.UpperDirection, boom.ForeDirection, boom.Turn.X,
            toBody * tip, toBody * (ball + up * BallRadius), _slack), _time, shiver, dt);
    }

    // 붐 끝에서 쇠공까지의 길이. 놓은 뒤 표적에 닿을 때까지 떨어지고, 눌러 박힌 채 머물렀다가 두 번에 나눠 감긴다.
    private float DropHang(Vector3 tip, float rest)
    {
        float landed = tip.Y - _siteAim.Y, raised = rest - .22f;
        if (_dropAge < Release) return Mathf.Lerp(rest, raised, Smooth(0, Hoist, _dropAge));
        if (_dropAge < Slam)
        {
            _chain.Rattle(1);
            float fall = (_dropAge - Release) / (Slam - Release);
            return Mathf.Lerp(raised, landed, fall * fall);
        }
        if (!_struck)
        {
            _struck = true;
            _freeze = HitStop;
            _sinkSpeed -= 3.2f;
            _landed = _root.ToGlobal(_siteAim);
            Hit(_siteAim, true);
            return landed;
        }
        _slack = Mathf.Max(0, 1 - (_dropAge - Slam) / (Haul - Slam));
        return Mathf.Lerp(landed, rest, Hitch(Haul, Hauled, _dropAge, 2));
    }

    private void SwingPendulum(Vector3 tip, float dt)
    {
        if (Dropping) _pendulum *= .7f;
        if (_lastTip != Vector3.Zero && dt > 0)
        {
            Vector3 speed = (tip - _lastTip) / dt * new Vector3(1, 0, 1);
            _pendulumSpeed += (-_pendulum * 16 - _pendulumSpeed * 1.7f - speed * 2.6f) * dt;
            _pendulum += _pendulumSpeed * dt;
        }
        _lastTip = tip;
    }

    private void Hit(Vector3 at, bool heavy)
    {
        Jolt(heavy ? 1.7f : 1.1f);
        _chain.Rattle(1);
        Vector3 ground = _root.ToGlobal(new Vector3(at.X, .06f, at.Z));
        _effects.Impact(ground, _root.GlobalBasis.X.Length(), at.Y, heavy);
        Struck?.Invoke(at, heavy);
    }

    // 새 표적으로는 빠르게 따라가고, 쇠공을 놓거나 휘두르기 전까지는 꼭 맞춘다. 기체가 도는 중에 쳐도 빗나가지 않도록
    // 맞을 때까지 표적을 따라가고, 박힌 뒤에는 맞은 땅에 붙여 둔다.
    private void FollowAim(float dt)
    {
        float follow = 1 - Mathf.Exp(-dt * 14), windUp = WindEnd * SwingSeconds;
        if (!Swinging) _aim = _aim.Lerp(_aimGoal, follow);
        else if (_swingAge < SwingHit * SwingSeconds) _aim = _aim.Lerp(_aimGoal, dt / (Mathf.Max(0, windUp - _swingAge) + dt + .0001f));
        if (!Dropping || _dropAge > Haul) _siteAim = _siteAim.Lerp(_siteGoal, follow);
        else if (_struck) _siteAim = _root.ToLocal(_landed);
        else _siteAim = _siteAim.Lerp(_siteGoal, Mathf.Min(1, 2 * dt / (Mathf.Max(0, Release - _dropAge) + dt + .0001f)));
    }

    // ── 톱니와 증기 ──

    // 톱니는 사슬에 물려 돈다. 서 있을 때도 천천히 돈다.
    private void TurnGears(float clock, bool packing, in Boom boom)
    {
        float turn = _time * .55f + _chain.Travel * 1.6f;
        _gearA.Basis = new Basis(GearAxis.Normalized(), turn);
        _gearB.Basis = new Basis(GearAxis.Normalized(), -turn * 2.05f);
        _winch.Basis = new Basis(Vector3.Right, -_chain.Travel / .62f);
        _pulley.Transform = Along(boom.Hand, boom.ForeDirection, boom.Turn.X)
            * new Transform3D(new Basis(Vector3.Right, -_chain.Travel / .36f), Vector3.Zero);
        _fireRing.Basis = new Basis(FireRingAxis, Smooth(0, .5f, clock) * (packing ? -.9f : .9f));
    }

    private void Vent(float clock, bool packing, float dt)
    {
        bool moving = Moving(clock);
        _chuff -= dt;
        // 걸을 때는 디딜 때마다 한 번씩 칙칙거린다.
        bool hard = moving || _walk > .3f;
        _effects.Stack.Emitting = moving || _walk < .1f || _chuff > 0;
        _effects.Stack.InitialVelocityMin = hard ? 2.4f : 1;
        _effects.Stack.InitialVelocityMax = hard ? 3.4f : 1.6f;
        _effects.SafetyValve.Emitting = moving;
        bool blow = packing ? Between(.02f, .4f, clock) || Between(1.04f, 1.3f, clock) || Between(2.2f, 2.48f, clock)
            : Between(.04f, .42f, clock) || Between(1.2f, 1.6f, clock) || Between(2.2f, 2.48f, clock);
        _effects.LeftValve.Emitting = blow || Between(.46f, .66f, _swingAge);
        _effects.RightValve.Emitting = blow || Between(Slam, Slam + .16f, _dropAge);
        _effects.WinchSteam.Emitting = Between(.55f, 1.05f, _dropAge)
            || (packing ? Between(.1f, 1.05f, clock) : Between(1.25f, 2.3f, clock));
        _effects.Brake.Emitting = Dropping && Between(Release, Slam, _dropAge);
        foreach (Leg leg in _legs)
        {
            float start = packing ? leg.PackStart : leg.DeployStart;
            leg.Jet.Emitting = Between(start - .06f, start + .16f, clock)
                || (packing ? Between(1.04f, 1.2f, clock) : Between(1.26f, 1.52f, clock));
        }
        _heat = Mathf.MoveToward(_heat, moving ? 1 : 0, dt * 3);
        _ember.EmissionEnergyMultiplier = .75f + _heat * (.5f + .18f * Mathf.Sin(_time * 23));
    }

    // ── 계산 도구 ──

    private static float Smooth(float from, float to, float t)
    {
        t = Mathf.Clamp((t - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static float Cubic(float from, float to, float t)
    {
        t = Mathf.Clamp((t - from) / (to - from), 0, 1);
        return t * t * t;
    }

    // 너무 무거운 것은 걸리면서 움직인다: 버티고, 미끄러지고, 다시 버틴다.
    private static float Hitch(float from, float to, float t, int catches)
    {
        t = Mathf.Clamp((t - from) / (to - from), 0, 1) * catches;
        float whole = Mathf.Floor(t);
        return Mathf.Clamp((whole + Smooth(.18f, .86f, t - whole)) / catches, 0, 1);
    }

    private static Vector3 Pitched(float angle) => new(0, Mathf.Sin(angle), -Mathf.Cos(angle));

    private static Basis BoneBasis(Vector3 along, Vector3 side)
    {
        Vector3 y = along.Normalized(), x = (side - y * side.Dot(y)).Normalized();
        return new Basis(x, y, x.Cross(y));
    }

    // 부품의 -Z를 along으로 돌린다. 윗면은 위를 본다.
    private static Transform3D Along(Vector3 at, Vector3 along, Vector3 across)
    {
        Vector3 back = -along.Normalized(), up = across.Cross(back).Normalized();
        if (up.Y < 0) up = -up;
        return new Transform3D(new Basis(up.Cross(back).Normalized(), up, back), at);
    }
}
