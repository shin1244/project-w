using Godot;
using System.Collections.Generic;

// 램머(윈치 레킹볼, units/models/WinchRammer.glb)의 경기 연출. 서버 상태만 따라가며 규칙은 바꾸지 않는다.
//  - 걷기: 위치 변화. 대각선 두 쌍이 번갈아 디디고, 디딜 때 몸이 꺼지며 발밑에 먼지(MachineWeight).
//  - 이동 모드 공격: STATE 공격 번호가 바뀔 때 쇠공을 쥔 윈치 팔을 크게 휘두른다(준비 → 타격 → 히트스톱 → 반동).
//  - 현장 모드: SIEGE_STATE 진행률대로 다리를 벌리고 몸을 낮추며 붐을 뽑아 올린다. 전개된 동안의 공격은
//    쇠사슬을 풀어 쇠공을 표적 쪽에 떨어뜨렸다가 감아올린다.
// 모양과 동작은 시안 미리보기 previews/FoundryRammer/FoundryRammer.gd에서 옮겼다(docs/art-direction.md).
// 뼈 노드는 -Z로 뻗고, 다리·팔은 두 관절 IK(LookAt)로 맞춘다. 길이는 모델 단위라 세계 배율(k)을 곱한다.
public partial class RammerAnimation : Node
{
    private const float ThighLength = .75f, ShinLength = .9f, UpperArmLength = .8f, ForearmRight = 1.5f, ForearmLeft = .8f;
    private const float StageTravel = 1.06f, Pulley = .4f, BodyMove = 1.05f, BodySite = .62f;
    // 주기 중 발을 드는 비율과 발이 앞뒤로 움직이는 반폭(모델 단위). 한 주기에 두 걸음이라
    // 헤비 이동 속도에서 초당 약 3.7걸음(docs/art-direction.md 걸음과 무게).
    private const float SwingPart = .35f;
    internal const float StrideHalf = .82f;
    internal static float CycleLength => 2 * StrideHalf / (1 - SwingPart);
    private static readonly Vector3 SiteAnchor = new(1.22f, 4.72f, -3.88f);
    private static readonly string[] LegNames = { "LegFL", "LegFR", "LegRL", "LegRR" };

    private sealed class Leg
    {
        public Node3D Thigh, Knee, Foot;
        public Vector3 Hip;
        public bool Front, Right, Landed = true;
    }

    private sealed class Arm
    {
        public Node3D Upper, Fore, Hand;
    }

    private Unit _unit;
    private Node3D _rig, _body, _torso, _driver, _drum, _outer, _inner, _ball, _effects;
    private Node3D _flywheelL, _flywheelR, _governor;
    private StandardMaterial3D _fireboxMat;
    private readonly List<Node3D> _links = new();
    private readonly List<Leg> _legs = new();
    private readonly Arm _armRight = new(), _armLeft = new();
    private readonly List<MeshInstance3D> _rings = new();
    private readonly Vector3[] _targets = new Vector3[4];
    private CpuParticles3D _smoke, _steam, _valveSteam, _debris, _sparks;
    private MeshInstance3D _impactFlash;
    private StandardMaterial3D _impactFlashMat;
    private ProjectileTrail _ballTrail;
    private MachineWeight _weight;
    private Vector3 _bodyRest, _torsoRest, _lastPosition, _lastAnchor, _siteAnchor = SiteAnchor;
    private float _time, _gait, _walk, _dip, _rollLag, _ringAge = 10, _ringStrength = 1, _impactSteam, _flywheelSpin, _governorSpin;
    private float _swingAge = 10, _dropAge = 10, _swingSeconds = 1.15f, _dropSeconds = 1.2f;
    private bool _impactSeen = true, _ready;

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<Node3D>("Visual/Rig");
        MergeParts(_rig);
        Node3D root = _rig.GetNode<Node3D>("RammerRig");
        _body = root.GetNode<Node3D>("Body");
        _bodyRest = _body.Position;
        _torso = _body.GetNode<Node3D>("Torso");
        _torsoRest = _torso.Position;
        _ball = root.GetNode<Node3D>("Ball");
        foreach (Node link in root.GetNode("Chain").GetChildren()) _links.Add((Node3D)link);
        foreach (string name in LegNames)
        {
            var leg = _body.GetNode<Node3D>(name);
            _legs.Add(new Leg
            {
                Thigh = leg.GetNode<Node3D>(name + "Thigh"),
                Knee = leg.GetNode<Node3D>($"{name}Thigh/{name}Knee"),
                Foot = leg.GetNode<Node3D>($"{name}Thigh/{name}Knee/{name}Foot"),
                Hip = _body.Position + leg.Position, Front = leg.Position.Z < 0, Right = leg.Position.X > 0
            });
        }
        Node3D chest = _torso.GetNode<Node3D>("Chest");
        _driver = chest.GetNode<Node3D>("Head");
        _drum = chest.GetNode<Node3D>("ArmR/LiftDrum");
        foreach ((string side, Arm arm) in new[] { ("ArmR", _armRight), ("ArmL", _armLeft) })
        {
            arm.Upper = chest.GetNode<Node3D>($"{side}/{side}Upper");
            arm.Fore = arm.Upper.GetNode<Node3D>($"{side}Elbow/{side}Fore");
            arm.Hand = arm.Fore.GetNode<Node3D>($"{side}Hand");
        }
        // Two sliding sections live inside the winch forearm; the wrist carries the pulley.
        _outer = Sleeve(_armRight.Fore, .424f, new Color("494c50"));
        _inner = Sleeve(_armRight.Fore, .317f, new Color("85847b"));
        Node3D boiler = _body.GetNode<Node3D>("Boiler");
        BuildSteampunkHardware(boiler, chest);
        BuildEffects(boiler);
        _lastPosition = _unit.GlobalPosition;
        _unit.StateChanged += OnStateChanged;
        ProcessPriority = 10;
        _ready = true;
        Pose(0);
    }

    // The model splits every part into one mesh per material (141 meshes). Each part's meshes are merged
    // into one multi-surface mesh, cached per part, so a rammer draws about 50 instances and the outline's
    // per-instance hit flash fits many rammers. The baked plating carries its weathering in vertex colours;
    // the materials are shared per source so TeamMaterials still finds "team_enamel" by name.
    private static readonly Dictionary<string, ArrayMesh> MergedParts = new();

    private static void MergeParts(Node3D rig)
    {
        foreach (Node node in rig.FindChildren("*", "Node3D", true, false))
        {
            if (node is MeshInstance3D || node is not Node3D part) continue;
            var meshes = new List<MeshInstance3D>();
            foreach (Node child in part.GetChildren())
                if (child is MeshInstance3D mesh && mesh.Mesh != null) meshes.Add(mesh);
            if (meshes.Count == 0) continue;
            string key = rig.GetPathTo(part).ToString();
            if (!MergedParts.TryGetValue(key, out ArrayMesh merged))
                MergedParts[key] = merged = Merge(meshes, key);
            foreach (MeshInstance3D mesh in meshes) { part.RemoveChild(mesh); mesh.QueueFree(); }
            part.AddChild(new MeshInstance3D { Name = part.Name + "Mesh", Mesh = merged });
        }
    }

    private static ArrayMesh Merge(List<MeshInstance3D> meshes, string path)
    {
        // Give each silhouette one bright center, even where adjacent legs and boilers overlap.
        bool upper = path.EndsWith("/Chest") || path.Contains("/Chest/") &&
            !path.Contains("Elbow") && !path.Contains("Fore") && !path.Contains("Hand");
        float light = upper ? .82f : .55f;
        var merged = new ArrayMesh();
        foreach (MeshInstance3D mesh in meshes)
        {
            Transform3D transform = mesh.Transform;
            Basis normals = transform.Basis.Inverse().Transposed();
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                var arrays = mesh.Mesh.SurfaceGetArrays(surface);
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                for (int i = 0; i < vertices.Length; i++) vertices[i] = transform * vertices[i];
                arrays[(int)Mesh.ArrayType.Vertex] = vertices;
                if (arrays[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array)
                {
                    var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                    for (int i = 0; i < normal.Length; i++) normal[i] = (normals * normal[i]).Normalized();
                    arrays[(int)Mesh.ArrayType.Normal] = normal;
                }
                if (arrays[(int)Mesh.ArrayType.Tangent].VariantType == Variant.Type.PackedFloat32Array)
                {
                    var tangent = arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array();
                    for (int i = 0; i + 3 < tangent.Length; i += 4)
                    {
                        Vector3 t = (transform.Basis * new Vector3(tangent[i], tangent[i + 1], tangent[i + 2])).Normalized();
                        tangent[i] = t.X; tangent[i + 1] = t.Y; tangent[i + 2] = t.Z;
                    }
                    arrays[(int)Mesh.ArrayType.Tangent] = tangent;
                }
                merged.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                Material source = mesh.GetSurfaceOverrideMaterial(surface) ?? mesh.Mesh.SurfaceGetMaterial(surface);
                if (source is BaseMaterial3D standard)
                {
                    var copy = (BaseMaterial3D)standard.Duplicate();
                    copy.VertexColorUseAsAlbedo = true;
                    copy.ResourceName = standard.ResourceName;
                    copy.AlbedoColor *= new Color(light, light, light);
                    copy.Roughness = Mathf.Max(.59f, copy.Roughness);
                    // One continuous crown per rammer. Keep the brass straps and end caps separate.
                    if (mesh.Name == "RearTank" || (mesh.Name == "ArmLPlating" && standard.ResourceName == "Rust_aged"))
                    {
                        copy.ResourceName = "team_enamel";
                        copy.AlbedoColor = TeamMaterials.FriendlyColor;
                    }
                    if (upper && copy.ResourceName == "team_enamel")
                        TeamMaterials.FinishUpperEnamel(copy);
                    source = copy;
                }
                merged.SurfaceSetMaterial(merged.GetSurfaceCount() - 1, source);
            }
        }
        return merged;
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;
        float dt = Mathf.Max(0, (float)delta);
        Vector3 position = _unit.GlobalPosition;
        float distance = position.DistanceTo(_lastPosition);
        _lastPosition = position;
        if (_unit.IsDying)
        {
            _smoke.Emitting = false; _steam.Emitting = false;
            if (_valveSteam != null) _valveSteam.Emitting = false;
            foreach (MeshInstance3D ring in _rings) ring.Visible = false;
            SetProcess(false);
            return;
        }
        if (!_unit.IsVisibleInTree()) return;
        bool moving = dt > 0 && distance > .00001f && distance < 1;
        _walk = Mathf.MoveToward(_walk, moving ? 1 : 0, dt * (moving ? 6 : 3));
        if (moving) _gait = Mathf.PosMod(_gait + distance / (CycleLength * Scale), 1);
        _time += dt;
        _swingAge += dt;
        _dropAge += dt;
        Pose(dt);
    }

    private float Scale => _rig.GlobalBasis.X.Length();

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (!_ready || _unit.IsDying || !swung || state.Activity != UnitActivity.Attack) return;
        float interval = _unit.Stats is { Interval: > 0 } stats ? stats.Interval : 1.35f;
        SiegeSnapshot? siege = _unit.Siege;
        // The server never attacks while folding or unfolding; a late message must not swing either.
        if (siege?.Transitioning == true) return;
        _impactSeen = false;
        if (siege?.Mode == SiegeMode.Deployed)
        {
            _dropSeconds = Mathf.Clamp(interval * .9f, 1f, 2.2f);
            _dropAge = 0;
        }
        else
        {
            _swingSeconds = Mathf.Clamp(interval * .85f, .8f, 1.25f);
            _swingAge = 0;
        }
    }

    private void Pose(float dt)
    {
        float k = Scale;
        SiegeSnapshot? siege = _unit.Siege;
        float deploy = siege?.DeploymentAt(_unit.RenderTick) ?? 0;
        SiegeMode mode = siege?.Mode ?? SiegeMode.Mobile;
        // Unfolding sinks a little past the stance and springs back; folding eases out.
        float site = mode == SiegeMode.Deploying ? Settle(deploy) : Mathf.SmoothStep(0, 1, deploy);
        float transition = mode == SiegeMode.Deploying ? deploy : mode == SiegeMode.Packing ? 1 - deploy : -1;
        bool deployed = mode == SiegeMode.Deployed;
        _impactSteam = Mathf.Max(0, _impactSteam - dt);
        _steam.Emitting = (transition >= 0 && transition < .8f) || _impactSteam > 0;
        float w = _walk, cycle = _gait * Mathf.Tau;

        // External-combustion boiler life: spinning brass flywheels, Watt governor, and breathing coal firebox.
        float strikeHeat = (_swingAge < _swingSeconds || _dropAge < _dropSeconds) ? 1f : 0f;
        float pressure = w * 2.4f + strikeHeat * 3.1f + (transition >= 0 ? 2.8f : 0f) + (deployed ? .6f : 0f);
        _flywheelSpin = Mathf.PosMod(_flywheelSpin + dt * (1.35f + pressure), Mathf.Tau);
        _governorSpin = Mathf.PosMod(_governorSpin + dt * (4.2f + pressure * 1.9f), Mathf.Tau);
        if (_flywheelL != null) _flywheelL.Rotation = new Vector3(_flywheelSpin, 0, 0);
        if (_flywheelR != null) _flywheelR.Rotation = new Vector3(_flywheelSpin, 0, 0);
        if (_governor != null) _governor.Rotation = new Vector3(0, _governorSpin, 0);
        if (_fireboxMat != null)
        {
            float pulse = .5f + .5f * Mathf.Sin(_time * 4.4f);
            _fireboxMat.EmissionEnergyMultiplier = 1.25f + .35f * pulse + .45f * strikeHeat + .25f * w;
        }
        if (_valveSteam != null)
            _valveSteam.SpeedScale = 1f + .35f * w + .55f * strikeHeat + (transition >= 0 ? .6f : 0f);

        // ── 다리 ──
        float roll = 0;
        for (int i = 0; i < _legs.Count; i++)
        {
            Leg leg = _legs[i];
            float sx = leg.Right ? 1 : -1, sz = leg.Front ? -1 : 1;
            var moveFoot = new Vector3(sx * 1.3f, .14f, leg.Hip.Z + sz * .1f);
            var siteFoot = new Vector3(sx * 1.85f, .14f, leg.Hip.Z + sz * .55f);
            Vector3 foot = moveFoot.Lerp(siteFoot, Mathf.Clamp(site, 0, 1));
            bool lifted = false;
            if (transition >= 0)
            {
                // 발을 하나씩 들어 옮긴다(앞왼 → 앞오 → 뒤왼 → 뒤오).
                float step = Mathf.Clamp((transition - i * .13f) / .35f, 0, 1);
                if (step > 0 && step < 1) { foot.Y += Mathf.Sin(step * Mathf.Pi) * .45f; lifted = true; }
            }
            if (w > .001f)
            {
                float pair = i is 0 or 3 ? 0 : .5f;
                float phase = Mathf.PosMod(_gait + pair, 1);
                Vector3 walking = foot;
                if (phase < SwingPart)
                {
                    float s = phase / SwingPart;
                    walking.Z += Mathf.Lerp(StrideHalf, -StrideHalf, Mathf.SmoothStep(0, 1, s));
                    // 천천히 들었다가 빠르게 내려 박는다.
                    walking.Y += (s < .8f ? Mathf.Sin(Mathf.Min(s * 1.25f, 1) * Mathf.Pi) : 0) * .38f;
                    lifted |= w > .5f;
                }
                else walking.Z += Mathf.Lerp(-StrideHalf, StrideHalf, (phase - SwingPart) / (1 - SwingPart));
                foot = foot.Lerp(walking, w);
                roll = Mathf.Sin(cycle - .32f) * .026f * w;
            }
            if (!lifted && !leg.Landed)
            {
                Stomp(_rig.ToGlobal(foot));
                _dip = Mathf.Max(_dip, w > .5f ? .1f : .14f);
            }
            leg.Landed = !lifted;
            _targets[i] = _rig.ToGlobal(foot);
        }

        // ── 상반신·팔·쇠공 ──
        float brace = Mathf.SmoothStep(0, .82f, site);
        float slide = Mathf.SmoothStep(.24f, 1, deploy);
        var handR = new Vector3(1.4f, 1.7f, -2.1f);
        var handL = new Vector3(-1.4f, 1.8f, -1.9f);
        float yaw = w * .112f * Mathf.Sin(cycle - .52f);
        float lean = w * (-.035f + .026f * Mathf.Cos(cycle * 2 - .8f));
        float lurch = 0;
        handR += w * new Vector3(.19f, -.05f + .11f * Mathf.Sin(cycle - .92f), Mathf.Sin(cycle) * .32f);
        handL += w * new Vector3(0, 0, -Mathf.Sin(cycle) * .2f);
        float dropY = -1;
        if (site <= .001f && _swingAge < _swingSeconds)
            Swing(_swingAge / _swingSeconds, ref handR, ref handL, ref yaw, ref lean, ref lurch);
        else if (site > .001f)
        {
            float s = Mathf.Clamp(site, 0, 1);
            handR = handR.Lerp(new Vector3(1.3f, 4.7f, -2.3f), s);
            handL = handL.Lerp(new Vector3(-2.3f, .2f, -2.3f), s);
            lean = Mathf.Lerp(lean, .1f, s) + .21f * brace;
            if (deployed) dropY = Drop();
        }
        AimSite(dt, deployed && _dropAge >= _dropSeconds);

        // ── 몸통: 높이·꺼짐·흔들림 ──
        _dip = Mathf.MoveToward(_dip, 0, dt * .45f);
        _rollLag = Mathf.Lerp(_rollLag, roll, Mathf.Min(1, dt * 4));
        float bob = -.03f * Mathf.Abs(Mathf.Sin(cycle)) * w;
        _body.Position = new Vector3(_bodyRest.X, Mathf.Lerp(BodyMove, BodySite, site) + bob - _dip, _bodyRest.Z - lurch * .4f);
        _body.Rotation = new Vector3(Mathf.Lerp(0, -.05f, Mathf.Clamp(site, 0, 1)) + _dip * .3f, 0, roll * 2.5f);
        // Solve after shifting the chassis, keeping planted feet in world space.
        for (int i = 0; i < _legs.Count; i++)
        {
            Leg leg = _legs[i];
            Ik(leg.Thigh, leg.Knee, ThighLength * k, ShinLength * k, _targets[i],
                _rig.GlobalBasis.Orthonormalized() * new Vector3(leg.Right ? 1 : -1, 1.1f, 0));
            leg.Foot.GlobalBasis = _rig.GlobalBasis;
        }
        // 상반신은 몸통보다 한 박자 늦게 따라온다.
        // Centre the winch over the axles, releasing the offset for impact and deployment.
        float balance = (1 - brace) * (1 - Mathf.SmoothStep(0, .3f, lurch));
        _torso.Position = _torsoRest + Vector3.Back * (.27f * balance);
        _torso.Rotation = new Vector3(lean + _dip * .4f, yaw, -_rollLag * 3);
        _driver.Rotation = new Vector3(-.46f * _dip - .028f * Mathf.Sin(_time * 3), -yaw * .09f, -roll * .58f);
        float reach = ForearmRight + StageTravel * 2 * slide;
        _outer.Position = new Vector3(0, 0, -ForearmRight - StageTravel * slide);
        _inner.Position = new Vector3(0, 0, -reach);
        _outer.Visible = _inner.Visible = slide > .001f;
        _armRight.Hand.Position = new Vector3(0, 0, -reach);
        // Aim at the pulley so chassis recoil does not drag the ball across the ground.
        reach += Pulley * slide;
        handR = handR.Lerp(_siteAnchor, slide);
        Basis facing = _rig.GlobalBasis.Orthonormalized();
        Ik(_armRight.Upper, _armRight.Fore, UpperArmLength * k, reach * k, _rig.ToGlobal(handR), facing * new Vector3(1, -.4f, .8f));
        Ik(_armLeft.Upper, _armLeft.Fore, UpperArmLength * k, ForearmLeft * k, _rig.ToGlobal(handL), facing * new Vector3(-1, -.4f, .8f));

        Node3D hand = _armRight.Hand;
        Vector3 anchor = hand.GlobalPosition - hand.GlobalBasis.Z.Normalized() * Pulley * k;
        _lastAnchor = anchor;
        Vector3 ballPosition;
        if (!deployed)
        {
            float release = transition >= 0 ? Mathf.SmoothStep(0, .48f, deploy) : 0;
            Vector3 line = (-hand.GlobalBasis.Z).Normalized().Slerp(Vector3.Down, release);
            ballPosition = anchor + line * Mathf.Lerp(.95f, 1.2f, release) * k;
        }
        else
        {
            float hang = anchor.Y - 1.2f * k;
            float y = dropY < 0 ? hang : Mathf.Min(hang, _rig.ToGlobal(new Vector3(0, dropY, 0)).Y);
            ballPosition = new Vector3(anchor.X, y, anchor.Z);
        }
        bool strikeTrail = site <= .001f && _swingAge < _swingSeconds && _swingAge / _swingSeconds is >= .28f and < .42f;
        bool dropTrail = deployed && _dropAge < .28f;
        if (_ballTrail != null) _ballTrail.Recording = strikeTrail || dropTrail;
        PlaceBall(anchor, ballPosition, k);
        UpdateRings(dt);
    }

    // 이동 모드 휘두르기(0..1): 긴 준비로 쇠공을 뒤로 끌어올리고 → 짧게 내려치고 → 히트스톱 → 반동.
    private void Swing(float s, ref Vector3 handR, ref Vector3 handL, ref float yaw, ref float lean, ref float lurch)
    {
        const float windEnd = .3f, strikeEnd = .4f, holdEnd = .48f;
        var up = new Vector3(2.36f, 3.73f, -.38f);
        var hit = new Vector3(-.3f, 1, -2.9f);
        Vector3 rest = handR;
        if (s < windEnd)
        {
            float k = Mathf.SmoothStep(0, 1, s / windEnd);
            handR = rest.Lerp(up, k);
            yaw = Mathf.Lerp(yaw, -.6f, k);
            lean = Mathf.Lerp(lean, .1f, k);
            lurch = Mathf.Lerp(0, -.15f, k);
        }
        else if (s < strikeEnd)
        {
            float k = Mathf.Ease((s - windEnd) / (strikeEnd - windEnd), 1.85f);
            handR = up.Lerp(hit, k) + new Vector3(.66f, .18f, -.72f) * Mathf.Sin(k * Mathf.Pi);
            float drive = Mathf.SmoothStep(0, .91f, (s - windEnd) / (strikeEnd - windEnd));
            yaw = Mathf.Lerp(-.6f, .5f, drive);
            lean = Mathf.Lerp(.1f, -.16f, drive);
            lurch = Mathf.Lerp(-.15f, .3f, drive);
        }
        else if (s < holdEnd)
        {
            // 히트스톱: 맞은 자세로 잠깐 멈춘다.
            handR = hit; yaw = .5f; lean = -.16f; lurch = .3f;
            if (!_impactSeen)
            {
                _impactSeen = true;
                _dip = .18f;
                Impact(_rig.ToGlobal(new Vector3(-.4f, .05f, -3.4f)), .85f, false);
            }
        }
        else
        {
            // 반동으로 살짝 밀렸다가 천천히 돌아온다.
            float k = Mathf.Ease((s - holdEnd) / (1 - holdEnd), .6f);
            float back = Mathf.Sin(Mathf.Min((s - holdEnd) / (1 - holdEnd) * 3, 1) * Mathf.Pi) * .12f;
            handR = hit.Lerp(rest, k);
            yaw = Mathf.Lerp(.5f, yaw, k);
            lean = Mathf.Lerp(-.16f, lean, k) + back * .3f;
            lurch = Mathf.Lerp(.3f, 0, k) - back;
        }
        handL += new Vector3(-.25f, -.3f, .35f);
    }

    // 현장 모드 쇠공 낙하: 서버 타격 직후 풀려 떨어지고, 바닥에서 잠깐 머문 뒤 감아올린다. 모델 높이를 돌려준다.
    private float Drop()
    {
        if (_dropAge >= _dropSeconds) return -1;
        const float fall = .28f, floor = .7f;
        float hang = _rig.ToLocal(_lastAnchor).Y - 1.2f;
        if (_dropAge < fall)
        {
            float k = _dropAge / fall;
            return Mathf.Lerp(hang, floor, k * k);
        }
        if (!_impactSeen)
        {
            _impactSeen = true;
            _dip = .22f;
            Impact(new Vector3(_lastAnchor.X, _unit.GlobalPosition.Y + .05f, _lastAnchor.Z), 1.15f, true);
        }
        float rest = _dropSeconds * .45f;
        if (_dropAge < rest) return floor;
        return Mathf.Lerp(floor, hang, Mathf.Ease((_dropAge - rest) / (_dropSeconds * .95f - rest), .6f));
    }

    // Between drops the boom swings over the target so the next ball lands on it.
    private void AimSite(float dt, bool free)
    {
        if (!free) return;
        Vector3 aim = SiteAnchor;
        if (_unit.ActionTarget is Node3D target && target.IsVisibleInTree())
        {
            Vector3 local = _rig.ToLocal(target.GlobalPosition);
            aim = new Vector3(Mathf.Clamp(local.X, .3f, 1.8f), SiteAnchor.Y, Mathf.Clamp(local.Z, -4.4f, -3.2f));
        }
        _siteAnchor = _siteAnchor.MoveToward(aim, dt * 1.5f);
    }

    // 내려앉을 때 목표보다 조금 더 내려갔다가 튕겨 올라온다.
    private static float Settle(float k)
    {
        if (k < .55f) return Mathf.SmoothStep(0, 1, k / .55f) * 1.18f;
        float r = (k - .55f) / .45f;
        return 1.18f - .18f * (1 - Mathf.Pow(1 - r, 3)) + Mathf.Sin(r * Mathf.Pi * 2) * .04f * (1 - r);
    }

    private void PlaceBall(Vector3 anchor, Vector3 ballPosition, float k)
    {
        _ball.GlobalPosition = ballPosition;
        Vector3 up = anchor - ballPosition;
        Vector3 dir = up.Length() > .01f ? up.Normalized() : Vector3.Up;
        Vector3 x = dir.Cross(Mathf.Abs(dir.Dot(Vector3.Forward)) < .9f ? Vector3.Forward : Vector3.Right).Normalized();
        _ball.GlobalBasis = new Basis(x, dir, x.Cross(dir)).Scaled(Vector3.One * k);
        // The lifting eye reaches the wrist in fist mode. Keep the chain inside the winch.
        Vector3 start = ballPosition + dir * 1.04f * k;
        float length = up.Length() - 1.04f * k;
        _drum.Rotation = new Vector3(-Mathf.Max(0, length / k) / .335f, 0, 0);
        int count = length > .03f * k ? Mathf.Clamp(Mathf.RoundToInt(length / (.245f * k)), 1, _links.Count) : 0;
        Vector3 side = dir.Cross(Vector3.Right);
        if (side.LengthSquared() < .01f) side = dir.Cross(Vector3.Forward);
        side = side.Normalized();
        var linkBasis = new Basis(dir.Cross(side), dir, side);
        for (int i = 0; i < _links.Count; i++)
        {
            Node3D link = _links[i];
            link.Visible = i < count;
            if (i >= count) continue;
            link.GlobalPosition = start.Lerp(anchor, (i + .5f) / count);
            Basis basis = i % 2 == 1 ? linkBasis.Rotated(dir, Mathf.Pi / 2) : linkBasis;
            link.GlobalBasis = basis.Scaled(Vector3.One * k);
        }
    }

    private static void Ik(Node3D upper, Node3D lower, float l1, float l2, Vector3 target, Vector3 pole)
    {
        Vector3 start = upper.GlobalPosition;
        Vector3 to = target - start;
        if (to.LengthSquared() < .0001f) return;
        float distance = Mathf.Clamp(to.Length(), Mathf.Abs(l1 - l2) + .01f, l1 + l2 - .01f);
        Vector3 dir = to.Normalized();
        float along = (l1 * l1 - l2 * l2 + distance * distance) / (2 * distance);
        float height = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - along * along));
        Vector3 bend = (pole - dir * pole.Dot(dir)).Normalized();
        Vector3 joint = start + dir * along + bend * height;
        upper.LookAt(joint, bend);
        lower.LookAt(start + dir * distance, bend);
    }

    private void Stomp(Vector3 point)
    {
        _weight ??= _unit.GetNodeOrNull<MachineWeight>("MachineWeight");
        if (_weight == null) return;
        _weight.FootfallDriven = true;
        _weight.Stomp(point);
    }

    private void Impact(Vector3 point, float strength, bool heavy)
    {
        if (!_unit.IsVisibleInTree()) return;
        Sfx.At(heavy ? "rammer-drop-hit" : "rammer-slam", point);
        _impactSteam = heavy ? .42f : .22f;
        for (int i = 0; i < 3; i++)
            Stomp(point + new Vector3((float)GD.RandRange(-.6, .6), 0, (float)GD.RandRange(-.6, .6)));
        _debris.GlobalPosition = point + Vector3.Up * .2f;
        _debris.Restart();
        _sparks.GlobalPosition = point + Vector3.Up * .4f;
        _sparks.Restart();
        _ringAge = 0;
        _ringStrength = strength;
        if (_impactFlash != null) _impactFlash.GlobalPosition = point + Vector3.Up * .25f;
        foreach (MeshInstance3D ring in _rings) ring.GlobalPosition = point + Vector3.Up * .03f;
    }

    private void UpdateRings(float dt)
    {
        _ringAge += dt;
        if (_impactFlash != null && _impactFlashMat != null)
        {
            const float flashLife = .18f;
            _impactFlash.Visible = _ringAge < flashLife;
            if (_impactFlash.Visible)
            {
                float ft = _ringAge / flashLife;
                float ease = 1 - (1 - ft) * (1 - ft);
                float s = Mathf.Lerp(.45f, 2.35f * _ringStrength, ease) * Scale;
                _impactFlash.Scale = new Vector3(s, s * .65f, s);
                _impactFlashMat.AlbedoColor = new Color(1f, Mathf.Lerp(.90f, .46f, ft), Mathf.Lerp(.56f, .16f, ft), Mathf.Pow(1 - ft, 1.4f) * .92f);
            }
        }
        for (int i = 0; i < _rings.Count; i++)
        {
            MeshInstance3D ring = _rings[i];
            float age = _ringAge - i * .08f;
            ring.Visible = age >= 0 && age < .6f;
            if (!ring.Visible) continue;
            float k = age / .6f;
            float r = Mathf.Lerp(.5f, 3.2f * _ringStrength, Mathf.Ease(k, .4f)) * Scale;
            ring.Scale = new Vector3(r, .025f, r);
            var material = (StandardMaterial3D)ring.MaterialOverride;
            material.AlbedoColor = material.AlbedoColor with { A = (1 - k) * .88f };
        }
    }

    private static Node3D Sleeve(Node3D parent, float width, Color paint)
    {
        var section = new Node3D { Name = "BoomStage", Visible = false };
        parent.AddChild(section);
        foreach (bool collar in new[] { false, true })
        {
            float span = width + (collar ? .065f : 0);
            var box = new BoxMesh
            {
                Size = new Vector3(span, span, collar ? .115f : 1.32f),
                Material = new StandardMaterial3D
                {
                    AlbedoColor = collar ? new Color("a27b48") : paint, Metallic = .74f, Roughness = .53f
                }
            };
            section.AddChild(new MeshInstance3D { Mesh = box, Position = new Vector3(0, 0, collar ? .08f : .66f) });
        }
        return section;
    }

    private void BuildSteampunkHardware(Node3D boiler, Node3D chest)
    {
        // Twin exposed spoked brass flywheels bolted to left/right end-caps of the horizontal boiler drum.
        _flywheelL = SteampunkHardware.CreateSpokedGear("BoilerFlywheelL", .48f, .13f, 12, 4, axisX: true);
        _flywheelL.Position = new Vector3(-.62f, 0, .02f);
        boiler.AddChild(_flywheelL);

        _flywheelR = SteampunkHardware.CreateSpokedGear("BoilerFlywheelR", .48f, .13f, 12, 4, axisX: true);
        _flywheelR.Position = new Vector3(.62f, 0, .02f);
        boiler.AddChild(_flywheelR);

        // Iconic James Watt centrifugal flyball steam governor spinning atop the boiler crown.
        _governor = SteampunkHardware.CreateSteamGovernor("BoilerGovernor", 1.08f);
        _governor.Position = new Vector3(-.18f, .57f, .02f);
        boiler.AddChild(_governor);

        // Steady white pressurized steam venting from the boiler relief dome alongside coal chimney smoke.
        _valveSteam = SteampunkHardware.CreateSteamPlume("BoilerValveSteam", new Vector3(-.18f, .76f, .02f), 10, .38f, .65f, 1.15f);
        boiler.AddChild(_valveSteam);

        // Recessed furnace-orange (#FF8A3D) coal firebox core right behind RammerMantle's 5 vertical steel bars.
        (MeshInstance3D ember, StandardMaterial3D mat) = SteampunkHardware.CreateFireboxCore("FireboxEmber", new Vector3(.94f, .60f, .04f));
        ember.Position = new Vector3(0, 1.04f, -1.265f);
        chest.AddChild(ember);
        _fireboxMat = mat;
    }

    private void BuildEffects(Node3D boiler)
    {
        var stack = new Vector3(.52f, 2.05f, 1.06f);
        _smoke = Particles(18, 2.2f, new Color(.16f, .15f, .14f, .7f), .45f, .8f, 1.4f);
        _smoke.Direction = new Vector3(.3f, 1, .4f);
        _smoke.Spread = 14;
        _smoke.Gravity = new Vector3(.25f, .25f, .1f);
        _smoke.OneShot = false;
        _smoke.Position = stack;
        boiler.AddChild(_smoke);
        _smoke.Emitting = true;
        _steam = Particles(30, 1.1f, new Color(.9f, .92f, .9f, .8f), .35f, 1.6f, 2.6f);
        _steam.Direction = new Vector3(.2f, 1, .3f);
        _steam.Spread = 22;
        _steam.OneShot = false;
        _steam.Position = stack;
        boiler.AddChild(_steam);
        // Kinetic swing/drop ribbon attached to the wrecking ball.
        _ballTrail = new ProjectileTrail
        {
            Name = "BallTrail",
            Life = .14f,
            Width = .34f,
            HeadColor = new Color(1f, .76f, .34f, .88f),
            Recording = false
        };
        _ball.AddChild(_ballTrail);
        // Impact pieces live outside the rig so hit reactions and turning do not drag them.
        _effects = new Node3D { Name = "RammerImpact", TopLevel = true };
        AddChild(_effects);
        _impactFlashMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, .86f, .52f, 0),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _impactFlash = new MeshInstance3D
        {
            Name = "ImpactFlash",
            Mesh = new SphereMesh { Radius = .45f, Height = .9f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = _impactFlashMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        _effects.AddChild(_impactFlash);
        _debris = Particles(22, 1.1f, new Color(.28f, .24f, .2f), .09f, 3, 5.5f, true);
        _debris.Direction = Vector3.Up;
        _debris.Spread = 55;
        _debris.Gravity = new Vector3(0, -14, 0);
        _effects.AddChild(_debris);
        _sparks = Particles(32, .45f, new Color(1, .64f, .22f), .05f, 3.8f, 7.6f);
        _sparks.Direction = new Vector3(0, .8f, 0);
        _sparks.Spread = 75;
        _sparks.Gravity = new Vector3(0, -12, 0);
        _effects.AddChild(_sparks);
        for (int i = 0; i < 3; i++)
        {
            var ring = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = .88f, OuterRadius = 1, Rings = 48, RingSegments = 4 },
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoColor = new Color(1f, .78f, .38f, 0)
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            _effects.AddChild(ring);
            _rings.Add(ring);
        }
    }

    private static CpuParticles3D Particles(int amount, float lifetime, Color color, float radius, float minSpeed, float maxSpeed, bool boxes = false)
    {
        var particles = new CpuParticles3D
        {
            OneShot = true, Emitting = false, Amount = amount, Lifetime = lifetime, Explosiveness = 1,
            LocalCoords = false, InitialVelocityMin = minSpeed, InitialVelocityMax = maxSpeed,
            DampingMin = 1.5f, DampingMax = 2.5f, ScaleAmountMin = .6f, ScaleAmountMax = 1.3f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        var ramp = new Gradient();
        ramp.SetColor(0, color);
        ramp.SetColor(1, color with { A = 0 });
        particles.ColorRamp = ramp;
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true
        };
        if (boxes)
        {
            particles.Mesh = new BoxMesh { Size = Vector3.One * radius * 2, Material = material };
            particles.DampingMin = 0;
            particles.DampingMax = .3f;
            return particles;
        }
        material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
        material.BillboardKeepScale = true;
        var falloff = new GradientTexture2D
        {
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1, .5f),
            Gradient = new Gradient { Colors = new[] { Colors.White, new Color(1, 1, 1, 0) } }
        };
        material.AlbedoTexture = falloff;
        particles.Mesh = new QuadMesh { Size = Vector2.One * radius * 3, Material = material };
        var curve = new Curve { MaxValue = 2 };
        curve.AddPoint(new Vector2(0, .5f));
        curve.AddPoint(new Vector2(1, 1.6f));
        particles.ScaleAmountCurve = curve;
        return particles;
    }

    public override void _ExitTree()
    {
        if (_unit != null) _unit.StateChanged -= OnStateChanged;
    }
}
