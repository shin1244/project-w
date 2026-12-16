using Godot;
using System;
using System.Collections.Generic;

// 높은 RTS 카메라에서도 유닛과 건물의 윤곽이 읽히도록 모델에 테두리를 씌웁니다.
// 모든 유닛은 진영과 무관하게 얇은 검은 테두리 하나를 씁니다. 편은 옷의 진영색(영웅은 체력바 색)으로 읽습니다.
// 건물은 어두운 기름때 색 테두리입니다.
// 재질은 종류마다 하나를 모든 모델이 공유하고, 메시마다 MaterialOverlay 한 칸만 씁니다.
public sealed class ModelOutline : IDisposable
{
    public static readonly Color UnitColor = new("0a0a0a");
    public static readonly Color NeutralColor = new("1d1b19");
    // 기체(UnitCatalog.IsHeavyMachine)도 다른 유닛처럼 얇게 둔다. 건물만큼 굵게(1.6) 두었더니 밀집 교전에서
    // 겹친 기체 사이 틈을 검은 테두리가 메워 한 덩어리로 뭉쳐 보였다(2026-12-16 비교). 무게감은 크기·그림자·먼지가 맡는다.
    private const float UnitWidth = .8f, HeavyUnitWidth = .8f, NeutralWidth = 1.6f;
    // 화면에서 거의 보이지 않는 작은 부품과 바닥에 붙은 판은 테두리를 그려도 읽히지 않고 그리기 횟수만 늘립니다.
    private const float MinimumPartSize = .12f, FlatHeight = .03f;

    private static ShaderMaterial _unit, _heavyUnit, _neutral;
    private readonly List<MeshInstance3D> _meshes = new();
    private ShaderMaterial _current;
    private bool _disposed;

    public static ShaderMaterial UnitMaterial => _unit ??= Create(UnitColor, UnitWidth);
    public static ShaderMaterial HeavyUnitMaterial => _heavyUnit ??= Create(UnitColor, HeavyUnitWidth);
    public static ShaderMaterial Neutral => _neutral ??= Create(NeutralColor, NeutralWidth);

    public ModelOutline(params Node[] roots)
    {
        foreach (Node root in roots)
            if (root != null) Collect(root);
    }

    public IReadOnlyList<MeshInstance3D> Meshes => _meshes;

    public void ApplyUnit() => Set(UnitMaterial);

    public void ApplyHeavyUnit() => Set(HeavyUnitMaterial);

    public void ApplyNeutral() => Set(Neutral);

    // 사망 연출(그을림, 부서짐)은 테두리 없이 보여 줍니다.
    public void Clear() => Set(null);

    public void Dispose()
    {
        if (_disposed) return;
        Clear();
        _meshes.Clear();
        _disposed = true;
    }

    // 불투명하고 조명을 받는 부품만 테두리를 받습니다. 증기·불꽃·빛 같은 효과(반투명, 무조명,
    // 셰이더 재질)와 다른 연출이 이미 덮개 재질을 쓰는 메시는 건드리지 않습니다.
    public static bool Accepts(MeshInstance3D mesh)
    {
        if (mesh.Mesh == null || mesh.MaterialOverlay != null || mesh.HasMeta("skip_outline")) return false;
        Vector3 size = mesh.Mesh.GetAabb().Size * mesh.Scale.Abs();
        if (size.Y < FlatHeight || Mathf.Max(size.X, Mathf.Max(size.Y, size.Z)) < MinimumPartSize) return false;
        if (mesh.MaterialOverride != null) return Solid(mesh.MaterialOverride);
        // 여러 재질을 구운 건물 모델은 불투명한 표면이 하나라도 있으면 테두리를 받습니다.
        for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            if (Solid(mesh.GetSurfaceOverrideMaterial(surface) ?? mesh.Mesh.SurfaceGetMaterial(surface))) return true;
        return mesh.Mesh.GetSurfaceCount() == 0;
    }

    private static bool Solid(Material material) => material switch
    {
        null => true,
        StandardMaterial3D standard => standard.Transparency == BaseMaterial3D.TransparencyEnum.Disabled
            && standard.ShadingMode != BaseMaterial3D.ShadingModeEnum.Unshaded,
        _ => false,
    };

    private static ShaderMaterial Create(Color color, float width)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://visuals/ModelOutline.gdshader") };
        material.SetShaderParameter("outline_color", color);
        material.SetShaderParameter("width_pixels", width);
        return material;
    }

    private void Set(ShaderMaterial material)
    {
        if (_disposed || _current == material) return;
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!GodotObject.IsInstanceValid(mesh)) continue;
            // 그 사이 다른 연출이 덮개를 바꿨으면 그 연출을 우선합니다.
            if (mesh.MaterialOverlay == null || mesh.MaterialOverlay == _current) mesh.MaterialOverlay = material;
        }
        _current = material;
    }

    private void Collect(Node node)
    {
        if (node is MeshInstance3D mesh && Accepts(mesh)) _meshes.Add(mesh);
        foreach (Node child in node.GetChildren()) Collect(child);
    }
}
