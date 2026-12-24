using Godot;
using System;
using static SteamWalker;

// 2티어 디젤 기체(타설포·벌목기)가 함께 쓰는 얀센 링크 여덟 다리(tools/models/jansen_walker.py): 걸은 거리만큼 크랭크를 돌리고,
// 모드 전환 때 한 쌍씩 벌렸다 모은다. 차체가 어디 있는지는 유닛마다의 Rig가 정한다. 좌표는 모델 단위이고 앞이 -Z다.
public sealed class JansenLegs
{
    // 모델과 함께 바꿔야 하는 값(jansen_walker.py의 S, 발바닥 두께, 다리와 크랭크의 자리).
    private const float LinkScale = .0145f, Sole = .12f, CrankSide = .86f, CrankSpan = .95f, InnerLane = .25f, OuterLane = .65f;
    private static readonly string[] Parts =
        { "UpperPlate", "LowerPlate", "RodJ", "RodK", "RodC", "RodF", "Pad", "CrankFront", "CrankRear" };
    private static readonly float WalkSplay = Mathf.DegToRad(17), SiteSplay = Mathf.DegToRad(46);
    // 걸을 때와 주저앉았을 때 크랭크 축의 높이. 세운 크랭크에서는 발이 90눈금, 걸을 때는 가장 낮을 때 92눈금 아래에 있다.
    public static readonly float WalkHeight = 92 * LinkScale * Mathf.Cos(WalkSplay) + Sole;
    public static readonly float SiteHeight = 90 * LinkScale * Mathf.Cos(SiteSplay) + Sole;
    // 세워 둘 때 크랭크 핀은 곧장 아래를 본다. 그러면 앞뒤 다리가 거울처럼 벌어진다.
    private const float ParkedCrank = 1.5f * Mathf.Pi;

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

    private readonly Leg[] _legs = new Leg[8];
    private readonly Crank[] _cranks = new Crank[4];
    private readonly Vector2[] _pins = new Vector2[JansenLinkage.PinCount];
    private readonly float _stancePerRadian;
    private float _beat, _height;

    // 걷는 정도(0..1)와 크랭크 각.
    public float Walking { get; private set; }
    public float Gait { get; private set; }
    // 걷다가 발이 땅을 디딘 자리(모델 좌표).
    public event Action<Vector3> Stepped;
    // 접을 때 모은 다리 한 쌍이 땅에 닿았다.
    public event Action Planted;

    public JansenLegs(Node3D root)
    {
        for (int i = 0; i < _cranks.Length; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            bool front = i < 2;
            _cranks[i] = new Crank
            {
                Side = side, Z = front ? -CrankSpan : CrankSpan, Wheel = Copy(root, front ? "CrankFront" : "CrankRear", root, "Crank" + i),
                Start = (front ? 0 : Mathf.Pi) + (side < 0 ? 0 : Mathf.Pi / 2),
                DeployStart = .66f + .13f * (front ? i : 5 - i), PackStart = 1.4f + .12f * (front ? 3 - i : i - 2)
            };
            for (int k = 0; k < 2; k++)
            {
                var leg = new Node3D { Name = "Leg" + (i * 2 + k) };
                root.AddChild(leg);
                Node3D Bone(string part) => Copy(root, part, leg);
                _legs[i * 2 + k] = new Leg
                {
                    Root = leg, Side = side, Pair = i, Mirrored = k == 1, Lane = k == 1 ? OuterLane : InnerLane,
                    Upper = Bone("UpperPlate"), Lower = Bone("LowerPlate"), RodJ = Bone("RodJ"), RodK = Bone("RodK"),
                    RodC = Bone("RodC"), RodF = Bone("RodF"), Pad = Bone("Pad")
                };
            }
        }
        Discard(root, Parts);
        _stancePerRadian = MeasureStance();
    }

    // 모델에 하나만 들어 있는 부품을 메시를 나눠 쓰며 늘린다. 다 늘린 원본은 Discard로 지운다.
    public static Node3D Copy(Node3D root, string part, Node3D parent, string name = null)
    {
        var copy = (Node3D)root.GetNode<Node3D>(part).Duplicate();
        parent.AddChild(copy);
        copy.Name = name ?? part;
        return copy;
    }

    public static void Discard(Node3D root, params string[] parts)
    {
        foreach (string part in parts)
        {
            Node3D template = root.GetNode<Node3D>(part);
            root.RemoveChild(template);
            template.QueueFree();
        }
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

    // 걸은 거리(모델 단위)만큼 크랭크를 돌린다.
    public void Walk(float distance, float dt)
    {
        bool moving = distance > .0001f;
        Walking = Mathf.MoveToward(Walking, moving ? 1 : 0, dt * (moving ? 5 : 3.2f));
        Gait = Mathf.PosMod(Gait + distance / _stancePerRadian, Mathf.Tau);
    }

    // hull은 하체의 자리(원점이 크랭크 축 높이). 벌린 다리는 drop초쯤 몸이 떨어지며 자리를 잡는다.
    public void Pose(Transform3D hull, float clock, bool packing, float dt, float drop = 1.36f)
    {
        _beat -= dt;
        _height = hull.Origin.Y;
        foreach (Crank crank in _cranks)
        {
            float outward = clock < 0 ? 0 : packing ? 1 - Smooth(crank.PackStart, crank.PackStart + .3f, clock) : Smooth(crank.DeployStart, crank.DeployStart + .32f, clock);
            // 몸을 받침에 맡긴 다리는 목표보다 조금 더 벌렸다가 떨어지며 자리를 잡는다.
            float over = packing || clock < 0 ? 0 : outward * (1 - Smooth(drop, drop + .14f, clock)) * .1f;
            crank.Splay = Mathf.Lerp(WalkSplay, SiteSplay, outward) + over;
            crank.Angle = Mathf.LerpAngle(Gait + crank.Start, ParkedCrank, Smooth(0, .7f, outward));
            // 크랭크 축은 늘 수평이고, 다리는 저마다 축에 걸린 자리에서 벌어진다. 함께 기울이면 바깥 다리가 땅에서 뜬다.
            crank.Frame = hull * new Transform3D(Basis.Identity, new Vector3(crank.Side * CrankSide, 0, crank.Z));
            Basis outside = crank.Side > 0 ? Basis.Identity : new Basis(Vector3.Up, Mathf.Pi);
            float turn = Mathf.Atan2(Mathf.Sin(crank.Angle), -crank.Side * Mathf.Cos(crank.Angle));
            crank.Wheel.Transform = crank.Frame * new Transform3D(outside * new Basis(Vector3.Right, turn), Vector3.Zero);
            bool planted = !packing || outward < .02f;
            if (planted && !crank.Planted && dt > 0) Planted?.Invoke();
            crank.Planted = planted;
        }
        foreach (Leg leg in _legs) Solve(leg);
    }

    private void Solve(Leg leg)
    {
        Crank crank = _cranks[leg.Pair];
        JansenLinkage.Solve(leg.Mirrored ? Mathf.Pi - crank.Angle : crank.Angle, _pins);
        // 몸이 낮아 발이 땅을 뚫을 만하면 그만큼 다리를 더 벌린다. 링크는 굽혀지지 않는 쇠막대다.
        float foot = -_pins[JansenLinkage.Foot].Y * LinkScale;
        float least = Mathf.Acos(Mathf.Clamp((_height - Sole) / foot, 0, 1));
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
        if (!landed || Walking < .4f || _beat > 0) return;
        // 여덟 발을 모두 울리면 잘게 떨기만 하니 무거운 박자로 솎는다.
        _beat = .2f;
        Stepped?.Invoke(toe);
    }

    // 여덟 발판이 지금 있는 자리(모델 좌표).
    public System.Collections.Generic.IEnumerable<Vector3> Pads()
    {
        foreach (Leg leg in _legs) yield return leg.Root.Transform * leg.Pad.Position;
    }

    private Vector3 Pin(int pin) => new(0, _pins[pin].Y * LinkScale, _pins[pin].X * LinkScale);

    private void Lay(Node3D part, int from, int to)
    {
        Vector3 start = Pin(from), along = Pin(to) - start;
        part.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Atan2(along.Y, -along.Z)), start);
    }
}
