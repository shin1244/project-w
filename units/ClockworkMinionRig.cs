using Godot;
using System;
using System.Collections.Generic;

// 태엽 미니언(docs/art-direction.md#유닛): every lane minion is the same mass-produced wind-up automaton.
// A team-painted tin barrel body with chipped paint and a stencilled serial plate, brass ball joints,
// a steel can head with two gas-lamp eyes, and a big brass key in the back that ticks round a quarter
// turn at a time (a gear behind the chest porthole turns with it). Each kind only bolts its own gear
// onto that body. The key starts at rest and winds down when the unit dies.
//
// At match zoom a minion is only about 40 pixels tall, so each kind keeps one mass of its own colour and
// shape that survives that size (docs/minions.md): a dark shako and a silver blade, a long bow, a white
// enamel body, a black stove with glowing vents, a big brass diver behind a slab, a teal rod on top.
// The shared key stays small, or it would be the one shape they all show.
//
// Meshes and materials are shared by every minion, so block graphics convert each kind once and
// TeamMaterials tints only its own copies of the "team_cloth" paint. Animation scripts find the parts
// by name: ArcherAnimation (Rig/LeftArm, Rig/RightArm, Rig/Body, LeftArm/Bow), MinionHealerAnimation
// (Rig/Body/LeftArm, Rig/Body/RightArm/Staff/Crystal) and ClockworkMinionAnimation; UnitBreakupEffect
// lists the same parts.
public partial class ClockworkMinionRig : Node3D
{
    public enum Model { Melee, Ranged, Healer, Furnace, Warden, Arc }

    [Export] public Model Kind { get; set; }

    // Shoulders and the ranged left hand stay where the conscript minions had them: ArcherAnimation
    // aims from these.
    public static readonly Vector3 Shoulder = new(.36f, 1.28f, 0);
    private static readonly Vector3 BowGrip = new(-.23f, -.45f, -.16f);
    private const float HipHeight = .64f, BodyHeight = .74f;
    // Heavy kinds stand bigger than the light ones (the whole rig, so the animations' aim points scale too).
    private static float Size(Model kind) => kind switch
    {
        Model.Warden => 1.12f, Model.Furnace => 1.06f, Model.Ranged or Model.Arc => .95f, Model.Healer => .92f, _ => 1
    };

    private static readonly StandardMaterial3D Paint = Material("4a6f9c", .15f, .55f, "team_cloth");
    private static readonly StandardMaterial3D Lacquer = Material("2f363d", .7f, .3f);
    private static readonly StandardMaterial3D Iron = Material("3b434b", .5f, .55f);
    private static readonly StandardMaterial3D Steel = Material("8f979c", .75f, .3f);
    private static readonly StandardMaterial3D Brass = Material("a88349", .75f, .3f);
    private static readonly StandardMaterial3D Copper = Material("b0673e", .6f, .4f);
    private static readonly StandardMaterial3D Soot = Material("1c1a18", 0, .95f);
    private static readonly StandardMaterial3D Tag = Material("d8cdac", 0, .9f);
    private static readonly StandardMaterial3D Enamel = Material("e6dcc2", .1f, .45f);
    private static readonly StandardMaterial3D Leather = Material("6b4a33", 0, .85f);
    private static readonly StandardMaterial3D Lamp = Glow("ffd37a", 1.4f);
    private static readonly StandardMaterial3D Teal = Glow("5fe3d0", 1.1f);
    private static readonly StandardMaterial3D Fire = Glow("ff8a3d", 2.2f);
    // A dimmer, redder coal glow for the furnace's big vents, so they stay orange instead of blowing out.
    private static readonly StandardMaterial3D Coals = Glow("ff5a1a", 1.2f);
    private static readonly Dictionary<string, Mesh> Meshes = new();

    private Unit _unit;
    private Node3D _key, _gear;
    private float _turns, _period, _drive = 1;

    public override void _Ready()
    {
        _unit = GetParent()?.GetParent() as Unit;
        bool ranged = Kind is Model.Ranged or Model.Arc;
        Scale = Vector3.One * Size(Kind);

        foreach (int side in new[] { -1, 1 }) Leg(side);
        Node3D body = Pivot(this, "Body", new(0, BodyHeight, 0));
        Torso(body);
        Head(Pivot(body, "Head", new(0, .68f, 0)));
        // ArcherAnimation aims arms in the rig's space; the others swing them with the body.
        Node3D armParent = ranged ? this : body;
        Vector3 offset = ranged ? Vector3.Zero : body.Position;
        Node3D left = Arm(armParent, "LeftArm", new Vector3(-Shoulder.X, Shoulder.Y, 0) - offset, ranged ? BowGrip : Vector3.Down * .5f);
        Node3D right = Arm(armParent, "RightArm", Shoulder - offset, Vector3.Down * .5f);
        Gear(body, left, right);
    }

    public override void _Process(double delta)
    {
        if (_key == null) return;
        float dt = (float)delta;
        if (_period <= 0)
        {
            // Each one ticks at its own pace, so a wave does not click in step.
            uint seed = (_unit?.UnitId ?? 0) * 2654435761u;
            _period = .5f + (seed >> 27) / 31f * .16f;
        }
        if (_unit != null && _unit.IsDying)
        {
            _drive = Mathf.MoveToward(_drive, 0, dt * 1.6f);
            if (_drive <= 0) SetProcess(false);
        }
        // A ratchet: the key rests, then snaps a quarter turn. It rests at 0 for the first ticks,
        // while block graphics convert the model.
        _turns += dt * _drive / _period;
        float whole = Mathf.Floor(_turns);
        float quarters = whole + Mathf.SmoothStep(.72f, 1, _turns - whole);
        _key.Rotation = new Vector3(0, 0, quarters * Mathf.Pi / 2);
        if (_gear != null) _gear.Rotation = new Vector3(0, 0, -quarters * Mathf.Pi / 3);
    }

    private void Leg(int side)
    {
        Node3D leg = Pivot(this, side < 0 ? "LeftLeg" : "RightLeg", new(side * .17f, HipHeight, 0));
        Part(leg, "Thigh", Box(new(.15f, .24f, .17f), Iron), new(0, -.13f, 0));
        Part(leg, "Knee", Cylinder(.075f, .17f, Brass), new(0, -.28f, 0), new(0, 0, Mathf.Pi / 2));
        Part(leg, "Shin", Box(new(.19f, .22f, .21f), Lacquer), new(0, -.43f, 0));
        Part(leg, "Foot", Box(new(.22f, .1f, .34f), Iron), new(0, -.59f, -.05f));
        if (Kind == Model.Warden) Part(leg, "Greave", Box(new(.19f, .16f, .05f), Iron), new(0, -.42f, -.11f));
    }

    private void Torso(Node3D body)
    {
        Part(body, "Hips", Box(new(.4f, .12f, .26f), Iron), new(0, -.02f, 0));
        // The furnace is a black stove and the healer a white enamel orderly; their team paint moves to the
        // head and forearms.
        StandardMaterial3D shell = Kind switch { Model.Furnace => Iron, Model.Healer => Enamel, _ => Paint };
        Part(body, "Shell", Cylinder(.31f, .27f, .62f, shell, 10), new(0, .31f, 0)).Scale = new(1, 1, .8f);
        // No brass hoops round the shell: in block graphics the outermost part takes the blocks, and the
        // team paint has to keep them.
        Part(body, "Neck", Cylinder(.07f, .12f, Steel), new(0, .66f, 0));
        Part(body, "NeckRing", Cylinder(.12f, .04f, Brass, 10), new(0, .63f, 0));
        // Stencilled serial number, and two chips where the paint has come off the tin.
        MeshInstance3D plate = Part(body, "SerialPlate", Box(new(.15f, .08f, .02f), Tag), new(.15f, .13f, -.215f), new(0, -.4f, 0));
        for (int i = 0; i < 3; i++) Part(plate, $"Digit{i}", Box(new(.025f, .05f, .01f), Soot), new((i - 1) * .04f, 0, -.012f));
        Part(body, "ChipA", Box(new(.08f, .05f, .02f), Steel), new(-.18f, .5f, -.19f), new(0, .6f, .1f));
        Part(body, "ChipB", Box(new(.06f, .05f, .02f), Steel), new(.22f, .06f, -.15f), new(0, -.8f, 0));

        // The mainspring drum the key winds: an iron barrel on the back. Details stay in iron, paint and
        // each kind's own colour; more brass would only add the speckle every kind shares at match zoom.
        Part(body, "SpringDrum", Cylinder(.13f, .08f, Iron, 12), new(0, .36f, .22f), new(Mathf.Pi / 2, 0, 0));
        if (Kind is not (Model.Furnace or Model.Healer)) Gauge(body, new(-.15f, .5f, -.22f));

        // The key in the back: a steel shaft and a flat brass bow. Small enough not to be the shape every
        // kind shares at match zoom.
        _key = Pivot(body, "Key", new(0, .36f, .24f));
        Part(_key, "Shaft", Cylinder(.03f, .18f, Steel), new(0, 0, .09f), new(Mathf.Pi / 2, 0, 0));
        Part(_key, "LobeLeft", Cylinder(.075f, .04f, Brass, 12), new(-.08f, 0, .2f));
        Part(_key, "LobeRight", Cylinder(.075f, .04f, Brass, 12), new(.08f, 0, .2f));
        Part(_key, "Grip", Box(new(.08f, .05f, .07f), Brass), new(0, 0, .2f));

        if (Kind is Model.Furnace or Model.Healer) return; // Their chests hold a firebox or a tonic window.
        Part(body, "Porthole", Cylinder(.12f, .05f, Brass, 12), new(0, .36f, -.235f), new(Mathf.Pi / 2, 0, 0));
        Part(body, "Socket", Cylinder(.09f, .05f, Soot, 12), new(0, .36f, -.25f), new(Mathf.Pi / 2, 0, 0));
        _gear = Pivot(body, "Gear", new(0, .36f, -.28f));
        Part(_gear, "Hub", Cylinder(.045f, .03f, Brass, 8), Vector3.Zero, new(Mathf.Pi / 2, 0, 0));
        for (int i = 0; i < 6; i++)
        {
            float angle = i * Mathf.Pi / 3;
            Part(_gear, $"Tooth{i}", Box(new(.035f, .05f, .03f), Brass), new(Mathf.Sin(angle) * .065f, Mathf.Cos(angle) * .065f, 0), new(0, 0, -angle));
        }
    }

    private void Head(Node3D head)
    {
        if (Kind == Model.Warden)
        {
            // A brass diving helmet with one round teal window.
            Part(head, "Helmet", Sphere(.24f, Brass), new(0, .17f, 0));
            Part(head, "HelmetCollar", Cylinder(.2f, .22f, .07f, Iron, 12), new(0, -.02f, 0));
            // Four wing bolts round the collar and an air hose from the back of the helmet.
            for (int i = 0; i < 4; i++)
            {
                float angle = Mathf.Pi / 4 + i * Mathf.Pi / 2;
                Part(head, $"Bolt{i}", Sphere(.035f, Brass), new(Mathf.Cos(angle) * .22f, .0f, Mathf.Sin(angle) * .22f));
            }
            Part(head, "HoseCuff", Cylinder(.055f, .05f, Brass, 8), new(.08f, .16f, .23f), new(Mathf.Pi / 2, 0, 0));
            Part(head, "Viewport", Cylinder(.11f, .05f, Brass, 12), new(0, .17f, -.22f), new(Mathf.Pi / 2, 0, 0));
            Part(head, "Window", Cylinder(.085f, .04f, Teal, 12), new(0, .17f, -.245f), new(Mathf.Pi / 2, 0, 0));
            return;
        }
        Part(head, "Skull", Cylinder(.19f, .28f, Kind == Model.Furnace ? Iron : Steel, 12), new(0, .15f, 0));
        Part(head, "Grille", Box(new(.16f, .05f, .02f), Soot), new(0, .06f, -.19f));
        foreach (int side in new[] { -1, 1 })
            Part(head, side < 0 ? "EarLeft" : "EarRight", Cylinder(.06f, .05f, Brass), new(side * .2f, .15f, 0), new(0, 0, Mathf.Pi / 2));
        StandardMaterial3D eye = Kind switch { Model.Furnace => Fire, Model.Arc => Teal, _ => Lamp };
        foreach (int side in new[] { -1, 1 })
        {
            if (Kind == Model.Ranged && side > 0)
            {
                // One long telescopic range-finding eye: a brass snout in profile.
                Part(head, "Scope", Cylinder(.08f, .28f, Brass), new(.08f, .17f, -.3f), new(Mathf.Pi / 2, 0, 0));
                Part(head, "ScopeLens", Cylinder(.065f, .03f, Lamp), new(.08f, .17f, -.45f), new(Mathf.Pi / 2, 0, 0));
                Part(head, "ScopeKnob", Cylinder(.035f, .06f, Brass), new(.16f, .17f, -.3f), new(0, 0, Mathf.Pi / 2));
                continue;
            }
            Part(head, side < 0 ? "EyeRimLeft" : "EyeRimRight", Cylinder(.07f, .04f, Brass), new(side * .08f, .17f, -.18f), new(Mathf.Pi / 2, 0, 0));
            Part(head, side < 0 ? "EyeLeft" : "EyeRight", Cylinder(.05f, .04f, eye), new(side * .08f, .17f, -.2f), new(Mathf.Pi / 2, 0, 0));
        }
        switch (Kind)
        {
            case Model.Melee:
                // A tall black-lacquered tin soldier's shako: the one dark head in the wave.
                Node3D shako = Pivot(head, "Shako", new(0, .29f, 0));
                shako.Rotation = new(0, 0, .08f);
                Part(shako, "Crown", Cylinder(.18f, .2f, .32f, Lacquer, 12), new(0, .16f, 0));
                Part(shako, "Peak", Box(new(.27f, .03f, .13f), Soot), new(0, .01f, -.21f), new(.25f, 0, 0));
                Part(shako, "Badge", Box(new(.1f, .11f, .02f), Brass), new(0, .16f, -.19f), new(-.07f, 0, 0));
                Part(shako, "Plume", Box(new(.05f, .12f, .05f), Lacquer), new(0, .38f, -.12f));
                Part(shako, "ChinStrap", Box(new(.4f, .03f, .025f), Soot), new(0, -.2f, -.1f), new(.5f, 0, 0));
                break;
            case Model.Healer:
                // A white enamel orderly's cap with a broad team band and a teal vial mark (no cross).
                Part(head, "Cap", Cylinder(.2f, .21f, .14f, Enamel, 12), new(0, .38f, 0));
                Part(head, "CapBand", Cylinder(.22f, .09f, Paint, 12), new(0, .3f, 0));
                Part(head, "VialMark", Box(new(.06f, .08f, .02f), Teal), new(0, .37f, -.2f));
                break;
            case Model.Furnace:
                // A team-painted stove lid: the black body carries no paint.
                Part(head, "Lid", Cylinder(.22f, .2f, .1f, Paint, 12), new(0, .33f, 0));
                Part(head, "Vent", Cylinder(.06f, .08f, .12f, Iron), new(0, .43f, 0));
                break;
            case Model.Arc:
                // A lightning rod: copper mast, brass coil rings and a caged teal crystal on top.
                Part(head, "Dome", Sphere(.19f, Paint, true), new(0, .29f, 0));
                Node3D antenna = Pivot(head, "Antenna", new(0, .38f, 0));
                Part(antenna, "Mast", Cylinder(.03f, .5f, Copper), new(0, .25f, 0));
                for (int i = 0; i < 3; i++)
                    Part(antenna, $"Coil{i}", Cylinder(.085f, .04f, i == 1 ? Teal : Copper, 10), new(0, .08f + i * .1f, 0));
                Part(antenna, "Crystal", Box(new(.17f, .17f, .17f), Teal), new(0, .56f, 0), new(Mathf.Pi / 4, 0, Mathf.Pi / 4));
                Part(antenna, "Cage", Cylinder(.05f, .05f, Brass), new(0, .71f, 0));
                Part(antenna, "Collar", Cylinder(.07f, .05f, Brass, 10), new(0, 0, 0));
                break;
            default:
                // A team-painted tin dome: the colour the camera sees first.
                Part(head, "Dome", Sphere(.19f, Paint, true), new(0, .29f, 0));
                break;
        }
    }

    // A shoulder ball, upper arm, elbow, painted forearm and an iron hand at `reach`.
    private static Node3D Arm(Node3D parent, string name, Vector3 position, Vector3 reach)
    {
        Node3D arm = Pivot(parent, name, position);
        Node3D limb = Pivot(arm, "Limb", Vector3.Zero);
        limb.Quaternion = new Quaternion(Vector3.Down, reach.Normalized());
        float length = reach.Length() / .5f;
        Part(limb, "Ball", Sphere(.085f, Brass), Vector3.Zero);
        Part(limb, "UpperArm", Box(new(.12f, .2f, .13f), Iron), new(0, -.15f * length, 0));
        Part(limb, "Elbow", Cylinder(.065f, .15f, Brass), new(0, -.27f * length, 0), new(0, 0, Mathf.Pi / 2));
        Part(limb, "Forearm", Box(new(.15f, .18f, .16f), Paint), new(0, -.37f * length, 0));
        Part(limb, "Hand", Box(new(.13f, .09f, .13f), Iron), new(0, -.5f * length, 0));
        return arm;
    }

    private void Gear(Node3D body, Node3D left, Node3D right)
    {
        Vector3 hand = Vector3.Down * .5f;
        switch (Kind)
        {
            case Model.Melee:
                ClockHand(right);
                RoundShield(left);
                // Team-painted epaulettes with a dark fringe.
                foreach (int side in new[] { -1, 1 })
                {
                    Node3D epaulette = Pivot(body, side < 0 ? "EpauletteLeft" : "EpauletteRight", new(side * .34f, .62f, 0));
                    Part(epaulette, "Board", Box(new(.16f, .04f, .2f), Paint), Vector3.Zero, new(0, 0, side * -.25f));
                    for (int i = 0; i < 3; i++)
                        Part(epaulette, $"Fringe{i}", Box(new(.03f, .08f, .03f), Lacquer), new(side * .07f, -.05f, (i - 1) * .065f));
                }
                break;
            case Model.Warden:
                ClockHand(right);
                TowerShield(left);
                foreach (Node3D arm in new[] { left, right })
                    Part(arm, "Pauldron", Box(new(.28f, .13f, .32f), Brass), new(0, .06f, 0), new(0, 0, arm == left ? .2f : -.2f));
                // The diving helmet's air hose runs down to the spring drum.
                Tube(body, "AirHose", new(.08f, .84f, .25f), new(.13f, .45f, .28f), .04f, Soot);
                break;
            case Model.Furnace:
                Firebox(body);
                Gauge(body, new(0, .55f, -.255f));
                // A coal scuttle on the left hip.
                Node3D scuttle = Pivot(body, "Scuttle", new(-.31f, .04f, .06f));
                scuttle.Rotation = new(0, 0, .12f);
                Part(scuttle, "Bucket", Cylinder(.1f, .075f, .16f, Iron, 8), Vector3.Zero);
                Part(scuttle, "Coal", Box(new(.13f, .04f, .13f), Soot), new(0, .08f, 0));
                Part(scuttle, "Handle", Box(new(.02f, .12f, .02f), Brass), new(0, .14f, 0));
                // A poker with a glowing tip and an iron heat plate.
                Node3D poker = Pivot(right, "Poker", hand + new Vector3(0, 0, -.02f));
                poker.Rotation = new(-1.15f, 0, 0);
                Part(poker, "Rod", Cylinder(.025f, .78f, Iron), new(0, .3f, 0));
                Part(poker, "Tip", Box(new(.06f, .14f, .06f), Fire), new(0, .72f, 0));
                Node3D plate = Pivot(left, "HeatPlate", hand + new Vector3(-.04f, .08f, -.12f));
                plate.Rotation = new(0, .3f, 0);
                Part(plate, "Rim", Box(new(.46f, .54f, .04f), Brass), new(0, 0, .02f));
                Part(plate, "Plate", Box(new(.42f, .5f, .06f), Iron), Vector3.Zero);
                break;
            case Model.Ranged:
            case Model.Arc:
                if (Kind == Model.Ranged)
                {
                    // A leather bracer on the bow arm.
                    Node3D limb = left.GetNode<Node3D>("Limb");
                    Part(limb, "Bracer", Box(new(.17f, .12f, .18f), Leather), limb.GetNode<Node3D>("Forearm").Position);
                }
                else
                {
                    // Little copper coils with teal tips on both shoulders.
                    foreach (int side in new[] { -1, 1 })
                    {
                        Node3D coil = Pivot(body, side < 0 ? "CoilLeft" : "CoilRight", new(side * .24f, .66f, .08f));
                        Part(coil, "Winding", Cylinder(.06f, .14f, Copper, 8), new(0, .07f, 0));
                        Part(coil, "Tip", Box(new(.06f, .06f, .06f), Teal), new(0, .17f, 0), new(Mathf.Pi / 4, 0, Mathf.Pi / 4));
                    }
                }
                var bow = GD.Load<PackedScene>("res://units/models/ArcherBow.tscn").Instantiate<Node3D>();
                bow.Name = "Bow";
                bow.Position = BowGrip;
                // The ranged minion's long bow is its silhouette; the arc minion's rod is its own.
                bow.Scale = Vector3.One * (Kind == Model.Ranged ? .95f : .7f);
                left.AddChild(bow);
                if (Kind == Model.Ranged)
                {
                    // A leather quiver slung on the back, its pale fletching standing over the shoulder.
                    Node3D quiver = Pivot(body, "Quiver", new(-.16f, .34f, .3f));
                    quiver.Rotation = new(.25f, 0, .45f);
                    Part(quiver, "Case", Cylinder(.1f, .46f, Leather, 8), Vector3.Zero);
                    Part(quiver, "Band", Cylinder(.105f, .05f, Brass, 8), new(0, .18f, 0));
                    foreach (int side in new[] { -1, 1 })
                    {
                        Part(quiver, side < 0 ? "ArrowA" : "ArrowB", Box(new(.025f, .3f, .025f), Steel), new(side * .04f, .36f, 0));
                        Part(quiver, side < 0 ? "FletchA" : "FletchB", Box(new(.08f, .12f, .02f), Tag), new(side * .04f, .5f, 0));
                    }
                }
                break;
            case Model.Healer:
                Tonic(body);
                // Three spare ampoules on a strap at the hip.
                Node3D vials = Pivot(body, "Vials", new(.14f, .06f, -.2f));
                vials.Rotation = new(0, -.45f, 0);
                Part(vials, "Strap", Box(new(.2f, .04f, .03f), Leather), new(0, -.03f, 0));
                for (int i = 0; i < 3; i++) Part(vials, $"Vial{i}", Box(new(.04f, .1f, .04f), Teal), new((i - 1) * .06f, .03f, -.02f));
                // The sprayer: brass shaft, copper nozzle and the teal ampoule MinionHealerAnimation spins.
                Node3D staff = Pivot(right, "Staff", hand + new Vector3(0, 0, -.06f));
                Part(staff, "Shaft", Cylinder(.03f, .7f, Brass), new(0, .12f, 0));
                Part(staff, "Grip", Box(new(.08f, .12f, .08f), Leather), Vector3.Zero);
                Part(staff, "Crown", Cylinder(.07f, .06f, Brass, 10), new(0, .48f, 0));
                Part(staff, "Nozzle", Cylinder(.02f, .045f, .12f, Copper), new(0, .48f, -.09f), new(Mathf.Pi / 2, 0, 0));
                Node3D crystal = Pivot(staff, "Crystal", new(0, .58f, 0));
                Part(crystal, "Ampoule", Box(new(.1f, .14f, .1f), Teal), Vector3.Zero);
                Node3D satchel = Pivot(body, "Satchel", new(-.22f, .1f, .2f));
                Part(satchel, "Bag", Box(new(.2f, .2f, .12f), Leather), Vector3.Zero);
                Part(satchel, "Flap", Box(new(.21f, .07f, .13f), Paint), new(0, .08f, 0));
                break;
        }
    }

    // The sabre is a giant clock hand: a long bright steel blade with a spade tip on a brass hub.
    private static void ClockHand(Node3D arm)
    {
        Node3D sword = Pivot(arm, "Sword", new(0, -.5f, -.02f));
        sword.Rotation = new(-.55f, 0, 0);
        Part(sword, "Blade", Box(new(.11f, .76f, .04f), Steel), new(0, .42f, 0));
        Part(sword, "Tip", Box(new(.2f, .2f, .04f), Steel), new(0, .82f, 0), new(0, 0, Mathf.Pi / 4));
        Part(sword, "Hub", Cylinder(.08f, .05f, Brass, 10), Vector3.Zero, new(Mathf.Pi / 2, 0, 0));
        Part(sword, "Tail", Box(new(.06f, .15f, .03f), Lacquer), new(0, -.1f, 0));
    }

    private static void RoundShield(Node3D arm)
    {
        Node3D shield = Pivot(arm, "Shield", new(-.04f, -.42f, -.12f));
        shield.Rotation = new(0, .35f, 0);
        Part(shield, "Rim", Cylinder(.31f, .04f, Brass, 14), new(0, 0, .02f), new(Mathf.Pi / 2, 0, 0));
        Part(shield, "Face", Cylinder(.28f, .06f, Paint, 14), Vector3.Zero, new(Mathf.Pi / 2, 0, 0));
        Part(shield, "Boss", Sphere(.08f, Brass, true), new(0, 0, -.03f), new(-Mathf.Pi / 2, 0, 0));
        // Clock hands on the face, and four rivets where a dial's quarter hours would be.
        Part(shield, "HourHand", Box(new(.035f, .13f, .015f), Soot), new(-.051f, .04f, -.045f), new(0, 0, .9f));
        Part(shield, "MinuteHand", Box(new(.03f, .2f, .015f), Soot), new(.048f, .088f, -.045f), new(0, 0, -.5f));
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.Pi / 2;
            Part(shield, $"Rivet{i}", Box(new(.05f, .05f, .02f), Brass), new(Mathf.Sin(angle) * .21f, Mathf.Cos(angle) * .21f, -.035f));
        }
    }

    private static void TowerShield(Node3D arm)
    {
        Node3D shield = Pivot(arm, "Shield", new(-.05f, -.36f, -.18f));
        shield.Rotation = new(0, .3f, 0);
        Part(shield, "Plate", Box(new(.56f, .9f, .08f), Paint), Vector3.Zero);
        Part(shield, "RimTop", Box(new(.6f, .06f, .06f), Iron), new(0, .45f, .01f));
        Part(shield, "RimBottom", Box(new(.6f, .06f, .06f), Iron), new(0, -.45f, .01f));
        Part(shield, "RimLeft", Box(new(.06f, .9f, .06f), Iron), new(-.28f, 0, .01f));
        Part(shield, "RimRight", Box(new(.06f, .9f, .06f), Iron), new(.28f, 0, .01f));
        // The oath lantern: a teal flame caged in brass on the shield's face.
        Node3D lantern = Pivot(shield, "Lantern", new(0, .08f, -.1f));
        Part(lantern, "LanternTop", Box(new(.16f, .04f, .1f), Brass), new(0, .12f, 0));
        Part(lantern, "LanternGlass", Box(new(.1f, .18f, .06f), Teal), Vector3.Zero);
        Part(lantern, "LanternBottom", Box(new(.16f, .04f, .1f), Brass), new(0, -.12f, 0));
        foreach (int side in new[] { -1, 1 })
            Part(lantern, side < 0 ? "BarLeft" : "BarRight", Box(new(.025f, .22f, .025f), Brass), new(side * .065f, 0, -.04f));
    }

    // The furnace minion burns coal behind a firebox door in its chest and vents through a chimney.
    private static void Firebox(Node3D body)
    {
        Part(body, "Firebox", Box(new(.3f, .26f, .06f), Iron), new(0, .32f, -.24f));
        Part(body, "Grate", Box(new(.22f, .15f, .02f), Fire), new(0, .3f, -.272f));
        for (int i = 0; i < 3; i++) Part(body, $"GrateBar{i}", Box(new(.03f, .17f, .02f), Iron), new((i - 1) * .065f, .3f, -.285f));
        // Glowing vents down both flanks: a lane minion is mostly seen side-on.
        foreach (int side in new[] { -1, 1 })
            Part(body, side < 0 ? "VentLeft" : "VentRight", Box(new(.04f, .24f, .2f), Coals), new(side * .3f, .3f, 0));
        Part(body, "Chimney", Cylinder(.08f, .09f, .56f, Iron, 8), new(.17f, .81f, .16f));
        Part(body, "ChimneyCap", Cylinder(.11f, .07f, Coals, 8), new(.17f, 1.1f, .16f));
        Part(body, "ChimneyBand", Cylinder(.1f, .035f, Brass, 8), new(.17f, .86f, .16f));
    }

    // The healer's chest window shows the teal tonic it sprays.
    private static void Tonic(Node3D body)
    {
        Part(body, "Window", Cylinder(.14f, .05f, Brass, 12), new(0, .34f, -.235f), new(Mathf.Pi / 2, 0, 0));
        Part(body, "Tonic", Cylinder(.11f, .05f, Teal, 12), new(0, .34f, -.25f), new(Mathf.Pi / 2, 0, 0));
        Part(body, "WindowBar", Box(new(.03f, .24f, .02f), Brass), new(0, .34f, -.28f));
    }

    // A small pressure gauge: iron rim, enamel dial and a needle.
    private static void Gauge(Node3D body, Vector3 at)
    {
        Node3D gauge = Pivot(body, "Gauge", at);
        Part(gauge, "Rim", Cylinder(.06f, .04f, Iron, 10), Vector3.Zero, new(Mathf.Pi / 2, 0, 0));
        Part(gauge, "Dial", Cylinder(.045f, .02f, Enamel, 10), new(0, 0, -.02f), new(Mathf.Pi / 2, 0, 0));
        Part(gauge, "Needle", Box(new(.012f, .04f, .01f), Soot), new(.01f, .012f, -.032f), new(0, 0, -.7f));
    }

    // A straight cylinder from one point to another (hoses and cables).
    private static void Tube(Node3D parent, string name, Vector3 from, Vector3 to, float radius, Material material)
    {
        Vector3 span = to - from;
        var tube = new MeshInstance3D { Name = name, Mesh = Cylinder(radius, span.Length(), material), Position = (from + to) / 2 };
        tube.Quaternion = new Quaternion(Vector3.Up, span.Normalized());
        parent.AddChild(tube);
    }

    private static Node3D Pivot(Node parent, string name, Vector3 position)
    {
        var node = new Node3D { Name = name, Position = position };
        parent.AddChild(node);
        return node;
    }

    private static MeshInstance3D Part(Node parent, string name, Mesh mesh, Vector3 position, Vector3 rotation = default)
    {
        var part = new MeshInstance3D { Name = name, Mesh = mesh, Position = position, Rotation = rotation };
        parent.AddChild(part);
        return part;
    }

    private static Mesh Cached(string key, Func<Mesh> make)
    {
        if (!Meshes.TryGetValue(key, out Mesh mesh)) Meshes[key] = mesh = make();
        return mesh;
    }

    private static Mesh Box(Vector3 size, Material material) =>
        Cached(FormattableString.Invariant($"box {size.X} {size.Y} {size.Z} {material.GetInstanceId()}"),
            () => new BoxMesh { Size = size, Material = material });

    private static Mesh Cylinder(float radius, float height, Material material, int segments = 8) =>
        Cylinder(radius, radius, height, material, segments);

    private static Mesh Cylinder(float top, float bottom, float height, Material material, int segments = 8) =>
        Cached(FormattableString.Invariant($"cylinder {top} {bottom} {height} {segments} {material.GetInstanceId()}"),
            () => new CylinderMesh { TopRadius = top, BottomRadius = bottom, Height = height, RadialSegments = segments, Rings = 1, Material = material });

    private static Mesh Sphere(float radius, Material material, bool hemisphere = false) =>
        Cached(FormattableString.Invariant($"sphere {radius} {hemisphere} {material.GetInstanceId()}"),
            () => new SphereMesh
            {
                Radius = radius, Height = hemisphere ? radius : radius * 2, IsHemisphere = hemisphere,
                RadialSegments = 12, Rings = hemisphere ? 3 : 6, Material = material
            });

    private static StandardMaterial3D Material(string color, float metallic, float roughness, string name = null)
    {
        var material = new StandardMaterial3D { AlbedoColor = new Color(color), Metallic = metallic, Roughness = roughness };
        if (name != null) material.ResourceName = name;
        return material;
    }

    private static StandardMaterial3D Glow(string color, float energy) => new()
    {
        AlbedoColor = new Color(color), EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = energy, Roughness = .4f
    };
}
