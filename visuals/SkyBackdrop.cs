using Godot;
using System;

// The sky around the floating arena (docs/art-direction.md "하늘"): a sunlit sea of cloud far below,
// a few far-off islands of white stone and gilded domes, and airships drifting past. Presentation
// only; nothing here can be clicked, casts shadows or turns into blocks (both shaders are unshaded).
//
// The camera looks down at the map at a slant, so something deep below shows on screen at the ground
// point the view ray crosses first. Each piece is placed by where it should show (a point beside the
// arena on the ground plane) and how deep it hangs; Place works out its real position from that.
public partial class SkyBackdrop : Node3D
{
    private const float CloudDepth = 70f, CloudPlane = 900f;
    // How much of the camera's pan the cloud pattern follows: clouds pan slower than the ground, so
    // they read as far below it even under the orthographic camera.
    private const float CloudParallax = .45f;
    private const float HazePerUnit = .011f;
    private const float AirshipSpeed = 1.6f, AirshipSpan = 330f;

    // Where each island shows (beside the arena), how deep it hangs, its size and its look.
    private static readonly (Vector2 Shows, float Depth, float Radius, int Seed)[] Islands =
    {
        (new(-52, -62), 26, 9, 1), (new(38, -68), 34, 12, 2), (new(104, -32), 22, 7, 3),
        (new(-106, 18), 30, 10, 4), (new(92, 58), 24, 8, 5), (new(-70, 62), 36, 11, 6),
        (new(-6, -96), 46, 16, 7), (new(128, 22), 40, 13, 8)
    };
    // Airship lanes: where they show across the map, depth, size and direction of travel.
    private static readonly (float ShowsZ, float Depth, float Length, float Direction, float Start)[] Airships =
    {
        (-58, 16, 10, 1, -40), (60, 20, 9, -1, 30), (-84, 28, 12, -1, 90)
    };

    private static readonly Color Stone = new(.8f, .76f, .68f), Gilt = new(.84f, .62f, .24f),
        Rock = new(.36f, .3f, .29f), Paving = new(.6f, .56f, .5f), Slate = new(.24f, .28f, .34f), Soot = new(.24f, .21f, .2f),
        Canvas = new(.76f, .7f, .58f), Banner = new(.6f, .2f, .18f);

    private MeshInstance3D _clouds;
    private ShaderMaterial _cloudMaterial;
    // Share static tint/depth pairs so the skyline does not exhaust the
    // instance uniform buffer needed by units in a busy match.
    private readonly System.Collections.Generic.Dictionary<(Color, float), ShaderMaterial> _silhouettes = new();
    private readonly System.Collections.Generic.List<(Node3D Ship, float Direction)> _ships = new();
    private float _slant = .69f; // ground distance per unit of depth along the view ray

    public override void _Ready()
    {
        if (GetViewport().GetCamera3D() is { } camera)
        {
            Vector3 forward = -camera.GlobalBasis.Z;
            if (forward.Y < -.05f) _slant = new Vector2(forward.X, forward.Z).Length() / -forward.Y;
        }
        _cloudMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://visuals/CloudSea.gdshader") };
        _clouds = new MeshInstance3D
        {
            Name = "CloudSea", Mesh = new PlaneMesh { Size = Vector2.One * CloudPlane },
            MaterialOverride = _cloudMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0, -CloudDepth, 0)
        };
        AddChild(_clouds);
        foreach (var island in Islands) AddChild(Island(island.Shows, island.Depth, island.Radius, island.Seed));
        foreach (var lane in Airships)
        {
            Node3D ship = Airship(lane.Length, Haze(lane.Depth));
            ship.Position = Place(new Vector2(lane.Start, lane.ShowsZ), lane.Depth);
            if (lane.Direction < 0) ship.RotationDegrees = new Vector3(0, 180, 0);
            AddChild(ship);
            _ships.Add((ship, lane.Direction));
        }
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        // The plane stays under the view; the pattern keeps to the world, sliding by the parallax share.
        Vector3 forward = -camera.GlobalBasis.Z;
        if (forward.Y < -.05f)
        {
            Vector3 focus = camera.GlobalPosition + forward * (-camera.GlobalPosition.Y / forward.Y);
            Vector3 below = camera.GlobalPosition + forward * ((-CloudDepth - camera.GlobalPosition.Y) / forward.Y);
            _clouds.GlobalPosition = new Vector3(below.X, -CloudDepth, below.Z);
            _cloudMaterial.SetShaderParameter("drift", new Vector2(focus.X, focus.Z) * CloudParallax);
        }
        foreach (var (ship, direction) in _ships)
        {
            Vector3 p = ship.Position;
            p.X += direction * AirshipSpeed * (float)delta;
            if (p.X > AirshipSpan * .5f) p.X -= AirshipSpan;
            else if (p.X < -AirshipSpan * .5f) p.X += AirshipSpan;
            ship.Position = p;
        }
    }

    private Vector3 Place(Vector2 shows, float depth) => new(shows.X, -depth, shows.Y - depth * _slant);

    private static float Haze(float depth) => 1f - Mathf.Exp(-depth * HazePerUnit);

    // A floating rock with a white-stone quarter on top: towers, one gilded dome, a spire and a stack.
    private Node3D Island(Vector2 shows, float depth, float radius, int seed)
    {
        var random = new RandomNumberGenerator { Seed = (ulong)seed * 7919 };
        float haze = Haze(depth);
        var root = new Node3D { Name = $"Island{seed}", Position = Place(shows, depth), RotationDegrees = new Vector3(0, random.RandfRange(0, 360), 0) };
        // A steep rock band under the rim (it faces the camera on the near side), then the hanging point.
        Part(root, new CylinderMesh { TopRadius = radius, BottomRadius = radius * .82f, Height = radius * .5f, RadialSegments = 7, Rings = 1 },
            new Vector3(0, -radius * .25f, 0), Rock, haze);
        Part(root, new CylinderMesh { TopRadius = radius * .82f, BottomRadius = radius * .12f, Height = radius * 1.1f, RadialSegments = 7, Rings = 1 },
            new Vector3(0, -radius * 1.05f, 0), Rock.Darkened(.15f), haze);
        Part(root, new CylinderMesh { TopRadius = radius * .97f, BottomRadius = radius, Height = .6f, RadialSegments = 7, Rings = 1 },
            new Vector3(0, .3f, 0), Paving, haze);
        int towers = 6 + random.RandiRange(0, 2);
        float tallest = 0;
        Vector3 domeAt = Vector3.Zero;
        for (int i = 0; i < towers; i++)
        {
            float angle = Mathf.Tau * i / towers + random.RandfRange(-.3f, .3f);
            float distance = radius * random.RandfRange(.1f, .68f);
            float width = radius * random.RandfRange(.14f, .26f), height = radius * random.RandfRange(.35f, 1.1f);
            var at = new Vector3(Mathf.Cos(angle) * distance, .6f + height * .5f, Mathf.Sin(angle) * distance);
            float length = width * random.RandfRange(.8f, 1.3f);
            Part(root, new BoxMesh { Size = new Vector3(width, height, length) }, at, Stone, haze);
            // Seen from above a tower is mostly roof: a dark slate pyramid.
            float span = Mathf.Max(width, length);
            var roof = new CylinderMesh { TopRadius = 0, BottomRadius = span * .72f, Height = span * .5f, RadialSegments = 4, Rings = 1 };
            Part(root, roof, at + Vector3.Up * (height + span * .5f) * .5f, Slate, haze, yaw: 45);
            if (height > tallest) { tallest = height; domeAt = at + Vector3.Up * height * .5f; }
        }
        Part(root, new SphereMesh { Radius = radius * .2f, Height = radius * .2f, IsHemisphere = true, RadialSegments = 10, Rings = 4 },
            domeAt, Gilt, haze);
        Part(root, new CylinderMesh { TopRadius = 0, BottomRadius = radius * .06f, Height = radius * .45f, RadialSegments = 5, Rings = 1 },
            domeAt + Vector3.Up * radius * .38f, Gilt, haze);
        Part(root, new CylinderMesh { TopRadius = radius * .05f, BottomRadius = radius * .06f, Height = radius * .8f, RadialSegments = 6, Rings = 1 },
            new Vector3(-radius * .55f, .6f + radius * .4f, radius * .25f), Soot, haze);
        return root;
    }

    // A cigar balloon with a gondola, tail fins and a flag, travelling along its local +X.
    private Node3D Airship(float length, float haze)
    {
        var root = new Node3D { Name = "Airship" };
        Part(root, new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 12, Rings = 6 }, Vector3.Zero, Canvas, haze,
            new Vector3(length, length * .32f, length * .32f));
        Part(root, new BoxMesh { Size = new Vector3(length * .32f, length * .1f, length * .12f) }, new Vector3(0, -length * .21f, 0), Soot, haze);
        Part(root, new BoxMesh { Size = new Vector3(length * .16f, length * .2f, .1f) }, new Vector3(-length * .45f, length * .08f, 0), Banner, haze);
        Part(root, new BoxMesh { Size = new Vector3(length * .16f, .1f, length * .22f) }, new Vector3(-length * .45f, 0, 0), Banner, haze);
        return root;
    }

    private void Part(Node3D root, Mesh mesh, Vector3 position, Color colour, float haze, Vector3? scale = null, float yaw = 0)
    {
        if (!_silhouettes.TryGetValue((colour, haze), out var material))
        {
            material = new ShaderMaterial { Shader = GD.Load<Shader>("res://visuals/SkySilhouette.gdshader") };
            material.SetShaderParameter("body_color", colour);
            material.SetShaderParameter("haze", haze);
            _silhouettes.Add((colour, haze), material);
        }
        var part = new MeshInstance3D
        {
            Mesh = mesh, MaterialOverride = material, Position = position, Scale = scale ?? Vector3.One,
            RotationDegrees = new Vector3(0, yaw, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(part);
    }
}
