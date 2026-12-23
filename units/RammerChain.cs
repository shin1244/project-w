using Godot;
using System;
using System.Collections.Generic;

// 램머의 쇠사슬 한 줄: 보일러를 두 바퀴 감고 윈치를 넘어 붐을 따라 쇠공까지 이어진다. 고리를 쇠공 쪽부터 세기 때문에
// 붐이 늘어나거나 쇠공이 떨어진 만큼 보일러에 감긴 사슬이 실제로 풀려 나간다. 좌표는 모두 몸통(Body) 기준이다.
public sealed class RammerChain
{
    private const int LinkCount = 170, FloatsPerLink = 12;
    private const float Pitch = .196f, BoilerAxis = 1.23f, BoilerRadius = 1, WinchRadius = .64f;

    // 이번 자세에서 사슬이 지나가는 붐의 자리. Across는 붐의 오른쪽, Slack은 바닥에 놓인 쇠공 위로 늘어진 정도(0..1).
    public readonly record struct Route(Vector3 Shoulder, Vector3 Elbow, Vector3 Hand, Vector3 UpperDirection, Vector3 ForeDirection,
        Vector3 Across, Vector3 Tip, Vector3 BallTop, float Slack);

    private static TorusMesh _link;

    private readonly MultiMesh _links;
    private readonly float[] _buffer = new float[LinkCount * FloatsPerLink];
    private readonly List<Vector3> _path = new(), _normals = new();
    private readonly List<float> _lengths = new();
    private float _lastLength = -1, _speed, _rattle, _wound;
    private int _shown;
    private Route _route;

    // 지금까지 풀려 나간 길이. 윈치와 톱니가 이만큼 돈다.
    public float Travel { get; private set; }

    public RammerChain(Node3D body)
    {
        _link ??= new TorusMesh
        {
            InnerRadius = .06f, OuterRadius = .138f, Rings = 8, RingSegments = 6,
            Material = new StandardMaterial3D { AlbedoColor = new Color("8d9090"), Metallic = .7f, Roughness = .5f }
        };
        _links = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = _link, InstanceCount = LinkCount,
            // 고리를 매 프레임 옮기므로 경계 상자를 다시 재지 않게 넉넉히 정해 둔다.
            CustomAabb = new Aabb(new Vector3(-5, -3, -7), new Vector3(10, 9, 10))
        };
        body.AddChild(new MultiMeshInstance3D { Name = "Chain", Multimesh = _links, Layers = 1 | Unit.RimLightLayer });
    }

    public void Rattle(float amount) => _rattle = Mathf.Max(_rattle, amount);

    // 가려졌다 다시 보일 때 그사이 달라진 길이를 움직임으로 치지 않는다.
    public void Reset() => _lastLength = -1;

    public void Lay(in Route route, float time, float shiver, float dt)
    {
        // 가만히 서 있으면 고리도 그대로다.
        if (_lastLength >= 0 && shiver + _rattle < .002f && route == _route) return;
        _route = route;
        Trace(route, time);
        float total = _lengths[^1];
        if (_lastLength < 0) _lastLength = total;
        float paidOut = total - _lastLength;
        _lastLength = total;
        Travel += paidOut;
        _speed = Mathf.Lerp(_speed, dt > 0 ? paidOut / dt : 0, 1 - Mathf.Exp(-dt * 22));
        _rattle = Mathf.Max(Mathf.Clamp(Mathf.Abs(_speed) / 3.5f, 0, 1), _rattle * Mathf.Exp(-dt * 7));
        shiver += _rattle * .075f;

        _shown = Math.Min(LinkCount, (int)(total / Pitch) + 1);
        int segment = _path.Count - 2;
        for (int i = 0; i < _shown; i++)
        {
            float s = total - i * Pitch;
            while (segment > 0 && _lengths[segment] > s) segment--;
            float span = Mathf.Max(.0001f, _lengths[segment + 1] - _lengths[segment]);
            float f = Mathf.Clamp((s - _lengths[segment]) / span, 0, 1);
            Vector3 along = (_path[segment + 1] - _path[segment]).Normalized();
            Vector3 normal = _normals[segment].Lerp(_normals[segment + 1], f).Normalized();
            // 물결이 사슬을 타고 내려가며 보일러를 친다.
            float wave = Mathf.Sin(s * 5.1f - time * 46) + .6f * Mathf.Sin(s * 11.3f + time * 71);
            float sideways = Mathf.Sin(s * 7.7f + time * 58);
            Vector3 at = _path[segment].Lerp(_path[segment + 1], f) + normal * (Mathf.Max(-.25f, wave) * shiver)
                + along.Cross(normal).Normalized() * (sideways * shiver * .55f);
            // 고리는 하나 걸러 하나씩 눕는다.
            Vector3 face = normal.Rotated(along, (i % 2 == 0 ? .35f : -1.2f) + sideways * _rattle * .5f);
            Write(i, along * 1.18f, face, along.Cross(face) * .9f, at);
        }
        _links.VisibleInstanceCount = _shown;
        _links.Buffer = _buffer;
    }

    // 부서질 때: 보일러와 윈치에 감긴 고리만 몸통에 남긴다.
    public void Snap()
    {
        if (_lengths.Count == 0) return;
        int gone = Mathf.Clamp(Mathf.CeilToInt((_lengths[^1] - _wound) / Pitch), 0, _shown);
        _shown -= gone;
        Array.Copy(_buffer, gone * FloatsPerLink, _buffer, 0, _shown * FloatsPerLink);
        _links.VisibleInstanceCount = _shown;
        _links.Buffer = _buffer;
    }

    private void Trace(in Route route, float time)
    {
        _path.Clear();
        _normals.Clear();
        _lengths.Clear();
        for (int degrees = -150; degrees <= 422; degrees += 10)
        {
            float a = Mathf.DegToRad(degrees);
            var outward = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0);
            Add(new Vector3(0, BoilerAxis, Mathf.Lerp(.74f, .34f, (degrees + 150) / 572f)) + outward * BoilerRadius, outward);
        }
        for (int degrees = -70; degrees <= 380; degrees += 15)
        {
            float a = Mathf.DegToRad(degrees);
            var outward = new Vector3(0, Mathf.Cos(a), -Mathf.Sin(a));
            Add(route.Shoulder + new Vector3(Mathf.Lerp(-.17f, .12f, (degrees + 70) / 450f), 0, 0) + outward * WinchRadius, outward);
        }
        _wound = _lengths[^1];
        Vector3 fore = route.ForeDirection;
        Vector3 upperTop = route.Across.Cross(route.UpperDirection).Normalized(), foreTop = route.Across.Cross(fore).Normalized();
        Vector3 overPulley = (foreTop + fore).Normalized();
        Add(route.Elbow + upperTop * .42f, upperTop);
        Add(route.Elbow + fore * .2f + foreTop * .4f, foreTop);
        Add(route.Hand + foreTop * .4f, foreTop);
        Add(route.Hand + overPulley * .4f, overPulley);
        Add(route.Tip, fore);
        for (int i = 1; i < 6 && route.Slack > .01f; i++)
        {
            float f = i / 6f, loose = route.Slack * .26f * Mathf.Sin(f * Mathf.Pi);
            Add(route.Tip.Lerp(route.BallTop, f)
                + (route.Across * Mathf.Sin(f * 9.4f + time * 9) + fore * Mathf.Cos(f * 7)) * loose, fore);
        }
        Add(route.BallTop, fore);
    }

    private void Add(Vector3 point, Vector3 normal)
    {
        _lengths.Add(_path.Count == 0 ? 0 : _lengths[^1] + point.DistanceTo(_path[^1]));
        _path.Add(point);
        _normals.Add(normal);
    }

    // MultiMesh.Buffer는 고리마다 3×4 행렬을 행 순서로 받는다.
    private void Write(int link, Vector3 x, Vector3 y, Vector3 z, Vector3 origin)
    {
        int at = link * FloatsPerLink;
        for (int row = 0; row < 3; row++)
        {
            _buffer[at++] = x[row];
            _buffer[at++] = y[row];
            _buffer[at++] = z[row];
            _buffer[at++] = origin[row];
        }
    }
}
