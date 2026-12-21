using Godot;
using System;
using System.Collections.Generic;

// 팀 표시용으로 이름 붙인 재질만 인스턴스별로 복제합니다. 메시와 원본 재질은 공유해도 안전합니다.
public sealed class TeamMaterials : IDisposable
{
    public static readonly Color FriendlyColor = new("3f7ad6");
    public static readonly Color EnemyColor = new("cc3b3b");
    // 금빛 조명 아래 서늘한 회색 돌바닥에서는 같은 채도라도 코발트가 진홍보다 먼저 회청색으로 바랜다.
    // 아군 도장만 채도를 더 남겨, 같은 밀집 장면에서 보이는 진영색 면적이 빨강의 약 1/3에서 비슷한 수준이 되게 한다.
    private const float FriendlyEnamelSaturation = 1.4f;

    // Painted steel on the upper hull should retain its hue under the warm rim light.
    public static void FinishUpperEnamel(BaseMaterial3D material)
    {
        material.Metallic = .28f;
        material.SetMeta("enamel_value", 1.32f);
        material.SetMeta("enamel_saturation", 1.6f);
    }

    private sealed class TintMaterial
    {
        public StandardMaterial3D Material;
        public Color OriginalColor;
        public float Shade;
        public bool Enamel;
        public float EnamelSaturation, EnamelValue;
    }

    private sealed class Binding
    {
        public MeshInstance3D Mesh;
        public int Surface;
        public Material PreviousOverride;
        public StandardMaterial3D Override;
    }

    private readonly Dictionary<ulong, TintMaterial> _materials = new();
    private readonly List<Binding> _bindings = new();
    private int _relationship;
    private bool _disposed;

    public TeamMaterials(Node visualRoot)
    {
        ArgumentNullException.ThrowIfNull(visualRoot);
        Collect(visualRoot);
    }

    // 팀 번호 자체가 아니라 현재 플레이어와의 관계가 달라졌을 때만 색을 갱신합니다.
    public void Apply(uint objectTeam, uint localTeam)
    {
        if (_disposed) return;
        int relationship = objectTeam == 0 || localTeam == 0 ? 0 : objectTeam == localTeam ? 1 : 2;
        if (_relationship == relationship) return;
        _relationship = relationship;

        foreach (TintMaterial entry in _materials.Values)
        {
            Color color = relationship == 1 ? FriendlyColor : EnemyColor;
            if (entry.Enamel)
            {
                float saturation = color.S * .7f * entry.EnamelSaturation * (relationship == 1 ? FriendlyEnamelSaturation : 1f);
                color = Color.FromHsv(color.H, Mathf.Min(saturation, 1f), Mathf.Min(1f, color.V * .87f * entry.EnamelValue));
            }
            entry.Material.AlbedoColor = relationship == 0
                ? entry.OriginalColor
                : new Color(color.R * entry.Shade, color.G * entry.Shade,
                    color.B * entry.Shade, entry.OriginalColor.A);
        }
    }

    // 진영과 상관없는 한 색(파일럿의 고유색). 이후 Apply는 쓰지 않는다.
    public void ApplyColor(Color color)
    {
        if (_disposed) return;
        _relationship = -1;
        foreach (TintMaterial entry in _materials.Values)
            entry.Material.AlbedoColor = new Color(color.R * entry.Shade, color.G * entry.Shade, color.B * entry.Shade, entry.OriginalColor.A);
    }

    private void Collect(Node node)
    {
        if (node is MeshInstance3D mesh)
        {
            if (mesh.MaterialOverride != null)
            {
                // 전체 덮어쓰기 재질이 있으면 표면 재질은 표시되지 않습니다.
                AddBinding(mesh, -1, mesh.MaterialOverride, mesh.MaterialOverride);
            }
            else if (mesh.Mesh != null)
            {
                for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
                {
                    Material previous = mesh.GetSurfaceOverrideMaterial(surface);
                    AddBinding(mesh, surface, previous ?? mesh.Mesh.SurfaceGetMaterial(surface), previous);
                }
            }
        }

        foreach (Node child in node.GetChildren()) Collect(child);
    }

    private void AddBinding(MeshInstance3D mesh, int surface, Material material, Material previous)
    {
        if (material is not StandardMaterial3D source || !TryGetShade(source.ResourceName, out float shade))
            return;

        ulong sourceId = source.GetInstanceId();
        if (!_materials.TryGetValue(sourceId, out TintMaterial entry))
        {
            entry = new TintMaterial
            {
                Material = (StandardMaterial3D)source.Duplicate(),
                OriginalColor = source.AlbedoColor,
                Enamel = source.ResourceName == "team_enamel",
                EnamelValue = source.GetMeta("enamel_value", 1f).AsSingle(),
                EnamelSaturation = source.GetMeta("enamel_saturation", 1f).AsSingle(),
                Shade = shade
            };
            _materials.Add(sourceId, entry);
        }

        if (surface < 0) mesh.MaterialOverride = entry.Material;
        else mesh.SetSurfaceOverrideMaterial(surface, entry.Material);

        _bindings.Add(new Binding
        {
            Mesh = mesh,
            Surface = surface,
            PreviousOverride = previous,
            Override = entry.Material
        });
    }

    private static bool TryGetShade(string name, out float shade)
    {
        shade = name switch
        {
            "team_cloth" or "team_enamel" or "banner" or "roof_light" => 1f,
            "roof_mid" => .91f,
            "roof" => .8f,
            _ => 0f
        };
        return shade > 0f;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        // 살아 있는 노드에서는 기존 덮어쓰기를 복원하고, 소유한 복제본만 해제합니다.
        foreach (Binding binding in _bindings)
        {
            if (!GodotObject.IsInstanceValid(binding.Mesh)) continue;
            if (binding.Surface < 0)
            {
                if (binding.Mesh.MaterialOverride == binding.Override)
                    binding.Mesh.MaterialOverride = binding.PreviousOverride;
            }
            else if (binding.Mesh.Mesh != null && binding.Surface < binding.Mesh.Mesh.GetSurfaceCount()
                && binding.Mesh.GetSurfaceOverrideMaterial(binding.Surface) == binding.Override)
            {
                binding.Mesh.SetSurfaceOverrideMaterial(binding.Surface, binding.PreviousOverride);
            }
        }

        _bindings.Clear();
        foreach (TintMaterial entry in _materials.Values) entry.Material.Dispose();
        _materials.Clear();
    }
}
