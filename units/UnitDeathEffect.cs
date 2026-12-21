using Godot;
using System.Collections.Generic;

// 사망 화면 연출. 게임에서의 제거는 UnitManager가 먼저 처리합니다.
// 서버의 DEATH 원인으로 고릅니다: 베기는 부위 절단 + 넘어짐, 화염은 재, 포격은 산산조각, 그 밖은 넘어짐입니다.
public static class UnitDeathEffect
{
    public const double FallSeconds = 0.45;
    public const double FadeSeconds = 0.45;
    // 쓰러지거나 흩어진 뒤 흐려지기 전까지 그대로 남는 시간입니다. 기어는 대량 징집병이라 금방 사라집니다.
    public const double HoldSeconds = 0.3, GearHoldSeconds = 0.1;
    // 베기는 잘린 부위가 바닥을 굴러가는 모습이 보이도록 조금 더 머뭅니다(기어는 그대로 짧게).
    public const double SeverHoldSeconds = 0.4;

    public static double Hold(Unit unit) => UnitCatalog.IsGear(unit.UnitType) ? GearHoldSeconds : HoldSeconds;
    public static double SeverHold(Unit unit) => UnitCatalog.IsGear(unit.UnitType) ? GearHoldSeconds : SeverHoldSeconds;
    // 분해·재 연출이 동시에 이만큼이면 넘어지는 연출로 대신해 큰 교전에서도 화면과 비용을 지킵니다.
    private const int MaxActive = 16;
    private static int _active;

    public static Tween Play(Unit unit)
    {
        unit.GetNodeOrNull<AnimationPlayer>("AnimationPlayer")?.Pause();
        // 헤비는 마지막 타격과 무관하게 장비가 파열된다. HIDE는 BeginDeath를 거치지 않는다.
        if (UnitCatalog.IsHeavyMachine(unit.UnitType))
        {
            Tween burst = UnitBreakupEffect.TryShatter(unit);
            if (burst == null) return Fall(unit, Hold(unit));
            CameraShake.Kick(unit, unit.GlobalPosition, unit.UnitType == UnitCatalog.PourCannon ? .35f : .16f);
            return burst;
        }
        switch (unit.DeathCause)
        {
            case DeathCause.Blast:
                CameraShake.Kick(unit, unit.GlobalPosition, UnitCatalog.IsMechanical(unit.UnitType) ? .35f : .12f);
                return UnitBreakupEffect.TryShatter(unit) ?? Fall(unit, Hold(unit));
            case DeathCause.Fire: return UnitBurnEffect.TryPlay(unit) ?? Fall(unit, Hold(unit));
            case DeathCause.Blade: return Fall(unit, UnitBreakupEffect.TrySever(unit) ? SeverHold(unit) : Hold(unit));
            default: return Fall(unit, Hold(unit));
        }
    }

    // 유닛이 트리에서 나갈 때까지 연출 하나로 셉니다.
    public static bool TryReserve(Unit unit)
    {
        if (_active >= MaxActive) return false;
        _active++;
        unit.Connect(Node.SignalName.TreeExiting, Callable.From(() => _active--), (uint)GodotObject.ConnectFlags.OneShot);
        return true;
    }

    private static Tween Fall(Unit unit, double holdSeconds)
    {
        Node3D visual = unit.GetNode<Node3D>("Visual");
        var meshes = new List<MeshInstance3D>();
        CollectMeshes(visual, meshes);

        Quaternion start = visual.Quaternion;
        Quaternion fallen = start * new Quaternion(Vector3.Back, -Mathf.Pi / 2);
        Vector3 startPosition = visual.Position;
        // 옆으로 누웠을 때 모델의 가장 낮은 부분이 바닥 아래로 파묻히지 않게 합니다.
        float floorY = 0;
        Transform3D inverse = visual.GlobalTransform.AffineInverse();
        foreach (MeshInstance3D mesh in meshes)
        {
            if (!mesh.IsVisibleInTree()) continue;
            Transform3D relative = inverse * mesh.GlobalTransform;
            Aabb bounds = mesh.GetAabb();
            for (int i = 0; i < 8; i++)
                floorY = Mathf.Min(floorY, (new Basis(fallen) * (relative * bounds.GetEndpoint(i))).Y);
        }
        Vector3 endPosition = new(startPosition.X, -floorY + 0.025f, startPosition.Z);

        Tween tween = unit.CreateTween();
        using var fall = tween.TweenMethod(Callable.From<float>(amount =>
        {
            visual.Quaternion = start.Slerp(fallen, amount);
            visual.Position = startPosition.Lerp(endPosition, amount);
        }), 0f, 1f, FallSeconds);
        fall.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        using var hold = tween.TweenInterval(holdSeconds);
        using var fade = tween.TweenMethod(Callable.From<float>(amount =>
        {
            foreach (MeshInstance3D mesh in meshes) mesh.Transparency = amount;
        }), 0f, 1f, FadeSeconds);
        using var finish = tween.TweenCallback(Callable.From(unit.QueueFree));
        return tween;
    }

    private static void CollectMeshes(Node node, List<MeshInstance3D> meshes)
    {
        if (node is MeshInstance3D mesh) meshes.Add(mesh);
        foreach (Node child in node.GetChildren()) CollectMeshes(child, meshes);
    }
}
