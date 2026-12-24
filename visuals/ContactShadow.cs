using Godot;
using System.Collections.Generic;

// A soft dark band where a building meets the ground, so it sits on the slate instead of hovering
// over it (docs/art-direction.md). The band follows the outline of the model's own ground-level
// vertices, not the placement footprint, which is often a little larger than the walls. It is an
// unshaded transparent quad, so block graphics leave it smooth and it costs one draw per building.
public static class ContactShadow
{
    private const float GroundBand = .2f; // Vertices this close to the ground make up the base.
    private const float Spread = .75f;    // How far past the base the shadow fades out.
    private const float Lift = .02f;      // Above the ground, under rally lines and selection rings.
    private static readonly Dictionary<Mesh, Rect2> Bases = new();
    private static Shader _shader;
    private static PlaneMesh _unitPlane;

    // Share the quad and material across the army. Only the node scale varies.
    public static MeshInstance3D AttachUnit(Unit unit)
    {
        if (_unitPlane == null)
        {
            _shader ??= GD.Load<Shader>("res://visuals/ContactShadow.gdshader");
            var material = new ShaderMaterial { Shader = _shader, RenderPriority = -1 };
            material.SetShaderParameter("round_base", true);
            material.SetShaderParameter("strength", .58f);
            material.SetShaderParameter("shadow_color", new Color("182333"));
            _unitPlane = new PlaneMesh { Size = Vector2.One * 2, Material = material };
        }
        float radius = unit.PlacementRadius * 1.55f;
        var shadow = new MeshInstance3D
        {
            Name = "ContactShadow",
            Mesh = _unitPlane,
            Scale = new Vector3(radius, 1, radius),
            Position = Vector3.Up * Lift,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        unit.AddChild(shadow);
        return shadow;
    }


    public static MeshInstance3D Attach(Node3D owner, MeshInstance3D visual)
    {
        if (visual?.Mesh == null) return null;
        Rect2 base_ = BaseOf(visual.Mesh);
        if (base_.Size.X <= 0 || base_.Size.Y <= 0) return null;
        // The visual may be scaled or moved inside its building.
        Transform3D toOwner = visual.Transform;
        Vector3 a = toOwner * new Vector3(base_.Position.X, 0, base_.Position.Y);
        Vector3 b = toOwner * new Vector3(base_.End.X, 0, base_.End.Y);
        Vector2 min = new(Mathf.Min(a.X, b.X), Mathf.Min(a.Z, b.Z)), max = new(Mathf.Max(a.X, b.X), Mathf.Max(a.Z, b.Z));
        Vector2 half = (max - min) / 2, centre = (max + min) / 2;
        _shader ??= GD.Load<Shader>("res://visuals/ContactShadow.gdshader");
        var material = new ShaderMaterial { Shader = _shader };
        material.SetShaderParameter("half_size", half);
        // Keep the corners of a round foundation clear, even when its bounds are square.
        if (visual.GetMeta("round_plinth", false).AsBool())
        {
            material.SetShaderParameter("corner", Mathf.Min(half.X, half.Y));
            material.SetShaderParameter("spread", Spread * .6f);
        }
        var shadow = new MeshInstance3D
        {
            Name = "ContactShadow",
            Mesh = new PlaneMesh { Size = (half + Vector2.One * Spread) * 2 },
            MaterialOverride = material,
            Position = new Vector3(centre.X, Lift, centre.Y),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        owner.AddChild(shadow);
        return shadow;
    }

    // The xz bounds of the vertices that touch the ground, in the mesh's own space.
    private static Rect2 BaseOf(Mesh mesh)
    {
        if (Bases.TryGetValue(mesh, out Rect2 cached)) return cached;
        bool any = false;
        Vector2 min = Vector2.Zero, max = Vector2.Zero;
        for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            if (mesh is not ArrayMesh && mesh is not PrimitiveMesh) continue;
            var arrays = mesh.SurfaceGetArrays(surface);
            if (arrays.Count <= (int)Mesh.ArrayType.Vertex) continue;
            foreach (Vector3 v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array())
            {
                if (v.Y > GroundBand) continue;
                var p = new Vector2(v.X, v.Z);
                if (!any) { min = max = p; any = true; continue; }
                min = min.Min(p);
                max = max.Max(p);
            }
        }
        Rect2 result = any ? new Rect2(min, max - min) : new Rect2();
        Bases[mesh] = result;
        return result;
    }
}
