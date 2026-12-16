using Godot;
using System.Linq;

// 왼쪽 위(지휘관만, '방으로 나가기' 위): 지금 가진 유닛 수를 종류마다 그림과 숫자로 보여 줍니다.
// 크루(노동자) 아래의 [-] [n] [+]는 노동자 목표 수입니다. 노동자가 n보다 적으면 서버가 HQ에서 알아서 만듭니다
// (서버 WORKER_TARGET, 0이면 끔). 목표 수는 서버가 돌려준 값을 보여 주고, 누른 순간에는 보낸 값을 먼저 보여 줍니다.
public partial class ArmyCountPanel : PanelContainer
{
    public UnitManager Units;
    private const double PollSeconds = .25;
    private const int MaxTarget = 99; // 서버 maxWorkerTarget와 같은 두 자리. 넘으면 서버가 거절합니다.
    private static readonly uint[] UnitOrder =
    {
        UnitCatalog.Worker, UnitCatalog.Knight, UnitCatalog.Archer, UnitCatalog.Medic, UnitCatalog.FlameAutomaton, UnitCatalog.SteamArtillery
    };
    private readonly Label[] _counts = new Label[UnitOrder.Length];
    private readonly TextureRect[] _icons = new TextureRect[UnitOrder.Length];
    private SelectionPortraits _portraits;
    private Label _target;
    private Button _less, _more;
    private double _poll;
    private bool _iconsReady;

    public int WorkerTarget { get; private set; }
    public int CountOf(uint type) => System.Array.IndexOf(UnitOrder, type) is int i and >= 0 && int.TryParse(_counts[i].Text, out int n) ? n : 0;
    public string TargetText => _target.Text;

    public override void _Ready()
    {
        Name = "ArmyCount";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        OffsetLeft = 12; OffsetTop = 6;
        var frame = Hud.Casting(5);
        frame.ContentMarginLeft = 12; frame.ContentMarginRight = 18;
        AddThemeStyleboxOverride("panel", frame);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        AddChild(row);
        for (int i = 0; i < UnitOrder.Length; i++)
        {
            var column = new VBoxContainer { Name = $"Type{UnitOrder[i]}", MouseFilter = MouseFilterEnum.Ignore };
            column.AddThemeConstantOverride("separation", 1);
            var chip = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, TooltipText = UnitCatalog.Name(UnitOrder[i]) };
            chip.AddThemeConstantOverride("separation", 3);
            _icons[i] = new TextureRect
            {
                CustomMinimumSize = new Vector2(22, 22), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Pass,
                TooltipText = UnitCatalog.Name(UnitOrder[i])
            };
            chip.AddChild(_icons[i]);
            _counts[i] = new Label { Text = "0", VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            Hud.Paint(_counts[i], Hud.BodySize, Hud.Text);
            chip.AddChild(_counts[i]);
            column.AddChild(chip);
            if (UnitOrder[i] == UnitCatalog.Worker) column.AddChild(TargetRow());
            row.AddChild(column);
        }
        _portraits = new SelectionPortraits { Name = "Portraits" };
        AddChild(_portraits);
        SetTarget(0);
    }

    private Control TargetRow()
    {
        var target = new HBoxContainer { Name = "WorkerTarget", MouseFilter = MouseFilterEnum.Ignore };
        target.AddThemeConstantOverride("separation", 1);
        _less = StepButton("Less", "-", -1);
        _more = StepButton("More", "+", +1);
        _target = new Label { Name = "Target", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new Vector2(22, 18), MouseFilter = MouseFilterEnum.Pass };
        Hud.Paint(_target, Hud.CaptionSize + 1, Hud.BrassLight);
        target.AddChild(_less);
        target.AddChild(_target);
        target.AddChild(_more);
        return target;
    }

    private Button StepButton(string name, string text, int step)
    {
        var button = new Button
        {
            Name = name, Text = text, CustomMinimumSize = new Vector2(18, 18), FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        button.AddThemeStyleboxOverride("normal", Hud.CellNormal(0));
        button.AddThemeStyleboxOverride("hover", Hud.CellHover(0));
        button.AddThemeStyleboxOverride("pressed", Hud.CellPressed(0));
        button.AddThemeStyleboxOverride("disabled", Hud.CellDisabled(0));
        button.AddThemeColorOverride("font_color", Hud.Text);
        button.AddThemeFontSizeOverride("font_size", Hud.CaptionSize + 1);
        button.Pressed += () => Step(step);
        return button;
    }

    // [-]·[+]: 서버에 새 목표를 보내고 바로 그 값을 보여 줍니다. 서버가 같은 값을 돌려줍니다.
    public void Step(int step)
    {
        int next = Mathf.Clamp(WorkerTarget + step, 0, MaxTarget);
        if (next == WorkerTarget || !GodotObject.IsInstanceValid(Units) || !Units.RequestWorkerTarget(next)) return;
        SetTarget(next);
    }

    // WORKER_TARGET n (그 지휘관에게만, 바뀔 때와 접속·재접속 때)
    public bool HandleWorkerTarget(string[] parts)
    {
        if (parts.Length != 2 || !int.TryParse(parts[1], out int target) || target < 0 || target > MaxTarget) return false;
        SetTarget(target);
        return true;
    }

    // 역할이 바뀌거나 새 경기에 들어가면 서버가 다시 알려 줄 때까지 꺼진 값으로 둡니다.
    public void Clear() => SetTarget(0);

    private void SetTarget(int target)
    {
        WorkerTarget = target;
        if (_target == null) return;
        _target.Text = target.ToString();
        _target.TooltipText = target == 0
            ? Lang.T("노동자 목표 수 · 0이면 자동 생산 안 함")
            : Lang.F("노동자가 {0}명보다 적으면 HQ에서 자동 생산", target);
        _less.Disabled = target <= 0;
        _more.Disabled = target >= MaxTarget;
    }

    private bool Available => GodotObject.IsInstanceValid(Units) && Units.LocalTeam != 0 && Units.CommanderControl && !Units.Spectating;

    public override void _Process(double delta)
    {
        _poll -= delta;
        if (_poll > 0) return;
        _poll = PollSeconds;
        Refresh();
    }

    public void Refresh()
    {
        Visible = Available;
        if (!Visible) return;
        if (!_iconsReady)
        {
            for (int i = 0; i < UnitOrder.Length; i++) _icons[i].Texture = _portraits.GetPortrait(Units.SceneFor(UnitOrder[i]));
            _iconsReady = true;
        }
        uint owner = Units.LocalPlayerId;
        for (int i = 0; i < UnitOrder.Length; i++)
        {
            uint type = UnitOrder[i];
            int count = Units.LiveUnits.Count(u => GodotObject.IsInstanceValid(u) && !u.IsDying && u.OwnerId == owner && u.UnitType == type);
            _counts[i].Text = count.ToString();
            _counts[i].Modulate = count == 0 ? new Color(1, 1, 1, .45f) : Colors.White;
            _icons[i].Modulate = count == 0 ? new Color(1, 1, 1, .45f) : Colors.White;
        }
    }
}
