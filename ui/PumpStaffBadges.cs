using Godot;
using System;
using System.Collections.Generic;

// 지휘관 화면에서 우리 편 완성된 시추탑·석탄 시추기 위에 [-] [N] [+]를 띄웁니다. N은 서버 PUMP_STAFF의
// 목표 인원이고, 누르면 선택하지 않아도 PUMP_WORKERS를 보냅니다(UnitManager.CanSetPumpStaffOnMap).
// 전장 위 표식이라 HUD 판에 가리는 곳에서는 숨깁니다(AttackAlerts.Covered).
public partial class PumpStaffBadges : Control
{
    public Camera3D Camera { get; set; }
    public BuildingManager Buildings { get; set; }
    public UnitManager Units { get; set; }
    public AttackAlerts Cover { get; set; }

    private const float LiftPixels = 10; // 체력바 높이에서 조금 더 위

    private sealed class Badge
    {
        public HBoxContainer Box;
        public Button Less, More;
        public Label Count;
    }

    private readonly Dictionary<uint, Badge> _badges = new();
    private readonly HashSet<uint> _seen = new();

    public override void _Ready()
    {
        Name = "PumpStaffBadges";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta) => Refresh();

    public void Refresh()
    {
        _seen.Clear();
        bool active = GodotObject.IsInstanceValid(Camera) && GodotObject.IsInstanceValid(Buildings) && GodotObject.IsInstanceValid(Units) &&
            Units.CommanderControl && !Units.Spectating;
        if (active)
        {
            Rect2 screen = GetViewport().GetVisibleRect();
            foreach (Building pump in Buildings.LiveBuildings)
            {
                if (!Shows(pump)) continue;
                Vector3 top = pump.GlobalPosition + Vector3.Up * pump.HealthBarHeight;
                if (Camera.IsPositionBehind(top)) continue;
                Vector2 at = Camera.UnprojectPosition(top) - new Vector2(0, LiftPixels);
                if (!screen.HasPoint(at) || GodotObject.IsInstanceValid(Cover) && Cover.Covered(at, 0)) continue;
                _seen.Add(pump.BuildingId);
                Show(pump, at);
            }
        }
        List<uint> gone = null;
        foreach (var (id, badge) in _badges)
        {
            if (_seen.Contains(id)) continue;
            badge.Box.Visible = false;
            if (!GodotObject.IsInstanceValid(Buildings) || !Buildings.TryGetBuilding(id, out _)) (gone ??= new()).Add(id);
        }
        if (gone != null)
            foreach (uint id in gone)
            {
                _badges[id].Box.QueueFree();
                _badges.Remove(id);
            }
    }

    private bool Shows(Building pump) => GodotObject.IsInstanceValid(pump) && BuildingManager.IsPump(pump.BuildingType) &&
        pump.SideId == Units.LocalTeam && !pump.IsUnderConstruction && !pump.IsGhost && pump.Staff.HasValue && pump.IsVisibleInTree();

    private void Show(Building pump, Vector2 at)
    {
        if (!_badges.TryGetValue(pump.BuildingId, out Badge badge))
        {
            badge = Create(pump.BuildingId);
            _badges[pump.BuildingId] = badge;
        }
        PumpStaff staff = pump.Staff.Value;
        badge.Count.Text = staff.Wanted.ToString();
        // 아직 다 모이지 않았으면 흐린 글자로 보여 줍니다.
        badge.Count.AddThemeColorOverride("font_color", staff.Working < staff.Wanted ? Hud.Muted : Hud.Text);
        badge.Box.TooltipText = Lang.F("일하는 노동자 {0} / 목표 {1} (최대 {2})", staff.Working, staff.Wanted, staff.Max);
        badge.Less.Disabled = !Units.CanSetPumpStaffOnMap(pump, staff.Wanted - 1);
        badge.More.Disabled = !Units.CanSetPumpStaffOnMap(pump, staff.Wanted + 1);
        badge.Box.Visible = true;
        badge.Box.ResetSize();
        badge.Box.Position = (at - new Vector2(badge.Box.Size.X * .5f, badge.Box.Size.Y)).Round();
    }

    private Badge Create(uint id)
    {
        var badge = new Badge
        {
            Box = new HBoxContainer { Name = $"Pump_{id}", MouseFilter = MouseFilterEnum.Pass },
            Less = StepButton("-", Lang.T("인원 줄이기")),
            More = StepButton("+", Lang.T("인원 늘리기")),
            Count = Hud.NewLabel("", 15, Hud.Text, outline: true),
        };
        badge.Box.AddThemeConstantOverride("separation", 2);
        badge.Count.CustomMinimumSize = new Vector2(24, 24);
        badge.Count.HorizontalAlignment = HorizontalAlignment.Center;
        badge.Count.VerticalAlignment = VerticalAlignment.Center;
        badge.Count.MouseFilter = MouseFilterEnum.Pass;
        var countCell = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
        countCell.AddThemeStyleboxOverride("panel", Hud.Cell(Hud.Iron, Hud.BrassDim, 0));
        countCell.AddChild(badge.Count);
        badge.Box.AddChild(badge.Less);
        badge.Box.AddChild(countCell);
        badge.Box.AddChild(badge.More);
        badge.Less.Pressed += () => Step(id, -1);
        badge.More.Pressed += () => Step(id, 1);
        AddChild(badge.Box);
        return badge;
    }

    private static Button StepButton(string text, string tooltip)
    {
        var button = new Button { Text = text, TooltipText = tooltip, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(24, 24) };
        button.AddThemeFontSizeOverride("font_size", 15);
        button.AddThemeStyleboxOverride("normal", Hud.CellNormal(0));
        button.AddThemeStyleboxOverride("hover", Hud.CellHover(0));
        button.AddThemeStyleboxOverride("pressed", Hud.CellPressed(0));
        button.AddThemeStyleboxOverride("disabled", Hud.CellDisabled(0));
        return button;
    }

    // 누른 순간의 목표에서 한 칸. 서버가 PUMP_STAFF로 새 목표를 돌려주면 숫자가 바뀝니다.
    public bool Step(uint id, int change)
    {
        if (!GodotObject.IsInstanceValid(Buildings) || !GodotObject.IsInstanceValid(Units)) return false;
        return Buildings.TryGetBuilding(id, out Building pump) && pump.Staff is PumpStaff staff &&
            Units.RequestPumpStaff(pump, staff.Wanted + change, onMap: true);
    }

    public bool IsShown(uint id) => _badges.TryGetValue(id, out Badge badge) && badge.Box.Visible;
    public string CountText(uint id) => _badges.TryGetValue(id, out Badge badge) ? badge.Count.Text : "";
}
