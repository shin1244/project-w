using Godot;
using System.Collections.Generic;

// 개발자가 수동 실행하는 PNG 생성 도구입니다. 게임 씬에서는 참조하지 않습니다.
public partial class BakeSelectionPortraits : Node
{
    private readonly Dictionary<(string Path, bool Enemy), SubViewport> _cache = new();
    private readonly List<TeamMaterials> _materials = new();

    public override async void _Ready()
    {
        try
        {
            const string directory = "res://ui/portraits";
            Error result = DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(directory));
            if (result != Error.Ok) throw new System.InvalidOperationException($"Cannot create portrait directory: {result}");
            var portraits = new Dictionary<string, Texture2D>();
            bool compactProductionOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--compact-production-only") >= 0;
            bool flameOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--flame-only") >= 0;
            bool artilleryOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--artillery-only") >= 0;
            bool workshopUnitsOnly = flameOnly || artilleryOnly || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--workshop-units-only") >= 0;
            bool tierTwoOnly = compactProductionOnly || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--tier-two-only") >= 0;
            bool storeOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--store-only") >= 0;
            bool oilDerrickOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--oil-derrick-only") >= 0;
            bool golemOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--golem-only") >= 0;
            bool knightOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--knight-only") >= 0;
            bool medicOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--medic-only") >= 0;
            bool soldiersOnly = medicOnly || knightOnly || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--soldiers-only") >= 0;
            bool defensesOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--defenses-only") >= 0;
            bool inspectionOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--inspection-only") >= 0;
            bool hunterOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--bounty-hunter-only") >= 0;
            if (hunterOnly) portraits.Add("bounty-hunter", GetPortrait(GD.Load<PackedScene>("res://units/HeroRanger.tscn")));
            bool heroOnly = golemOnly || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--hero-only") >= 0;
            bool archerOnly = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--archer-only") >= 0;
            bool rangedOnly = archerOnly || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--ranged-only") >= 0;
            if (!workshopUnitsOnly && !tierTwoOnly && !oilDerrickOnly && !storeOnly && rangedOnly)
                foreach (bool enemy in new[] { false, true })
                {
                    portraits.Add("archer" + (enemy ? "-enemy" : ""), GetPortrait(GD.Load<PackedScene>("res://units/Archer.tscn"), enemy: enemy));
                    if (!archerOnly) portraits.Add("minion-archer" + (enemy ? "-enemy" : ""), GetPortrait(GD.Load<PackedScene>("res://units/MinionArcher.tscn"), enemy: enemy));
                }
            if (!workshopUnitsOnly && !tierTwoOnly && !oilDerrickOnly && !storeOnly && !rangedOnly && (heroOnly || (!soldiersOnly && !defensesOnly && !inspectionOnly && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--buildings-only") < 0)))
                foreach (string hero in golemOnly ? new[] { "HeroGolem" } : new[] { "HeroTest", "HeroGolem" })
                    foreach (bool enemy in new[] { false, true })
                        portraits.Add((hero == "HeroGolem" ? "rune-golem" : "mutant-wolf") + (enemy ? "-enemy" : ""),
                            GetPortrait(GD.Load<PackedScene>($"res://units/{hero}.tscn"), enemy: enemy));
            if (!workshopUnitsOnly && !tierTwoOnly && !oilDerrickOnly && !storeOnly && !rangedOnly && !heroOnly && !defensesOnly && !inspectionOnly && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--buildings-only") < 0)
                foreach (string unit in medicOnly ? new[] { "Medic" } : knightOnly ? new[] { "Knight" } : soldiersOnly ? new[] { "Knight", "Archer" } : new[] { "Worker", "Knight", "Archer", "Medic" })
                    portraits.Add(unit.ToLowerInvariant(), GetPortrait(GD.Load<PackedScene>($"res://units/{unit}.tscn")));
            if (medicOnly) portraits.Add("medic-enemy", GetPortrait(GD.Load<PackedScene>("res://units/Medic.tscn"), enemy: true));
            if (knightOnly) portraits.Add("knight-enemy", GetPortrait(GD.Load<PackedScene>("res://units/Knight.tscn"), enemy: true));
            if (!workshopUnitsOnly && !tierTwoOnly && !oilDerrickOnly && !storeOnly && !rangedOnly && !heroOnly && (inspectionOnly || (!soldiersOnly && !defensesOnly && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--buildings-only") < 0)))
            {
                foreach (string unit in new[] { "Worker", "Knight", "Archer", "Medic" })
                    portraits.Add(unit.ToLowerInvariant() + "-enemy", GetPortrait(GD.Load<PackedScene>($"res://units/{unit}.tscn"), enemy: true));
                foreach (string unit in new[] { "Knight", "Archer", "Healer", "Furnace", "Warden", "Arc" })
                    foreach (bool enemy in new[] { false, true })
                        portraits.Add($"minion-{unit.ToLowerInvariant()}{(enemy ? "-enemy" : "")}", GetPortrait(GD.Load<PackedScene>($"res://units/Minion{unit}.tscn"), enemy: enemy));
            }
            if (workshopUnitsOnly || (!tierTwoOnly && !oilDerrickOnly && !storeOnly && !rangedOnly && !heroOnly && !soldiersOnly && !defensesOnly && !inspectionOnly && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--buildings-only") < 0))
                foreach (string unit in flameOnly ? new[] { "FlameAutomaton" } : artilleryOnly ? new[] { "SteamArtillery" } : new[] { "FlameAutomaton", "SteamArtillery" })
                    foreach (bool enemy in new[] { false, true })
                        portraits.Add((unit == "FlameAutomaton" ? "flame-automaton" : "steam-artillery") + (enemy ? "-enemy" : ""),
                            GetPortrait(GD.Load<PackedScene>($"res://units/{unit}.tscn"), enemy: enemy));
            foreach (string building in compactProductionOnly ? new[] { "Barracks", "Forge", "Workshop" } : workshopUnitsOnly ? System.Array.Empty<string>() : tierTwoOnly ? new[] { "Workshop", "ResearchLab", "CoalDrill", "Tunnel" } : oilDerrickOnly ? new[] { "OilDerrick" } : storeOnly ? new[] { "Store" } : rangedOnly || heroOnly || soldiersOnly || inspectionOnly ? System.Array.Empty<string>() : defensesOnly ? new[] { "Fortress", "Tower" } : new[] { "TownHall", "Fortress", "Store", "Supply", "Barracks", "Forge", "Tower", "OilDerrick", "Workshop", "ResearchLab", "CoalDrill", "Tunnel" })
                foreach (bool enemy in new[] { false, true })
                    portraits.Add($"{building switch { "OilDerrick" => "oil_derrick", "ResearchLab" => "research_lab", "CoalDrill" => "coal_drill", _ => building.ToLowerInvariant() }}-{(enemy ? "enemy" : "ally")}",
                        GetPortrait(GD.Load<PackedScene>($"res://buildings/{building}.tscn"), true, enemy));

            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            foreach ((string name, Texture2D texture) in portraits)
            {
                using Image image = texture.GetImage();
                string path = $"{directory}/{name}.png";
                if (image == null || image.IsEmpty() || image.SavePng(path) != Error.Ok)
                    throw new System.InvalidOperationException($"Cannot save portrait: {path}");
                GD.Print($"Saved portrait: {path}");
            }
            Callable.From(FinishBake).CallDeferred();
        }
        catch (System.Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    public Texture2D GetPortrait(PackedScene scene, bool building = false, bool enemy = false)
    {
        if (scene == null) return null;
        var key = (scene.ResourcePath, enemy);
        if (_cache.TryGetValue(key, out SubViewport cached)) return cached.GetTexture();

        var viewport = new SubViewport
        {
            Name = $"Portrait{_cache.Count}", Size = new Vector2I(192, 192),
            OwnWorld3D = true, TransparentBg = false,
            GuiDisableInput = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        AddChild(viewport);
        var model = new Node3D();
        viewport.AddChild(model);
        // 루트 스크립트, 충돌, 체력바, 애니메이션은 초상화에서 실행하지 않습니다.
        Node source = scene.Instantiate();
        bool hero = source is Unit heroSource && UnitCatalog.IsHero(heroSource.UnitType);
        float buildingHeight = building ? ((Building)source).HealthBarHeight : 0;
        float unitHeight = source is Unit unitSource ? unitSource.HealthBarHeight : 2.4f;
        foreach (string childName in new[] { "Visual", "Turret" })
        {
            Node3D visual = source.GetNodeOrNull<Node3D>(childName);
            if (visual == null) continue;
            ClearOwners(visual);
            source.RemoveChild(visual);
            model.AddChild(visual);
        }
        source.Free();
        if (!hero)
        {
            var materials = new TeamMaterials(model);
            materials.Apply(enemy ? 2u : 1u, 1);
            _materials.Add(materials);
        }

        viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color("101c26"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("b8d2e2"), AmbientLightEnergy = .75f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic
            }
        });
        viewport.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-40, -35, 0),
            LightColor = new Color("fff0d5"), LightEnergy = 1.6f
        });
        bool medic = scene.ResourcePath == "res://units/Medic.tscn";
        bool walker = scene.ResourcePath == "res://units/Archer.tscn";
        bool knight = scene.ResourcePath == "res://units/Knight.tscn";
        bool beast = scene.ResourcePath == "res://units/HeroTest.tscn";
        bool golem = scene.ResourcePath == "res://units/HeroGolem.tscn";
        bool artillery = scene.ResourcePath == "res://units/SteamArtillery.tscn";
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Current = true,
            Size = building ? Mathf.Max(buildingHeight * 1.5f, 3f) : medic ? 2.46f : walker ? 3.75f : knight ? 4.22f : artillery ? 5.2f : beast ? 4.0f : golem ? 3.7f : unitHeight * .94f,
            Position = building ? new Vector3(7, 6, -10) : medic ? new Vector3(-3.3f, 3.8f, -6) : artillery ? new Vector3(5, 4, -7) : beast ? new Vector3(4.8f, 3.1f, -5) : new Vector3(2.4f, 2.5f, -5)
        };
        viewport.AddChild(camera);
        camera.LookAt(medic ? new Vector3(0,1.83f,-.37f) : walker ? new Vector3(0, 1.47f, -.24f) : knight ? new Vector3(0, 1.62f, 0) : beast ? new Vector3(.15f, 1.38f, -.3f) : new Vector3(0, building ? buildingHeight * .42f : unitHeight * .48f, 0));
        _cache.Add(key, viewport);
        return viewport.GetTexture();
    }

    private async void FinishBake()
    {
        System.GC.Collect();
        System.GC.WaitForPendingFinalizers();
        // Instantiated source scenes also allocate collision shapes; let the physics server release them.
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        GetTree().Quit();
    }

    private static void ClearOwners(Node node)
    {
        node.Owner = null;
        foreach (Node child in node.GetChildren()) ClearOwners(child);
    }

    public override void _ExitTree()
    {
        foreach (TeamMaterials materials in _materials) materials.Dispose();
        _materials.Clear();
        _cache.Clear();
    }
}
