using Godot;
using System;
using System.Collections.Generic;

// 원본 깊이 검사를 유지하며 안개(우선순위 120) 뒤에 건물 표면만 다시 그립니다.
// 지형 시야 마스크를 넓히지 않아 주변 땅이나 다른 물체를 공개하지 않습니다.
public sealed class BuildingFogReveal : IDisposable
{
    private readonly Dictionary<MeshInstance3D, MeshInstance3D> _meshes = new();
    private readonly Dictionary<StandardMaterial3D, StandardMaterial3D> _materials = new();
    public bool Enabled { get; private set; }
    // 잔상: 마지막으로 본 건물을 안개 위에 채도를 낮춰 반투명하게 다시 그립니다.
    public bool Ghost { get; private set; }

    public void Include(Node root)
    {
        if (root == null) return;
        foreach (Node child in root.GetChildren())
            if (child.Name != "FogReveal" && !LightOnly(child)) Include(child);
        if (root is not MeshInstance3D source || source.Mesh == null || _meshes.ContainsKey(source)) return;
        var overlay = new MeshInstance3D
        {
            Name = "FogReveal", Mesh = source.Mesh, Visible = Enabled,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        for (int i = 0; i < source.Mesh.GetSurfaceCount(); i++)
        {
            if (source.GetActiveMaterial(i) is not StandardMaterial3D material)
                throw new InvalidOperationException("Building fog reveal requires StandardMaterial3D: " + source.GetPath());
            if (!_materials.TryGetValue(material, out StandardMaterial3D copy))
            {
                copy = (StandardMaterial3D)material.Duplicate();
                copy.NextPass = null;
                copy.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                copy.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
                copy.NoDepthTest = false;
                copy.RenderPriority = 121;
                _materials.Add(material, copy);
            }
            overlay.SetSurfaceOverrideMaterial(i, copy);
        }
        source.AddChild(overlay);
        _meshes.Add(source, overlay);
    }

    // 탐조등 빛줄기는 건물 표면이 아니라 켜진 등불의 연출이라, 안개 속 잔상으로 다시 그리지 않는다.
    private static bool LightOnly(Node node) => node.Name == "SearchlightBeam";

    public void SetEnabled(bool enabled)
    {
        if (Enabled != enabled)
            foreach (MeshInstance3D mesh in _meshes.Values) mesh.Visible = enabled;
        Enabled = enabled;
        if (enabled) RefreshColors();
    }

    public void SetGhost(bool ghost)
    {
        if (Ghost == ghost) return;
        Ghost = ghost;
        RefreshColors();
    }

    public void RefreshColors()
    {
        foreach (var pair in _materials)
        {
            Color color = pair.Key.AlbedoColor;
            if (Ghost)
            {
                // 그을음 쪽으로 채도를 빼고 어둡게, 반투명하게 해서 실제 건물과 구분합니다.
                float gray = color.R * .3f + color.G * .59f + color.B * .11f;
                color = new Color(
                    Mathf.Lerp(color.R, gray, .75f) * .62f,
                    Mathf.Lerp(color.G, gray, .75f) * .62f,
                    Mathf.Lerp(color.B, gray, .75f) * .66f,
                    color.A * .55f);
            }
            pair.Value.AlbedoColor = color;
        }
    }

    public void Dispose()
    {
        foreach (MeshInstance3D mesh in _meshes.Values)
        {
            if (!GodotObject.IsInstanceValid(mesh)) continue;
            mesh.Hide();
            // 오버레이가 복제 재질의 마지막 참조를 쥔 채 삭제되면 재질이 렌더 인스턴스보다 먼저 해제되어
            // 헤드리스(더미) 렌더러가 해제된 재질을 읽습니다. 재질을 먼저 놓고 삭제합니다.
            for (int i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++) mesh.SetSurfaceOverrideMaterial(i, null);
            mesh.QueueFree();
        }
        foreach (StandardMaterial3D material in _materials.Values) material.Dispose();
        _meshes.Clear();
        _materials.Clear();
    }
}
