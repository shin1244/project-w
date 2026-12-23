using Godot;
using System.Collections.Generic;

// Presentation only: REMOVE has already taken the unit out of the game, so the server never computes this.
// The blocky rigs come apart at their own part nodes like mass-produced figures, with no blood, wounds or
// physics bodies and nothing to click. Heavies always burst. A siege shell also throws every part of crew and gears: people pop apart
// in a puff of ash, machines out of a fireball. A blade (BLADE) cuts one or two random parts off while the
// rest of the body falls (docs/combat-feedback.md).
public static class UnitBreakupEffect
{
    // About when shattered pieces have come to rest; they then hold for the unit's UnitDeathEffect.Hold and fade.
    private const float PersonLandSeconds = .75f, MachineLandSeconds = 1.05f;
    private const float StepSeconds = 1 / 60f, Gravity = 16;

    // Pieces are listed children before parents; the last piece is the core that keeps what is left.
    // A blade cuts only among the first Severable pieces: head and limbs, not packs or weapons.
    private sealed record Recipe(bool Machine, int Severable, string[][] Pieces);

    private static readonly Dictionary<uint, Recipe> Recipes = new()
    {
        [UnitCatalog.Crew] = new(false, 5, new[]
        {
            new[] { "Torso/Head", "Torso/Hat", "Torso/HatBrim" }, new[] { "Torso/LeftArm" },
            new[] { "Torso/RightArm" }, new[] { "LeftLeg" }, new[] { "RightLeg" }, new[] { "Torso" }
        }),
        // Steam rammer (SteamRammer.glb): each leg comes off whole, the boom breaks at the elbow, the ball flies on its
        // own, and the boiler stays as the core with the chain still wound round it (RammerChain.Snap).
        [UnitCatalog.Rammer] = new(true, 0, new[]
        {
            RammerLeg("LF"), RammerLeg("RF"), RammerLeg("LB"), RammerLeg("RB"), new[] { "Rig/Ball" },
            new[] { "Rig/Body/ForeOut", "Rig/Body/ForeMid", "Rig/Body/ForeTip", "Rig/Body/Pulley" },
            new[] { "Rig/Body/UpperOut", "Rig/Body/UpperIn", "Rig/Body/Elbow", "Rig/Body/RamOut", "Rig/Body/RamIn" },
            new[] { "Rig/Body/Winch" }, new[] { "Rig/Body/FireRing" }, new[] { "Rig/Body" }
        }),
        // Steam taka (SteamTaka.glb): the rebar gun and the launcher fly on their own, the loaded rebars stay in the rack
        // and the steam hose is gone (TakaRig.Stop).
        [UnitCatalog.Nailer] = new(true, 0, new[]
        {
            TakaLeg("LF"), TakaLeg("RF"), TakaLeg("LB"), TakaLeg("RB"), new[] { "Rig/Box" },
            new[] { "Rig/MastLow", "Rig/MastHigh", "Rig/Turntable" }, new[] { "Rig/Body/GunGear" },
            new[] { "Rig/Body/Gun", "Rig/Body/Barrel", "Rig/Body/Spike" }, new[] { "Rig/Body" }
        }),
        // Steam ASH (SteamAsh.glb): the boom, its hook and the repair arm fly on their own, and the medicine hose is gone
        // (AshRig.Stop).
        [UnitCatalog.Ash] = new(true, 0, new[]
        {
            AshLeg("LF"), AshLeg("RF"), AshLeg("LB"), AshLeg("RB"), new[] { "Rig/Hook", "Rig/Cable" },
            new[] { "Rig/Body/Boom1", "Rig/Body/Boom2", "Rig/Body/Boom3", "Rig/Body/Boom4", "Rig/Body/BoomGear" },
            new[] { "Rig/Body/MastMid", "Rig/Body/MastTop", "Rig/Body/Head" },
            new[] { "Rig/Body/ArmBase", "Rig/Body/ArmUpper", "Rig/Body/ArmFore", "Rig/Body/ArmTool" },
            new[] { "Rig/Body/TopGear" }, new[] { "Rig/Body", "Rig/Hull" }
        }),
        // Clockwork gears (ClockworkGearRig): weapons go with the arm that holds them, and a shell
        // also pops the wind-up key out of the back.
        [UnitCatalog.GearMelee] = new(false, 5, Each("Rig/Body/Head", "Rig/Body/LeftArm", "Rig/Body/RightArm", "Rig/LeftLeg",
            "Rig/RightLeg", "Rig/Body/Key", "Rig/Body")),
        [UnitCatalog.GearFurnace] = new(false, 5, Each("Rig/Body/Head", "Rig/Body/LeftArm", "Rig/Body/RightArm", "Rig/LeftLeg",
            "Rig/RightLeg", "Rig/Body/Key", "Rig/Body/Chimney", "Rig/Body")),
        [UnitCatalog.GearWarden] = new(false, 5, Each("Rig/Body/Head", "Rig/Body/LeftArm", "Rig/Body/RightArm", "Rig/LeftLeg",
            "Rig/RightLeg", "Rig/Body/Key", "Rig/Body")),
        [UnitCatalog.GearArc] = new(false, 5, Each("Rig/Body/Head", "Rig/LeftArm", "Rig/RightArm", "Rig/LeftLeg", "Rig/RightLeg",
            "Rig/Body/Key", "Rig/Body")),
        [UnitCatalog.GearRanged] = new(false, 5, Each("Rig/Body/Head", "Rig/LeftArm", "Rig/RightArm", "Rig/LeftLeg", "Rig/RightLeg",
            "Rig/Body/Key", "Rig/Body/Quiver", "Rig/Body")),
        [UnitCatalog.GearHealer] = new(false, 5, Each("Rig/Body/Head", "Rig/Body/LeftArm", "Rig/Body/RightArm", "Rig/LeftLeg",
            "Rig/RightLeg", "Rig/Body/Key", "Rig/Body/Satchel", "Rig/Body")),
        // Pour cannon (DieselPourCannon.glb): all eight linkage legs, the drum, the gun and the four jacks fly on their own,
        // and the engine house drops onto the hull. The concrete on the chute is gone (PourCannonRig.Stop).
        [UnitCatalog.PourCannon] = new(true, 0, new[]
        {
            new[] { "Rig/Leg0" }, new[] { "Rig/Leg1" }, new[] { "Rig/Leg2" }, new[] { "Rig/Leg3" },
            new[] { "Rig/Leg4" }, new[] { "Rig/Leg5" }, new[] { "Rig/Leg6" }, new[] { "Rig/Leg7" },
            new[] { "Rig/Jack0" }, new[] { "Rig/Jack1" }, new[] { "Rig/Jack2" }, new[] { "Rig/Jack3" },
            new[] { "Rig/House/Drum" }, new[] { "Rig/House/Barrel", "Rig/House/Tube" }, new[] { "Rig/House/Flywheel" },
            new[] { "Rig/House" }, new[] { "Rig/Hull", "Rig/Crank0", "Rig/Crank1", "Rig/Crank2", "Rig/Crank3" }
        })
    };

    // How hard pieces fly. Severed parts hop off and roll along the ground while the body falls.
    private sealed record Style(float Spread, float Lift, float Spin, bool Roll = false);
    private static readonly Style PersonShatter = new(1.9f, 2.8f, 8.5f);
    private static readonly Style RammerBurst = new(3.6f, 4.1f, 3.2f);
    private static readonly Style NailerBurst = new(4.1f, 4.6f, 5f);
    private static readonly Style AshBurst = new(3.2f, 4.8f, 4f);
    private static readonly Style CannonBurst = new(4.6f, 5.4f, 4.5f);
    private static readonly Style Sever = new(2.4f, 1.5f, 7f, Roll: true);

    private static readonly SphereMesh PuffMesh = new() { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 4 };
    private static readonly StandardMaterial3D Ash = Puff(new Color(.49f, .48f, .45f, .7f));
    private static readonly QuadMesh VaporMesh = new();
    private static readonly StandardMaterial3D Steam = Vapor(new Color(.83f, .9f, .94f, .85f));
    private static readonly StandardMaterial3D Smoke = Vapor(new Color(.085f, .075f, .07f, .94f));
    private static readonly StandardMaterial3D Fire = Glow("ff8a3d");
    private static readonly StandardMaterial3D Flash = Glow("ffd37a");

    // Null means the caller should play the plain fall instead.
    public static Tween TryShatter(Unit unit)
    {
        if (!TryGroups(unit, out Recipe recipe, out List<List<Node3D>> groups, out _)) return null;
        var detached = new List<int>();
        for (int i = 0; i < groups.Count; i++) detached.Add(i);
        float fadeFrom = (recipe.Machine ? MachineLandSeconds : PersonLandSeconds) + (float)UnitDeathEffect.Hold(unit);
        Style style = unit.UnitType switch
        {
            UnitCatalog.Rammer => RammerBurst,
            UnitCatalog.Nailer => NailerBurst,
            UnitCatalog.Ash => AshBurst,
            UnitCatalog.PourCannon => CannonBurst,
            _ => PersonShatter
        };
        var effect = new Breakup(unit, style, recipe.Machine, groups, detached, Vector3.Zero, fadeFrom);
        Tween tween = unit.CreateTween();
        using var play = tween.TweenMethod(Callable.From<float>(effect.AdvanceTo), 0f, effect.Seconds, effect.Seconds);
        using var finish = tween.TweenCallback(Callable.From(unit.QueueFree));
        return tween;
    }

    // Cuts two parts off before the caller's fall starts, so the fall carries only what is left.
    // False means nothing was cut and the caller plays the plain fall.
    public static bool TrySever(Unit unit)
    {
        if (!TryGroups(unit, out Recipe recipe, out List<List<Node3D>> groups, out List<int> severable) || severable.Count == 0)
            return false;
        // Two different parts, the same ones every time for the same unit.
        uint seed = unit.UnitId * 2246822519u + 7;
        int Pick(int count) { seed = seed * 1664525u + 1013904223u; return (int)((seed >> 8) % (uint)count); }
        int first = Pick(severable.Count);
        var detached = new List<int> { severable[first] };
        if (severable.Count > 1)
        {
            int second = Pick(severable.Count - 1);
            detached.Add(severable[second >= first ? second + 1 : second]);
        }
        // Throw them away from the side the body falls to (its local +X), so the corpse never covers them.
        Vector3 clear = -(unit.GetNode<Node3D>("Visual").GlobalBasis * Vector3.Right);
        clear.Y = 0;
        // Fades with the body: after its fall and the same hold.
        float fadeFrom = (float)(UnitDeathEffect.FallSeconds + UnitDeathEffect.SeverHold(unit));
        var effect = new Breakup(unit, Sever, recipe.Machine, groups, detached, clear.Normalized(), fadeFrom);
        // Bound to the unit: the fall's tween frees the unit, and with it these pieces.
        Tween tween = unit.CreateTween();
        using var play = tween.TweenMethod(Callable.From<float>(effect.AdvanceTo), 0f, effect.Seconds, effect.Seconds);
        return true;
    }

    private static bool TryGroups(Unit unit, out Recipe recipe, out List<List<Node3D>> groups, out List<int> severable)
    {
        groups = new List<List<Node3D>>();
        severable = new List<int>();
        if (!Recipes.TryGetValue(unit.UnitType, out recipe) || !unit.IsVisibleInTree()) return false;
        Node3D visual = unit.GetNode<Node3D>("Visual");
        for (int piece = 0; piece < recipe.Pieces.Length; piece++)
        {
            var nodes = new List<Node3D>();
            foreach (string path in recipe.Pieces[piece])
                if (visual.GetNodeOrNull<Node3D>(path) is { } node) nodes.Add(node);
            if (nodes.Count == 0) continue;
            if (piece < recipe.Severable) severable.Add(groups.Count);
            groups.Add(nodes);
        }
        return groups.Count >= 2 && UnitDeathEffect.TryReserve(unit);
    }

    private sealed class Piece
    {
        public Node3D Pivot;
        public Vector3 Velocity, Spin;
        public float Radius;
        public bool Resting;
    }

    private sealed class Breakup
    {
        private readonly List<Piece> _pieces = new();
        private readonly List<GeometryInstance3D> _meshes = new();
        private readonly List<(MeshInstance3D Mesh, Vector3 Start, Vector3 Drift, float From, float To, float Life)> _puffs = new();
        private readonly Style _style;
        private readonly float _fadeFrom;
        private float _time;
        public float Seconds { get; }

        // Bias leans the pieces' outward direction; zero keeps them flying straight out from the body.
        public Breakup(Unit unit, Style style, bool machine, List<List<Node3D>> groups, List<int> detached, Vector3 bias, float fadeFrom)
        {
            _style = style;
            _fadeFrom = fadeFrom;
            Seconds = fadeFrom + (float)UnitDeathEffect.FadeSeconds;
            uint seed = unit.UnitId * 2654435761u + 1;
            float Next() { seed = seed * 1664525u + 1013904223u; return (seed >> 8) / 16777216f; }
            var bounds = new List<Aabb>();
            Vector3 origin = Vector3.Zero;
            foreach (List<Node3D> nodes in groups)
            {
                Aabb box = Bounds(nodes);
                bounds.Add(box);
                origin += box.GetCenter();
            }
            // Burst from just below the middle of the figure so the pieces fly up and out.
            origin /= groups.Count;
            origin.Y -= machine ? .15f : .25f;
            bool sever = style == Sever;
            foreach (int i in detached)
            {
                Aabb box = bounds[i];
                var pivot = new Node3D { Name = "BreakupPiece" + i };
                unit.AddChild(pivot);
                pivot.GlobalPosition = box.GetCenter();
                foreach (Node3D node in groups[i]) node.Reparent(pivot);
                var meshes = new List<MeshInstance3D>();
                CollectMeshes(pivot, meshes);
                _meshes.AddRange(meshes);
                foreach (Node chain in pivot.FindChildren("*", nameof(MultiMeshInstance3D), true, false)) _meshes.Add((GeometryInstance3D)chain);
                bool core = i == groups.Count - 1;
                Vector3 away = box.GetCenter() - origin;
                away.Y = 0;
                if (away.LengthSquared() < .0025f)
                {
                    float angle = Next() * Mathf.Tau;
                    away = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                }
                away = away.Normalized() + bias;
                if (away.LengthSquared() < .01f) away = bias;
                float spread = style.Spread * (.7f + .6f * Next());
                // Heads and hats pop highest; the core slumps instead of flying.
                float lift = style.Lift * (.8f + .4f * Next()) + Mathf.Max(0, box.GetCenter().Y - origin.Y) * (sever ? .5f : 1.2f);
                if (machine)
                {
                    // Use the size of the detached assembly as a proxy for its weight.
                    float impulse = Mathf.Clamp(1.32f - .28f * box.Size.Length(), .46f, 1.2f);
                    spread *= impulse;
                    lift *= Mathf.Sqrt(impulse);
                }
                if (core) { spread *= .3f; lift *= .45f; }
                Vector3 axis = new Vector3(Next() - .5f, Next() - .5f, Next() - .5f).Normalized();
                _pieces.Add(new Piece
                {
                    Pivot = pivot,
                    Velocity = away.Normalized() * spread + Vector3.Up * lift,
                    Spin = axis * style.Spin * (.6f + .8f * Next()) * (core ? machine ? .8f : .4f : 1),
                    Radius = Mathf.Clamp(Mathf.Min(box.Size.X, Mathf.Min(box.Size.Y, box.Size.Z)) / 2, .05f, .6f)
                });
                // A clean cut shows a spark, never a wound.
                if (sever) AddPuff(unit, Flash, unit.ToLocal(box.GetCenter()), Vector3.Zero, .08f, .32f, .18f);
            }
            if (sever) return;
            Vector3 local = unit.ToLocal(origin);
            if (machine)
            {
                // Short lateral steam jets separate from the slower rising soot.
                float power = style.Spread / CannonBurst.Spread;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 jet = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Pi / 2 + .35f);
                    AddPuff(unit, Steam, local + jet * .52f, jet * 4.2f + Vector3.Up * 1.4f, .35f, 1.55f, .44f);
                }
                for (int i = 0; i < 5; i++)
                    AddPuff(unit, i % 2 == 0 ? Flash : Fire, local + Scatter(Next, .6f) + Vector3.Up * 1.35f, new Vector3(0, 1.2f, 0), .65f, 2.85f * power, .36f);
                for (int i = 0; i < 6; i++)
                    AddPuff(unit, Smoke, local + Scatter(Next, .6f) + Vector3.Up * .9f, new Vector3(0, 1.1f, 0) + Scatter(Next, .4f), .55f, 2.6f * power, 1.45f);
            }
            else
                for (int i = 0; i < 3; i++)
                    AddPuff(unit, Ash, local + Scatter(Next, .2f) + Vector3.Up * .25f, Scatter(Next, .4f) + Vector3.Up * .4f, .12f, .55f, .4f);
        }

        public void AdvanceTo(float time)
        {
            // Fixed sub-steps keep the motion the same at any frame rate and under Tween.CustomStep.
            while (_time < time)
            {
                float dt = Mathf.Min(StepSeconds, time - _time);
                _time += dt;
                foreach (Piece piece in _pieces) Step(piece, dt, _style.Roll);
            }
            float fade = Mathf.Clamp((_time - _fadeFrom) / (Seconds - _fadeFrom), 0, 1);
            foreach (GeometryInstance3D mesh in _meshes)
                if (GodotObject.IsInstanceValid(mesh)) mesh.Transparency = fade;
            foreach (var (mesh, start, drift, from, to, life) in _puffs)
            {
                float t = Mathf.Clamp(_time / life, 0, 1);
                mesh.Visible = t < 1;
                mesh.Scale = Vector3.One * Mathf.Lerp(from, to, 1 - (1 - t) * (1 - t));
                mesh.Position = start + drift * _time;
                mesh.Transparency = Mathf.Lerp(.3f, 1, t);
            }
        }

        private static void Step(Piece piece, float dt, bool roll)
        {
            if (!GodotObject.IsInstanceValid(piece.Pivot)) return;
            if (!piece.Resting) piece.Velocity += Vector3.Down * Gravity * dt;
            Vector3 position = piece.Pivot.GlobalPosition + piece.Velocity * dt;
            if (position.Y < piece.Radius)
            {
                position.Y = piece.Radius;
                if (piece.Velocity.Y < 0)
                {
                    // A dull bounce, then the piece skids, or rolls, to a stop on the ground.
                    float keep = roll ? .8f : .55f;
                    piece.Velocity = new Vector3(piece.Velocity.X * keep, -piece.Velocity.Y * .3f, piece.Velocity.Z * keep);
                    piece.Spin *= .5f;
                    if (piece.Velocity.Y < .7f) { piece.Velocity.Y = 0; piece.Resting = true; }
                }
            }
            if (piece.Resting)
            {
                float friction = Mathf.Max(0, 1 - (roll ? 1.4f : 5) * dt);
                piece.Velocity *= friction;
                piece.Spin *= friction;
                // Rolling: turn about the ground axis across the motion, as fast as the piece travels.
                if (roll) piece.Spin = Vector3.Up.Cross(piece.Velocity).LimitLength(12 * piece.Radius) / piece.Radius;
            }
            piece.Pivot.GlobalPosition = position;
            float speed = piece.Spin.Length();
            if (speed > .001f) piece.Pivot.GlobalRotate(piece.Spin / speed, speed * dt);
        }

        private void AddPuff(Unit unit, Material material, Vector3 position, Vector3 drift, float from, float to, float life)
        {
            var puff = new MeshInstance3D
            {
                Name = "BreakupPuff" + _puffs.Count, Mesh = material == Ash ? PuffMesh : VaporMesh, MaterialOverride = material, Position = position,
                Scale = Vector3.One * from, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            unit.AddChild(puff);
            _puffs.Add((puff, position, drift, from, to, life));
        }

        private static Vector3 Scatter(System.Func<float> next, float size) =>
            new Vector3(next() - .5f, (next() - .5f) * .5f, next() - .5f) * size * 2;
    }

    public static Aabb Bounds(List<Node3D> nodes)
    {
        var meshes = new List<MeshInstance3D>();
        foreach (Node3D node in nodes) CollectMeshes(node, meshes);
        Aabb? total = null;
        foreach (MeshInstance3D mesh in meshes)
        {
            if (!mesh.IsVisibleInTree()) continue;
            Aabb box = mesh.GlobalTransform * mesh.GetAabb();
            total = total is { } sum ? sum.Merge(box) : box;
        }
        return total ?? new Aabb(nodes[0].GlobalPosition - Vector3.One * .1f, Vector3.One * .2f);
    }

    public static void CollectMeshes(Node node, List<MeshInstance3D> meshes)
    {
        if (node is MeshInstance3D mesh) meshes.Add(mesh);
        foreach (Node child in node.GetChildren()) CollectMeshes(child, meshes);
    }

    private static string[] RammerLeg(string side) => new[]
    {
        "Rig/Thigh" + side, "Rig/Knee" + side, "Rig/Cog" + side, "Rig/Shin" + side, "Rig/Foot" + side, "Rig/Pile" + side
    };

    private static string[] TakaLeg(string side) => new[]
    {
        "Rig/Thigh" + side, "Rig/Knee" + side, "Rig/Shin" + side, "Rig/Rod" + side, "Rig/Foot" + side, "Rig/Pins" + side
    };

    private static string[] AshLeg(string side) => new[]
    {
        "Rig/Thigh" + side, "Rig/Knee" + side, "Rig/Shin" + side, "Rig/Rod" + side, "Rig/Foot" + side, "Rig/Pad" + side
    };

    private static string[][] Each(params string[] paths)
    {
        var pieces = new string[paths.Length][];
        for (int i = 0; i < paths.Length; i++) pieces[i] = new[] { paths[i] };
        return pieces;
    }

    private static StandardMaterial3D Puff(Color color) => new()
    {
        AlbedoColor = color, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    private static StandardMaterial3D Vapor(Color color)
    {
        var material = Puff(color);
        material.AlbedoTexture = MachineWeight.SoftDot();
        material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
        return material;
    }

    private static StandardMaterial3D Glow(string color) => new()
    {
        AlbedoTexture = MachineWeight.SoftDot(), BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
        AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = 1.4f,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha
    };
}
