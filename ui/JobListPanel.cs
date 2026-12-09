using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// 지휘관 생산 패널의 작업 목록: 우리 팀 작업판(JOB)을 명령 패널 바로 위에 짧게 보여 줍니다.
// 건설은 한 줄씩(누르면 그 자리로 카메라, ✕는 JOB_CANCEL), 다듬기 조각·그루터기 뽑기·운반·줍기는 종류마다 한 줄로 모읍니다.
// 상태: 공격받는 중 · 노동자 없음 · 자재 기다림 · 대기 · 노동자 가는 중 · 짓는 중. 운반 짐은 따로 취소하지 않습니다(그 일을 취소).
public partial class JobListPanel : PanelContainer
{
    public const int MaxBuildRows = 5;
    public BuildingManager Buildings;
    public UnitManager Units;
    public MapWorld Map;
    public event Action<Vector3> FocusRequested;

    // 생산 패널을 보는 동안만 켭니다. 작업이 없으면 숨깁니다.
    public bool Shown
    {
        get => _shown;
        set { _shown = value; Refresh(); }
    }
    public IReadOnlyList<string> RowTexts => _rowTexts;
    public string HeaderText => _header?.Text ?? "";

    private readonly List<string> _rowTexts = new();
    private VBoxContainer _rows;
    private Label _header;
    private bool _shown;
    private double _clock;

    public override void _Ready()
    {
        Name = "JobList";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.BottomRight);
        // 명령 패널(286×216)과 생산 쪽 탭(F1~F3) 위에서 위로 자랍니다.
        OffsetLeft = -286; OffsetRight = 0; OffsetTop = -250; OffsetBottom = -250;
        GrowHorizontal = GrowDirection.Begin;
        GrowVertical = GrowDirection.Begin;
        var frame = Hud.Frame(6, bandOnTop: true);
        AddThemeStyleboxOverride("panel", frame);
        var content = new VBoxContainer { Name = "Content" };
        content.AddThemeConstantOverride("separation", 2);
        AddChild(content);
        _header = Hud.NewLabel("", 12, Hud.BrassLight, outline: true);
        _header.Name = "Header";
        content.AddChild(_header);
        _rows = new VBoxContainer { Name = "Rows" };
        _rows.AddThemeConstantOverride("separation", 1);
        content.AddChild(_rows);
        if (GodotObject.IsInstanceValid(Buildings)) Buildings.JobsChanged += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(Buildings)) Buildings.JobsChanged -= Refresh;
    }

    // 노동자 수(노동자 없음 표시)는 JOB 없이도 바뀌므로 보는 동안 0.5초마다 다시 씁니다.
    public override void _Process(double delta)
    {
        if (!Visible) return;
        _clock += delta;
        if (_clock < .5) return;
        _clock = 0;
        Refresh();
    }

    public void Refresh()
    {
        if (_rows == null) return;
        _rowTexts.Clear();
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        List<WorkJob> jobs = GodotObject.IsInstanceValid(Buildings) ? Buildings.Jobs.Values.OrderBy(job => job.Id).ToList() : new();
        Visible = _shown && jobs.Count > 0;
        if (!Visible) return;
        bool noWorkers = OwnWorkers() == 0;
        int danger = jobs.Count(job => job.Danger);
        _header.Text = danger > 0 ? Lang.F("작업 {0} · 위험 {1}", jobs.Count, danger) : Lang.F("작업 {0}", jobs.Count);

        List<WorkJob> builds = jobs.Where(job => job.IsBuild).ToList();
        foreach (WorkJob job in builds.Take(MaxBuildRows))
        {
            (string status, Color color) = Status(job, noWorkers);
            AddRow(BuildingCatalog.Name(job.Target), status, color, new Vector3(job.X, 0, job.Z), job.Id);
        }
        if (builds.Count > MaxBuildRows)
            AddRow(Lang.F("건설 {0}개 더", builds.Count - MaxBuildRows), "", Hud.Muted, null, 0);

        List<WorkJob> roads = jobs.Where(job => job.IsRoad).ToList();
        if (roads.Count > 0) AddGroup(roads, Lang.F("다듬기 조각 {0}개", roads.Count), Lang.T("다듬는 중"), noWorkers, RoadPoint(roads[0]));
        List<WorkJob> stumps = jobs.Where(job => job.IsStump).ToList();
        if (stumps.Count > 0)
            AddGroup(stumps, Lang.F("그루터기 뽑기 {0}개", stumps.Count), Lang.T("뽑는 중"), noWorkers, new Vector3(stumps[0].X, 0, stumps[0].Z));
        List<WorkJob> hauls = jobs.Where(job => job.IsHaul).ToList();
        if (hauls.Count > 0)
            AddGroup(hauls, Lang.F("자재 운반 {0}짐", hauls.Count), Lang.T("나르는 중"), noWorkers, new Vector3(hauls[0].X, 0, hauls[0].Z));
        List<WorkJob> pickups = jobs.Where(job => job.IsPickup).ToList();
        if (pickups.Count > 0)
            AddGroup(pickups, Lang.F("흘린 더미 줍기 {0}개", pickups.Count), Lang.T("줍는 중"), noWorkers, new Vector3(pickups[0].X, 0, pickups[0].Z));
    }

    // 조각처럼 작은 작업은 한 줄로 묶어 셉니다.
    private void AddGroup(List<WorkJob> group, string name, string working, bool noWorkers, Vector3? focus)
    {
        int danger = group.Count(job => job.Danger), waiting = group.Count(job => job.Worker == 0 && !job.Danger);
        (string status, Color color) = danger > 0 ? (Lang.F("위험 {0}", danger), Hud.Bad) :
            waiting > 0 ? (noWorkers ? Lang.T("노동자 없음") : Lang.F("대기 {0}", waiting), Hud.Warning) : (working, Hud.Good);
        AddRow(name, status, color, focus, 0);
    }

    private static (string, Color) Status(WorkJob job, bool noWorkers) =>
        job.Danger ? (Lang.T("공격받는 중"), Hud.Bad) :
        job.AwaitingMaterials ? (Lang.F("자재 {0} 기다림", job.Amount), Hud.Warning) :
        job.Worker == 0 ? noWorkers ? (Lang.T("노동자 없음"), Hud.Warning) : (Lang.T("노동자 기다림"), Hud.Muted) :
        job.Placed ? (Lang.T("짓는 중"), Hud.Good) : (Lang.T("노동자 가는 중"), Hud.Text);

    private int OwnWorkers()
    {
        if (!GodotObject.IsInstanceValid(Units)) return 0;
        int count = 0;
        foreach (Unit unit in Units.LiveUnits)
            if (GodotObject.IsInstanceValid(unit) && unit.UnitType == UnitCatalog.Worker && unit.OwnerId == Units.LocalPlayerId) count++;
        return count;
    }

    private Vector3? RoadPoint(WorkJob job)
    {
        if (!GodotObject.IsInstanceValid(Map)) return null;
        int piece = Buildings.RoadTerms is RoadDefinition terms ? terms.PieceCells : 1;
        return new Vector3(Map.GridOrigin.X + (job.X + piece / 2f) * Map.CellSize, 0, Map.GridOrigin.Y + (job.Z + piece / 2f) * Map.CellSize);
    }

    private void AddRow(string name, string status, Color color, Vector3? focus, uint cancelJob)
    {
        _rowTexts.Add(status.Length > 0 ? $"{name} · {status}" : name);
        var row = new HBoxContainer { Name = $"Row{_rows.GetChildCount()}" };
        row.AddThemeConstantOverride("separation", 4);
        _rows.AddChild(row);
        var main = new Button
        {
            Name = "Focus", Flat = true, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = name, ClipText = true,
            TooltipText = focus.HasValue ? Lang.T("눌러서 그 자리로 카메라 이동") : ""
        };
        main.AddThemeFontSizeOverride("font_size", 12);
        main.AddThemeColorOverride("font_color", Hud.Text);
        if (focus is Vector3 point) main.Pressed += () => FocusRequested?.Invoke(point);
        else main.Disabled = true;
        row.AddChild(main);
        if (status.Length > 0)
        {
            Label state = Hud.NewLabel(status, 12, color);
            state.Name = "Status";
            state.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(state);
        }
        if (cancelJob == 0) return;
        var cancel = new Button { Name = "Cancel", Text = "✕", Flat = true, FocusMode = FocusModeEnum.None, TooltipText = Lang.T("작업 취소 (세우기 전이면 비용을 모두 돌려받음)") };
        cancel.AddThemeFontSizeOverride("font_size", 12);
        cancel.AddThemeColorOverride("font_color", Hud.Muted);
        cancel.Pressed += () => Units?.RequestCancelJob(cancelJob);
        row.AddChild(cancel);
    }
}
