using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

// Block graphics (docs/art-direction.md#블록-그래픽, settings "블록 그래픽"): every solid model part in the
// match becomes axis-aligned blocks and the ground becomes block tiles. Presentation only; nodes,
// materials, outlines and animation stay, only MeshInstance3D.Mesh changes. Main adds this node when
// the setting is on. Models of one kind are converted once (on a worker thread) and shared, so a new
// unit shows its smooth model for the few frames its first conversion takes.
public partial class BlockLook : Node
{
    public const float BlockSize = .1f, TileSize = .2f;
    // Big ground pieces (walls) use coarser blocks so the map border stays cheap.
    private const float LargePiece = 4f;
    private const string Done = "block_look";
    // Main-thread time per frame for starting and finishing conversions.
    private const ulong FrameBudgetUsec = 6000;

    private Node3D _world;
    private BlockGround _ground;
    private readonly Dictionary<Node, int> _pending = new();
    private readonly Dictionary<string, Model> _models = new();
    private readonly List<Model> _working = new();
    private readonly Queue<(Node3D Root, List<MeshInstance3D> Parts)> _groups = new();

    private sealed class Model
    {
        public Task<BlockVoxelizer.Arrays[][]> Work;
        public Material[][] Materials;
        public Mesh[] Meshes;
        public readonly List<MeshInstance3D[]> Waiting = new();
    }

    // Converted models so far, for previews and stats.
    public int ModelKinds => _models.Count;

    public override void _Ready()
    {
        _world = GetParent<Node3D>();
        // Main waits disabled behind the loading screen; converting meanwhile hides the work there.
        ProcessMode = ProcessModeEnum.Always;
        _ground = new BlockGround { Name = "BlockGround" };
        AddChild(_ground);
        GetTree().NodeAdded += Queue;
        foreach (Node node in _world.FindChildren("*", "GeometryInstance3D", true, false)) Queue(node);
    }

    public override void _ExitTree() => GetTree().NodeAdded -= Queue;

    private void Queue(Node node)
    {
        if (node is MeshInstance3D or MultiMeshInstance3D && _world.IsAncestorOf(node)) _pending.TryAdd(node, 0);
    }

    public override void _Process(double delta)
    {
        _ground.Track(_world.GetNodeOrNull("Ground")?.FindChild("TerrainSurface", true, false) as MeshInstance3D);
        Finish();
        if (_pending.Count > 0) Group();
        // A whole map at once (hundreds of trees) would stall a frame; the rest waits for the next one.
        ulong start = Time.GetTicksUsec();
        while (_groups.Count > 0 && Time.GetTicksUsec() - start < FrameBudgetUsec)
        {
            (Node3D root, List<MeshInstance3D> parts) = _groups.Dequeue();
            parts.RemoveAll(p => !IsInstanceValid(p) || !p.IsInsideTree() || p.HasMeta(Done) || p.Mesh == null);
            if (parts.Count > 0 && IsInstanceValid(root)) Convert(root, parts);
        }
    }

    // Sorts this frame's new meshes into models: the parts of one unit, building or tree convert together.
    private void Group()
    {
        var groups = new Dictionary<Node3D, List<MeshInstance3D>>();
        foreach ((Node node, int age) in _pending.ToArray())
        {
            _pending.Remove(node);
            if (!IsInstanceValid(node) || !node.IsInsideTree() || node.HasMeta(Done) || UnderCamera(node)) continue;
            if (node is MultiMeshInstance3D multi)
            {
                if (multi.Multimesh?.Mesh == null) { if (age < 60) _pending[node] = age + 1; continue; }
                ConvertMulti(multi);
                continue;
            }
            var mesh = (MeshInstance3D)node;
            // Rigs often fill in their meshes a frame or two after entering the tree.
            if (mesh.Mesh == null) { if (age < 60) _pending[node] = age + 1; continue; }
            if (mesh.Name == "TerrainSurface" || mesh.Mesh.HasMeta(Done) || !Eligible(mesh)) continue;
            Node3D root = RootOf(mesh);
            if (!groups.TryGetValue(root, out var parts)) groups[root] = parts = new List<MeshInstance3D>();
            parts.Add(mesh);
        }
        foreach ((Node3D root, var parts) in groups) _groups.Enqueue((root, parts));
    }

    private static bool UnderCamera(Node node)
    {
        for (Node p = node.GetParent(); p != null; p = p.GetParent())
            if (p is Camera3D) return true;
        return false;
    }

    // The grid a part lines up with: the unit, building or tree it belongs to. A tree's Visual turns
    // to the nearest quarter so its blocks line up with the ground's; trees of one variant then share
    // one conversion. Ground pieces (walls, props, stumps) each get their own grid.
    private Node3D RootOf(MeshInstance3D mesh)
    {
        Node3D current = mesh;
        while (current.GetParent() is Node3D parent && parent != _world)
        {
            string name = parent.Name;
            if (parent.GetParent() == _world && name is "Units" or "Buildings") return current;
            if (parent.GetParent() == _world && name == "Resources")
            {
                if (current.GetNodeOrNull<Node3D>("Visual") is not { } visual || !visual.IsAncestorOf(mesh)) return current;
                if (!visual.HasMeta(Done))
                {
                    visual.SetMeta(Done, true);
                    visual.Rotation = visual.Rotation with { Y = Mathf.Round(visual.Rotation.Y / (Mathf.Pi / 2)) * (Mathf.Pi / 2) };
                }
                return visual;
            }
            if (parent.GetParent() == _world && name == "Ground") return mesh;
            current = parent;
        }
        return current;
    }

    // Solid, lit parts only: smoke, flames, glows, rings and markers keep their smooth shapes.
    private static bool Eligible(MeshInstance3D mesh)
    {
        Mesh source = mesh.Mesh;
        if (source.GetSurfaceCount() == 0) return false;
        Vector3 size = source.GetAabb().Size;
        if (Mathf.Max(size.X, Mathf.Max(size.Y, size.Z)) <= 0) return false;
        for (int s = 0; s < source.GetSurfaceCount(); s++)
        {
            if (source is ArrayMesh array && array.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) return false;
            if (!Solid(mesh.GetActiveMaterial(s))) return false;
        }
        return true;
    }

    // Materials are shared by many parts, and reading a shader's code is slow; decide each one once.
    private static readonly Dictionary<ulong, bool> SolidMaterials = new();

    private static bool Solid(Material material)
    {
        if (material == null) return true;
        ulong id = material.GetInstanceId();
        if (!SolidMaterials.TryGetValue(id, out bool solid)) SolidMaterials[id] = solid = IsSolid(material);
        return solid;
    }

    private static bool IsSolid(Material material) => material switch
    {
        null => true,
        // Blocks carry no texture coordinates, so textured, billboarded and UV-driven (moving) surfaces stay smooth.
        BaseMaterial3D standard => standard.Transparency == BaseMaterial3D.TransparencyEnum.Disabled &&
            standard.ShadingMode != BaseMaterial3D.ShadingModeEnum.Unshaded && standard.BlendMode == BaseMaterial3D.BlendModeEnum.Mix &&
            standard.AlbedoTexture == null && standard.BillboardMode == BaseMaterial3D.BillboardModeEnum.Disabled,
        ShaderMaterial shader => shader.Shader is { } code && !code.Code.Contains("unshaded") && !code.Code.Contains("blend_") &&
            !code.Code.Contains("ALPHA") && !code.Code.Contains("UV"),
        _ => false
    };

    private float VoxelFor(Node3D root, IEnumerable<MeshInstance3D> parts)
    {
        bool ground = _world.GetNodeOrNull("Ground") is { } map && map.IsAncestorOf(root);
        bool large = ground && parts.Any(p => p.Mesh.GetAabb().Size.Length() > LargePiece);
        float size = large ? Mathf.Max(BlockSize, TileSize * .5f) : BlockSize;
        // A tree's Visual carries its random size; ignoring it lets every tree of a variant share blocks.
        if (root.Name == "Visual" && root.HasMeta(Done)) return size;
        Vector3 scale = root.GlobalTransform.Basis.Scale;
        return size / Mathf.Max(.0001f, (scale.X + scale.Y + scale.Z) / 3);
    }

    private void Convert(Node3D root, List<MeshInstance3D> parts)
    {
        float voxel = VoxelFor(root, parts);
        Transform3D rootInverse = root.GlobalTransform.AffineInverse();
        var relative = parts.Select(p => rootInverse * p.GlobalTransform).ToArray();
        // A piece that is its own model (a wall, a stump) starts its block rows at its own bottom.
        if (parts.Count == 1 && parts[0] == root) relative[0] = FromBottom(parts[0].Mesh);
        foreach (MeshInstance3D part in parts) part.SetMeta(Done, true);
        var signature = new StringBuilder(voxel.ToString("F4", CultureInfo.InvariantCulture));
        for (int i = 0; i < parts.Count; i++)
            signature.Append('|').Append(Describe(parts[i].Mesh)).Append(Round(relative[i]));
        string key = signature.ToString();
        if (!_models.TryGetValue(key, out Model model))
        {
            var data = parts.Select((p, i) => BlockVoxelizer.Extract(p.Mesh, relative[i], voxel)).ToArray();
            model = new Model
            {
                Materials = data.Select(d => d.Surfaces.Select(s => Matte(s.Material)).ToArray()).ToArray(),
                Work = Task.Run(() => BlockVoxelizer.Compute(data, voxel))
            };
            _models[key] = model;
            _working.Add(model);
        }
        if (model.Meshes != null) Apply(parts.ToArray(), model.Meshes);
        else model.Waiting.Add(parts.ToArray());
    }

    private void Finish()
    {
        ulong start = Time.GetTicksUsec();
        for (int i = _working.Count - 1; i >= 0; i--)
        {
            Model model = _working[i];
            if (!model.Work.IsCompleted) continue;
            if (Time.GetTicksUsec() - start > FrameBudgetUsec) break;
            _working.RemoveAt(i);
            if (model.Work.IsFaulted)
            {
                GD.PushWarning($"BlockLook: {model.Work.Exception?.InnerException?.Message}");
                model.Waiting.Clear();
                continue;
            }
            BlockVoxelizer.Arrays[][] result = model.Work.Result;
            model.Meshes = new Mesh[result.Length];
            for (int p = 0; p < result.Length; p++)
            {
                var mesh = BlockVoxelizer.Assemble(result[p], model.Materials[p]);
                mesh.SetMeta(Done, true);
                model.Meshes[p] = mesh;
            }
            foreach (MeshInstance3D[] parts in model.Waiting) Apply(parts, model.Meshes);
            model.Waiting.Clear();
        }
    }

    private static void Apply(MeshInstance3D[] parts, Mesh[] meshes)
    {
        for (int i = 0; i < parts.Length; i++)
        {
            MeshInstance3D part = parts[i];
            if (!IsInstanceValid(part)) continue;
            part.Mesh = meshes[i];
            if (part.MaterialOverride != null) part.MaterialOverride = Matte(part.MaterialOverride);
            for (int s = 0; s < meshes[i].GetSurfaceCount(); s++)
                if (part.GetSurfaceOverrideMaterial(s) is { } surfaceOverride)
                    part.SetSurfaceOverrideMaterial(s, Matte(surfaceOverride));
        }
    }

    private static readonly Dictionary<ulong, Mesh> MultiMeshes = new();

    private static void ConvertMulti(MultiMeshInstance3D multi)
    {
        multi.SetMeta(Done, true);
        Mesh source = multi.Multimesh.Mesh;
        if (source.HasMeta(Done)) return;
        if (!MultiMeshes.TryGetValue(source.GetInstanceId(), out Mesh blocks))
        {
            for (int s = 0; s < source.GetSurfaceCount(); s++)
                if (!Solid(multi.MaterialOverride ?? source.SurfaceGetMaterial(s))) return;
            if (source is ArrayMesh array && Enumerable.Range(0, array.GetSurfaceCount()).Any(s => array.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles)) return;
            // Props are few and small; convert them here rather than wait a frame. Each prop part is
            // its own MultiMesh, so parts cannot share a grid; starting rows at each part's bottom keeps
            // a thin band (a drum's rim) one block tall instead of two, below the drum's lid.
            var part = BlockVoxelizer.Extract(source, FromBottom(source), BlockSize);
            blocks = BlockVoxelizer.Assemble(BlockVoxelizer.Compute(new[] { part }, BlockSize)[0],
                part.Surfaces.Select(s => Matte(s.Material)).ToArray());
            blocks.SetMeta(Done, true);
            MultiMeshes[source.GetInstanceId()] = blocks;
        }
        multi.Multimesh.Mesh = blocks;
    }

    private static Transform3D FromBottom(Mesh mesh) => new(Basis.Identity, new Vector3(0, -mesh.GetAabb().Position.Y, 0));

    private static string Describe(Mesh mesh)
    {
        var text = new StringBuilder(mesh.GetType().Name).Append(mesh.GetAabb().ToString());
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            text.Append(',').Append(mesh.SurfaceGetMaterial(s)?.GetInstanceId() ?? 0);
            if (mesh is ArrayMesh array) text.Append(':').Append(array.SurfaceGetArrayLen(s));
        }
        return text.ToString();
    }

    private static string Round(Transform3D t) => string.Join(",", new[]
    {
        t.Basis.X.X, t.Basis.X.Y, t.Basis.X.Z, t.Basis.Y.X, t.Basis.Y.Y, t.Basis.Y.Z,
        t.Basis.Z.X, t.Basis.Z.Y, t.Basis.Z.Z, t.Origin.X, t.Origin.Y, t.Origin.Z
    }.Select(v => MathF.Round(v, 3).ToString(CultureInfo.InvariantCulture)));

    // Polished metal on a flat block face catches the light all at once and washes the face out, so
    // shiny materials get rougher copies. Team-tinted materials stay: TeamMaterials recolours them.
    private static readonly Dictionary<ulong, Material> MatteCopies = new();

    private static Material Matte(Material material)
    {
        if (material is not BaseMaterial3D source || (source.Roughness >= .55f && source.Metallic <= .5f) ||
            source.ResourceName is "team_cloth" or "team_enamel" or "banner" or "roof_light" or "roof_mid" or "roof") return material;
        if (!MatteCopies.TryGetValue(source.GetInstanceId(), out Material copy))
        {
            var matte = (BaseMaterial3D)source.Duplicate();
            matte.Roughness = Mathf.Max(source.Roughness, .55f);
            matte.Metallic = Mathf.Min(source.Metallic, .5f);
            MatteCopies[source.GetInstanceId()] = copy = matte;
        }
        return copy;
    }
}
