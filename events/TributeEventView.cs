using Godot;
using System;

// One public objective: all animation is cosmetic; the server owns collection and timing.
public partial class TributeEventView : Node3D
{
    public const uint PickLayer = 1u << 4;
    private const float ArcInner = 1.78f, ArcOuter = 1.93f;
    private const int ArcSteps = 64;
    private static readonly Vector3 ArcPosition = new(0, .055f, 0);
    public uint EventId { get; private set; }
    public bool Active => _snapshot?.Active == true;
    public float ChannelProgress => _snapshot?.Progress(_tick) ?? 0;

    private TributeSnapshot _snapshot;
    private uint _tick, _localTeam;
    private Area3D _pickArea;
    private MeshInstance3D _progress;
    private StandardMaterial3D _progressMaterial;
    private int _arcSteps = -1;
    private static readonly Color Amber = new("e5bc69");

    public override void _Ready()
    {
        // Flat strips use only a few hundred triangles and do not cast extra shadows.
        AddMesh("NeutralHalo", RingMesh(1.67f, 1.73f, 64), Unlit(new Color("a08b63")),
            new Vector3(0, .045f, 0), false);
        _progressMaterial = Unlit(Amber);
        _progress = AddMesh("ChannelArc", RingMesh(ArcInner, ArcOuter, 0), _progressMaterial,
            ArcPosition, false);
        _progress.Visible = false;

        // A pale boulder veined with gold, chocked on a low concrete base; nothing floats.
        AddKit("OreCradle", Vector3.Zero, 1f);
        AddKit("Ore", new Vector3(0, .2f, 0), 1f);

        _pickArea = new Area3D
        {
            Name = "TributePickArea", CollisionLayer = 0, CollisionMask = 0,
            Monitoring = false, Monitorable = false, InputRayPickable = false
        };
        _pickArea.AddChild(new CollisionShape3D
        {
            Name = "PickShape", Position = new Vector3(0, 1.3f, 0),
            Shape = new CylinderShape3D { Radius = 1.6f, Height = 2.6f }
        });
        AddChild(_pickArea);
        Visible = Active;
        Refresh();
    }

    public void Apply(TributeSnapshot snapshot, uint currentTick, uint localTeam)
    {
        // The server ends a channel without a reason. While the stone stays up it was interrupted
        // (completion takes the stone away), so the arc on screen breaks instead of just vanishing.
        if (_snapshot is { Channeling: true } previous && snapshot.Active && snapshot.EventId == previous.EventId &&
            (snapshot.CapturerId != previous.CapturerId || snapshot.ChannelStartTick != previous.ChannelStartTick) &&
            _progress is { Visible: true })
            TributeChannelBreak.Spawn(this, ArcPosition, ArcInner, ArcOuter, _arcSteps, ArcSteps, _progressMaterial.AlbedoColor);
        _snapshot = snapshot;
        _tick = currentTick;
        _localTeam = localTeam;
        EventId = snapshot.EventId;
        Position = snapshot.Position;
        Visible = snapshot.Active;
        Refresh();
    }

    public void SetTick(uint tick)
    {
        _tick = tick;
        Refresh();
    }

    public void Reset()
    {
        _snapshot = null; EventId = 0; _tick = 0;
        Visible = false;
        foreach (Node child in GetChildren()) if (child is TributeChannelBreak) child.QueueFree();
        Refresh();
    }

    private void Refresh()
    {
        if (_pickArea == null) return;
        _pickArea.CollisionLayer = Active ? PickLayer : 0;
        if (!Active) { _progress.Visible = false; return; }
        bool channeling = _snapshot.Channeling;
        Color color = channeling ? TeamColor(_snapshot.CapturerTeam) : Amber;
        _progressMaterial.AlbedoColor = color;
        _progress.Visible = channeling;
        int steps = channeling ? Math.Clamp((int)Math.Ceiling(ChannelProgress * ArcSteps), 0, ArcSteps) : 0;
        if (steps != _arcSteps)
        {
            _arcSteps = steps;
            _progress.Mesh = RingMesh(ArcInner, ArcOuter, steps);
        }
    }

    private Color TeamColor(uint team) => _localTeam is 1 or 2
        ? team == _localTeam ? Minimap.AllyColor : Minimap.EnemyColor
        : team == 1 ? new Color("80bce7") : new Color("efae77");

    private MeshInstance3D AddMesh(string name, Mesh mesh, Material material, Vector3 position, bool shadow = true)
    {
        var instance = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material, Position = position,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(instance);
        return instance;
    }

    private void AddKit(string piece, Vector3 position, float size)
    {
        // Only the mesh is needed; its material comes with it (maps/WorksKit.gd uses the same file).
        Node kit = GD.Load<PackedScene>("res://maps/models/WorksKit.glb").Instantiate();
        AddChild(new MeshInstance3D
        {
            Name = piece, Mesh = kit.GetNode<MeshInstance3D>(piece).Mesh, Position = position, Scale = Vector3.One * size
        });
        kit.Free();
    }

    private static StandardMaterial3D Unlit(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = color,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private static ArrayMesh RingMesh(float inner, float outer, int segments, int fullCircleSegments = ArcSteps)
    {
        var mesh = new ArrayMesh();
        if (segments <= 0) return mesh;
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < segments; i++)
        {
            float a = -Mathf.Pi / 2 + Mathf.Tau * i / fullCircleSegments;
            float b = -Mathf.Pi / 2 + Mathf.Tau * (i + 1) / fullCircleSegments;
            Vector3 p = new(Mathf.Cos(a), 0, Mathf.Sin(a)), q = new(Mathf.Cos(b), 0, Mathf.Sin(b));
            Triangle(surface, p * inner, q * inner, q * outer, Colors.White);
            Triangle(surface, p * inner, q * outer, p * outer, Colors.White);
        }
        surface.Commit(mesh);
        return mesh;
    }

    private static void Triangle(SurfaceTool surface, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        // Godot front faces wind clockwise; authored palette colors are sRGB.
        surface.SetNormal((b - a).Cross(c - a).Normalized());
        surface.SetColor(color.SrgbToLinear());
        surface.AddVertex(a); surface.AddVertex(c); surface.AddVertex(b);
    }
}
