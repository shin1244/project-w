using Godot;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

// Exercise the real Main dispatch and viewport input, without a network server.
public partial class RecoveryClientChecks : Main
{
    private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private const string CatalogLine="ITEM_CATALOG [{\"id\":1,\"key\":\"sword\",\"name\":\"강철 장검\",\"description\":\"공격력 +40\",\"cost\":400,\"effects\":[{\"stat\":\"attack\",\"value\":40}]},{\"id\":3,\"key\":\"boots\",\"name\":\"진군의 장화\",\"description\":\"이동 속도 +0.6\",\"cost\":300,\"effects\":[{\"stat\":\"moveSpeed\",\"value\":0.6}]},{\"id\":7,\"key\":\"greatsword\",\"name\":\"명장의 대검\",\"description\":\"공격력 +120\",\"cost\":600,\"from\":1,\"effects\":[{\"stat\":\"attack\",\"value\":120}]}]";
    public override async void _Ready()
    {
        try
        {
            CheckParsers();
            var net=GetNode<NetClient>("/root/Net");
            using var wire=new MemoryStream();
            using var writer=new StreamWriter(wire,new UTF8Encoding(false)) { AutoFlush=true };
            typeof(NetClient).GetField("_writer",Private).SetValue(net,writer);
            typeof(Main).GetField("_net",Private).SetValue(this,net);
            InvokeMain("ConnectInput");
            Units.CommandRequested+=command=>InvokeMain("SendCommand",command);
            Fog.Configure(Map);
            Begin();
            CheckManaSync(wire);
            Begin();
            CheckSkillProgression(wire);
            CheckCrewSkillTargets(wire);
            CheckMarshalSkillTargets(wire);
            CheckItemTiers(wire);
            Begin();
            Check(LocalPilotType==202 && Units.TryGetUnit(701,out _) && Skills.PilotUnitId==701 &&
                Skills.Definition(0)?.Id=="marshal-shot", "Marshal must be spawned and controllable with server abilities");
            Receive(CatalogLine);
            Receive("PILOT_ITEMS 400 1 0 0 0 0 0 0 0 0 0");
            var sword=Shop.Catalog[1];
            Check(((Button)Shop.FindChild("Item1",true,false)).Text==$"{sword.DisplayName}   400 G\n{sword.EffectText}" && sword.EffectText==Lang.F("공격력 +{0:0.##}",40),
                "The shop shows the item's name and the effect worded from the catalog's numbers");
            long before=wire.Length;Shop.RequestBuy(1);
            Check(After(wire,before)=="BUY_ITEM 1\n" && Shop.Inventory.Gold==400 && Shop.Inventory.Items[0]==0,
                "Purchase sends one request, without optimistic gold or equipment changes");
            Receive("PILOT_ITEMS 0 1 0 1 0 0 0 0 0 0 0");
            Check(Shop.Inventory.Items[0]==1 && Shop.BuyBlockReason(1)!=null && Shop.BuyBlockReason(7)!=null,
                "Server equipment, duplicate family and team tier restrictions");
            before=wire.Length;Shop.RequestBuy(3);Check(wire.Length==before,"Insufficient gold is blocked");
            Shop.RequestSell(0);Check(After(wire,before)=="SELL_ITEM 0\n","Selling uses zero-based slot");
            Receive("PILOT_ITEMS 900 0 0 1 0 0 0 0 0 0 0 2");
            before=wire.Length;Shop.RequestBuy(7);Shop.RequestSell(0);
            Check(After(wire,before)=="BUY_ITEM 7\n","Remote upgrade works; remote selling is blocked");
            Receive("PILOT_ITEMS 300 0 1 7 1 0 0 0 0 0 0");
            Receive("ITEM_CRATE 900 7 7 0 0 0");await Flush();
            Check(Crates.Count==1 && Crates[900].Available,"Crate appears only from snapshot");
            before=wire.Length;RightClick(Crates[900]);await Flush();
            Check(After(wire,before)=="PICKUP_CRATE 701 900\n","Actual viewport right click picks up own crate once");
            Receive("ITEM_CRATE 901 8 3 0 3 0");
            before=wire.Length;Units.RequestContextOrder(Crates[901],new Vector3(3,0,0));
            Check(wire.Length==before,"Hero cannot pick up another player's equipment");
            InvokeMain("RequestRecall");Check(After(wire,before)=="RECALL 701\n","Recall command carries own hero ID");
            Receive("RECALL 701 300 540");Receive("TICK 420");
            Check(Shop.RecallText.Contains("4.0"),"Recall remaining time follows server tick");
            Receive("TICK 540");Check(Shop.RecallText==Lang.T("귀환 확인 중"),"Recall completion is not predicted");
            Receive("RECALL 701 0 0");Check(Shop.RecallText==Lang.T("귀환 [B]"),"Server cancels recall channel");
            CheckEscort(wire);
            Receive("MARSHAL 701 660 1440");
            Check(Skills.StatusText==Lang.F("E · 돌격 나팔 {0}초",4)+" / "+Lang.F("R · 강제 징집 {0}초",30),"Marshal persistent effects use server end ticks");
            Receive("TICK 660");Check(Skills.StatusText==Lang.F("R · 강제 징집 {0}초",26),"March expires independently of rally");
            Receive("HIDE 701");Check(!Skills.PilotUnitId.HasValue && Skills.StatusText==Lang.T("파일럿 대기 중"),"Hidden hero drops stale effects and controls");
            before=wire.Length;InvokeMain("RequestRecall");Check(wire.Length==before,"No recall without own hero");
            Receive("WELCOME 7 1 COMMANDER");
            Check(Shop.EscortCount==0 && !Shop.EscortShown,"A role change forgets the escort until the server sends it again");
            Receive("ESCORT 7 4");Check(Shop.EscortCount==0,"A commander has no escort button");
            Receive("UNIT 0 710 7 -5 -3 1");Receive("HP 710 500 500");
            Units.SelectSingle(Units.LiveUnits.Single(u=>u.UnitId==710));await Flush();
            before=wire.Length;RightClick(Crates[900]);await Flush();
            Check(After(wire,before)=="DELIVER_ITEM 900 710\n","Selected worker sends one delivery command via viewport");
            Receive("ITEM_CRATE 900 7 7 710 -3 -2");
            before=wire.Length;Units.RequestContextOrder(Crates[900],Vector3.Zero);
            Check(!Crates[900].Available && wire.Length==before,"Carried crates cannot be assigned again");
            var stale=Crates[900];Receive("ITEM_CRATE_REMOVE 900");
            Units.RequestContextOrder(stale,Vector3.Zero);
            Check(!Crates.ContainsKey(900) && wire.Length==before,"Removed crate cannot issue commands through stale references");
            Receive($"MAP 2 {Map.MapHash}");Check(Crates.Count==0 && !Shop.Visible && Shop.Inventory==null,"Map reset clears economy UI and crates");
            Receive("ITEM_CRATE 999 7 1 0 0 0");Check(Crates.Count==0,"Unsynchronized snapshots are ignored");
            Begin();Receive(CatalogLine);Receive("PILOT_ITEMS 900 0 1 1 0 3 1 0 0 0 0");Receive("ITEM_CRATE 902 7 3 0 0 0");
            InvokeMain("OnConnectionClosed","recovery check");Check(Crates.Count==0 && !Shop.Visible && Shop.Catalog.Count==0,"Disconnect clears all new state");
            typeof(NetClient).GetField("_writer",Private).SetValue(net,writer);
            Begin();Receive(CatalogLine);Receive("PILOT_ITEMS 900 0 1 1 0 3 1 0 0 0 0");Receive("ITEM_CRATE 903 7 3 0 0 0");
            if (OS.GetCmdlineUserArgs().Contains("--capture")) await CapturePreview();
            Receive("MATCH_END 1 BASE_DESTROYED 120");before=wire.Length;
            Shop.RequestBuy(7);InvokeMain("RequestRecall");
            Check(Crates.Count==0 && !Shop.Visible && wire.Length==before,"Match completion freezes purchases and recall");
            GD.Print("PASS: recovered marshal, accepted skill targets, catalog/equipment, purchase/upgrade/sell, crate viewport pickup/delivery, recall, effects and lifecycle cleanup");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString());GetTree().Quit(1); }
    }
    private void CheckCrewSkillTargets(MemoryStream wire)
    {
        Begin();
        Receive("UNIT 0 711 8 0 0 2");Receive("HP 711 500 500");
        Receive("UNIT 0 712 9 -2 2 1");Receive("HP 712 500 500");
        Receive("UNIT 1 713 8 1 2 2");Receive("HP 713 650 650");
        Unit enemy=Units.LiveUnits.Single(u=>u.UnitId==711), ally=Units.LiveUnits.Single(u=>u.UnitId==712);
        long sent=wire.Length;
        Check(!Skills.AcceptsTarget(0,enemy),"Enemy worker cannot be selected for hero Q");
        Units.RequestPilotSkill(Skills.Definition(0).Value,701,new SkillInput(0,enemy));
        Check(wire.Length==sent,"Direct hero skill request cannot bypass enemy worker exclusion");
        Receive("ABILITY UNIT 202 1 blessing ALLY 9 12 0");
        Check(!Skills.AcceptsTarget(1,ally),"Ally worker cannot be selected for hero buffs");
        Units.RequestPilotSkill(Skills.Definition(1).Value,701,new SkillInput(1,ally));
        Check(wire.Length==sent,"Direct hero skill request cannot bypass ally worker exclusion");
        Unit soldier=Units.LiveUnits.Single(u=>u.UnitId==713);
        Check(Skills.AcceptsTarget(0,soldier),"Military units remain selectable hero skill targets");
        Units.RequestPilotSkill(Skills.Definition(0).Value,701,new SkillInput(0,soldier));
        Check(After(wire,sent)=="SKILL 0 713\n","Hero skill commands still target soldiers normally");
        sent=wire.Length;
        Units.RequestContextOrder(enemy,enemy.GlobalPosition);
        Check(After(wire,sent)=="ATTACK 711 701\n","Workers remain valid hero basic attack targets");
        Check(SkillDescriptions.Passive(UnitCatalog.PilotMarshal).Contains(Lang.T("자신과 크루에게는 적용되지 않으며 같은 오라는 중첩되지 않습니다.")) &&
            SkillDescriptions.Active(UnitCatalog.PilotWolf,3,"wolf-devour",rank:1).Contains(Lang.T("크루는 파일럿 스킬 효과의 대상에서 제외됩니다.")),
            "Hero descriptions disclose worker exclusion");
    }
    private void CheckMarshalSkillTargets(MemoryStream wire)
    {
        Begin();
        Receive("UNIT 1 713 8 1 2 2");Receive("HP 713 100 100");
        Unit target=Units.LiveUnits.Single(unit=>unit.UnitId==713);
        var animation=Units.LiveUnits.Single(unit=>unit.UnitId==701).GetNode<MarshalAnimation>("MarshalAnimation");
        Node3D ShotTarget() => (Node3D)typeof(MarshalAnimation).GetField("_shotTarget",Private).GetValue(animation);
        long sent=wire.Length;
        Units.RequestPilotSkill(Skills.Definition(0).Value,701,new SkillInput(0,target));
        Check(After(wire,sent)=="SKILL 0 713\n" && ShotTarget()==null,
            "Skill input sends a request without starting target presentation");
        Receive("SKILL 701 0 713");
        Check(ShotTarget()==target,"Accepted skill targets the current visible unit");
        Receive("SKILL 701 0");
        Check(ShotTarget()==null,"Untargeted activation clears the previous shot target");
        Receive("SKILL 701 0 713");target.Hide();Receive("SKILL 701 0 713");
        Check(ShotTarget()==null,"Invisible unit cannot remain a shot target");
        target.Show();Receive("SKILL 701 0 713");Receive("REMOVE 713");Receive("SKILL 701 0 713");
        Check(ShotTarget()==null,"Removed or dying unit cannot remain a shot target");
        Receive("UNIT 1 713 8 2 1 2");Receive("HP 713 100 100");
        Unit replacement=Units.LiveUnits.Single(unit=>unit.UnitId==713);
        Receive("SKILL 701 0 713");
        Check(replacement!=target && ShotTarget()==replacement,"Reappearing ID resolves the current unit instance");
        Receive("SKILL 701 0 999999");
        Check(ShotTarget()==null,"Unknown target clears the previous shot target");

        Receive("BUILDING 6 714 2 1 0 0");Receive("HP 714 100 100");
        Receive("BUILDING_VISION 714 1");Fog.RefreshVision();
        Building building=Buildings.LiveBuildings.Single(item=>item.BuildingId==714);
        Receive("SKILL 701 0 714");
        Check(ShotTarget()==building,"Accepted skill can target a currently visible building");
        Receive("BUILDING_VISION 714 0");Fog.RefreshVision();Receive("SKILL 701 0 714");
        Check(ShotTarget()==null,"Server-hidden building cannot remain a shot target");
        Receive("BUILDING_VISION 714 1");Fog.RefreshVision();Receive("SKILL 701 0 714");
        Receive("BUILDING_HIDE 714");Receive("SKILL 701 0 714");
        Check(ShotTarget()==null,"Removed building cannot remain a shot target");
    }
    // 파일럿 호위대: 내 파일럿의 ESCORT 수만 장비 칸 아래 버튼으로 보이고, 버튼·N은 ESCORT_RELEASE 하나만 보냅니다.
    // 수는 서버 값만 따르고, 다른 파일럿의 값·잘못된 메시지는 무시합니다. 역할이 바뀌면 0으로 돌아가는 것은 본문에서 봅니다.
    private void CheckEscort(MemoryStream wire)
    {
        var button=(Button)Shop.FindChild("Escort",true,false);
        Check(button!=null && !Shop.EscortShown && Shop.EscortCount==0,"No escort hides the release button");
        long before=wire.Length;InvokeMain("RequestEscortRelease");
        Check(wire.Length==before,"Nothing to release sends nothing");
        Receive("ESCORT 8 3");Check(Shop.EscortCount==0 && !Shop.EscortShown,"Another hero's escort count is ignored");
        Receive("ESCORT 7 3");
        Check(Shop.EscortCount==3 && Shop.EscortShown && button.Text==Lang.F("호위대 {0}기 · 해산 [N]",3),"My hero's escort shows its size");
        Receive("ESCORT 7 -1");Receive("ESCORT 7");Receive("ESCORT x 2");
        Check(Shop.EscortCount==3,"Malformed escort messages keep the last count");
        before=wire.Length;button.EmitSignal(BaseButton.SignalName.Pressed);
        Check(After(wire,before)=="ESCORT_RELEASE\n" && Shop.EscortCount==3,"The button sends one release without predicting the result");
        Receive("ESCORT 7 0");Check(!Shop.EscortShown,"The server's zero hides the button");
        Receive("ESCORT 7 2");Check(Shop.EscortCount==2,"A new count replaces the last one");
    }

    private void CheckItemTiers(MemoryStream wire)
    {
        Begin();
        string catalog = CatalogLine[..^1] + ",{\"id\":13,\"key\":\"emperor_sword\",\"name\":\"황제의 대검\",\"description\":\"공격력 +200\",\"cost\":900,\"from\":7,\"tier\":3}]";
        Receive(catalog);
        Check(Shop.Catalog.Count == 4 && Shop.Catalog[13].Tier == 3 && Shop.Catalog[7].Tier == 2,
            "Catalog parses three tiers and infers legacy item tiers from ancestry");
        Receive("PILOT_ITEMS 1000 1 1 7 0 0 0 0 0 0 0 2");
        long sent = wire.Length;
        Shop.RequestBuy(13);
        Check(wire.Length == sent && Shop.BuyBlockReason(13) == Lang.F("아군 HQ {0}티어 필요", 3), "Forge cannot bypass tier-three town hall requirement");
        Receive("PILOT_ITEMS 1000 1 0 7 0 0 0 0 0 0 0 3");
        Shop.RequestBuy(13);
        Check(After(wire,sent) == "BUY_ITEM 13\n" && Shop.Inventory.Items[0] == 7 && Shop.Inventory.Gold == 1000,
            "Tier-three purchase needs no forge and awaits server inventory confirmation");
        Receive("PILOT_ITEMS 1000 1 0 13 0 0 0 0 0 0 0 3");
        Check(Shop.BuyBlockReason(1) == Lang.T("보유한 계열") && Shop.BuyBlockReason(7) != null &&
            ((Button)Shop.FindChild("Slot0",true,false)).TooltipText.Contains("950 G"),
            "Tier-three ownership blocks base duplicates and sale value includes both ancestors");
        Receive("PILOT_ITEMS 1000 1 0 7 1 0 0 0 0 0 0 3");
        Check(Shop.BuyBlockReason(13) == Lang.T("이전 단계 장비 수령 필요"), "Pending tier-two delivery cannot be upgraded");
        var inventory = Shop.Inventory;
        Receive("PILOT_ITEMS 1000 1 0 7 0 0 0 0 0 0 0 4");
        Check(Shop.Inventory == inventory, "Invalid appended team tier cannot replace inventory");
        Receive("PILOT_ITEMS 1000 1 1 7 0 0 0 0 0 0 0");
        Check(Shop.Inventory.TeamTier == 1 && Shop.BuyBlockReason(13) != null, "Legacy inventory is parsed conservatively without unlocking tiers");
        Check(!PilotItemDefinition.TryParseCatalog(catalog.Replace("\"from\":7", "\"from\":13"),out _) &&
            !PilotItemDefinition.TryParseCatalog(catalog.Replace("\"tier\":3", "\"tier\":2"),out _),
            "Cyclic ancestry and mismatched tier catalogs are rejected");
    }
    private void CheckSkillProgression(MemoryStream wire)
    {
        Receive("PILOT_SKILLS 202 1 0 0 0 0 0 0 0");
        Check(Skills.CanUse(0) && Skills.CanUse(1) && Skills.CanUse(2) && !Skills.CanUse(3),"QWE available, R locked at level 1");
        long start=wire.Length;Skills.RequestUpgrade(3);Check(wire.Length==start,"Level 1 cannot learn R");
        Receive("PILOT_SKILLS 202 5 4 0 0 0 0 0 0");
        Check(Skills.CanUpgrade(3),"R can be learned at level 5");
        using var learn=new InputEventKey { Pressed=true,Keycode=Key.R,CtrlPressed=true };
        Check(Skills.TryHandleShortcut(learn) && After(wire,start)=="UPGRADE_SKILL 3\n","Ctrl+R sends exactly one learn command");
        Check(!Skills.CanUse(3) && Skills.Progress?.Points==4,"UI waits for server confirmation");
        start=wire.Length;learn.Echo=true;Skills.TryHandleShortcut(learn);Check(wire.Length==start,"Repeat key does not spend twice");
        Receive("PILOT_SKILLS 202 5 3 1 0 0 0 0 0");
        var ultimateButton=Skills.GetNode<Button>("Content/Slots/RSlot/Upgrade");
        for (int level=5;level<10;level++)
        {
            Receive($"PILOT_SKILLS 202 {level} {level-2} 1 0 0 0 0 0");
            Check(Skills.CanUse(3) && !Skills.CanUpgrade(3) && ultimateButton.Disabled &&
                ultimateButton.TooltipText.Contains(Lang.T("10레벨부터 1포인트로 궁극기 강화")),"Learned R usable but upgrade locked before level 10");
            start=wire.Length;learn.Echo=false;Skills.TryHandleShortcut(learn);ultimateButton.EmitSignal(Button.SignalName.Pressed);
            Check(wire.Length==start,"Locked R upgrade sends no command by shortcut or button");
        }
        Receive("PILOT_SKILLS 202 10 8 1 0 0 0 0 0");
        Check(Skills.CanUpgrade(3) && !ultimateButton.Disabled,"R upgrade unlocks at level 10");
        start=wire.Length;Skills.TryHandleShortcut(learn);
        Check(After(wire,start)=="UPGRADE_SKILL 3\n","Ctrl+R upgrades at level 10");
        Receive("PILOT_SKILLS 202 10 7 1 0 0 0 1 0");
        Check(!Skills.CanUpgrade(3),"R upgrade cap is one");
        var progress=Skills.Progress;
        Receive("PILOT_SKILLS 202 5 1 1 0 0 0 2 0");Receive("PILOT_SKILLS 202 5 99 1 0 0 0 1 0");Receive("PILOT_SKILLS 200 5 4 0 0 0 0 0 0");
        Check(Skills.Progress==progress,"Malformed and foreign progression rejected");
        Receive("PILOT_SKILLS 202 10 1 1 4 2 0 1 0");
        Check(!Skills.CanUpgrade(0) && Skills.CanUpgrade(1),"Basic skill caps at four");
        var button=Skills.GetNode<Button>("Content/Slots/WSlot/Upgrade");
        start=wire.Length;button.EmitSignal(Button.SignalName.Pressed);
        Check(After(wire,start)=="UPGRADE_SKILL 1\n","Upgrade button sends the same authoritative command");
        Receive("SKILL_ACTIVE 701 1 1");Check(!Skills.CanUpgrade(1),"Running skill cannot be upgraded");
        Receive("RESPAWN 900");Receive("REMOVE 701");Receive("UNIT 202 702 7 -4 0 1");Receive("HP 702 3200 3200");
        Check(Skills.Progress?.Q==4 && Skills.Progress?.R==1 && Skills.CanUse(3),"Respawn preserves learned ranks");
        Receive("WELCOME 7 1 PILOT 200");Receive("UNIT 200 802 7 -4 0 1");Receive("HP 802 3000 3000");
        Receive("ABILITY UNIT 200 3 wolf-devour ALLY 8 40 0");Receive("PILOT_SKILLS 200 10 7 1 0 0 0 1 0");
        Receive("PILOT_ABILITY UNIT 200 3 wolf-devour SELF 0 40 0");
        Receive("ABILITY UNIT 200 3 wolf-devour ALLY 8 40 0");
        Check(Skills.Definition(3)?.Target==SkillTargetMode.Self,"Own upgraded definition overrides global catalog");
        Receive("WOLF 802 0 0 3");Check(Skills.StatusText.Contains(Lang.F("R · 강화 공격 {0}회",3)),"Remaining devour attacks displayed");
        Check(Skills.CanUpgrade(4),"Passive can spend the same point pool");
        start=wire.Length;
        using var passiveKey=new InputEventKey { Pressed=true,Keycode=Key.P,CtrlPressed=true };
        Check(Skills.TryHandleShortcut(passiveKey) && After(wire,start)=="UPGRADE_SKILL 4\n","Ctrl+P upgrades passive without casting");
        Check(Skills.Progress?.Passive==0 && Skills.Progress?.Points==7,"Passive rank waits for server acknowledgement");
        start=wire.Length;passiveKey.Echo=true;Skills.TryHandleShortcut(passiveKey);Check(wire.Length==start,"Holding Ctrl+P does not repeat spend");
        using var plainP=new InputEventKey { Pressed=true,Keycode=Key.P };
        Check(!Skills.TryHandleShortcut(plainP),"Passive cannot be cast with P");
        Receive("PILOT_SKILLS 200 10 6 1 0 0 0 1 1");
        var passivePanel=Skills.GetNode<Control>("Content/Slots/PassiveSlot/Passive");
        Check(passivePanel.TooltipText.Contains("+6%") && passivePanel.TooltipText.Contains("+60%"),"Wolf passive tooltip follows server rank");
        var passiveButton=Skills.GetNode<Button>("Content/Slots/PassiveSlot/Upgrade");
        start=wire.Length;passiveButton.EmitSignal(Button.SignalName.Pressed);
        Check(After(wire,start)=="UPGRADE_SKILL 4\n","Passive button uses same command as shortcut");
        Receive("PILOT_SKILLS 200 10 3 1 0 0 0 1 4");
        Check(!Skills.CanUpgrade(4) && passiveButton.Disabled && passivePanel.TooltipText.Contains("+14%") &&
            passivePanel.TooltipText.Contains(Lang.T("최대 중첩 명중 시 대상 최대 체력 10% 추가 피해.\nQ 배율은 추가 피해에 곱하지 않으며, 대상 피해 감소·보호막이 적용됩니다.")),"Passive caps at four and displays full-charge talent");
        progress=Skills.Progress;
        Receive("PILOT_SKILLS 200 10 2 1 0 0 0 1 5");Receive("PILOT_SKILLS 200 10 4 1 0 0 0 1 4");
        Check(Skills.Progress==progress,"Invalid passive rank/budget rejected");
        Receive("RESPAWN 900");Receive("REMOVE 802");Receive("UNIT 200 803 7 -4 0 1");Receive("HP 803 3000 3000");
        Check(Skills.Progress?.Passive==4,"Passive persists across death and respawn");
        Receive("WELCOME 7 1 COMMANDER");
        Check(Skills.Progress==null && !Skills.CanUpgrade(0),"Role change clears progression");
        Check(!PilotSkillProgressSnapshot.TryParse("PILOT_SKILLS 200 4 2 1 0 0 0 0 0".Split(' '),out _) &&
            !PilotSkillProgressSnapshot.TryParse("PILOT_SKILLS 200 9 6 1 0 0 0 1 0".Split(' '),out _) &&
            !PilotSkillProgressSnapshot.TryParse("PILOT_SKILLS 200 5 -1 0 0 0 0 0 0".Split(' '),out _) &&
            !PilotSkillProgressSnapshot.TryParse($"PILOT_SKILLS 200 {PilotSkillProgressSnapshot.MaxPilotLevel+1} {PilotSkillProgressSnapshot.MaxPilotLevel} 0 0 0 0 0 0".Split(' '),out _) &&
            PilotSkillProgressSnapshot.TryParse($"PILOT_SKILLS 200 {PilotSkillProgressSnapshot.MaxPilotLevel} {PilotSkillProgressSnapshot.MaxPilotLevel-1} 0 0 0 0 0 0".Split(' '),out _),"Invalid progression levels/points rejected; max level accepted");
    }
    private void CheckManaSync(MemoryStream wire)
    {
        foreach (string invalid in new[] { "MANA 0 1 9", "MANA 701 -1 9", "MANA 701 10 9", "MANA 701 0 0", "MANA 701 1.5 9", "MANA 701 NaN 9", "MANA 701 2 9 extra" })
            Check(!ManaSnapshot.TryParse(invalid.Split(' '), out _), "Malformed mana must be rejected");
        foreach (string invalid in new[] { "MANA_COST 0 0 1", "MANA_COST 202 4 1", "MANA_COST 202 -1 1", "MANA_COST 202 0 -1", "MANA_COST 202 0 NaN", "MANA_COST 202 0 Infinity", "MANA_COST 202 0 1 extra" })
            Check(!ManaCostSnapshot.TryParse(invalid.Split(' '), out _), "Malformed mana costs must be rejected");
        Check(Skills.CanUse(1), "Old servers without a mana contract remain usable");
        Receive("MANA_COST 202 1 35");
        Check(!Skills.CanUse(1), "Known mana cost waits for authoritative current mana");
        Receive("MANA 701 34 91");
        Receive("MANA_COST 200 1 0");
        long before = wire.Length;
        using var cast = new InputEventKey { Pressed = true, Keycode = Key.W };
        Skills.TryHandleShortcut(cast);
        Skills.GetNode<Button>("Content/Slots/WSlot/W").EmitSignal(Button.SignalName.Pressed);
        Check(wire.Length == before && !Skills.CanUse(1), "Insufficient mana blocks keyboard and button without sending commands");
        Receive("MANA 701 35 91");
        Receive("MANA 701 92 91");
        Receive("MANA_COST 202 1 NaN");
        Check(Skills.CanUse(1) && Skills.CurrentMana == 35 && Skills.ManaCost(1) == 35,
            "Exact cost enables casting; malformed updates preserve last values");
        Skills.TryHandleShortcut(cast);
        Check(After(wire, before) == "SKILL 1\n" && Skills.CurrentMana == 35,
            "Casting sends one request and does not spend mana or start cooldown optimistically");
        Receive("UNIT 202 999 8 2 0 2"); Receive("MANA 999 13 77");
        Check(Units.TryGetUnit(999, out var enemy) && enemy.Mana == new ManaSnapshot(999, 13, 77) && Skills.CurrentMana == 35,
            "Visible enemy mana belongs to inspection only");
        Receive("HIDE 999"); Receive("MANA 999 77 77");
        Receive("UNIT 202 999 8 2 0 2");
        Check(Units.TryGetUnit(999, out enemy) && enemy.Mana == null, "A reappearing unit cannot retain hidden or late mana");
        Receive("RESPAWN 900"); Receive("REMOVE 701"); Receive("MANA 701 91 91");
        Check(Skills.CurrentMana == null && !Skills.CanUse(1), "Death clears mana and blocks stale casts");
        Receive("UNIT 202 702 7 -4 0 1"); Receive("HP 702 300 300");
        Check(!Skills.CanUse(1), "Respawn waits for the new unit's mana snapshot");
        Receive("MANA 702 91 91");
        Check(Skills.CanUse(1), "Respawn binds mana to the new authoritative unit");
        Receive($"MAP 2 {Map.MapHash}");
        Check(Skills.CurrentMana == null && Skills.ManaCost(1) == null, "Map reset clears mana and costs");
    }

    private void Begin()
    {
        Receive($"MAP 2 {Map.MapHash}");Receive("WORLD_READY");Receive("WELCOME 7 1 PILOT 202");
        Receive("SIGHT UNIT 202 10");Receive("UNIT 202 701 7 -4 0 1");Receive("HP 701 3200 3200");Receive("TICK 300");
        Receive("ABILITY UNIT 202 0 marshal-shot ENEMY 7 7 0");
        Receive("ABILITY UNIT 202 1 marshal-bulwark SELF 0 12 0");
        Receive("ABILITY UNIT 202 2 marshal-march SELF 0 12 0");
        Receive("ABILITY UNIT 202 3 marshal-command SELF 0 60 0");
        Units.Camera.Size=26;CameraNavigation.FocusGround(Units.Camera,Vector3.Zero);
    }
    private async Task CapturePreview()
    {
        Units.Camera.Size=19;CameraNavigation.FocusGround(Units.Camera,new Vector3(-2,0,0));
        Receive("UNIT 202 720 8 -1 -3 2");Receive("HP 720 3200 3200");
        Receive("UNIT 0 721 7 1 3 1");Receive("HP 721 500 500");
        Receive("ITEM_CRATE 904 7 1 721 1 3");Receive("MARSHAL 701 420 1200");
        Receive("PILOT_SKILLS 202 10 3 1 1 1 0 0 3");
        Shop.Toggle();await Flush();
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        using Image image=GetViewport().GetTexture().GetImage();
        Check(image.SavePng("res://docs/images/recovered-client.png")==Error.Ok,"Save recovery preview");
    }
    private static void CheckParsers()
    {
        Check(SkillActivationSnapshot.TryParse("SKILL 701 0 713".Split(' '),out var targeted) && targeted.TargetId==713 && !targeted.Empowered &&
            SkillActivationSnapshot.TryParse("SKILL 701 2 713 EMPOWERED".Split(' '),out var empowered) && empowered.TargetId==713 && empowered.Empowered,
            "Targeted activations preserve the server target and empowered flag");
        Check(SkillActivationSnapshot.TryParse("SKILL 701 0".Split(' '),out var untargeted) && untargeted.TargetId==null &&
            SkillActivationSnapshot.TryParse("SKILL 701 2 713 -2 EMPOWERED".Split(' '),out var point) && point.TargetId==null && point.Empowered,
            "Self and point activations do not infer a target ID from coordinates");
        foreach (string invalid in new[] { "SKILL 701 0 0", "SKILL 701 0 -1", "SKILL 701 0 nope", "SKILL 701 2 NaN 0" })
            Check(!SkillActivationSnapshot.TryParse(invalid.Split(' '),out _),"Invalid skill target or coordinates are rejected");
        Check(PilotItemDefinition.TryParseCatalog(CatalogLine,out var defs) && defs.Length==3 && defs[2].From==1,"Catalog with Korean names and upgrade lineage");
        Check(!PilotItemDefinition.TryParseCatalog("ITEM_CATALOG [null]",out _) &&
            !PilotInventorySnapshot.TryParse("PILOT_ITEMS 5 0 0 0 1 0 0 0 0 0 0".Split(' '),out _) &&
            !PilotInventorySnapshot.TryParse("PILOT_ITEMS -1 0 0 0 0 0 0 0 0 0 0".Split(' '),out _) &&
            !ItemCrateSnapshot.TryParse("ITEM_CRATE 9 7 1 0 NaN 0".Split(' '),out _) &&
            !RecallSnapshot.TryParse("RECALL 7 300 200".Split(' '),out _) &&
            !MarshalEffectSnapshot.TryParse("MARSHAL 0 0 0".Split(' '),out _),"Reject invalid wire data");
    }
    private static string After(MemoryStream stream,long start) => Encoding.UTF8.GetString(stream.ToArray()[(int)start..]).Replace("\r\n","\n");
    private void Receive(string line) => InvokeMain("OnMessage",line);
    private void InvokeMain(string method,params object[] args) => typeof(Main).GetMethod(method,Private).Invoke(this,args);
    private static void Check(bool condition,string message) { if (!condition) throw new InvalidOperationException(message); }
    private async Task Flush()
    { await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame); }
    private void RightClick(Node3D target)
    {
        Vector2 point=Units.Camera.UnprojectPosition(target.GlobalPosition+Vector3.Up*.4f);
        using var motion=new InputEventMouseMotion { Position=point,GlobalPosition=point };GetViewport().PushInput(motion,true);
        using var click=new InputEventMouseButton { Position=point,GlobalPosition=point,Pressed=true,ButtonIndex=MouseButton.Right,ButtonMask=MouseButtonMask.Right };
        GetViewport().PushInput(click,true);click.Pressed=false;click.ButtonMask=0;GetViewport().PushInput(click,true);
    }
}
