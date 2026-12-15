using Godot;
using System;
using System.Collections.Generic;

// Block graphics ground (docs/art-direction.md#블록-그래픽). The terrain keeps its mesh, collision and
// overlays; only its look changes to one colour per tile (maps/materials/BlockGround.gdshader):
// - grass, earth, coal and cinder take the ground shader's own colour, rendered once from above;
// - lane and plaza paving are laid again as tile bricks (lanes in running bond, the plaza in rings);
// - the lane track gets real sleepers and rails as raised blocks, like a narrow-gauge railway.
// Presentation only; the server's road cells decide nothing here.
public partial class BlockGround : Node
{
    private const uint BakeLayer = 1u << 19;
    private const int BakePixels = 2; // per tile; the ground shader fades its fine detail at this size
    // Track layout from Ground.gdshader (GAUGE, TRACK_HALF, SLEEPER_STEP and the sleeper's size).
    private const float Gauge = 1f, TrackHalf = 1.35f, SleeperStep = .8f, SleeperHalfWidth = .12f, SleeperHalfLength = .9f;
    private const float SleeperTop = .035f, RailTop = .07f;
    private const float PlazaCourse = .4f, RedBrickShare = .04f;
    // Art direction palette: scorched timber and bright steel.
    private static readonly Color Timber = new("5A4232"), Steel = new("8F979C");

    private MeshInstance3D _surface, _track;
    private bool _building;

    public float TileSize { get; set; } = BlockLook.TileSize;

    // Called every frame with the current terrain; a new map (resync) is converted again.
    public void Track(MeshInstance3D surface)
    {
        if (surface == null || surface == _surface || _building) return;
        _surface = surface;
        Build(surface);
    }

    private async void Build(MeshInstance3D surface)
    {
        if (surface.Mesh?.SurfaceGetMaterial(0) is not ShaderMaterial ground) return;
        _building = true;
        try
        {
            Vector2 origin = ground.GetShaderParameter("map_origin").AsVector2();
            Vector2 size = ground.GetShaderParameter("map_size").AsVector2();
            if (size.X <= 0 || size.Y <= 0) return;
            int width = Mathf.CeilToInt(size.X / TileSize), depth = Mathf.CeilToInt(size.Y / TileSize);
            Image bake = await Bake(surface, origin, width, depth);
            if (bake == null || !IsInstanceValid(surface)) return;
            // Painting reads every tile of a big map, so it runs on a worker thread over plain copies.
            var source = new Source
            {
                Bake = Pixels.From(bake), Road = Pixels.From(ground.GetShaderParameter("road_mask").As<Texture2D>()?.GetImage()),
                Surface = Pixels.From(ground.GetShaderParameter("surface_mask").As<Texture2D>()?.GetImage()),
                Lane = ground.GetShaderParameter("lane_points").AsVector2Array(), Origin = origin, Size = size,
                Width = width, Depth = depth, Tile = TileSize
            };
            (byte[] rgb, Dictionary<Vector2I, Raised> raised) = await System.Threading.Tasks.Task.Run(() => Paint(source));
            if (!IsInstanceValid(surface) || !IsInsideTree()) return;
            var tiles = Image.CreateFromData(width, depth, false, Image.Format.Rgb8, rgb);
            var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://maps/materials/BlockGround.gdshader") };
            material.SetShaderParameter("tiles", ImageTexture.CreateFromImage(tiles));
            material.SetShaderParameter("map_origin", origin);
            material.SetShaderParameter("tile_size", TileSize);
            material.SetShaderParameter("map_size", size);
            material.SetShaderParameter("felled_mask", ground.GetShaderParameter("felled_mask"));
            surface.MaterialOverride = material;
            if (IsInstanceValid(_track)) _track.QueueFree();
            _track = TrackBlocks(raised, origin);
            surface.GetParent().AddChild(_track);
        }
        finally { _building = false; }
    }

    // The ground shader's albedo from straight above, BakePixels per tile, without light or tone mapping.
    private async System.Threading.Tasks.Task<Image> Bake(MeshInstance3D surface, Vector2 origin, int width, int depth)
    {
        var viewport = new SubViewport
        {
            Size = new Vector2I(width * BakePixels, depth * BakePixels), TransparentBg = true, Msaa3D = Viewport.Msaa.Disabled,
            DebugDraw = Viewport.DebugDrawEnum.Unshaded, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            World3D = surface.GetWorld3D()
        };
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = depth * TileSize, KeepAspect = Camera3D.KeepAspectEnum.Height,
            CullMask = BakeLayer, Near = .1f, Far = 200,
            Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, TonemapMode = Godot.Environment.ToneMapper.Linear }
        };
        viewport.AddChild(camera);
        AddChild(viewport);
        Vector3 center = surface.GlobalTransform * new Vector3(origin.X + width * TileSize / 2, 0, origin.Y + depth * TileSize / 2);
        camera.GlobalTransform = new Transform3D(Basis.FromEuler(new Vector3(-Mathf.Pi / 2, 0, 0)), center + Vector3.Up * 50);
        surface.Layers |= BakeLayer;
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = viewport.GetTexture().GetImage();
        if (IsInstanceValid(surface)) surface.Layers &= ~BakeLayer;
        viewport.QueueFree();
        return image;
    }

    private enum Kind { Ground, Lane, Track, Plaza }

    // A raised track block on the half-tile grid: its top and colour.
    private readonly record struct Raised(float Top, bool Steel, Color Color);

    private sealed class Source
    {
        public Pixels Bake, Road, Surface;
        public Vector2[] Lane;
        public Vector2 Origin, Size;
        public int Width, Depth;
        public float Tile;
    }

    // An image's RGBA8 bytes, readable off the main thread.
    private sealed class Pixels
    {
        private byte[] _data;
        public int Width, Height;

        public static Pixels From(Image image)
        {
            if (image == null || image.IsEmpty()) return null;
            if (image.IsCompressed()) image.Decompress();
            if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
            return new Pixels { _data = image.GetData(), Width = image.GetWidth(), Height = image.GetHeight() };
        }

        public Color Get(int x, int y)
        {
            int i = (y * Width + x) * 4;
            return new Color(_data[i] / 255f, _data[i + 1] / 255f, _data[i + 2] / 255f, _data[i + 3] / 255f);
        }

        // Bilinear, as the ground shader's filter_linear masks.
        public Color Sample(Vector2 uv)
        {
            float fx = Mathf.Clamp(uv.X * Width - .5f, 0, Width - 1), fz = Mathf.Clamp(uv.Y * Height - .5f, 0, Height - 1);
            int x0 = (int)fx, z0 = (int)fz, x1 = Mathf.Min(x0 + 1, Width - 1), z1 = Mathf.Min(z0 + 1, Height - 1);
            float tx = fx - x0, tz = fz - z0;
            return Get(x0, z0).Lerp(Get(x1, z0), tx).Lerp(Get(x0, z1).Lerp(Get(x1, z1), tx), tz);
        }
    }

    private static (byte[] Rgb, Dictionary<Vector2I, Raised> Raised) Paint(Source source)
    {
        Pixels bake = source.Bake, road = source.Road, surface = source.Surface;
        Vector2[] lane = source.Lane;
        Vector2 origin = source.Origin;
        int width = source.Width, depth = source.Depth;
        float tile = source.Tile;
        var kinds = new Kind[width, depth];
        var colors = new Color[width, depth];
        var sums = new Dictionary<Kind, (Color Sum, int Count)>();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < depth; z++)
            {
                Color sum = new(0, 0, 0, 0);
                for (int px = 0; px < BakePixels; px++)
                    for (int pz = 0; pz < BakePixels; pz++)
                        sum += bake.Get(Mathf.Min(x * BakePixels + px, bake.Width - 1), Mathf.Min(z * BakePixels + pz, bake.Height - 1));
                colors[x, z] = sum / (BakePixels * BakePixels);
                Vector2 p = origin + new Vector2(x + .5f, z + .5f) * tile;
                Vector2 uv = (p - origin) / source.Size;
                Kind kind = Kind.Ground;
                if (road != null && surface != null && road.Sample(uv).R > .5f)
                {
                    Color paving = surface.Sample(uv);
                    if (paving.B > .5f) kind = Kind.Plaza;
                    else if (paving.R > .5f && lane.Length > 1) kind = LaneFrame(lane, p).X < TrackHalf ? Kind.Track : Kind.Lane;
                }
                kinds[x, z] = kind;
                if (kind == Kind.Ground || colors[x, z].A < .5f) continue;
                sums.TryGetValue(kind, out var entry);
                sums[kind] = (entry.Sum + colors[x, z], entry.Count + 1);
            }
        // One base colour per paving, from the shader's own average, so grading and haze still match.
        Color Base(Kind kind) => sums.TryGetValue(kind, out var e) && e.Count > 0 ? e.Sum / e.Count : new Color(.5f, .47f, .42f);
        Color laneBrick = Base(Kind.Lane).Lightened(.04f), cinder = Base(Kind.Track), plazaBrick = Base(Kind.Plaza).Lightened(.04f);

        var rgb = new byte[width * depth * 3];
        var raised = new Dictionary<Vector2I, Raised>();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < depth; z++)
            {
                Vector2 p = origin + new Vector2(x + .5f, z + .5f) * tile;
                Color color;
                switch (kinds[x, z])
                {
                    case Kind.Lane:
                        // Running bond: bricks two tiles long, every other course shifted by one tile.
                        color = Brick(laneBrick, Mathf.FloorToInt((x + (z & 1)) / 2f), z, 7);
                        break;
                    case Kind.Plaza:
                        color = PlazaBrick(plazaBrick, p);
                        break;
                    case Kind.Track:
                        color = Shade(cinder, x, z, .08f);
                        LayTrack(lane, origin, tile, x, z, raised);
                        break;
                    default:
                        color = Shade(colors[x, z], x, z, .1f);
                        break;
                }
                int i = (z * width + x) * 3;
                rgb[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(color.R * 255), 0, 255);
                rgb[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(color.G * 255), 0, 255);
                rgb[i + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(color.B * 255), 0, 255);
            }
        return (rgb, raised);
    }

    private static Color Brick(Color baseColor, int brickX, int brickZ, int salt)
    {
        float tone = Hash(brickX * 3 + salt, brickZ);
        // Half the tone spread of the smooth paving's old look: the pattern stays quieter than the units.
        Color color = baseColor * (.95f + tone * .09f);
        if (Hash(brickX + 101, brickZ * 7 + salt) < RedBrickShare) color *= new Color(1.05f, .95f, .93f);
        return color;
    }

    // Concentric brick courses with a darker band every fifth ring, as on the smooth plaza.
    private static Color PlazaBrick(Color baseColor, Vector2 p)
    {
        float radius = p.Length();
        int ring = Mathf.FloorToInt(radius / PlazaCourse);
        int count = Mathf.Max(6, Mathf.FloorToInt(Mathf.Tau * (ring + .5f) * PlazaCourse / .8f));
        float around = (Mathf.Atan2(p.Y, p.X) / Mathf.Tau + .5f) * count + (ring & 1) * .5f;
        Color color = Brick(baseColor, Mathf.FloorToInt(around), ring, 13);
        return ring % 5 == 4 ? color * new Color(.9f, .88f, .88f) : color;
    }

    private static Color Shade(Color color, int x, int z, float amount)
    {
        float tone = 1 + (Hash(x, z) - .5f) * amount;
        return new Color(color.R * tone, color.G * tone, color.B * tone);
    }

    // Ground.gdshader lane_frame: distance from the nearer lane's centre line and the run along it.
    // The bottom lane mirrors the top one.
    private static Vector2 LaneFrame(Vector2[] points, Vector2 p) => LaneFrame(points, p, out _);

    private static Vector2 LaneFrame(Vector2[] points, Vector2 p, out Vector2 direction)
    {
        var q = new Vector2(p.X, -Mathf.Abs(p.Y));
        float best = float.MaxValue, along = 0, run = 0;
        direction = Vector2.Right;
        for (int i = 0; i + 1 < points.Length; i++)
        {
            Vector2 a = points[i], ab = points[i + 1] - a;
            float length = ab.Length();
            if (length <= 0) continue;
            float t = Mathf.Clamp((q - a).Dot(ab) / (length * length), 0, 1);
            float d = (q - a - ab * t).Length();
            if (d < best) { best = d; along = run + t * length; direction = ab / length; }
            run += length;
        }
        return new Vector2(best, along);
    }

    // Rails and sleepers on a half-tile grid, near the models' block size, so they still read on a
    // curve. A rail is one block wide however the lane turns (the |x|+|z| width keeps a diagonal
    // joined at the edges); a sleeper has one colour so it reads as one piece of timber.
    private static void LayTrack(Vector2[] lane, Vector2 origin, float tile, int x, int z, Dictionary<Vector2I, Raised> raised)
    {
        float cell = tile / 2;
        for (int sx = 0; sx < 2; sx++)
            for (int sz = 0; sz < 2; sz++)
            {
                var key = new Vector2I(x * 2 + sx, z * 2 + sz);
                Vector2 q = origin + new Vector2(key.X + .5f, key.Y + .5f) * cell;
                Vector2 frame = LaneFrame(lane, q, out Vector2 direction);
                float railWidth = cell * .5f * (Mathf.Abs(direction.X) + Mathf.Abs(direction.Y));
                if (Mathf.Abs(frame.X - Gauge * .5f) <= railWidth)
                {
                    raised[key] = new Raised(RailTop, true, Steel);
                    continue;
                }
                float phase = Mathf.Abs(Mathf.PosMod(frame.Y / SleeperStep, 1f) - .5f) * SleeperStep;
                if (phase < SleeperHalfWidth && frame.X < SleeperHalfLength)
                {
                    int sleeper = Mathf.FloorToInt(frame.Y / SleeperStep);
                    raised[key] = new Raised(SleeperTop, false, (Timber * (.9f + Hash(sleeper, q.Y > 0 ? 1 : 0) * .2f)) with { A = 1 });
                }
            }
    }

    // One mesh for every raised block. Along each row, blocks of the same top and colour share one
    // top face and one long side, which keeps the track to a few thousand quads.
    private MeshInstance3D TrackBlocks(Dictionary<Vector2I, Raised> raised, Vector2 origin)
    {
        float cell = TileSize / 2;
        var wood = new SurfaceTool();
        var steel = new SurfaceTool();
        wood.Begin(Mesh.PrimitiveType.Triangles);
        steel.Begin(Mesh.PrimitiveType.Triangles);
        bool anyWood = false, anySteel = false;
        float TopAt(Vector2I key) => raised.TryGetValue(key, out Raised r) ? r.Top : 0;
        var keys = new List<Vector2I>(raised.Keys);
        keys.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        for (int i = 0; i < keys.Count;)
        {
            Vector2I start = keys[i];
            Raised block = raised[start];
            int end = i;
            while (end + 1 < keys.Count && keys[end + 1] == keys[end] + Vector2I.Right && raised[keys[end + 1]] == block) end++;
            int length = end - i + 1;
            SurfaceTool tool = block.Steel ? steel : wood;
            if (block.Steel) anySteel = true; else anyWood = true;
            float x0 = origin.X + start.X * cell, x1 = x0 + length * cell, z0 = origin.Y + start.Y * cell, z1 = z0 + cell, top = block.Top;
            Color side = block.Color.Darkened(.12f);
            Quad(tool, new(x0, top, z0), new(x1, top, z0), new(x1, top, z1), new(x0, top, z1), Vector3.Up, block.Color);
            if (TopAt(start + Vector2I.Left) < top) Quad(tool, new(x0, 0, z0), new(x0, top, z0), new(x0, top, z1), new(x0, 0, z1), Vector3.Left, side);
            if (TopAt(keys[end] + Vector2I.Right) < top) Quad(tool, new(x1, 0, z0), new(x1, top, z0), new(x1, top, z1), new(x1, 0, z1), Vector3.Right, side);
            // Long sides: split where the neighbouring row is as tall.
            foreach ((Vector2I facing, float z, Vector3 normal) in new[] { (Vector2I.Up, z0, Vector3.Forward), (Vector2I.Down, z1, Vector3.Back) })
            {
                int run = -1;
                for (int k = 0; k <= length; k++)
                {
                    bool open = k < length && TopAt(start + new Vector2I(k, 0) + facing) < top;
                    if (open && run < 0) run = k;
                    if (!open && run >= 0)
                    {
                        float a = x0 + run * cell, b = x0 + k * cell;
                        Quad(tool, new(a, 0, z), new(a, top, z), new(b, top, z), new(b, 0, z), normal, side);
                        run = -1;
                    }
                }
            }
            i = end + 1;
        }
        var mesh = new ArrayMesh();
        if (anyWood)
        {
            wood.SetMaterial(new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .9f });
            wood.Commit(mesh);
        }
        if (anySteel)
        {
            steel.SetMaterial(new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .5f, Metallic = .45f });
            steel.Commit(mesh);
        }
        mesh.SetMeta("block_look", true);
        var node = new MeshInstance3D { Name = "BlockTrack", Mesh = mesh };
        node.SetMeta("block_look", true);
        return node;
    }

    // Wound clockwise seen from outside (Godot's front face).
    private static void Quad(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color color)
    {
        if ((b - a).Cross(c - a).Dot(outward) > 0) (b, d) = (d, b);
        tool.SetColor(color);
        tool.SetNormal(outward);
        foreach (Vector3 v in new[] { a, b, c, a, c, d }) tool.AddVertex(v);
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
