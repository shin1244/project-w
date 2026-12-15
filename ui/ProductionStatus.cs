using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// 자원 패널 바로 아래(지휘관만): 우리 건물에서 생산 중·대기 중인 유닛의 종류와 수, 진행 중인 업그레이드·연구와 남은 시간.
// 서버가 보낸 QUEUE·TEAM_TIER·ARMY_UPGRADE·*_RESEARCH·KNIGHT_PLATE를 읽기만 하고 숫자를 따로 계산하지 않습니다.
// 매 프레임이 아니라 PollSeconds마다 다시 그립니다. 생산·연구가 하나도 없으면 숨습니다.
public partial class ProductionStatus : PanelContainer
{
    public UnitManager Units;
    public BuildingManager Buildings;
    private const double PollSeconds = .25;
    private static readonly uint[] UnitOrder =
    {
        UnitCatalog.Worker, UnitCatalog.Knight, UnitCatalog.Archer, UnitCatalog.Medic, UnitCatalog.FlameAutomaton, UnitCatalog.SteamArtillery
    };
    private VBoxContainer _rows;
    private SelectionPortraits _portraits;
    private double _poll;
    private string _shown = "";

    // 한 줄: 그림, 이름, 오른쪽 상태(대기 수·진행률·남은 초)
    public readonly record struct Entry(Texture2D Icon, string Name, string State);

    public IReadOnlyList<Entry> Entries { get; private set; } = Array.Empty<Entry>();

    private const float MinWidth = 150;

    public override void _Ready()
    {
        Name = "ProductionStatus";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        // 자원 패널(Main.tscn Stock: 오른쪽 위 8~42) 아래, 오른쪽 끝을 맞춥니다.
        OffsetLeft = -12 - MinWidth; OffsetRight = -12; OffsetTop = 58;
        GrowHorizontal = GrowDirection.Begin;
        var frame = Hud.Casting(7);
        frame.ContentMarginLeft = frame.ContentMarginRight = 16;
        AddThemeStyleboxOverride("panel", frame);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _rows.AddThemeConstantOverride("separation", 2);
        AddChild(_rows);
        _portraits = new SelectionPortraits { Name = "Portraits" };
        AddChild(_portraits);
    }

    private bool Available => GodotObject.IsInstanceValid(Units) && GodotObject.IsInstanceValid(Buildings) &&
        Units.LocalTeam != 0 && Units.CommanderControl && !Units.Spectating;

    public override void _Process(double delta)
    {
        _poll -= delta;
        if (_poll > 0) return;
        _poll = PollSeconds;
        Refresh();
    }

    public void Refresh()
    {
        Entries = Available ? Collect() : Array.Empty<Entry>();
        string signature = string.Join("|", Entries.Select(e => e.Name + ":" + e.State));
        Visible = Entries.Count > 0;
        if (signature == _shown) return;
        _shown = signature;
        foreach (Node child in _rows.GetChildren()) { _rows.RemoveChild(child); child.QueueFree(); }
        foreach (Entry entry in Entries) _rows.AddChild(Row(entry));
        Fit();
        CallDeferred(MethodName.Fit);
    }

    // 오른쪽 끝을 자원 패널에 맞춘 채 내용 크기로 줄입니다(ResetSize는 왼쪽을 고정하므로 직접 맞춤).
    private void Fit()
    {
        Vector2 min = GetCombinedMinimumSize();
        float width = Mathf.Max(MinWidth, min.X);
        OffsetRight = -12; OffsetLeft = -12 - width;
        OffsetBottom = OffsetTop + min.Y;
    }

    private List<Entry> Collect()
    {
        var entries = new List<Entry>();
        uint team = Units.LocalTeam;
        var buildings = Buildings.LiveBuildings.Where(b => GodotObject.IsInstanceValid(b) && b.SideId == team).ToList();
        foreach (uint type in UnitOrder)
        {
            int count = buildings.Sum(b => b.ProductionQueue.Count(queued => queued == type));
            if (count == 0) continue;
            // 그 종류를 맨 앞에서 만드는 건물 중 가장 많이 진행된 것
            int percent = buildings.Where(b => b.ProductionQueue.Count > 0 && b.ProductionQueue[0] == type)
                .Select(b => b.ProductionPercent).DefaultIfEmpty(-1).Max();
            string state = percent >= 0 ? Lang.F("×{0} · {1}%", count, percent) : Lang.F("×{0} 대기", count);
            entries.Add(new Entry(_portraits.GetPortrait(Units.SceneFor(type)), UnitCatalog.Name(type), state));
        }
        TeamTierSnapshot tier = Buildings.TeamTier(team);
        if (tier.Upgrading) entries.Add(Research("command-upgrade", Lang.F("HQ {0}티어", tier.TargetTier), tier.Remaining));
        ArmyUpgradeSnapshot army = Buildings.ArmyUpgrade(team);
        if (army.Attack.Researching)
            entries.Add(Research("research-attack", Lang.F("공격력 {0}단계", army.Attack.TargetLevel), army.Attack.Remaining));
        if (army.Hp.Researching)
            entries.Add(Research("research-armor", Lang.F("체력 {0}단계", army.Hp.TargetLevel), army.Hp.Remaining));
        if (Buildings.KnightResearch(team) is { Researching: true, Unlocked: false } knight)
            entries.Add(Research("research-wire", Lang.T("와이어 돌진"), knight.Remaining));
        if (Buildings.ItemResearch(team) is { Researching: true, Unlocked: false } item)
            entries.Add(Research("research-discount", Lang.T("아이템 할인"), item.Remaining));
        if (Buildings.KnightPlate(team) is { Researching: true, Unlocked: false } plate)
            entries.Add(new Entry(_portraits.GetPortrait(Units.SceneFor(UnitCatalog.Knight)),
                Lang.F("{0} 강화", UnitCatalog.Name(UnitCatalog.Knight)), Seconds(plate.Remaining)));
        if (Buildings.FlameResearch(team) is { Researching: true, Unlocked: false } flame)
            entries.Add(new Entry(_portraits.GetPortrait(Units.SceneFor(UnitCatalog.FlameAutomaton)),
                Lang.F("{0} 가속", UnitCatalog.Name(UnitCatalog.FlameAutomaton)), Seconds(flame.Remaining)));
        return entries;
    }

    private static Entry Research(string icon, string name, double remaining) =>
        new(GD.Load<Texture2D>($"res://ui/icons/{icon}.svg"), name, Seconds(remaining));

    private static string Seconds(double remaining) => Lang.F("{0:0}초", Math.Max(0, Math.Ceiling(remaining)));

    private static Control Row(Entry entry)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(new TextureRect
        {
            Texture = entry.Icon, CustomMinimumSize = new Vector2(22, 22), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
        });
        var name = new Label { Text = entry.Name, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        Hud.Paint(name, Hud.CaptionSize + 1, Hud.Text);
        row.AddChild(name);
        var state = new Label { Text = entry.State, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        Hud.Paint(state, Hud.CaptionSize + 1, Hud.BrassLight);
        row.AddChild(state);
        return row;
    }
}
