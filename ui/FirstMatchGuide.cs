using Godot;
using System;

// 첫 판 안내 (docs/game-modes.md#첫-판-안내). 지휘관과 영웅에게 해야 할 일 세 가지와 승리 조건을
// 오른쪽 위에 보여 주고, 이미 받은 서버 상태로 한 단계씩 저절로 체크한다. 세 단계를 마치거나 닫으면
// 그 역할의 안내는 설정(Settings.GuideDone)에 남아 다음 경기부터 나오지 않는다.
public partial class FirstMatchGuide : PanelContainer
{
    private readonly record struct Step(string Title, string Hint);

    // 지금 언어로 만든다. 단계 수는 역할마다 _done 길이와 같다.
    private static Step[] StepsFor(PlayerRole role) => role switch
    {
        PlayerRole.Commander => new Step[]
        {
            new(Lang.T("나무 캐기"), Lang.T("F4 다음 W를 누르고 숲을 끌어 채집 구역 칠하기")),
            new(Lang.T("인력 사무소 짓기"), Lang.T("노동자 선택 → Z → A, 빈 땅을 클릭")),
            new(Lang.T("병력 뽑기"), Lang.T("인력 사무소 선택 → Q")),
        },
        PlayerRole.Hero => new Step[]
        {
            new(Lang.T("영웅 움직이기"), Lang.T("땅을 우클릭해 라인으로 이동")),
            new(Lang.T("스킬 배우고 쓰기"), Lang.T("Ctrl+Q/W/E로 배우고 Q/W/E로 사용")),
            new(Lang.T("팀 레벨 3 만들기"), Lang.T("적 미니언과 영웅을 처치")),
        },
        _ => Array.Empty<Step>(),
    };
    private const float PollSeconds = .5f, FinishedSeconds = 6f;
    private const float CommanderTop = 76, HeroTop = 176;

    // Main이 역할에 맞게 단계 i(0부터)가 끝났는지 알려 준다. 한 번 끝난 단계는 다시 지우지 않는다.
    public Func<int, bool> StepDone { get; set; }
    // 지휘관 안내는 이 판(자원 패널 아래 생산 현황)이 보이면 그 아래로 내려갑니다.
    public Control Above { get; set; }

    private PlayerRole _role;
    private Step[] _steps = Array.Empty<Step>();
    private readonly bool[] _done = new bool[3];
    private Label _heading, _goal, _footer;
    private Button _close;
    private readonly Label[] _titles = new Label[3], _hints = new Label[3];
    private double _poll, _finishedFor = -1;

    public override void _Ready()
    {
        Name = "FirstMatchGuide";
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        OffsetLeft = -312; OffsetRight = -12; OffsetTop = 46;
        var frame = Hud.Casting(14);
        frame.ContentMarginLeft = 16;
        AddThemeStyleboxOverride("panel", frame);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 6);
        AddChild(rows);
        var top = new HBoxContainer();
        _heading = Line(top, "Heading", Hud.TitleSize, Hud.BrassLight);
        _heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _close = new Button { Name = "Close", Flat = true, CustomMinimumSize = new Vector2(28, 24), FocusMode = FocusModeEnum.None };
        _close.Pressed += Dismiss;
        top.AddChild(_close);
        rows.AddChild(top);
        for (int i = 0; i < _titles.Length; i++)
        {
            var step = new VBoxContainer { Name = $"Step{i + 1}" };
            step.AddThemeConstantOverride("separation", 0);
            _titles[i] = Line(step, "Title", Hud.BodySize + 1, Hud.Text);
            _hints[i] = Line(step, "Hint", Hud.BodySize - 1, Hud.Muted);
            rows.AddChild(step);
        }
        _goal = Line(rows, "Goal", Hud.BodySize - 1, Hud.Brass);
        _footer = Line(rows, "Footer", Hud.BodySize - 1, Hud.Muted);
        if (Settings.Instance != null) Settings.Instance.LanguageChanged += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (Settings.Instance != null) Settings.Instance.LanguageChanged -= Refresh;
    }

    private static Label Line(Control parent, string name, int size, Color color)
    {
        var label = new Label { Name = name, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
        Hud.Paint(label, size, color);
        parent.AddChild(label);
        return label;
    }

    private static string Key(PlayerRole role) => role == PlayerRole.Hero ? "hero" : "commander";

    // 역할이 바뀌거나 새 경기가 시작되면 처음부터 다시 센다. 관전자와 이미 마친 역할에는 보이지 않는다.
    public void SetRole(PlayerRole role)
    {
        if (role == _role) return;
        _role = role;
        Array.Clear(_done);
        _finishedFor = -1;
        _steps = StepsFor(role);
        Visible = _steps.Length > 0 && Settings.Instance?.GuideDone(Key(role)) != true;
        // A hero's gold and equipment bar holds the top-right corner, so the guide sits below it.
        OffsetTop = role == PlayerRole.Hero ? HeroTop : CommanderTop;
        Refresh();
    }

    // 경기가 끝나면 결과 화면을 가리지 않게 숨긴다. 마친 단계는 그대로 둔다.
    public void Finish() => Visible = false;

    public void Dismiss()
    {
        if (_steps.Length > 0) Settings.Instance?.MarkGuideDone(Key(_role));
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (_role == PlayerRole.Commander)
            OffsetTop = GodotObject.IsInstanceValid(Above) && Above.Visible ? Mathf.Max(CommanderTop, Above.GetRect().End.Y + 6) : CommanderTop;
        if (_finishedFor >= 0)
        {
            _finishedFor += delta;
            if (_finishedFor >= FinishedSeconds) Visible = false;
            return;
        }
        _poll -= delta;
        if (_poll > 0 || StepDone == null) return;
        _poll = PollSeconds;
        bool changed = false;
        for (int i = 0; i < _steps.Length; i++)
            if (!_done[i] && StepDone(i)) { _done[i] = true; changed = true; }
        if (!changed) return;
        if (Array.TrueForAll(_done, done => done))
        {
            Settings.Instance?.MarkGuideDone(Key(_role));
            _finishedFor = 0;
        }
        Refresh();
    }

    private void Refresh()
    {
        if (_heading == null) return;
        _heading.Text = "◆ " + Lang.T("첫 판 안내");
        _steps = StepsFor(_role); // The language may have changed.
        _close.Text = "×";
        _close.TooltipText = Lang.T("안내 닫기 (다음 경기부터 나오지 않습니다)");
        for (int i = 0; i < _titles.Length; i++)
        {
            bool shown = i < _steps.Length;
            _titles[i].GetParent<Control>().Visible = shown;
            if (!shown) continue;
            _titles[i].Text = (_done[i] ? "✓ " : "• ") + _steps[i].Title;
            _titles[i].AddThemeColorOverride("font_color", _done[i] ? Hud.Good : Hud.Text);
            _hints[i].Text = _steps[i].Hint;
            _hints[i].Visible = !_done[i];
        }
        _goal.Text = _role == PlayerRole.Hero
            ? Lang.T("목표: 적 HQ 파괴 · Space: 내 영웅 보기")
            : Lang.T("목표: 적 HQ 파괴 · A → 땅 클릭: 진격");
        _footer.Text = _finishedFor >= 0 ? Lang.T("준비 끝! 이 안내는 다음 경기부터 나오지 않습니다.") : "";
        _footer.Visible = _finishedFor >= 0;
    }
}
