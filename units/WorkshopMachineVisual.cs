using Godot;
using System.Collections.Generic;

// Presentation only: all attack and siege timing comes from authoritative snapshots.
// The steam pourCannon's walk, aim, muzzle flash and shells. The flame automaton that shared it was removed (2026-12-21).
public partial class WorkshopMachineVisual : Node3D
{
    private Unit _unit;
    private Node3D _rig, _muzzle;
    private PourCannonPose _pourCannonPose;
    private PourCannonPressureSteam _pressureSteam;
    private Vector3 _previousPosition;
    private readonly List<MeshInstance3D> _fire = new();
    private Node3D _fireRoot, _shotTarget;
    private float _clock, _walk, _gait, _shotAge = 10;
    private bool _ready, _siegeShot;
    private static readonly SphereMesh PuffMesh = new() { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 4 };
    private static StandardMaterial3D FireMaterial(string color) => new()
    {
        AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = 1.3f
    };
    private static readonly StandardMaterial3D Orange = FireMaterial("f77b28");
    private static readonly StandardMaterial3D Yellow = FireMaterial("ffdf74");

    public override void _Ready()
    {
        _unit = GetParent<Unit>();
        _rig = _unit.GetNode<Node3D>("Visual/Rig");
        _pourCannonPose = new PourCannonPose(_rig);
        _pressureSteam = new PourCannonPressureSteam(this, _rig.GetNode<Node3D>("Hull/MainTurret/ChimneyVents"));
        _muzzle = _pourCannonPose.MobileMuzzle;
        ApplyPourCannonPose(0);
        _previousPosition = _unit.GlobalPosition;
        _fireRoot = new Node3D { Name = "MuzzleFire", Visible = false, TopLevel = true };
        AddChild(_fireRoot);
        for (int i = 0; i < 3; i++)
        {
            var flame = new MeshInstance3D { Mesh = PuffMesh, MaterialOverride = i % 2 == 0 ? Orange : Yellow,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _fireRoot.AddChild(flame); _fire.Add(flame);
        }
        _unit.StateChanged += OnStateChanged;
        _unit.SiegeChanged += OnSiegeChanged;
        ProcessPriority = 10;
        _ready = true;
    }

    public override void _Process(double delta)
    {
        if (_unit.IsDying) { ClearEffects(); SetProcess(false); return; }
        float dt = (float)delta;
        _clock += dt; _shotAge += dt;
        Vector3 position = _unit.GlobalPosition;
        float distance = position.DistanceTo(_previousPosition);
        _previousPosition = position;
        float move = distance < 1 && dt > 0 ? distance / dt : 0;
        _walk = Mathf.Lerp(_walk, Mathf.Clamp(move / 2f, 0, 1), Mathf.Min(1, dt * 10));
        if (distance < 1 && _unit.Siege?.Mode is null or SiegeMode.Mobile) _gait = Mathf.PosMod(_gait + distance / (_pourCannonPose.StanceTravelPerRadian * _rig.GlobalBasis.Z.Length()), Mathf.Tau);
        ApplyPourCannonPose(dt);
        _pressureSteam.Update(_unit);
        UpdateFire();
    }

    private float Recoil => Mathf.Exp(-_shotAge * 14) * Mathf.Sin(Mathf.Min(_shotAge * 32, Mathf.Pi));
    private const float SiegeKick = .08f, SiegeHold = .14f, SiegeRunOut = .9f;

    // The siege tube slams back, holds, then the trunnion gears run it back out (0 = in battery, 1 = fully back).
    private float SiegeTravel
    {
        get
        {
            if (!_siegeShot) return 0;
            if (_shotAge < SiegeKick) { float t = _shotAge / SiegeKick; return 1 - (1 - t) * (1 - t); }
            return 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp((_shotAge - SiegeKick - SiegeHold) / SiegeRunOut, 0, 1));
        }
    }
    private void ApplyPourCannonPose(float dt)
    {
        Node3D target = _unit.ActionTarget;
        bool mobileAttacking = _unit.State.Activity == UnitActivity.Attack && _unit.Siege?.Mode is null or SiegeMode.Mobile;
        _pourCannonPose.Apply(_unit.Siege?.DeploymentAt(_unit.EffectTick) ?? 0, _gait, Recoil, _siegeShot, SiegeTravel, dt,
            _unit.State.FocusId == 0 && _walk > .1f, mobileAttacking, VisibleTarget(target) ? target.GlobalPosition : null);
    }

    private static bool VisibleTarget(Node3D target) => target != null && GodotObject.IsInstanceValid(target)
        && target.IsInsideTree() && !target.IsQueuedForDeletion() && target.IsVisibleInTree()
        && (target is not Unit unit || !unit.IsDying);

    private void OnStateChanged(UnitState state, bool swung)
    {
        if (!_unit.IsDying) ApplyPourCannonPose(0);
        if (!swung || state.Activity != UnitActivity.Attack || _unit.IsDying) return;
        // A late attack message must not fire a weapon while its carriage is folding or unfolding.
        if (_unit.Siege is { Transitioning: true }) { ClearShot(); return; }
        Node3D target = _unit.ActionTarget;
        if (!VisibleTarget(target)) { ClearShot(); return; }
        _shotTarget = target; _shotAge = 0;
        _siegeShot = _unit.Siege?.Mode == SiegeMode.Deployed;
        ApplyPourCannonPose(0); // STATE already turned Aim; launch from this mode's current muzzle immediately.
        _muzzle = _siegeShot ? _pourCannonPose.SiegeMuzzle : _pourCannonPose.MobileMuzzle;
        var shell = new WorkshopShellFlight { Name = "WorkshopShell", Shake = _siegeShot ? .3f : .1f };
        _unit.AddChild(shell);
        shell.Launch(_muzzle.GlobalPosition, TargetCenter(target), target);
        UpdateFire();
    }

    private static Vector3 TargetCenter(Node3D target) => target.GlobalPosition + Vector3.Up *
        (target is Unit unit ? unit.HealthBarHeight * .42f : 1.1f);

    private void UpdateFire()
    {
        const float duration = .13f;
        if (_shotAge >= duration || !VisibleTarget(_shotTarget) || !_unit.IsVisibleInTree()) { ClearShot(); return; }
        Vector3 end = TargetCenter(_shotTarget), start = _muzzle.GlobalPosition;
        Vector3 direction = end - start;
        if (direction.LengthSquared() < .01f) { ClearShot(); return; }
        _fireRoot.Visible = true; _fireRoot.GlobalPosition = start;
        _fireRoot.LookAt(end, Mathf.Abs(direction.Normalized().Dot(Vector3.Up)) > .99f ? Vector3.Right : Vector3.Up);
        float strength = Mathf.Sin(Mathf.Pi * Mathf.Clamp(_shotAge / duration, .05f, .99f));
        float length = _siegeShot ? 1.05f : .42f;
        for (int i = 0; i < _fire.Count; i++)
        {
            float fraction = (i + .5f) / _fire.Count;
            float width = (.12f + fraction * .18f) * (.55f + strength * .45f) * (_siegeShot ? 1.55f : 1);
            _fire[i].Position = new Vector3(Mathf.Sin(_clock * 55 + i * 2) * .025f, Mathf.Sin(i * 3 + _clock * 40) * .025f, -length * fraction);
            _fire[i].Scale = new Vector3(width, width, length / _fire.Count * 2.3f);
        }
    }

    private void OnSiegeChanged(Unit unit)
    {
        ClearShot();
        if (!unit.IsDying) ApplyPourCannonPose(0);
        _pressureSteam.Update(unit);
    }
    private void ClearShot() { _shotTarget = null; if (_fireRoot != null) _fireRoot.Visible = false; }
    private void ClearEffects()
    {
        ClearShot(); _pressureSteam?.Clear();
    }
    public override void _ExitTree()
    {
        if (!_ready || !GodotObject.IsInstanceValid(_unit)) return;
        _unit.StateChanged -= OnStateChanged; _unit.SiegeChanged -= OnSiegeChanged;
    }
}
