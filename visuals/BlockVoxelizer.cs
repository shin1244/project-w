using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Rebuilds a model's parts out of axis-aligned blocks (docs/art-direction.md#블록-그래픽). All parts of one
// model share the model root's grid, so a resting model reads as one block sculpture. When two parts
// claim the same block, the part that shows on its open faces wins: the one reaching furthest out
// there, or the smaller of two that reach about as far, which keeps buckles, eyes and badges while a
// lid's hidden hoop stays inside. Each part keeps
// its own mesh, so the rig still moves it. Extract reads Godot meshes on the main thread, Compute
// works on plain arrays (any thread), Assemble makes the meshes on the main thread.
public static class BlockVoxelizer
{
    private static readonly Vector3I[] Directions =
    {
        Vector3I.Right, Vector3I.Left, Vector3I.Up, Vector3I.Down, Vector3I.Back, Vector3I.Forward
    };

    public sealed class Surface
    {
        public Vector3[] Vertices = Array.Empty<Vector3>();
        public Color[] Colors;
        public int[] Indices = Array.Empty<int>();
        public Material Material;
    }

    public sealed class Part
    {
        public Surface[] Surfaces;
        public Transform3D Relative; // part space → model root space
        public float Rank;           // bounding volume in root space; the smaller part wins a tie
    }

    // One finished surface: triangles in the part's own space. Custom holds the smoothed corner
    // normal (three floats per vertex) the block outline pushes out along (ModelOutline.gdshader).
    public sealed class Arrays
    {
        public Vector3[] Positions = Array.Empty<Vector3>();
        public Vector3[] Normals = Array.Empty<Vector3>();
        public Color[] Colors = Array.Empty<Color>();
        public float[] Custom = Array.Empty<float>();
    }

    private struct Cell
    {
        public int Part, Surface;
        public float Rank;
        public Color Sum;
        public int Count;
    }

    // One part surface's samples inside a block: their colour and how far they reach in each direction.
    private struct Claim
    {
        public int Part, Surface;
        public Color Sum;
        public int Count;
        public float Reach0, Reach1, Reach2, Reach3, Reach4, Reach5;

        public float Reach(int d) => d switch { 0 => Reach0, 1 => Reach1, 2 => Reach2, 3 => Reach3, 4 => Reach4, _ => Reach5 };

        public void Add(Vector3 point, Color color)
        {
            Sum += color;
            Count++;
            Reach0 = Mathf.Max(Reach0, point.X); Reach1 = Mathf.Max(Reach1, -point.X);
            Reach2 = Mathf.Max(Reach2, point.Y); Reach3 = Mathf.Max(Reach3, -point.Y);
            Reach4 = Mathf.Max(Reach4, point.Z); Reach5 = Mathf.Max(Reach5, -point.Z);
        }
    }

    // Parts within this many blocks of the furthest reach count as level (a badge laid on a plate).
    private const float LevelReach = .1f;

    private readonly record struct Quad(int Surface, Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal, Color Color);

    public static Part Extract(Mesh mesh, Transform3D relative, float voxel)
    {
        var part = new Part { Relative = relative, Surfaces = new Surface[mesh.GetSurfaceCount()] };
        Vector3 extent = mesh.GetAabb().Size * relative.Basis.Scale;
        part.Rank = Mathf.Max(extent.X, voxel) * Mathf.Max(extent.Y, voxel) * Mathf.Max(extent.Z, voxel);
        for (int s = 0; s < part.Surfaces.Length; s++)
        {
            var surface = part.Surfaces[s] = new Surface { Material = mesh.SurfaceGetMaterial(s) };
            if (mesh is ArrayMesh array && array.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) continue;
            var arrays = mesh.SurfaceGetArrays(s);
            if (arrays.Count <= (int)Mesh.ArrayType.Index || arrays[(int)Mesh.ArrayType.Vertex].VariantType == Variant.Type.Nil) continue;
            surface.Vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            if (arrays[(int)Mesh.ArrayType.Color].VariantType != Variant.Type.Nil)
            {
                Color[] colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                if (colors.Length == surface.Vertices.Length) surface.Colors = colors;
            }
            surface.Indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
                ? Enumerable.Range(0, surface.Vertices.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        }
        return part;
    }

    // Surface voxelization: sample every triangle densely and mark the block each sample falls in.
    // X and Z blocks are centred on the grid lines, Y blocks start at them, so a model standing on
    // y = 0 still stands on the ground. Neighbouring visible faces of one colour are merged.
    public static Arrays[][] Compute(Part[] parts, float voxel)
    {
        var claims = new Dictionary<Vector3I, List<Claim>>();
        float epsilon = voxel * .001f;
        for (int p = 0; p < parts.Length; p++)
            for (int s = 0; s < parts[p].Surfaces.Length; s++)
            {
                Surface surface = parts[p].Surfaces[s];
                Vector3[] vertices = surface.Vertices;
                int[] indices = surface.Indices;
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    int ia = indices[t], ib = indices[t + 1], ic = indices[t + 2];
                    if (ia >= vertices.Length || ib >= vertices.Length || ic >= vertices.Length) continue;
                    Vector3 a = parts[p].Relative * vertices[ia] / voxel, b = parts[p].Relative * vertices[ib] / voxel,
                        c = parts[p].Relative * vertices[ic] / voxel;
                    Color ca = surface.Colors?[ia] ?? Colors.White, cb = surface.Colors?[ib] ?? Colors.White,
                        cc = surface.Colors?[ic] ?? Colors.White;
                    float longest = Mathf.Max((b - a).Length(), Mathf.Max((c - a).Length(), (c - b).Length()));
                    int n = Mathf.Clamp(Mathf.CeilToInt(longest / .45f), 1, 2000);
                    for (int i = 0; i <= n; i++)
                        for (int j = 0; j <= n - i; j++)
                        {
                            float u = (float)i / n, w = (float)j / n;
                            Vector3 point = a + (b - a) * u + (c - a) * w;
                            var key = new Vector3I(Mathf.RoundToInt(point.X), Mathf.FloorToInt(point.Y + epsilon), Mathf.RoundToInt(point.Z));
                            Color color = ca * (1 - u - w) + cb * u + cc * w;
                            if (!claims.TryGetValue(key, out var list)) claims[key] = list = new List<Claim>(1);
                            int at = -1;
                            for (int e = 0; e < list.Count && at < 0; e++)
                                if (list[e].Part == p && list[e].Surface == s) at = e;
                            Claim claim = at >= 0 ? list[at] : new Claim
                            {
                                Part = p, Surface = s, Reach0 = float.MinValue, Reach1 = float.MinValue, Reach2 = float.MinValue,
                                Reach3 = float.MinValue, Reach4 = float.MinValue, Reach5 = float.MinValue
                            };
                            claim.Add(point, color);
                            if (at >= 0) list[at] = claim; else list.Add(claim);
                        }
                }
            }

        var cells = new Dictionary<Vector3I, Cell>(claims.Count);
        var wins = new int[8];
        foreach ((Vector3I key, List<Claim> list) in claims)
        {
            int best = 0;
            if (list.Count > 1)
            {
                // Each open face goes to the claim that reaches furthest out there; level claims go
                // to the smaller part. The block goes to the claim with the most open faces.
                if (wins.Length < list.Count) wins = new int[list.Count];
                Array.Clear(wins, 0, list.Count);
                for (int d = 0; d < Directions.Length; d++)
                {
                    if (claims.ContainsKey(key + Directions[d])) continue;
                    float furthest = float.MinValue;
                    foreach (Claim claim in list) furthest = Mathf.Max(furthest, claim.Reach(d));
                    int winner = -1;
                    for (int e = 0; e < list.Count; e++)
                        if (list[e].Reach(d) >= furthest - LevelReach && (winner < 0 || parts[list[e].Part].Rank < parts[list[winner].Part].Rank))
                            winner = e;
                    wins[winner]++;
                }
                for (int e = 1; e < list.Count; e++)
                    if (wins[e] > wins[best] || (wins[e] == wins[best] && parts[list[e].Part].Rank < parts[list[best].Part].Rank))
                        best = e;
            }
            Claim owner = list[best];
            cells[key] = new Cell { Part = owner.Part, Surface = owner.Surface, Rank = parts[owner.Part].Rank, Sum = owner.Sum, Count = owner.Count };
        }

        var owned = new List<(Vector3I Key, Cell Cell)>[parts.Length];
        var occupied = new HashSet<Vector3I>[parts.Length];
        for (int p = 0; p < parts.Length; p++) { owned[p] = new(); occupied[p] = new(); }
        foreach ((Vector3I key, Cell cell) in cells)
        {
            owned[cell.Part].Add((key, cell));
            occupied[cell.Part].Add(key);
        }

        var result = new Arrays[parts.Length][];
        for (int p = 0; p < parts.Length; p++)
        {
            Transform3D toLocal = parts[p].Relative.AffineInverse();
            // Faces between two blocks of the same part are hidden; faces against another part stay,
            // because that part may swing away.
            var faces = new Dictionary<(int Surface, int Direction, int Slice), Dictionary<Vector2I, int>>();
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
            var quads = new List<Quad>();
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
                }
            }
            result[p] = Emit(quads, parts[p].Surfaces.Length);
        }
        return result;
    }

    public static ArrayMesh Assemble(Arrays[] surfaces, Material[] materials)
    {
        var mesh = new ArrayMesh();
        var format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        for (int s = 0; s < surfaces.Length; s++)
        {
            Arrays data = surfaces[s];
            // Every source surface keeps its index (overrides and team colours address surfaces by
            // index), even one that lost all its blocks to smaller parts.
            if (data.Positions.Length == 0)
                data = new Arrays
                {
                    Positions = new Vector3[3], Normals = new[] { Vector3.Up, Vector3.Up, Vector3.Up },
                    Colors = new[] { Colors.White, Colors.White, Colors.White }, Custom = new float[] { 0, 1, 0, 0, 1, 0, 0, 1, 0 }
                };
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = data.Positions;
            arrays[(int)Mesh.ArrayType.Normal] = data.Normals;
            arrays[(int)Mesh.ArrayType.Color] = data.Colors;
            arrays[(int)Mesh.ArrayType.Custom0] = data.Custom;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, format);
            mesh.SurfaceSetMaterial(s, materials[s]);
        }
        return mesh;
    }

    private static Arrays[] Emit(List<Quad> quads, int surfaces)
    {
        var smooth = new Dictionary<Vector3I, Vector3>();
        foreach (Quad quad in quads)
            foreach (Vector3 corner in new[] { quad.A, quad.B, quad.C, quad.D })
            {
                Vector3I at = Snap(corner);
                smooth[at] = smooth.GetValueOrDefault(at) + quad.Normal;
            }
        var result = new Arrays[surfaces];
        for (int s = 0; s < surfaces; s++)
        {
            Quad[] mine = quads.Where(q => q.Surface == s).ToArray();
            var data = result[s] = new Arrays
            {
                Positions = new Vector3[mine.Length * 6], Normals = new Vector3[mine.Length * 6],
                Colors = new Color[mine.Length * 6], Custom = new float[mine.Length * 18]
            };
            int v = 0;
            foreach (Quad quad in mine)
                foreach (Vector3 corner in new[] { quad.A, quad.B, quad.C, quad.A, quad.C, quad.D })
                {
                    Vector3 n = smooth[Snap(corner)].Normalized();
                    data.Positions[v] = corner;
                    data.Normals[v] = quad.Normal;
                    data.Colors[v] = quad.Color;
                    data.Custom[v * 3] = n.X;
                    data.Custom[v * 3 + 1] = n.Y;
                    data.Custom[v * 3 + 2] = n.Z;
                    v++;
                }
        }
        return result;
    }

    private static Vector3I Snap(Vector3 v) => new(Mathf.RoundToInt(v.X * 4096), Mathf.RoundToInt(v.Y * 4096), Mathf.RoundToInt(v.Z * 4096));

    // Alpha travels too: the works kit keeps its finish there (maps/materials/Works.gdshaderinc).
    private static int Pack(Color c) => (Level(c.A) << 18) | (Level(c.R) << 12) | (Level(c.G) << 6) | Level(c.B);

    private static int Level(float value) => Mathf.Clamp(Mathf.RoundToInt(value * 63), 0, 63);

    private static Color Unpack(int v) =>
        new(((v >> 12) & 63) / 63f, ((v >> 6) & 63) / 63f, (v & 63) / 63f, ((v >> 18) & 63) / 63f);

    // Block corner in grid units: X and Z blocks are centred on their index, Y blocks start at it.
    private static float Corner(int axis, int index, bool high) => axis == 1 ? index + (high ? 1 : 0) : index + (high ? .5f : -.5f);

    // One merged face rectangle in the part's own space, wound clockwise seen from outside (Godot's front face).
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
}
