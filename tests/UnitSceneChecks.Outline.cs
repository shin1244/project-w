using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class UnitSceneChecks
{
    // Every unit, machines included, wears the same thin black outline whatever its side. Outlines step aside for death effects.
    private async Task CheckTeamOutlines()
    {
        static IEnumerable<MeshInstance3D> Meshes(Node root) =>
            root.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>();
        static Material[] Overlays(Unit unit) =>
            Meshes(unit.GetNode("Visual")).Select(mesh => mesh.MaterialOverlay).Where(material => material != null).ToArray();
        static bool Outlined(Unit unit, Material outline) => Overlays(unit) is { Length: > 0 } overlays && overlays.All(m => m == outline);
        static bool Plain(Unit unit) => !Overlays(unit).Any(m => m == ModelOutline.UnitMaterial || m == ModelOutline.Neutral);
        Unit Spawn(uint type, uint id, uint owner, int x, uint team)
        {
            Receive($"UNIT {type} {id} {owner} {x} 15 {team}");
            Units.TryGetUnit(id, out Unit unit);
            return unit;
        }

        Unit own = Spawn(1, 9700, 7, -12, 1), enemy = Spawn(1, 9701, 8, -9, 2), minion = Spawn(100, 9702, 0, -6, 2);
        Check(Outlined(own, ModelOutline.UnitMaterial) && Outlined(enemy, ModelOutline.UnitMaterial) &&
            Outlined(minion, ModelOutline.UnitMaterial), "Units of either side, machines included, share one black outline");
        Check(own.HasNode("MachineWeight") && enemy.HasNode("MachineWeight") && !minion.HasNode("MachineWeight"),
            "Machines kick up footstep dust; minions do not");
        static int Shadows(Unit unit) => unit.FindChildren("ContactShadow", nameof(MeshInstance3D), true, false)
            .Cast<MeshInstance3D>().Count(mesh => mesh.IsVisibleInTree());
        Check(Shadows(own) == 1 && Shadows(minion) == 1, "Machines and minions stand on one contact shadow each");
        Check(Meshes(own).Concat(Meshes(enemy)).Where(mesh => mesh.MaterialOverlay != null).All(ModelOutlineAccepts),
            "Only opaque lit model parts carry an outline, never effects or flat decals");
        Check(own.GetNode<MeshInstance3D>("SelectionRing").MaterialOverlay == null, "Selection rings stay unoutlined");

        Units.SetSpectator(true);
        Check(Outlined(own, ModelOutline.UnitMaterial) && Outlined(enemy, ModelOutline.UnitMaterial),
            "Spectators see the same black outline");
        Units.SetSpectator(false);

        Receive("UNIT 1 9700 8 -12 15 2");
        Check(Outlined(own, ModelOutline.UnitMaterial), "A side change keeps the black outline");

        // Heroes read like other AOS heroes: no side colour on the model; the health bar carries the side.
        Unit mine = Spawn(UnitCatalog.HeroGolem, 9703, 7, -3, 1), ally = Spawn(UnitCatalog.HeroMarshal, 9704, 9, 0, 1),
            rival = Spawn(UnitCatalog.HeroGolem, 9705, 8, 3, 2);
        Check(!mine.HasNode("MachineWeight"), "Heroes keep the plain outline without machine weight");
        Check(Outlined(mine, ModelOutline.UnitMaterial) && Outlined(ally, ModelOutline.UnitMaterial) &&
            Outlined(rival, ModelOutline.UnitMaterial), "Heroes of either side share the black outline");
        static Color[] Cloth(Unit unit) => Meshes(unit.GetNode("Visual"))
            .SelectMany(mesh => Enumerable.Range(0, mesh.Mesh?.GetSurfaceCount() ?? 0).Select(mesh.GetActiveMaterial))
            .OfType<StandardMaterial3D>().Where(m => m.ResourceName == "team_cloth").Select(m => m.AlbedoColor).Distinct().ToArray();
        Check(Cloth(mine).Length > 0 && Cloth(mine).SequenceEqual(Cloth(rival)), "A hero's cloth is the same on both sides");
        Check(mine.HealthBar.Fill == Unit.OwnHealth && ally.HealthBar.Fill == Unit.AllyHealth &&
            rival.HealthBar.Fill == Unit.EnemyHealth, "Hero health bars show my hero, allies and enemies apart");
        Check(mine.AlwaysShowHealth && rival.AlwaysShowHealth && !own.AlwaysShowHealth, "Hero health bars show at full health");
        // Every unit's bar carries its side the same way; minions belong to no player, so they read as allies or enemies.
        Unit troop = Spawn(1, 9708, 7, 6, 1), allyMinion = Spawn(100, 9706, 0, -3, 1), boar = Spawn(UnitCatalog.JungleBoar, 9707, 0, 0, 0);
        Check(troop.HealthBar.Fill == Unit.OwnHealth && allyMinion.HealthBar.Fill == Unit.AllyHealth &&
            enemy.HealthBar.Fill == Unit.EnemyHealth && minion.HealthBar.Fill == Unit.EnemyHealth,
            "Troop and minion health bars show mine, allies and enemies apart");
        Check(boar.HealthBar.Fill == null, "Neutral jungle monsters keep their remaining-health colours");
        Units.SetSpectator(true);
        Check(mine.HealthBar.Fill == Unit.AllyHealth && rival.HealthBar.Fill == Unit.EnemyHealth &&
            troop.HealthBar.Fill == Unit.AllyHealth && enemy.HealthBar.Fill == Unit.EnemyHealth,
            "Spectators see team 1 and team 2 apart, with nothing of their own");
        Units.SetSpectator(false);
        foreach (uint id in new uint[] { 9706, 9707, 9708 }) Receive($"REMOVE {id}");
        Check(!mine.GetNode<MeshInstance3D>("SelectionRing").Visible, "Unselected heroes carry no ring");
        foreach (uint id in new uint[] { 9703, 9704, 9705 }) Receive($"REMOVE {id}");

        Receive("DEATH 9701 FIRE");
        Receive("REMOVE 9701");
        Receive("REMOVE 9702");
        Check(Plain(enemy) && Overlays(enemy).Length > 0, "Burning replaces the outline instead of fighting over the overlay");
        Check(Plain(minion), "Dying units drop their outline");
        Check(Shadows(enemy) == 0 && Shadows(minion) == 0, "Dying units leave no contact shadow behind");
        Receive("REMOVE 9700");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    // The outline is only ever placed on meshes the filter accepted; re-check with the overlay lifted.
    private static bool ModelOutlineAccepts(MeshInstance3D mesh)
    {
        Material overlay = mesh.MaterialOverlay;
        mesh.MaterialOverlay = null;
        bool accepted = ModelOutline.Accepts(mesh);
        mesh.MaterialOverlay = overlay;
        return accepted;
    }
}
