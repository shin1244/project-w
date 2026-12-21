using Godot;

// 서버가 공개한 양 팀 레벨과 경기 시간을 간결하게 표시한다. 레벨 아래 유리 실린더가 다음 레벨까지 차오른다.
public partial class BattleGuide : PanelContainer
{
    private Label _heading;
    private HBoxContainer _content;
    private readonly VBoxContainer[] _teamPanels = new VBoxContainer[2];
    private readonly Label[] _experienceLabels = new Label[2];
    private readonly GaugeCylinder[] _experienceBars = new GaugeCylinder[2];
    private readonly Color[] _experienceFills = new Color[2];
    private readonly TeamExperienceSnapshot?[] _experience = new TeamExperienceSnapshot?[2];
    private readonly int?[] _levels = new int?[2];
    private PlayerRole _role;
    private uint _team, _tick;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
        OffsetLeft = -184; OffsetRight = 184; OffsetTop = 9; OffsetBottom = 58;
        // Three plates joined by brass pipes (two level plaques around the clock), drawn by _content
        // itself so the labels stay direct children of the row.
        var margins = new StyleBoxEmpty { ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 6, ContentMarginBottom = 5 };
        AddThemeStyleboxOverride("panel", margins);
        _content = new HBoxContainer { Name = "Content", MouseFilter = MouseFilterEnum.Ignore };
        _content.AddThemeConstantOverride("separation", PipeGap);
        _content.Draw += DrawPlates;
        _content.SortChildren += _content.QueueRedraw;
        AddChild(_content);
        for (int i = 0; i < _teamPanels.Length; i++)
        {
            var panel = new VBoxContainer
            {
                Name = $"Team{i + 1}", CustomMinimumSize = new Vector2(80, 54),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore
            };
            panel.AddThemeConstantOverride("separation", GaugeGap);
            _content.AddChild(panel);
            _teamPanels[i] = panel;
            _experienceLabels[i] = Line(panel, $"Team{i + 1}Experience", 19, Hud.Text);
            _experienceLabels[i].MouseFilter = MouseFilterEnum.Pass;
            // The level gauge: fills toward the next level.
            var bar = new GaugeCylinder
            {
                Name = $"Team{i + 1}ExperienceProgress", MouseFilter = MouseFilterEnum.Pass,
                CustomMinimumSize = new Vector2(0, GaugeHeight), MaxValue = 1, Step = .001
            };
            panel.AddChild(bar);
            _experienceBars[i] = bar;
        }
        _heading = Line(_content, "Heading", 28, new Color("e1bf86"));
        _heading.CustomMinimumSize = new Vector2(112, 38);
        _heading.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _heading.VerticalAlignment = VerticalAlignment.Center;
        var digits = new FontVariation { BaseFont = _heading.GetThemeFont("font"), SpacingGlyph = 3 };
        _heading.AddThemeFontOverride("font", digits);
        // Keep Heading as the complete time for layout and spectator tools.
        var colon = Line(_heading, "Separator", 24, new Color("d4b582"));
        colon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        colon.VerticalAlignment = VerticalAlignment.Center;
        colon.Text = ":";
        for (int i = 0; i < 4; i++)
        {
            float x = i < 2 ? 2 + 25 * i : 61 + 25 * (i - 2);
            _tops[i] = Half(x, true);
            _bottoms[i] = Half(x, false);
            _falling[i] = Half(x, true);
            _landing[i] = Half(x, false);
        }
        Refresh();
    }

    private readonly Label[] _tops = new Label[4], _bottoms = new Label[4],
        _falling = new Label[4], _landing = new Label[4];
    private Tween _flip;
    private uint? _seconds;

    private Label Half(float x, bool top)
    {
        var clip = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        _heading.AddChild(clip);
        clip.AnchorTop = clip.AnchorBottom = .5f;
        clip.Position = new Vector2(x, _heading.Size.Y / 2 + (top ? -17 : 1));
        clip.Size = new Vector2(23, 16);
        var face = Line(clip, "Digit", 26, new Color(top ? "f0dbaf" : "dfc292"));
        face.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(top ? "343230" : "22211f") });
        face.VerticalAlignment = VerticalAlignment.Center;
        face.Size = new Vector2(23, 36);
        face.Position = new Vector2(0, top ? -1 : -19);
        face.PivotOffset = new Vector2(0, 18);
        return face;
    }

    private void UpdateClock(uint seconds)
    {
        if (_seconds == seconds) return;
        string old = _heading.Text;
        string time = $"{seconds / 60:00}:{seconds % 60:00}";
        _heading.Text = time;
        _flip?.Kill();
        bool animate = seconds == _seconds + 1 && old.Length == 5;
        _seconds = seconds;
        // Longer matches use the original flexible label.
        _heading.SelfModulate = time.Length == 5 ? Colors.Transparent : Colors.White;
        foreach (Control child in _heading.GetChildren()) child.Visible = time.Length == 5;
        if (time.Length != 5) return;
        _flip = null;
        float step = Mathf.Tau / 28;
        float end = (seconds % 140) * step;
        if (animate)
        {
            _flip = CreateTween().SetParallel();
            _flip.TweenMethod(Callable.From<float>(angle => { _phase = angle; _content.QueueRedraw(); }),
                end - step, end, .27).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }
        else _phase = end;
        for (int i = 0; i < 4; i++)
        {
            int index = i < 2 ? i : i + 1;
            string digit = time[index].ToString();
            Label upper = _falling[i], lower = _landing[i];
            _tops[i].Text = _bottoms[i].Text = digit;
            upper.Visible = lower.Visible = animate && old[index] != time[index];
            if (!upper.Visible) continue;
            upper.Text = _bottoms[i].Text = old[index].ToString();
            lower.Text = digit;
            upper.Scale = Vector2.One;
            lower.Scale = new Vector2(1, .01f);
            _flip.TweenProperty(upper, "scale:y", .01f, .10).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            _flip.TweenProperty(lower, "scale:y", 1f, .11).SetDelay(.10).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
    }

    private const int PipeGap = 26, GaugeGap = 11, GaugeHeight = 14;

    private void DrawPlates()
    {
        Rect2 clock = _heading.GetRect();
        // Pipes first so the plates cover their ends: one across each gap, two climbing to the screen edge.
        float pipeY = _experienceLabels[0].GetRect().GetCenter().Y - 3;
        DrawPipe(new Rect2(clock.Position.X - PipeGap - 12, pipeY, PipeGap + 24, 6), horizontal: true);
        DrawPipe(new Rect2(clock.End.X - 12, pipeY, PipeGap + 24, 6), horizontal: true);
        float top = -GetRect().Position.Y - _content.Position.Y;
        foreach (float x in new[] { clock.Position.X + 10, clock.End.X - 16 })
            DrawPipe(new Rect2(x, top, 6, clock.Position.Y - top), horizontal: false);

        for (int i = 0; i < _teamPanels.Length; i++)
        {
            VBoxContainer panel = _teamPanels[i];
            Color team = _experienceFills[i];
            Rect2 label = _experienceLabels[i].GetRect();
            Rect2 plaque = new Rect2(panel.Position + label.Position, label.Size).Grow(5);
            float gaugeY = panel.Position.Y + label.End.Y + GaugeGap;
            foreach (float x in new[] { panel.Position.X + 9, panel.GetRect().End.X - 9 })
            {
                var pin = new Rect2(x - 2, plaque.End.Y - 2, 4, gaugeY - plaque.End.Y + 5);
                _content.DrawRect(pin.Grow(1), Hud.Outline);
                _content.DrawRect(pin, Hud.WornBrass.Darkened(.28f));
                _content.DrawLine(pin.Position + Vector2.Right, pin.Position + new Vector2(1, pin.Size.Y), Hud.AccentBrass);
                _content.DrawRect(new Rect2(x - 4, gaugeY - 2, 8, 4), Hud.Outline);
                _content.DrawRect(new Rect2(x - 3, gaugeY - 1, 6, 2), Hud.WornBrass);
            }
            plaque.Position -= new Vector2(5, 0); plaque.Size += new Vector2(10, 0);
            _content.DrawStyleBox(Plate(Hud.CastIron.Lerp(team, .28f).Darkened(.22f), new Color("181513"), 3, 6), plaque);
            _content.DrawStyleBox(Plate(Colors.Transparent, new Color("8a7759"), 1, 4), plaque.Grow(-3));
            foreach (float x in new[] { plaque.Position.X + 6, plaque.End.X - 6 })
                Rivet(new Vector2(x, plaque.GetCenter().Y));
            // A gauge whose value we do not know (the opponent's) still sits there, empty.
            if (!_experienceBars[i].Visible)
            {
                GaugeCylinder.DrawGauge(_content, new Rect2(panel.Position.X, gaugeY,
                    panel.Size.X, GaugeHeight), 0, null);
            }
        }

        // Separate recessed windows for minutes and seconds. Keep the time as one accessible label.
        Rect2 plate = clock.GrowIndividual(10, 10, 10, 10);
        Vector2 hub = new(plate.GetCenter().X, plate.End.Y - 4);
        Gear(hub, 15, 14, _phase);
        foreach (int side in new[] { -1, 1 })
            Gear(hub + new Vector2(side * 22, -1), 10, 10, -.5f - _phase * 1.4f);
        _content.DrawStyleBox(_clockFrame, plate);
        foreach (float x in new[] { plate.Position.X + 10, plate.GetCenter().X + 4 })
        {
            Rect2 window = new(x, plate.Position.Y + 9, plate.Size.X / 2 - 14, plate.Size.Y - 18);
            _content.DrawStyleBox(Plate(new Color("131310"), new Color("6c5940"), 1, 3), window);
            _content.DrawLine(window.Position + new Vector2(2, 2), new Vector2(window.End.X - 2, window.Position.Y + 2),
                new Color("070707"), 2);
        }
    }

    private readonly StyleBoxTexture _clockFrame = Hud.Casting(0);

    private float _phase;

    private void Gear(Vector2 center, float radius, int teeth, float angle)
    {
        // The clock case hides the upper half of the wheel.
        Color metal = new("93744e");
        for (int i = 0; i < teeth; i++)
        {
            Vector2 d = Vector2.FromAngle(angle + i * Mathf.Tau / teeth);
            Color face = i % 3 == 0 ? metal.Darkened(.35f) : metal;
            _content.DrawLine(center + d * (radius - 2), center + d * (radius + 4), Hud.Outline, 5, true);
            _content.DrawLine(center + d * radius, center + d * (radius + 3), face, 3, true);
            if (i % 2 == 0)
                _content.DrawLine(center, center + d * radius, metal.Darkened(.42f), 2, true);
        }
        _content.DrawCircle(center, radius, Hud.Outline, false, 5, true);
        _content.DrawCircle(center, radius, metal.Darkened(.2f), false, 3, true);
        _content.DrawArc(center, radius - 1, angle, angle + 1.4f, 16, Hud.AccentBrass, 1, true);
    }

    private void DrawPipe(Rect2 rect, bool horizontal)
    {
        _content.DrawRect(rect.Grow(1), new Color("0b0c0c"));
        _content.DrawRect(rect, Hud.WornBrass.Darkened(.15f));
        Rect2 shine = horizontal ? new Rect2(rect.Position.X, rect.Position.Y + 1, rect.Size.X, 2)
            : new Rect2(rect.Position.X + 1, rect.Position.Y, 2, rect.Size.Y);
        _content.DrawRect(shine, Hud.AccentBrass with { A = .6f });
        // Collars where the pipe meets a plate.
        if (horizontal)
            foreach (float x in new[] { rect.Position.X + 12, rect.End.X - 15 })
                _content.DrawRect(new Rect2(x, rect.Position.Y - 2, 3, rect.Size.Y + 4), Hud.WornBrass);
    }

    private void Rivet(Vector2 at, float radius = 1.6f)
    {
        _content.DrawCircle(at, radius + .6f, new Color("0b0c0c"));
        _content.DrawCircle(at, radius, Hud.AccentBrass.Darkened(.1f));
    }

    private static StyleBoxFlat Plate(Color fill, Color border, int width, int radius)
    {
        var style = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = border, AntiAliasing = true, DrawCenter = fill.A > 0,
            BorderWidthLeft = width, BorderWidthTop = width, BorderWidthRight = width, BorderWidthBottom = width,
            ShadowColor = new Color(0, 0, 0, fill.A > 0 ? .35f : 0), ShadowSize = fill.A > 0 ? 3 : 0
        };
        style.SetCornerRadiusAll(radius);
        return style;
    }

    public void SetRole(PlayerRole role, uint team)
    {
        if (_role != role || _team != team || role == PlayerRole.None)
        {
            _tick = 0;
            System.Array.Clear(_experience);
            System.Array.Clear(_levels);
        }
        _role = role; _team = team;
        Refresh();
    }

    // 받은 팀 레벨. 아직 모르면 null.
    public int? Level(uint team) => team is 1 or 2 ? _levels[team - 1] : null;

    public void ApplyTeamExperience(TeamExperienceSnapshot experience)
    {
        if (experience.Team is not (1 or 2) ||
            !(_role == PlayerRole.Spectator ||
              _role is PlayerRole.Pilot or PlayerRole.Commander && experience.Team == _team)) return;
        _experience[experience.Team - 1] = experience;
        _levels[experience.Team - 1] = experience.Level;
        Refresh();
    }

    public void ApplyTeamLevel(TeamLevelSnapshot snapshot)
    {
        if (snapshot.Team is not (1 or 2) || snapshot.Level <= 0 ||
            _role is not (PlayerRole.Pilot or PlayerRole.Commander or PlayerRole.Spectator)) return;
        _levels[snapshot.Team - 1] = snapshot.Level;
        Refresh();
    }

    public void HandleTick(string[] parts)
    {
        if (parts.Length == 2 && uint.TryParse(parts[1], out uint tick)) { _tick = tick; Refresh(); }
    }

    private void Refresh()
    {
        if (_heading == null) return;
        Visible = _role is PlayerRole.Pilot or PlayerRole.Commander or PlayerRole.Spectator;
        int left = _role != PlayerRole.Spectator && _team == 2 ? 1 : 0;
        _content.MoveChild(_teamPanels[left], 0);
        _content.MoveChild(_heading, 1);
        _content.MoveChild(_teamPanels[1 - left], 2);
        for (int i = 0; i < _experienceLabels.Length; i++)
        {
            Label label = _experienceLabels[i];
            GaugeCylinder bar = _experienceBars[i];
            Color color = _role == PlayerRole.Spectator
                ? new Color(i == 0 ? "80bce7" : "efae77")
                : i + 1 == _team ? Minimap.AllyColor : Minimap.EnemyColor;
            label.AddThemeColorOverride("font_color", color.Lightened(.32f));
            _experienceFills[i] = color;
            bar.Liquid = color;
            label.Text = _levels[i] is { } level ? $"Lv.{level}" : "Lv.—";
            label.TooltipText = _role == PlayerRole.Spectator ? Lang.F("{0}팀", i + 1)
                : (i + 1 == _team ? Lang.T("우리 팀") : Lang.T("상대 팀")) + " · " + Lang.F("{0}팀", i + 1);
            bar.Visible = _experience[i].HasValue;
            if (_experience[i] is { } progress)
            {
                label.TooltipText += "\n" + (progress.IsMaxLevel ? "MAX" : Lang.F("경험치 {0} / {1}", progress.Current, progress.Required)) +
                    "\n" + Lang.F("누적 경험치 {0}", progress.TotalExperienceText);
                bar.Value = progress.IsMaxLevel ? 1 : (double)progress.Current / progress.Required;
            }
            else
            {
                bar.Value = 0;
            }
            bar.TooltipText = label.TooltipText;
        }
        uint seconds = _tick / InterpolationClock.TickRate;
        UpdateClock(seconds);
        _content.QueueRedraw();
    }

    private static Label Line(Node parent, string name, int size, Color color)
    {
        var label = new Label { Name = name, HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore };
        Hud.Paint(label, size, color);
        parent.AddChild(label);
        return label;
    }
}
