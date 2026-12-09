using Godot;
using System;
using System.Collections.Generic;

// 높은 RTS 카메라에서도 유닛의 진영과 건물의 윤곽이 읽히도록 모델에 테두리를 씌웁니다.
// 유닛은 현재 플레이어 기준 아군·적군 색, 중립(정글)과 건물은 어두운 기름때 색을 씁니다.
// 영웅은 다른 AOS처럼 진영색 없이 어두운 테두리를 유닛 두께로 씁니다(진영은 체력바 색).
// 재질은 종류마다 하나를 모든 모델이 공유하고, 메시마다 MaterialOverlay 한 칸만 씁니다.
public sealed class ModelOutline : IDisposable
{
    public static readonly Color FriendlyColor = new("2a6fb8");
    public static readonly Color EnemyColor = new("b8352e");
    public static readonly Color NeutralColor = new("1d1b19");
    private const float UnitWidth = 2.2f, NeutralWidth = 1.6f;
    // 화면에서 거의 보이지 않는 작은 부품과 바닥에 붙은 판은 테두리를 그려도 읽히지 않고 그리기 횟수만 늘립니다.
    private const float MinimumPartSize = .12f, FlatHeight = .03f;

    private static ShaderMaterial _friendly, _enemy, _neutral, _hero;
    private readonly List<MeshInstance3D> _meshes = new();
    private ShaderMaterial _current;
    private bool _disposed;

    public static ShaderMaterial Friendly => _friendly ??= Create(FriendlyColor, UnitWidth);
    public static ShaderMaterial Enemy => _enemy ??= Create(EnemyColor, UnitWidth);
    public static ShaderMaterial Neutral => _neutral ??= Create(NeutralColor, NeutralWidth);
    public static ShaderMaterial Hero => _hero ??= Create(NeutralColor, UnitWidth);

    public ModelOutline(params Node[] roots)
    {
        foreach (Node root in roots)
            if (root != null) Collect(root);
    }

    public IReadOnlyList<MeshInstance3D> Meshes => _meshes;

    // 유닛: 진영 관계에 따라 색을 고릅니다. 팀 0(정글)이나 아직 진영을 모를 때는 중립 색입니다.
    public void ApplyTeam(uint objectTeam, uint localTeam)
    {
        Set(objectTeam == 0 || localTeam == 0 ? Neutral : objectTeam == localTeam ? Friendly : Enemy);
    }

    public void ApplyNeutral() => Set(Neutral);

    public void ApplyHero() => Set(Hero);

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
        if (mesh.Mesh == null || mesh.MaterialOverlay != null) return false;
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
