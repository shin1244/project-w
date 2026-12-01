using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class UnitSceneChecks
{
    // Outlines follow the unit's side as the local player sees it, and step aside for death effects.
    private async Task CheckTeamOutlines()
    {
        static IEnumerable<MeshInstance3D> Meshes(Node root) =>
            root.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>();
        static Material[] Overlays(Unit unit) =>
            Meshes(unit.GetNode("Visual")).Select(mesh => mesh.MaterialOverlay).Where(material => material != null).ToArray();
        static bool Outlined(Unit unit, Material outline) => Overlays(unit) is { Length: > 0 } overlays && overlays.All(m => m == outline);
        static bool Plain(Unit unit) => !Overlays(unit).Any(m => m == ModelOutline.Friendly || m == ModelOutline.Enemy || m == ModelOutline.Neutral);
        Unit Spawn(uint type, uint id, uint owner, int x, uint team)
        {
            Receive($"UNIT {type} {id} {owner} {x} 15 {team}");
            Units.TryGetUnit(id, out Unit unit);
            return unit;
        }

        Unit own = Spawn(1, 9700, 7, -12, 1), enemy = Spawn(1, 9701, 8, -9, 2), minion = Spawn(100, 9702, 0, -6, 2);
        Check(Outlined(own, ModelOutline.Friendly) && Outlined(enemy, ModelOutline.Enemy) && Outlined(minion, ModelOutline.Enemy),
            "Units are outlined in their side's colour as the local team sees it");
        Check(Meshes(own).Concat(Meshes(enemy)).Where(mesh => mesh.MaterialOverlay != null).All(ModelOutlineAccepts),
            "Only opaque lit model parts carry an outline, never effects or flat decals");
        Check(own.GetNode<MeshInstance3D>("SelectionRing").MaterialOverlay == null, "Selection rings stay unoutlined");

        Units.SetSpectator(true);
        Check(Outlined(own, ModelOutline.Friendly) && Outlined(enemy, ModelOutline.Enemy), "Spectators see team 1 and team 2 apart");
        Units.SetSpectator(false);

        Receive("UNIT 1 9700 8 -12 15 2");
        Check(Outlined(own, ModelOutline.Enemy), "A side change recolours the outline");

        Receive("DEATH 9701 FIRE");
        Receive("REMOVE 9701");
        Receive("REMOVE 9702");
        Check(Plain(enemy) && Overlays(enemy).Length > 0, "Burning replaces the outline instead of fighting over the overlay");
        Check(Plain(minion), "Dying units drop their outline");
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
