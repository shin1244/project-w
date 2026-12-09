using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

// Experiment for the block-look review (not used by the game). Rebuilds every solid model part as
// axis-aligned blocks at runtime and swaps the ground for block tiles, so a preview shows today's art
// as voxels. Parts keep their nodes, materials, overlays and animation; only MeshInstance3D.Mesh changes.
// All parts of one model share the model root's grid, so a resting model reads as one block sculpture;
// when two parts claim the same block the smaller part wins, which keeps buckles, eyes and badges.
// Same-coloured neighbouring faces are merged (greedy meshing), shiny metal gets a matte copy, and
// the team outline switches to VoxelOutline.gdshader, which follows smoothed corner normals.
// Run: open res://previews/VoxelStage.tscn and press F6 (block 0.12, tiles 0.25), or from the command line
// with -- --voxel=0.08 --tile=0.25 [--capture=DIR --frames=12,90].
// User args: --voxel=SIZE (block edge in world units, 0 = today's look), --tile=SIZE (ground block),
// --ground=mode|avg (tile colour: most common colour in the tile, or smoothed average), --bumps,
// --no-outline, --ssao, --stats (print triangle and draw counts).
public partial class VoxelLook : Node
{
    private const uint BakeLayer = 1u << 19;
    private static readonly Vector3I[] Directions =
    {
        Vector3I.Right, Vector3I.Left, Vector3I.Up, Vector3I.Down, Vector3I.Back, Vector3I.Forward
    };

    public float VoxelSize = .12f, TileSize = .25f;
    private bool _ssao, _stats, _noOutline, _bumps;
    private string _ground = "mode";
    private Node3D _world;
    private readonly Dictionary<Node, int> _pending = new();
    private readonly Dictionary<string, Mesh[]> _cache = new();
    private readonly Dictionary<ulong, Mesh> _multiCache = new();
    private bool _terrainStarted;
    private readonly System.Diagnostics.Stopwatch _work = new();
    private int _built;
    private int _frames;

    private struct Cell
    {
        public int Part, Surface;
        public float Rank;
        public Color Sum;
        public int Count;
    }

    public override void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--voxel=")) VoxelSize = float.Parse(arg[8..], CultureInfo.InvariantCulture);
            else if (arg.StartsWith("--tile=")) TileSize = float.Parse(arg[7..], CultureInfo.InvariantCulture);
            else if (arg == "--ssao") _ssao = true;
            else if (arg == "--stats") _stats = true;
            else if (arg == "--no-outline") _noOutline = true;
            else if (arg == "--bumps") _bumps = true;
            else if (arg.StartsWith("--ground=")) _ground = arg[9..];
        }
        _world = GetParent<Node3D>();
        ProcessPriority = 10000;
        if (_ssao && _world.GetNodeOrNull<WorldEnvironment>("WorldEnvironment") is { Environment: { } env })
        {
            env.SsaoEnabled = true;
            env.SsaoRadius = .6f;
            env.SsaoIntensity = 1.6f;
            env.SsaoPower = 1.4f;
        }
        if (VoxelSize <= 0) return;
        GetTree().NodeAdded += Queue;
        foreach (Node node in _world.FindChildren("*", "GeometryInstance3D", true, false)) Queue(node);
    }

    public override void _ExitTree()
    {
        if (VoxelSize > 0) GetTree().NodeAdded -= Queue;
    }

    private void Queue(Node node)
    {
        if (node is MeshInstance3D or MultiMeshInstance3D && _world.IsAncestorOf(node) && !_pending.ContainsKey(node))
            _pending[node] = 0;
    }

    public override void _Process(double delta)
    {
        if (_stats && ++_frames % 30 == 0)
            GD.Print($"VOXEL_STATS frame={_frames} primitives={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} " +
                $"draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} " +
                $"objects={Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)} " +
                $"voxel_ms={_work.Elapsed.TotalMilliseconds:F0} models_built={_built} cached={_cache.Count}");
        if (VoxelSize <= 0) return;
        if (!_terrainStarted && FindTerrain() is { } terrain)
        {
            _terrainStarted = true;
            BuildTiles(terrain);
        }
        if (_pending.Count == 0) return;
        var models = new Dictionary<Node3D, List<MeshInstance3D>>();
        foreach ((Node node, int age) in _pending.ToArray())
        {
            _pending.Remove(node);
            if (!IsInstanceValid(node) || !node.IsInsideTree() || node.HasMeta("voxel")) continue;
            if (IsUnder<Camera3D>(node) || node.Name == "TerrainSurface") continue;
            if (node is MultiMeshInstance3D multi)
            {
                if (multi.Multimesh?.Mesh == null) { if (age < 30) _pending[node] = age + 1; continue; }
                VoxelizeMulti(multi);
                continue;
            }
            var mesh = (MeshInstance3D)node;
            if (mesh.Mesh == null) { if (age < 30) _pending[node] = age + 1; continue; }
            if (!Eligible(mesh)) continue;
            Node3D root = RootOf(mesh);
            if (!models.TryGetValue(root, out var parts)) models[root] = parts = new List<MeshInstance3D>();
            parts.Add(mesh);
        }
        foreach ((Node3D root, var parts) in models) VoxelizeModel(root, parts);
    }

    private static bool IsUnder<T>(Node node) where T : Node
    {
        for (Node p = node.GetParent(); p != null; p = p.GetParent())
            if (p is T) return true;
        return false;
    }

    // The model a part belongs to: the node right under Units, Buildings, Resources or the scene root.
    // Ground pieces (walls, props) each get their own grid.
    private Node3D RootOf(MeshInstance3D mesh)
    {
        Node3D current = mesh;
        while (current.GetParent() is Node3D parent && parent != _world)
        {
            string name = parent.Name;
            if (parent.GetParent() == _world && name is "Units" or "Buildings" or "Resources") return current;
            if (parent.GetParent() == _world && name == "Ground") return mesh;
            current = parent;
        }
        return current;
    }

    private bool InGround(Node node) => _world.GetNodeOrNull("Ground") is { } ground && ground.IsAncestorOf(node);

    // Solid, lit parts only: smoke, flames, glows, rings and markers stay as they are.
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

    private static bool Solid(Material material) => material switch
    {
        null => true,
        BaseMaterial3D standard => standard.Transparency == BaseMaterial3D.TransparencyEnum.Disabled &&
            standard.ShadingMode != BaseMaterial3D.ShadingModeEnum.Unshaded && standard.BlendMode == BaseMaterial3D.BlendModeEnum.Mix,
        ShaderMaterial shader => shader.Shader is { } code && !code.Code.Contains("unshaded") && !code.Code.Contains("blend_") &&
            !code.Code.Contains("ALPHA") && !code.ResourcePath.EndsWith("Ground.gdshader"),
        _ => false
    };

    private void VoxelizeModel(Node3D root, List<MeshInstance3D> parts)
    {
        bool ground = InGround(root);
        float size = ground ? Mathf.Max(VoxelSize, TileSize * .5f) : VoxelSize;
        Transform3D rootInverse = root.GlobalTransform.AffineInverse();
        Vector3 rootScale = root.GlobalTransform.Basis.Scale;
        float voxel = size / Mathf.Max(.0001f, (rootScale.X + rootScale.Y + rootScale.Z) / 3);
        var relative = parts.Select(p => rootInverse * p.GlobalTransform).ToArray();

        var signature = new StringBuilder(voxel.ToString("F4", CultureInfo.InvariantCulture));
        for (int i = 0; i < parts.Count; i++)
            signature.Append('|').Append(Describe(parts[i].Mesh)).Append(Round(relative[i]));
        string key = signature.ToString();
        if (!_cache.TryGetValue(key, out Mesh[] meshes))
        {
            _work.Start();
            meshes = Build(parts.Select(p => p.Mesh).ToArray(), relative, voxel);
            _work.Stop();
            _built++;
            _cache[key] = meshes;
        }
        for (int i = 0; i < parts.Count; i++)
        {
            parts[i].SetMeta("voxel", true);
            parts[i].Mesh = meshes[i];
            parts[i].MaterialOverlay = _noOutline ? null : BlockOutline(parts[i].MaterialOverlay);
            if (parts[i].MaterialOverride != null) parts[i].MaterialOverride = Matte(parts[i].MaterialOverride);
            for (int s = 0; s < parts[i].Mesh.GetSurfaceCount(); s++)
                if (parts[i].GetSurfaceOverrideMaterial(s) is { } surfaceOverride)
                    parts[i].SetSurfaceOverrideMaterial(s, Matte(surfaceOverride));
        }
    }

    private void VoxelizeMulti(MultiMeshInstance3D multi)
    {
        multi.SetMeta("voxel", true);
        Mesh source = multi.Multimesh.Mesh;
        if (source.HasMeta("voxel")) return;
        if (!_multiCache.TryGetValue(source.GetInstanceId(), out Mesh voxel))
        {
            bool solid = true;
            for (int s = 0; s < source.GetSurfaceCount(); s++)
                solid &= Solid(multi.MaterialOverride ?? source.SurfaceGetMaterial(s));
            if (!solid) return;
            voxel = Build(new[] { source }, new[] { Transform3D.Identity }, VoxelSize)[0];
            voxel.SetMeta("voxel", true);
            _multiCache[source.GetInstanceId()] = voxel;
        }
        multi.Multimesh.Mesh = voxel;
    }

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

    // Surface voxelization: sample every triangle densely, mark the block each sample falls in.
    // X and Z blocks are centred on the grid lines, Y blocks start at them, so a model standing on
    // y = 0 still stands on the ground.
    private static Mesh[] Build(Mesh[] sources, Transform3D[] relative, float voxel)
    {
        var cells = new Dictionary<Vector3I, Cell>();
        float epsilon = voxel * .001f;
        for (int p = 0; p < sources.Length; p++)
        {
            Mesh mesh = sources[p];
            Vector3 extent = mesh.GetAabb().Size * relative[p].Basis.Scale;
            float rank = Mathf.Max(extent.X, voxel) * Mathf.Max(extent.Y, voxel) * Mathf.Max(extent.Z, voxel);
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var arrays = mesh.SurfaceGetArrays(s);
                if (arrays.Count <= (int)Mesh.ArrayType.Index || arrays[(int)Mesh.ArrayType.Vertex].VariantType == Variant.Type.Nil) continue;
                Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                Color[] colors = arrays[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.Nil
                    ? null : arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                if (colors != null && colors.Length != vertices.Length) colors = null;
                int[] indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
                    ? Enumerable.Range(0, vertices.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    int ia = indices[t], ib = indices[t + 1], ic = indices[t + 2];
                    Vector3 a = relative[p] * vertices[ia] / voxel, b = relative[p] * vertices[ib] / voxel, c = relative[p] * vertices[ic] / voxel;
                    Color ca = colors?[ia] ?? Colors.White, cb = colors?[ib] ?? Colors.White, cc = colors?[ic] ?? Colors.White;
                    float longest = Mathf.Max((b - a).Length(), Mathf.Max((c - a).Length(), (c - b).Length()));
                    int n = Mathf.Clamp(Mathf.CeilToInt(longest / .45f), 1, 4000);
                    for (int i = 0; i <= n; i++)
                        for (int j = 0; j <= n - i; j++)
                        {
                            float u = (float)i / n, w = (float)j / n;
                            Vector3 point = a + (b - a) * u + (c - a) * w;
                            var cellKey = new Vector3I(Mathf.RoundToInt(point.X), Mathf.FloorToInt(point.Y + epsilon), Mathf.RoundToInt(point.Z));
                            Color color = ca * (1 - u - w) + cb * u + cc * w;
                            if (!cells.TryGetValue(cellKey, out Cell cell) || rank < cell.Rank)
                                cells[cellKey] = new Cell { Part = p, Surface = s, Rank = rank, Sum = color, Count = 1 };
                            else if (cell.Part == p && cell.Surface == s)
                            {
                                cell.Sum += color;
                                cell.Count++;
                                cells[cellKey] = cell;
                            }
                        }
                }
            }
        }

        var owned = new List<(Vector3I Key, Cell Cell)>[sources.Length];
        var occupied = new HashSet<Vector3I>[sources.Length];
        for (int p = 0; p < sources.Length; p++) { owned[p] = new(); occupied[p] = new(); }
        foreach ((Vector3I key, Cell cell) in cells)
        {
            owned[cell.Part].Add((key, cell));
            occupied[cell.Part].Add(key);
        }

        var result = new Mesh[sources.Length];
        for (int p = 0; p < sources.Length; p++)
        {
            Transform3D toLocal = relative[p].AffineInverse();
            int surfaces = sources[p].GetSurfaceCount();
            var tools = new SurfaceTool[surfaces];
            var used = new bool[surfaces];
            for (int s = 0; s < surfaces; s++)
            {
                tools[s] = new SurfaceTool();
                tools[s].Begin(Mesh.PrimitiveType.Triangles);
            }
            // Greedy meshing: per surface, direction and slice, merge neighbouring visible faces of the
            // same colour into one rectangle. Flat-coloured parts then cost about what the source did.
            var faces = new Dictionary<(int Surface, int Direction, int Slice), Dictionary<Vector2I, int>>();
            var quads = new List<Quad>();
            foreach ((Vector3I key, Cell cell) in owned[p])
            {
                int packed = Pack(cell.Sum / cell.Count);
                for (int d = 0; d < Directions.Length; d++)
                {
                    if (occupied[p].Contains(key + Directions[d])) continue;
                    int axis = d / 2;
                    var slot = (cell.Surface, d, key[axis]);
                    if (!faces.TryGetValue(slot, out var plane)) faces[slot] = plane = new Dictionary<Vector2I, int>();
                    plane[new Vector2I(key[(axis + 1) % 3], key[(axis + 2) % 3])] = packed;
                }
            }
            foreach (((int surface, int d, int slice), var plane) in faces)
            {
                int axis = d / 2;
                foreach (Vector2I start in plane.Keys.OrderBy(k => k.Y).ThenBy(k => k.X).ToArray())
                {
                    if (!plane.TryGetValue(start, out int color)) continue;
                    int width = 1, height = 1;
                    while (plane.TryGetValue(start + new Vector2I(width, 0), out int next) && next == color) width++;
                    while (true)
                    {
                        bool row = true;
                        for (int x = 0; x < width && row; x++)
                            row = plane.TryGetValue(start + new Vector2I(x, height), out int next) && next == color;
                        if (!row) break;
                        height++;
                    }
                    for (int y = 0; y < height; y++)
                        for (int x = 0; x < width; x++)
                            plane.Remove(start + new Vector2I(x, y));
                    quads.Add(Rect(surface, toLocal, voxel, axis, Directions[d][axis] > 0, slice, start, width, height, Unpack(color)));
                    used[surface] = true;
                }
            }
            // Smoothed corner normals in CUSTOM0 for the block outline (VoxelOutline.gdshader): the
            // flat face normals would split the outline hull at every step of the blocks.
            var smooth = new Dictionary<Vector3I, Vector3>();
            foreach (Quad quad in quads)
                foreach (Vector3 corner in quad.Corners())
                {
                    Vector3I at = Snap(corner);
                    smooth[at] = smooth.GetValueOrDefault(at) + quad.Normal;
                }
            for (int s = 0; s < surfaces; s++) tools[s].SetCustomFormat(0, SurfaceTool.CustomFormat.RgbFloat);
            foreach (Quad quad in quads)
            {
                SurfaceTool tool = tools[quad.Surface];
                tool.SetColor(quad.Color);
                tool.SetNormal(quad.Normal);
                foreach (Vector3 corner in new[] { quad.A, quad.B, quad.C, quad.A, quad.C, quad.D })
                {
                    Vector3 n = smooth[Snap(corner)].Normalized();
                    tool.SetCustom(0, new Color(n.X, n.Y, n.Z));
                    tool.AddVertex(corner);
                }
            }
            var mesh = new ArrayMesh();
            for (int s = 0; s < surfaces; s++)
            {
                if (!used[s])
                {
                    tools[s].SetNormal(Vector3.Up);
                    tools[s].SetCustom(0, new Color(0, 1, 0));
                    for (int k = 0; k < 3; k++) tools[s].AddVertex(Vector3.Zero);
                }
                tools[s].SetMaterial(Matte(sources[p].SurfaceGetMaterial(s)));
                tools[s].Commit(mesh);
            }
            result[p] = mesh;
        }
        return result;
    }

    private static int Pack(Color c) =>
        (Mathf.Clamp(Mathf.RoundToInt(c.R * 63), 0, 63) << 12) | (Mathf.Clamp(Mathf.RoundToInt(c.G * 63), 0, 63) << 6) |
        Mathf.Clamp(Mathf.RoundToInt(c.B * 63), 0, 63);

    private static Color Unpack(int v) => new(((v >> 12) & 63) / 63f, ((v >> 6) & 63) / 63f, (v & 63) / 63f);

    // Block corner in grid units: X and Z blocks are centred on their index, Y blocks start at it.
    private static float Corner(int axis, int index, bool high) => axis == 1 ? index + (high ? 1 : 0) : index + (high ? .5f : -.5f);

    private readonly record struct Quad(int Surface, Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal, Color Color)
    {
        public Vector3[] Corners() => new[] { A, B, C, D };
    }

    private static Vector3I Snap(Vector3 v) => new(Mathf.RoundToInt(v.X * 4096), Mathf.RoundToInt(v.Y * 4096), Mathf.RoundToInt(v.Z * 4096));

    // One merged face rectangle in the part's own space, wound clockwise from outside (Godot's front face).
    private static Quad Rect(int surface, Transform3D toLocal, float voxel, int axis, bool positive, int slice,
        Vector2I start, int width, int height, Color color)
    {
        int ua = (axis + 1) % 3, va = (axis + 2) % 3;
        float plane = Corner(axis, slice, positive);
        float u0 = Corner(ua, start.X, false), u1 = Corner(ua, start.X + width - 1, true);
        float v0 = Corner(va, start.Y, false), v1 = Corner(va, start.Y + height - 1, true);
        Vector3 Point(float u, float v)
        {
            var point = new Vector3();
            point[axis] = plane;
            point[ua] = u;
            point[va] = v;
            return toLocal * (point * voxel);
        }
        Vector3 a = Point(u0, v0), b = Point(u1, v0), c = Point(u1, v1), d = Point(u0, v1);
        var normal = new Vector3();
        normal[axis] = positive ? 1 : -1;
        Vector3 outward = (toLocal.Basis * normal).Normalized();
        if ((b - a).Cross(c - a).Dot(outward) > 0) (b, d) = (d, b);
        Vector3 faceNormal = -(b - a).Cross(c - a).Normalized();
        if (!faceNormal.IsFinite()) faceNormal = outward;
        return new Quad(surface, a, b, c, d, faceNormal, color);
    }

    // Blocks read as matte toys: polished metal on a flat face catches the light all at once and
    // washes the whole face out, so shiny materials get rougher copies.
    private static readonly Dictionary<ulong, Material> MatteCopies = new();

    private static Material Matte(Material material)
    {
        if (material is not BaseMaterial3D source || (source.Roughness >= .55f && source.Metallic <= .5f)) return material;
        if (!MatteCopies.TryGetValue(source.GetInstanceId(), out Material copy))
        {
            var matte = (BaseMaterial3D)source.Duplicate();
            matte.Roughness = Mathf.Max(source.Roughness, .55f);
            matte.Metallic = Mathf.Min(source.Metallic, .5f);
            MatteCopies[source.GetInstanceId()] = copy = matte;
        }
        return copy;
    }

    private static readonly Dictionary<ulong, ShaderMaterial> OutlineCopies = new();

    // The game's outline material with the same colour and width, reading the smoothed normals.
    private static Material BlockOutline(Material overlay)
    {
        if (overlay is not ShaderMaterial source || source.Shader?.ResourcePath != "res://visuals/ModelOutline.gdshader") return overlay;
        if (!OutlineCopies.TryGetValue(source.GetInstanceId(), out ShaderMaterial copy))
        {
            copy = new ShaderMaterial { Shader = GD.Load<Shader>("res://previews/VoxelOutline.gdshader") };
            copy.SetShaderParameter("outline_color", source.GetShaderParameter("outline_color"));
            copy.SetShaderParameter("width_pixels", source.GetShaderParameter("width_pixels"));
            OutlineCopies[source.GetInstanceId()] = copy;
        }
        return copy;
    }

    // ── Ground tiles ──

    private MeshInstance3D FindTerrain() =>
        _world.GetNodeOrNull("Ground")?.FindChild("TerrainSurface", true, false) as MeshInstance3D;

    // Renders the ground shader once from straight above (albedo only), averages it per tile and
    // builds block tiles in its colours. Grass tiles stand one step above paving, like a kerb.
    private async void BuildTiles(MeshInstance3D surface)
    {
        Aabb box = surface.GlobalTransform * surface.GetAabb();
        float tile = TileSize;
        int width = Mathf.CeilToInt(box.Size.X / tile), depth = Mathf.CeilToInt(box.Size.Z / tile);
        int pixels = Mathf.Clamp(Mathf.FloorToInt(8192f / Mathf.Max(width, depth)), 1, 12);
        var viewport = new SubViewport
        {
            Size = new Vector2I(width * pixels, depth * pixels), TransparentBg = true, Msaa3D = Viewport.Msaa.Disabled,
            DebugDraw = Viewport.DebugDrawEnum.Unshaded, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            World3D = _world.GetWorld3D()
        };
        var environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, TonemapMode = Godot.Environment.ToneMapper.Linear };
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = depth * tile, KeepAspect = Camera3D.KeepAspectEnum.Height,
            CullMask = BakeLayer, Environment = environment, Near = .1f, Far = 200
        };
        viewport.AddChild(camera);
        AddChild(viewport);
        camera.GlobalTransform = new Transform3D(Basis.FromEuler(new Vector3(-Mathf.Pi / 2, 0, 0)),
            new Vector3(box.Position.X + width * tile / 2, box.End.Y + 50, box.Position.Z + depth * tile / 2));
        surface.Layers |= BakeLayer;
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = viewport.GetTexture().GetImage();
        surface.Layers &= ~BakeLayer;
        viewport.QueueFree();

        float baseY = box.End.Y, step = Mathf.Min(.12f, tile * .3f);
        var top = new Color[width, depth];
        var height = new float[width, depth];
        var present = new bool[width, depth];
        var average = new Color[width, depth];
        for (int x = 0; x < width; x++)
            for (int z = 0; z < depth; z++)
            {
                // "mode": the most common colour in the middle of the tile (one brick's colour).
                // "avg": the whole tile's average, then smoothed with its neighbours below, so brick and
                // mortar do not alias into a maze; each tile then gets its own small shade.
                var buckets = new Dictionary<int, (Color Sum, int Count)>();
                int inset = _ground == "mode" && pixels >= 4 ? pixels / 4 : 0;
                for (int px = inset; px < pixels - inset; px++)
                    for (int pz = inset; pz < pixels - inset; pz++)
                    {
                        Color c = image.GetPixel(x * pixels + px, z * pixels + pz);
                        if (c.A < .5f) continue;
                        int bucket = _ground == "mode" ? (Mathf.RoundToInt(c.R * 15) << 8) | (Mathf.RoundToInt(c.G * 15) << 4) | Mathf.RoundToInt(c.B * 15) : 0;
                        buckets.TryGetValue(bucket, out var entry);
                        buckets[bucket] = (entry.Sum + c, entry.Count + 1);
                    }
                if (buckets.Count == 0 || (_ground != "mode" && buckets[0].Count * 2 < pixels * pixels)) continue;
                var best = buckets.Values.MaxBy(b => b.Count);
                present[x, z] = true;
                average[x, z] = best.Sum / best.Count;
            }
        for (int x = 0; x < width; x++)
            for (int z = 0; z < depth; z++)
            {
                if (!present[x, z]) continue;
                Color color = average[x, z];
                if (_ground != "mode")
                {
                    Color sum = average[x, z] * 2;
                    float weight = 2;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int nx = x + dx, nz = z + dz;
                            if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= width || nz >= depth || !present[nx, nz]) continue;
                            sum += average[nx, nz];
                            weight++;
                        }
                    color = sum / weight;
                }
                float jitter = 1 + (Hash(x, z) - .5f) * .14f;
                color = new Color(color.R * jitter, color.G * jitter, color.B * jitter, 1);
                bool grass = color.G > color.R * 1.08f && color.G > color.B * 1.2f;
                top[x, z] = color;
                float bump = Hash(z * 7 + 3, x * 13 + 1);
                height[x, z] = baseY + (grass ? step : _bumps && bump < .3f ? step * .25f : 0);
            }

        var material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .95f };
        var tiles = new Node3D { Name = "VoxelTiles" };
        surface.GetParent().AddChild(tiles);
        const int chunk = 48;
        int triangles = 0;
        for (int cx = 0; cx < width; cx += chunk)
            for (int cz = 0; cz < depth; cz += chunk)
            {
                var tool = new SurfaceTool();
                tool.Begin(Mesh.PrimitiveType.Triangles);
                bool any = false;
                for (int x = cx; x < Mathf.Min(width, cx + chunk); x++)
                    for (int z = cz; z < Mathf.Min(depth, cz + chunk); z++)
                    {
                        if (!present[x, z]) continue;
                        any = true;
                        float h = height[x, z];
                        Vector3 low = new(box.Position.X + x * tile, 0, box.Position.Z + z * tile);
                        TileFace(tool, low, tile, h, h, Vector3I.Up, top[x, z]);
                        triangles += 2;
                        bool kerb = h - baseY > step * .5f;
                        Color side = kerb ? top[x, z].Darkened(.28f) : top[x, z].Darkened(.08f);
                        foreach (Vector3I d in new[] { Vector3I.Right, Vector3I.Left, Vector3I.Back, Vector3I.Forward })
                        {
                            int nx = x + d.X, nz = z + d.Z;
                            float below = nx >= 0 && nz >= 0 && nx < width && nz < depth && present[nx, nz] ? height[nx, nz] : baseY - 4.5f;
                            if (below >= h) continue;
                            TileFace(tool, low, tile, below, h, d, side);
                            triangles += 2;
                        }
                    }
                if (!any) continue;
                tool.SetMaterial(material);
                tiles.AddChild(new MeshInstance3D { Mesh = tool.Commit(), Name = $"Chunk{cx}_{cz}", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
        surface.Visible = false;
        if (surface.GetParent().GetNodeOrNull<MeshInstance3D>("OuterCliffs") is { } cliffs) cliffs.Visible = false;
        GD.Print($"VOXEL_TILES {width}x{depth} tile={tile} triangles={triangles}");
    }

    private static void TileFace(SurfaceTool tool, Vector3 low, float tile, float bottom, float topY, Vector3I direction, Color color)
    {
        Vector3 a, b, c, d;
        float x0 = low.X, x1 = low.X + tile, z0 = low.Z, z1 = low.Z + tile;
        if (direction == Vector3I.Up) { a = new(x0, topY, z0); b = new(x1, topY, z0); c = new(x1, topY, z1); d = new(x0, topY, z1); }
        else if (direction == Vector3I.Right) { a = new(x1, bottom, z0); b = new(x1, topY, z0); c = new(x1, topY, z1); d = new(x1, bottom, z1); }
        else if (direction == Vector3I.Left) { a = new(x0, bottom, z0); b = new(x0, topY, z0); c = new(x0, topY, z1); d = new(x0, bottom, z1); }
        else if (direction == Vector3I.Back) { a = new(x0, bottom, z1); b = new(x0, topY, z1); c = new(x1, topY, z1); d = new(x1, bottom, z1); }
        else { a = new(x0, bottom, z0); b = new(x0, topY, z0); c = new(x1, topY, z0); d = new(x1, bottom, z0); }
        Vector3 outward = direction;
        if ((b - a).Cross(c - a).Dot(outward) > 0) (b, d) = (d, b);
        tool.SetColor(color);
        tool.SetNormal(outward);
        tool.AddVertex(a);
        tool.AddVertex(b);
        tool.AddVertex(c);
        tool.AddVertex(a);
        tool.AddVertex(c);
        tool.AddVertex(d);
    }

    private static float Hash(int x, int z)
    {
        uint h = (uint)x * 0x9E3779B1u ^ (uint)z * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0x2C1B3C6Du;
        h ^= h >> 12;
        return (h & 0xFFFF) / 65535f;
    }
}
