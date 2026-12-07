using Godot;
using System.Collections.Generic;

// Presentation only: when a model's health drops it flashes its outline hot white, gives a quick squash,
// and throws a small puff at the body (ash for people and beasts, sparks for machines and buildings).
// Nothing here reads or changes game state; the server's HP message is only the trigger (docs/combat-feedback.md).
public sealed class HitReaction
{
    // A model hit by many attackers at once reacts at most this often, so a melee knot does not strobe.
    private const ulong MinimumIntervalMs = 140;
    private const float FlashSeconds = .2f, SquashIn = .045f, SquashOut = .13f;

    private static readonly StringName FlashParameter = "hit_flash";
    private static StandardMaterial3D _ash, _spark;

    private readonly Node3D _visual;
    private readonly IReadOnlyList<MeshInstance3D> _meshes;
    private readonly Vector3 _restScale;
    private readonly bool _metal;
    private readonly float _squash, _puffHeight;
    private Tween _tween;
    private float _lastHealth = float.NaN;
    private ulong _lastHitMs;

    public HitReaction(Node3D visual, IReadOnlyList<MeshInstance3D> meshes, bool metal, float squash, float puffHeight)
    {
        _visual = visual;
        _meshes = meshes;
        _restScale = visual.Scale;
        _metal = metal;
        _squash = squash;
        _puffHeight = puffHeight;
    }

    // Returns true when this health is lower than the last one seen, i.e. a hit (not a heal or the first value).
    public bool Observe(float current)
    {
        bool hit = !float.IsNaN(_lastHealth) && current < _lastHealth - .01f;
        _lastHealth = current;
        if (!hit || !_visual.IsVisibleInTree()) return false;
        ulong now = Time.GetTicksMsec();
        if (now - _lastHitMs < MinimumIntervalMs) return false;
        _lastHitMs = now;
        Play();
        return true;
    }

    // Death, reset or reconnect: stop mid-reaction and put the model back.
    public void Stop()
    {
        if (GodotObject.IsInstanceValid(_tween)) _tween.Kill();
        _tween = null;
        if (GodotObject.IsInstanceValid(_visual)) _visual.Scale = _restScale;
        SetFlash(0);
        _lastHealth = float.NaN;
    }

    private void Play()
    {
        if (GodotObject.IsInstanceValid(_tween)) _tween.Kill();
        _visual.Scale = _restScale;
        _tween = _visual.CreateTween();
        _tween.SetParallel();
        _tween.TweenMethod(Callable.From<float>(SetFlash), 1f, 0f, FlashSeconds);
        if (_squash > 0)
        {
            Vector3 squashed = _restScale * new Vector3(1 + _squash, 1 - _squash * 1.4f, 1 + _squash);
            _tween.TweenProperty(_visual, "scale", squashed, SquashIn).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            _tween.Chain().TweenProperty(_visual, "scale", _restScale, SquashOut).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        Puff();
    }

    private void SetFlash(float value)
    {
        foreach (MeshInstance3D mesh in _meshes)
            if (GodotObject.IsInstanceValid(mesh)) mesh.SetInstanceShaderParameter(FlashParameter, value);
    }

    private void Puff()
    {
        var parent = _visual.GetParent<Node3D>();
        if (parent == null) return;
        var puff = new CpuParticles3D
        {
            OneShot = true,
            Emitting = false,
            Amount = _metal ? 7 : 5,
            Lifetime = _metal ? .32f : .45f,
            Explosiveness = 1,
            Direction = Vector3.Up,
            Spread = _metal ? 70 : 55,
            InitialVelocityMin = _metal ? 2.6f : .9f,
            InitialVelocityMax = _metal ? 4.4f : 1.6f,
            Gravity = _metal ? new Vector3(0, -9, 0) : new Vector3(0, .6f, 0),
            ScaleAmountMin = _metal ? .6f : .8f,
            ScaleAmountMax = _metal ? 1f : 1.4f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = .25f,
            Mesh = _metal ? new BoxMesh { Size = new Vector3(.08f, .08f, .2f), Material = Spark } :
                new SphereMesh { Radius = .18f, Height = .36f, RadialSegments = 6, Rings = 3, Material = Ash },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0, _puffHeight, 0),
        };
        if (!_metal) puff.ScaleAmountCurve = FadeCurve;
        parent.AddChild(puff);
        puff.Emitting = true;
        puff.Finished += puff.QueueFree;
    }

    private static Curve _fade;
    private static Curve FadeCurve
    {
        get
        {
            if (_fade != null) return _fade;
            _fade = new Curve();
            _fade.AddPoint(new Vector2(0, .6f));
            _fade.AddPoint(new Vector2(.3f, 1));
            _fade.AddPoint(new Vector2(1, 0));
            return _fade;
        }
    }

    private static StandardMaterial3D Ash => _ash ??= new StandardMaterial3D
    {
        AlbedoColor = new Color(.56f, .54f, .5f, .7f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
    };

    private static StandardMaterial3D Spark => _spark ??= new StandardMaterial3D
    {
        AlbedoColor = new Color("ffb45e"),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
    };
}
