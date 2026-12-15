using Godot;
using System;

// 스타2식 부대 번호 줄: 선택 정보 패널 바로 위 왼쪽에 지정한 부대(1~9)마다 칸 하나. 칸에는 부대 번호, 가장 많은 유닛의
// 초상화, 살아 있는 수가 있고, 지금 선택이 그 부대와 같으면 밝게 표시합니다. 칸을 누르면 그 부대를 고르고(숫자 키와 같음),
// 빠르게 두 번 누르면 카메라를 옮깁니다. 유닛이 하나도 남지 않은 부대는 숨깁니다. 영웅·관전자에게는 없습니다.
public partial class ControlGroupBar : HBoxContainer
{
    public UnitManager Units;
    public Control AttachedPanel { get; set; }
    // 번호, 카메라 이동 여부. Main이 숫자 키와 같은 처리(HandleControlGroup)로 받습니다.
    public event Action<int, bool> GroupRequested;
    private const double PollSeconds = .2, DoubleClickMs = 350;
    private readonly Button[] _cells = new Button[9];
    private readonly Label[] _counts = new Label[9];
    private readonly TextureRect[] _icons = new TextureRect[9];
    private SelectionPortraits _portraits;
    private double _poll;
    private int _lastClicked;
    private ulong _lastClickTime;
    private string _shown = "";

    public override void _Ready()
    {
        Name = "ControlGroupBar";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 3);
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        OffsetLeft = -228; OffsetRight = -228 + 9 * 47;
        AlignToPanel();
        GrowVertical = GrowDirection.Begin;
        _portraits = new SelectionPortraits { Name = "Portraits" };
        AddChild(_portraits);
        for (int i = 0; i < _cells.Length; i++)
        {
            int number = i + 1;
            var cell = new Button { Name = $"Group{number}", CustomMinimumSize = new Vector2(44, 34), FocusMode = FocusModeEnum.None,
                Visible = false, MouseFilter = MouseFilterEnum.Stop, TooltipText = Lang.F("부대 {0} (Ctrl+{0}으로 지정)", number) };
            var icon = new TextureRect
            {
                Name = "Icon", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            cell.AddChild(icon);
            icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            icon.OffsetLeft = 12; icon.OffsetTop = 2; icon.OffsetRight = -2; icon.OffsetBottom = -2;
            var key = new Label { Name = "Number", Text = number.ToString(), MouseFilter = MouseFilterEnum.Ignore };
            Hud.Paint(key, Hud.CaptionSize + 1, Hud.BrassLight);
            cell.AddChild(key);
            key.Position = new Vector2(3, 0);
            var count = new Label { Name = "Count", MouseFilter = MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Right };
            Hud.Paint(count, Hud.CaptionSize, Hud.Text);
            cell.AddChild(count);
            count.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
            count.OffsetLeft = -30; count.OffsetTop = -16; count.OffsetRight = -3; count.OffsetBottom = 0;
            cell.Pressed += () => OnPressed(number);
            AddChild(cell);
            _cells[i] = cell;
            _icons[i] = icon;
            _counts[i] = count;
        }
    }

    private bool Available => GodotObject.IsInstanceValid(Units) && Units.LocalTeam != 0 && Units.CommanderControl && !Units.Spectating;

    // Selection details may grow for paging. The minion editor has its own height.
    private void AlignToPanel()
    {
        if (!GodotObject.IsInstanceValid(AttachedPanel)) return;
        float edge = AttachedPanel.OffsetTop;
        if (Mathf.IsEqualApprox(OffsetBottom, edge)) return;
        OffsetTop = edge - 34;
        OffsetBottom = edge;
    }

    public override void _Process(double delta)
    {
        AlignToPanel();
        _poll -= delta;
        if (_poll > 0) return;
        _poll = PollSeconds;
        Refresh();
    }

    // 부대 저장·호출·유닛 사망 뒤 Main이 바로 부르기도 합니다.
    public void Refresh()
    {
        if (_cells[0] == null) return;
        var signature = new System.Text.StringBuilder();
        for (int i = 0; i < _cells.Length; i++)
        {
            uint lead = 0;
            bool selected = false;
            int count = Available ? Units.ControlGroupInfo(i + 1, out lead, out selected) : 0;
            Button cell = _cells[i];
            cell.Visible = count > 0;
            if (count == 0) continue;
            signature.Append(i).Append(':').Append(count).Append(':').Append(lead).Append(selected ? '*' : '-');
            _counts[i].Text = count.ToString();
            _icons[i].Texture = _portraits.GetPortrait(Units.SceneFor(lead));
            Hud.ApplyTab(cell, selected);
        }
        _shown = signature.ToString();
    }

    public string Shown => _shown;

    private void OnPressed(int number)
    {
        ulong now = Time.GetTicksMsec();
        bool focus = _lastClicked == number && now - _lastClickTime <= DoubleClickMs;
        _lastClicked = focus ? 0 : number;
        _lastClickTime = now;
        GroupRequested?.Invoke(number, focus);
    }
}
