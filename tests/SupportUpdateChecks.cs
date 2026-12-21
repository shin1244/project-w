using Godot;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

public partial class SupportUpdateChecks : Main
{
    private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    public override async void _Ready()
    {
        try
        {
            var net=GetNode<NetClient>("/root/Net");
            using var wire=new MemoryStream();
            using var writer=new StreamWriter(wire,new UTF8Encoding(false)) { AutoFlush=true };
            typeof(NetClient).GetField("_writer",Private).SetValue(net,writer);
            typeof(Main).GetField("_net",Private).SetValue(this,net);
            Invoke("ConnectInput");
            Units.CommandRequested+=command=>Invoke("SendCommand",command);
            Fog.Configure(Map);
            Begin();
            Receive("BUILDING 4 901 1 -6 -4 0");Receive("BUILDING 5 902 1 6 -4 0");
            Invoke("SelectBuilding",Buildings.GetChildren().OfType<Building>().Single(b=>b.BuildingId==901));
            var doctorSlot=Commands.GetNode<Button>("Slots/Slot9");
            long before=wire.Length;
            doctorSlot.EmitSignal(BaseButton.SignalName.Pressed);Units.RequestTrain(UnitCatalog.Ash);
            Check(((CommandSlot)doctorSlot).Caption==UnitCatalog.Name(UnitCatalog.Ash)+"(E)" && doctorSlot.Disabled && wire.Length==before &&
                Buildings.SelectedBuilding.CanTrain(UnitCatalog.Ash),"The barracks offers the quack doctor but waits for its server terms");
            // Arbitrary terms: the button follows the wire, not balance constants.
            Receive("REQUIRES UNIT 3 4 5");Receive("TRAIN_DEF 3 4 12 5 7 1 0 0 0");Receive("STOCK 0 12");Receive("STOCK 2 5");
            Check(!doctorSlot.Disabled && doctorSlot.TooltipText.Contains(Lang.F("목재 {0:N0} · 기름 {1:N0} · 크루 {2} · {3:0.##}초",12,5,1,7)),
                "A standing unlicensed lab and the server's terms open the quack doctor");
            doctorSlot.EmitSignal(BaseButton.SignalName.Pressed);
            Check(After(wire,before)=="TRAIN 901 3\n","The quack doctor trains at the selected barracks");

            Receive("UNIT 3 951 7 -2 2 1");Receive("UNIT 1 952 7 -1 2 1");Receive("UNIT 1 953 7 0 2 1");
            Units.TryGetUnit(951,out Unit doctor);Units.TryGetUnit(952,out Unit rammer);
            var rig = doctor.GetNode<QuackDoctorRig>("Visual/Rig");
            var tank = rig.GetNode<Node3D>("Body/Overtime");
            Check(tank.Visible && !rig.Overtime && rig.HasNode("Body/RightArm/Forearm/Tool/BeamOrigin"),
                "The base walker carries the welder and gas tank without enabling overtime");
            rig.Overtime = true;
            Check(tank.Visible, "The tank stays visible during overtime");
            rig.Overtime = false;
            Check(tank.Visible, "Leaving overtime keeps the tank visible");
            var basket = rig.GetNode<Node3D>("Body/Basket");
            var stowed = basket.Position;
            var motion = doctor.GetNode<QuackDoctorAnimation>("QuackDoctorAnimation");
            var mast = rig.GetNode<Node3D>("Body/CraneTurret/CraneMast");
            var pivot = mast.GetNode<Node3D>("Headstock");
            var jib = mast.GetNode<Node3D>("CraneJib");
            float travelHeight = pivot.Position.Y;
            foreach (bool extend in new[] { true, false })
            {
                motion.PreviewSite = extend;
                for (int step = 0; step < 4; step++)
                {
                    motion._Process(.25);
                    Check(mast.GetChildren().OfType<Node3D>().All(part => part.Scale.IsEqualApprox(Vector3.One)),
                        "ASH mast sections and speaker retain their shape");
                    Check(pivot.Position.IsEqualApprox(jib.Position),
                        "The jib stays seated on the pivot");
                }
                Vector3 direction = rig.GlobalBasis.Inverse() * -jib.GlobalBasis.Z;
                Check(extend ? direction.Z < -.99f : direction.Y > .99f && mast.ToLocal(jib.GlobalPosition).Y > 0 &&
                    rig.ToLocal(jib.GlobalPosition).Z > .6f, "ASH boom faces forward on site and stands behind the cab in transit");
                Check(extend ? pivot.Position.Y > travelHeight : Mathf.IsEqualApprox(pivot.Position.Y, travelHeight),
                    "The mast rises and returns to travel height");
            }
            Receive("HEALING 951 952");
            motion._Process(.6);
            Check(basket.Position.Z < stowed.Z, "Healing extends the work platform");
            Check(doctor.HealingTargetId==952 && doctor.HealingTarget==rammer,"HEALING names the doctor's patient");
            foreach (string malformed in new[]{"HEALING 951","HEALING 951 953 1","HEALING 951 -1","HEALING 951 951","HEALING x 953"}) Receive(malformed);
            Receive("HEALING 952 953");
            Check(doctor.HealingTargetId==952 && rammer.HealingTargetId==0,"Malformed lines and non-healers never move a beam");
            Receive("MANA 951 37 200");
            Check(doctor.Mana is { Current: 37, Maximum: 200 },"The quack doctor keeps its mana for the information panel");
            Receive("HEALING 951 0");
            motion._Process(.6);
            Check(basket.Position.IsEqualApprox(stowed), "Stopping healing stows the platform");
            Check(doctor.HealingTargetId==0 && doctor.HealingTarget==null,"HEALING 0 stops the beam");

            ConfigureGears();
            CheckLaneExperience(0,100);CheckLaneExperience(1,100);
            foreach (string malformed in new[]{"GEAR_XP_RULE 0 5","GEAR_XP_RULE 6 -1","GEAR_XP_RULE 6 101","GEAR_XP_RULE 6 10 extra","GEAR_XP_RULE 99999999999 5"}) Receive(malformed);
            Receive("GEAR_ADD_COST 4 100");Receive("STOCK 0 0");Receive("STOCK 4 200");
            foreach (string malformed in new[]{"GEAR_ADD_COST 4 -1","GEAR_ADD_COST 4 100 extra","GEAR_ADD_COST x 100","GEAR_ADD_COST 4 99999999999999999999"}) Receive(malformed);
            Check(Gears.AddCost==new GearAddCostSnapshot(4,100) && Gears.SlotFunds==200 && Gears.CanAffordAdd,
                "Malformed slot prices cannot replace the server's 에테르 price");
            Gears.SwitchView(true);await Flush();
            var stoneLabel=Gears.GetNode<Label>("Body/Content/Header/SlotFunds");
            Check(stoneLabel.IsVisibleInTree() && stoneLabel.Text.Contains(Lang.T("에테르")) && stoneLabel.Text.Contains("200") &&
                Gears.GetGlobalRect().Encloses(stoneLabel.GetGlobalRect()),
                "The 에테르 balance must remain readable inside the actual HUD");
            Gears.GetNode<Button>("Body/Content/Lanes/Rows/Lane0/Add").EmitSignal(BaseButton.SignalName.Pressed);await Flush();
            var option=Gears.GetNode<Button>("Picker/Content/Options/Option102");
            Check(!option.Disabled && option.FindChildren("Cost","Label",true,false).OfType<Label>().Single().Text.Contains(Lang.T("에테르")+" 100"),
                "The + picker shows the server's 에테르 price instead of wood");
            before=wire.Length;option.EmitSignal(BaseButton.SignalName.Pressed);
            Check(After(wire,before)=="GEAR_ADD 0 0 102\n" && Gears.IsRequestPending && Gears.SlotFunds==200,
                "An add sends once and waits for the authoritative balance and lane");
            Receive("STOCK 4 100");Receive("GEAR_LANE 0 1 7 100 100 100 101 101 101 102");await Flush();
            Check(!Gears.IsRequestPending && Gears.SlotFunds==100,"The server's STOCK spends the 에테르");
            CheckLaneExperience(0,95);CheckLaneExperience(1,100);
            var laneLabel=Gears.GetNode<Label>("Body/Content/Lanes/Rows/Lane0/Name");
            Check(laneLabel.Size.X>=80 && laneLabel.GetLineCount()==3 &&
                Gears.GetGlobalRect().Encloses(laneLabel.GetGlobalRect()),"Lane experience label fits inside HUD");
            Gears.GetNode<Button>("Body/Content/Lanes/Rows/Lane0/Slot0").EmitSignal(BaseButton.SignalName.Pressed);
            Check(!Gears.IsPickerOpen,"Slots never change type, so 에테르 cannot buy a replacement either");
            Receive("STOCK 4 99");
            Gears.GetNode<Button>("Body/Content/Lanes/Rows/Lane0/Add").EmitSignal(BaseButton.SignalName.Pressed);
            Check(!Gears.CanAffordAdd && Gears.GetNode<Button>("Body/Content/Lanes/Rows/Lane0/Add").Disabled,
                "Less 에테르 than one slot locks the + button");
            Receive("GEAR_LANE 0 2 8 100 100 100 101 101 101 102 100");CheckLaneExperience(0,90);
            Receive("GEAR_LANE 0 3 12 100 100 100 101 101 101 102 100 100 100 100 100");CheckLaneExperience(0,70);
            Receive("STOCK 4 200");Receive($"MAP 2 {Map.MapHash}");
            Check(Gears.AddCost==null && Gears.SlotFunds==0 && !Gears.IsPickerOpen,"Map reset drops the old price, 에테르 and picker");
            Begin();ConfigureGears(false);
            Check(!Gears.GetNode<Label>("Body/Content/Lanes/Rows/Lane0/Name").Text.Contains(Lang.T("경험치 {0}%").Split("{0}")[0]),
                "Map reset clears old experience rule; old servers do not display an assumed rate");
            Receive("GEAR_XP_RULE 6 5");CheckLaneExperience(0,100);Receive("GEAR_ADD_COST 4 100");Receive("STOCK 4 100");
            if (OS.GetCmdlineUserArgs().Contains("--capture-xp")) await Capture();
            Receive("WELCOME 7 1 PILOT 202");
            Check(Gears.AddCost==null && Gears.SlotFunds==0 && !Gears.Visible,"Hero role cannot keep commander 에테르 UI");
            GD.Print("PASS: quack doctor at the barracks with its lab, HEALING and mana; 에테르 + choice; lane XP 100/95/90/70%, rule validation, HUD fit and lifecycle reset");
            GetTree().Quit();
        }
        catch(Exception error) { GD.PushError(error.ToString());GetTree().Quit(1); }
    }
    private void Begin() { Receive($"MAP 2 {Map.MapHash}");Receive("WORLD_READY");Receive("WELCOME 7 1 COMMANDER"); }
    private void ConfigureGears(bool experienceRule=true)
    {
        Receive("GEAR_RULES 12 30");
        if (experienceRule) Receive("GEAR_XP_RULE 6 5");
        Receive("GEAR_OPTION 100 0 60 460");Receive("GEAR_OPTION 101 0 80 480");Receive("GEAR_OPTION 102 0 140 540");
        Receive("GEAR_LANE 0 0 6 100 100 100 101 101 101");
        Receive("GEAR_LANE 1 0 6 100 100 100 101 101 101");
    }
    private void CheckLaneExperience(int lane,int percent) => Check(
        Gears.GetNode<Label>($"Body/Content/Lanes/Rows/Lane{lane}/Name").Text.EndsWith(Lang.F("경험치 {0}%",percent)),
        $"Lane {lane} must show server-based experience {percent}%");
    private async Task Capture()
    {
        Receive("SIGHT UNIT 1 8");Receive("SIGHT UNIT 202 10");
        Receive("SIGHT BUILDING 4 6");Receive("SIGHT BUILDING 5 6");
        Receive("BUILDING 4 901 1 -5 -4 0");Receive("BUILDING 5 902 1 5 -4 0");
        Receive("UNIT 1 701 7 -3 2 1");Receive("HP 701 600 1100");
        Receive("UNIT 202 702 8 3 2 1");Receive("HP 702 2200 3200");
        Receive("TICK 600");Receive("GEAR_WAVE 900");Receive("STOCK 0 500");
        Receive("GEAR_LANE 0 1 7 100 100 100 101 101 101 102");
        Units.Camera.Size=23;CameraNavigation.FocusGround(Units.Camera,new Vector3(0,0,-1));
        Invoke("SelectBuilding",Buildings.GetChildren().OfType<Building>().Single(b=>b.BuildingId==901));
        Gears.SwitchView(true);await Flush();
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        using Image picture=GetViewport().GetTexture().GetImage();
        Check(picture.SavePng("res://docs/images/minion-experience-update.png")==Error.Ok,"Save update preview");
    }
    private async Task Flush() { await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame); }
    private void Receive(string line)=>Invoke("OnMessage",line);
    private void Invoke(string name,params object[] args)=>typeof(Main).GetMethod(name,Private).Invoke(this,args);
    private static string After(MemoryStream wire,long before)=>Encoding.UTF8.GetString(wire.ToArray()[(int)before..]).Replace("\r\n","\n");
    private static void Check(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
}
