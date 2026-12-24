using Godot;
using System.Collections.Generic;

// 1티어 증기 자동기계(램머·타카)의 자세 계산이 함께 쓰는 재질, 움직임 곡선, 뼈대 계산.
public static class SteamWalker
{
    // 모드 전환 동작을 짠 눈금의 길이. 실제 시간은 서버가 정하고, 다르면 SiteModeClock이 진행률에 맞춰 동작 전체를 빠르거나 느리게 한다.
    public const float TransitionSeconds = 2.5f;

    private static readonly Dictionary<string, StandardMaterial3D> Finishes = new();

    // 녹·그을음 질감을 입힌 재질은 모든 기체가 나눠 쓴다. 진영색은 TeamMaterials가 team_enamel 이름을 보고 칠한다.
    // 화실 불빛만 기체마다 따로 밝아지므로 복제해 돌려준다. bright에 바로 붙은 검은 쇠는 밝은 강철색으로 칠한다.
    public static StandardMaterial3D Paint(Node3D root, Node bright = null)
    {
        StandardMaterial3D ember = null;
        foreach (Node node in root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = (MeshInstance3D)node;
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(surface) is not StandardMaterial3D source) continue;
                if (source.ResourceName == "ember")
                    mesh.SetSurfaceOverrideMaterial(surface, ember ??= (StandardMaterial3D)source.Duplicate());
                else if (Finish(source, bright != null && mesh.GetParent() == bright) is { } finish)
                    mesh.SetSurfaceOverrideMaterial(surface, finish);
            }
        }
        return ember;
    }

    private static StandardMaterial3D Finish(StandardMaterial3D source, bool bright)
    {
        string name = source.ResourceName;
        if (name is "suit" or "skin" or "canvas" or "coal" or "leather" or "gauge") return null;
        bright &= name == "dark";
        string key = bright ? "bright" : name;
        if (Finishes.TryGetValue(key, out StandardMaterial3D finish)) return finish;
        finish = (StandardMaterial3D)source.Duplicate();
        finish.ResourceName = name;
        finish.AlbedoTexture = GD.Load<Texture2D>("res://units/models/WinchRammer_Oxidation.png");
        finish.Uv1Triplanar = true;
        finish.Uv1Scale = Vector3.One * .55f;
        finish.AlbedoColor = bright ? new Color("80878c") : finish.AlbedoColor * new Color(1.15f, 1.15f, 1.15f);
        if (name == "team_enamel") TeamMaterials.FinishUpperEnamel(finish);
        return Finishes[key] = finish;
    }

    public static bool Between(float from, float to, float t) => t > from && t < to;

    public static float Smooth(float from, float to, float t)
    {
        t = Mathf.Clamp((t - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static float Cubic(float from, float to, float t)
    {
        t = Mathf.Clamp((t - from) / (to - from), 0, 1);
        return t * t * t;
    }

    // 너무 무거운 것은 걸리면서 움직인다: 버티고, 미끄러지고, 다시 버틴다.
    public static float Hitch(float from, float to, float t, int catches)
    {
        t = Mathf.Clamp((t - from) / (to - from), 0, 1) * catches;
        float whole = Mathf.Floor(t);
        return Mathf.Clamp((whole + Smooth(.18f, .86f, t - whole)) / catches, 0, 1);
    }

    // y축이 along, x축이 side 쪽인 뼈의 방향.
    public static Basis BoneBasis(Vector3 along, Vector3 side)
    {
        Vector3 y = along.Normalized(), x = (side - y * side.Dot(y)).Normalized();
        return new Basis(x, y, x.Cross(y));
    }
}
