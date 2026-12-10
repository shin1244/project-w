using Godot;
using System;

// 미니맵 바로 위 구역 막대(지휘관만): F1 저장 구역 · F2 채집 구역 · F3 벌목 구역 · F4 구역 지우기.
// 버튼이나 키를 누르면 그 구역 도구를 집고(Main → BuildingPlacement.BeginZone), 쥔 도구는 밝게 표시합니다.
// 같은 키를 다시 누르면 내려놓습니다. 버튼 글자는 바닥 구역과 같은 색(지우기는 뺄 칸 미리보기의 붉은색)이고,
// 미니맵 폭에 네 칸이 들어가도록 짧은 이름만 쓰며 긴 이름과 설명은 툴팁에 둡니다.
public partial class ZoneBar : HBoxContainer
{
    public UnitManager Units;
    public BuildingPlacement Placement;
    public event Action<ZoneKind> ZoneRequested;

    // 버튼 순서 = F1~F4
    private static readonly ZoneKind[] Tools = { ZoneKind.Store, ZoneKind.Gather, ZoneKind.Clear, BuildingPlacement.EraseZones };
    private static readonly Color EraseColor = new(0.89f, 0.36f, 0.3f); // LoggingZone.gdshader의 remove_color
    private readonly Button[] _buttons = new Button[Tools.Length];
    private bool _shown;
    private ZoneKind? _held;

    public bool Shown => _shown;

    public override void _Ready()
    {
        Name = "ZoneBar";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 4);
        SetAnchorsPreset(LayoutPreset.BottomLeft);
        // 미니맵(왼쪽 아래 300×168) 바로 위 한 줄
        OffsetLeft = 0; OffsetRight = 300; OffsetTop = -200; OffsetBottom = -172;
        GrowVertical = GrowDirection.Begin;
        for (int i = 0; i < Tools.Length; i++)
        {
            ZoneKind kind = Tools[i];
            var button = new Button
            {
                Name = $"Zone{i + 1}", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ClipText = true, MouseFilter = MouseFilterEnum.Stop
            };
            button.AddThemeFontSizeOverride("font_size", 12);
            Color color = ToolColor(kind);
            button.AddThemeColorOverride("font_color", color);
            button.AddThemeColorOverride("font_hover_color", color.Lightened(.25f));
            button.AddThemeColorOverride("font_pressed_color", color.Lightened(.25f));
            button.Pressed += () => ZoneRequested?.Invoke(kind);
            AddChild(button);
            _buttons[i] = button;
        }
        Visible = false;
        Refresh(true);
    }

    private bool Available => GodotObject.IsInstanceValid(Units) && Units.LocalTeam != 0 && Units.CommanderControl && !Units.Spectating;

    public override void _Process(double delta) => Refresh(false);

    // 역할·관전·쥔 도구가 바뀌었을 때만 다시 그립니다.
    private void Refresh(bool force)
    {
        bool shown = Available;
        ZoneKind? held = GodotObject.IsInstanceValid(Placement) && Placement.PlacingZone ? Placement.ZoneTool : null;
        if (!force && shown == _shown && held == _held) return;
        _shown = shown;
        _held = held;
        Visible = shown;
        for (int i = 0; i < _buttons.Length; i++)
        {
            Button button = _buttons[i];
            bool current = held == Tools[i];
            button.Text = $"F{i + 1} {ShortName(Tools[i])}";
            button.TooltipText = $"{ToolName(Tools[i])} (F{i + 1})\n{ToolDetail(Tools[i])}";
            button.AddThemeColorOverride("font_color", current ? ToolColor(Tools[i]).Lightened(.3f) : ToolColor(Tools[i]));
            button.AddThemeStyleboxOverride("normal", current ? Hud.CellActive() : Hud.CellNormal());
        }
    }

    // F1~F4: 지휘관이면 그 구역 도구. 키 반복은 먹기만 합니다.
    public bool TryHandleShortcut(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true } key || !Available) return false;
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed || key.ShiftPressed) return false;
        Key code = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
        int index = code switch { Key.F1 => 0, Key.F2 => 1, Key.F3 => 2, Key.F4 => 3, _ => -1 };
        if (index < 0) return false;
        if (!key.Echo) ZoneRequested?.Invoke(Tools[index]);
        return true;
    }

    private static string ShortName(ZoneKind kind) => kind switch
    {
        ZoneKind.Store => Lang.T("저장", "zone"),
        ZoneKind.Gather => Lang.T("채집", "zone"),
        ZoneKind.Clear => Lang.T("벌목", "zone"),
        _ => Lang.T("지우기", "zone"),
    };

    private static Color ToolColor(ZoneKind kind) => kind == BuildingPlacement.EraseZones ? EraseColor : MapWorld.ZoneColor(kind);

    private static string ToolName(ZoneKind kind) => kind switch
    {
        ZoneKind.Store => Lang.T("저장 구역"),
        ZoneKind.Gather => Lang.T("채집 구역"),
        ZoneKind.Clear => Lang.T("벌목 구역"),
        _ => Lang.T("구역 지우기"),
    };

    private static string ToolDetail(ZoneKind kind) => kind switch
    {
        ZoneKind.Store => Lang.T("노동자가 자원 더미를 놓는 땅 · 어디든 칠할 수 있고 더미는 빈 칸에만 놓임 · 그 위 그루터기는 다시 자라지 않음 · 끌어서 지정, 구역 안에서 시작하면 해제"),
        ZoneKind.Gather => Lang.T("쉬는 노동자가 구역 안 나무를 스스로 베고 그루터기는 다시 자람 · 구역 안 나무는 황동색 테두리 · 끌어서 지정, 구역 안에서 시작하면 해제"),
        ZoneKind.Clear => Lang.T("쉬는 노동자가 나무를 베고 그루터기까지 뽑아 공터로 만듦 · 구역 안 나무는 적갈색 테두리 · 끌어서 지정, 구역 안에서 시작하면 해제"),
        _ => Lang.T("끌어서 그 안의 저장·채집·벌목 구역을 모두 해제"),
    };
}
