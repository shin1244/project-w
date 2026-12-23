using Godot;
using System;
using System.Collections.Generic;
using static SteamWalker;

// 1티어 증기 자동기계의 네 다리: 걸음, 모드 전환 때 하나씩 벌려 디디기, 늘어나는 정강이 피스톤, 발을 땅에 묶는 받침.
// 몸통이 어디 있는지는 유닛마다의 Rig가 정하고, 여기서는 발을 놓고 관절을 잇는다. 좌표는 모델 단위이고 앞이 -Z다.
public sealed class SteamLegs
{
    // 발이 앞뒤로 움직이는 반폭과, 한 주기에서 발을 드는 비율.
    private const float StrideHalf = .92f, LiftPart = .38f, StepSpan = .3f;
    private const float PadRaised = .52f;
    private static readonly string[] Names = { "LF", "RF", "LB", "RB" };
    // 걸을 때는 대각선 두 다리가 아주 조금 어긋나게 디딘다. 전환 때는 하나씩 옮긴다.
    private static readonly float[] Beats = { 0, .5f, .56f, .06f };
    private static readonly float[] DeployStarts = { .2f, .4f, .62f, .8f }, PackStarts = { 1.72f, 1.92f, 1.34f, 1.52f };

    private sealed class Leg
    {
        public Node3D Thigh, Knee, Shin, Rod, Foot, Brace;
        public CpuParticles3D Jet, Dust;
        // Out은 몸에서 바깥으로 향하는 방향, Hip은 몸통 기준.
        public Vector3 Out, Side, Hip, FootRest, BraceRest;
        public Basis ThighRest, ShinRest;
        public float ThighLength, Beat, DeployStart, PackStart;
        public bool Front, Down = true;
    }

    private readonly List<Leg> _legs = new();
    private readonly float _shinReach;
    private float _gait;

    // 걷는 정도(0..1)와 걸음 위상(0..1).
    public float Walking { get; private set; }
    public float Cycle => _gait * Mathf.Tau;
    // 발 하나가 땅을 디뎠다. true면 걷는 중.
    public event Action<bool> Landed;

    // brace는 현장 모드에서 발을 땅에 묶는 부품의 이름, shinReach는 정강이 피스톤이 늘어나는 한계.
    public SteamLegs(Node3D root, Vector3 bodyRest, string brace, float shinReach)
    {
        _shinReach = shinReach;
        for (int i = 0; i < Names.Length; i++)
        {
            Node3D Part(string part) => root.GetNode<Node3D>(part + Names[i]);
            var leg = new Leg
            {
                Thigh = Part("Thigh"), Knee = Part("Knee"), Shin = Part("Shin"), Rod = Part("Rod"), Foot = Part("Foot"), Brace = Part(brace),
                Beat = Beats[i], DeployStart = DeployStarts[i], PackStart = PackStarts[i], Front = i < 2
            };
            Vector3 hip = leg.Thigh.Position, knee = leg.Knee.Position, foot = leg.Foot.Position;
            leg.Out = (foot * new Vector3(1, 0, 1)).Normalized();
            leg.Side = leg.Out.Cross(Vector3.Up).Normalized();
            leg.Hip = hip - bodyRest;
            leg.FootRest = foot;
            leg.BraceRest = leg.Brace.Position - foot;
            leg.ThighLength = hip.DistanceTo(knee);
            leg.ThighRest = BoneBasis(knee - hip, leg.Side).Inverse();
            leg.ShinRest = BoneBasis(foot - knee, leg.Side).Inverse();
            leg.Jet = SteamEffects.Steam(leg.Knee, leg.Out * .25f, leg.Out + Vector3.Up * .3f, 17, .42f, 4, 6.5f);
            leg.Dust = SteamEffects.Dust(root, 22, .55f);
            _legs.Add(leg);
        }
    }

    // 걸은 거리(모델 단위)만큼 걸음을 넘긴다.
    public void Walk(float distance, float dt)
    {
        bool moving = distance > .0001f;
        Walking = Mathf.MoveToward(Walking, moving ? 1 : 0, dt * (moving ? 5 : 3.2f));
        _gait = Mathf.PosMod(_gait + distance * (1 - LiftPart) / (2 * StrideHalf), 1);
    }

    // 발을 놓고, 몸이 얼마나 내려앉았는지(0..1)와 든 다리 반대쪽으로 기우는 정도를 돌려준다.
    // front와 back은 현장 모드에서 앞뒤 발을 바깥으로 벌리는 거리.
    public float Step(float clock, bool packing, float front, float back, out Vector3 lean)
    {
        float lowered = 0;
        lean = Vector3.Zero;
        foreach (Leg leg in _legs)
        {
            float start = packing ? leg.PackStart : leg.DeployStart;
            float k = Mathf.Clamp((clock - start) / StepSpan, 0, 1), moved = Smooth(0, 1, k), wide = packing ? 1 - moved : moved;
            float lift = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.Pi * Mathf.Pow(k, .8f))), .8f) * .34f;
            bool down = k <= 0 || k >= 1;
            Vector3 stride = Walking > .001f ? Stride(leg, ref down) * Walking : Vector3.Zero;
            Vector3 foot = leg.FootRest + leg.Out * ((leg.Front ? front : back) * wide) + stride;
            if (down && !leg.Down)
            {
                leg.Dust.Position = foot;
                SteamEffects.Burst(leg.Dust);
                Landed?.Invoke(Walking > .3f);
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
        if (Walking > .4f) down = false;
        float height = q < .62f ? Mathf.Sin(q / .62f * Mathf.Pi / 2) : 1 - Mathf.Pow((q - .62f) / .38f, 2);
        return new Vector3(0, height * .42f, Mathf.Lerp(StrideHalf, -StrideHalf, Smooth(.08f, .9f, q)));
    }

    // 받침이 땅을 때릴 때 발마다 먼지를 낸다. outward는 발에서 바깥으로 떨어진 거리.
    public void Stamp(float outward = 0)
    {
        foreach (Leg leg in _legs)
        {
            leg.Dust.Position = leg.Foot.Position + leg.Out * outward;
            SteamEffects.Burst(leg.Dust);
        }
    }

    // 몸통(body)에 맞춰 관절을 잇는다. 정강이가 늘어나는 피스톤이라 무릎은 정한 각에 묶어 두고, 모자란 길이는 막대가 채운다.
    // front와 back은 앞뒤 허벅지가 들린 각.
    public void Solve(Transform3D body, float front, float back, float time, float tremble)
    {
        foreach (Leg leg in _legs)
        {
            Vector3 hip = body * leg.Hip, foot = leg.Foot.Position;
            Vector3 toward = ((foot - hip) * new Vector3(1, 0, 1)).Normalized(), outward = (leg.Out + toward).Normalized();
            float angle = leg.Front ? front : back;
            Vector3 KneeAt(float up) => hip + (outward * Mathf.Cos(up) + Vector3.Up * Mathf.Sin(up)) * leg.ThighLength;
            if (KneeAt(angle).DistanceTo(foot) > _shinReach)
            {
                // 막대로도 모자라면 닿을 때까지 무릎을 낮춘다.
                float low = -.7f, high = angle;
                for (int i = 0; i < 14; i++)
                {
                    float middle = (low + high) * .5f;
                    if (KneeAt(middle).DistanceTo(foot) > _shinReach) high = middle;
                    else low = middle;
                }
                angle = low;
            }
            Vector3 knee = KneeAt(angle) + leg.Side * (Mathf.Sin(time * 67 + leg.Out.X * 5) * tremble * 1.1f);
            Basis shin = BoneBasis(foot - knee, leg.Side) * leg.ShinRest;
            leg.Thigh.Transform = new Transform3D(BoneBasis(knee - hip, leg.Side) * leg.ThighRest, hip);
            leg.Knee.Position = knee;
            leg.Shin.Transform = new Transform3D(shin, knee);
            leg.Rod.Transform = new Transform3D(shin, foot);
        }
    }

    // 말뚝처럼 곧게 박히는 받침. raised는 땅에서 들린 높이.
    public void DropPins(float raised)
    {
        foreach (Leg leg in _legs) leg.Brace.Position = leg.Foot.Position + leg.BraceRest + Vector3.Up * raised;
    }

    // 정강이를 따라 올라가 있다가 땅으로 미끄러져 내려오는 받침판. down은 땅에 닿은 정도(0..1).
    public void SlidePads(float down)
    {
        foreach (Leg leg in _legs)
        {
            Vector3 foot = leg.Foot.Position, up = Vector3.Up.Slerp((leg.Knee.Position - foot).Normalized(), 1 - down);
            leg.Brace.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, up)), foot + up * (PadRaised * (1 - down)));
        }
    }

    // 다리를 옮길 때와 받침을 뽑고 박을 때 무릎에서 증기가 샌다. from과 to는 펴면서 받침을 박는 시간.
    public void Vent(float clock, bool packing, float from, float to)
    {
        foreach (Leg leg in _legs)
        {
            float start = packing ? leg.PackStart : leg.DeployStart;
            leg.Jet.Emitting = Between(start - .06f, start + .16f, clock)
                || (packing ? Between(.96f, 1.12f, clock) : Between(from, to, clock));
        }
    }

    public void Stop()
    {
        foreach (Leg leg in _legs) leg.Jet.Emitting = false;
    }
}
