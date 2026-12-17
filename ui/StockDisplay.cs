using Godot;
using System.Globalization;
using System.Collections.Generic;

// STOCK은 증감량이 아닌 내 자원의 현재 총량입니다. 타인의 자원은 서버가 보내지 않습니다.
public partial class StockDisplay : PanelContainer
{
    // Korean names, shown through Lang.T (tests/SettingsChecks.cs lists them as Indirect).
    [Export] public Godot.Collections.Dictionary<uint, string> ResourceNames { get; set; } = new() { { 0, "목재" }, { 2, "기름" }, { 4, "에테르" } };
    private readonly SortedDictionary<uint, long> _amounts = new();
    private HBoxContainer _resources;
    private readonly Dictionary<uint, HBoxContainer> _rows = new();
    private Texture2D _woodIcon, _oilIcon, _magicStoneIcon, _etherIcon, _genericIcon;
    private static readonly Vector2 IconSize = new(26, 26);
    private const int AmountSize = 18, RateSize = 10;
    private bool _woodSeen;
    // Income under the amount: what came in over the last minute, from the STOCK totals themselves
    // (rises only; spending is not income). 에테르 comes in canisters, so it shows no rate.
    private const ulong RateWindowMs = 60_000;
    private readonly Dictionary<uint, Queue<(ulong At, long Gain)>> _gains = new();
    private readonly HashSet<uint> _received = new();
    private double _rateClock;

    // 첫 판 안내(FirstMatchGuide)의 "나무 캐기": 받은 목재가 앞서 받은 값보다 늘었는지.
    public bool WoodGained { get; private set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        // Same plate as the match clock beside it, hanging from the top edge.
        var frame = Hud.Casting(6);
        frame.ContentMarginLeft = frame.ContentMarginRight = 17;
        AddThemeStyleboxOverride("panel", frame);
        _woodIcon = GD.Load<Texture2D>("res://ui/icons/wood.svg");
        _oilIcon = GD.Load<Texture2D>("res://ui/icons/oil.svg");
        _magicStoneIcon = GD.Load<Texture2D>("res://ui/icons/magic-stone.svg");
        _etherIcon = GD.Load<Texture2D>("res://ui/icons/ether.svg");
        _genericIcon = GD.Load<Texture2D>("res://ui/icons/resource.svg");
        _resources = new HBoxContainer { Name = "Resources", Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore };
        _resources.AddThemeConstantOverride("separation", 14);
        AddChild(_resources);
        Clear();
    }

    public void HandleStock(string[] parts)
    {
        if (parts.Length != 3 || parts[0] != "STOCK" ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint type) ||
            !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long amount))
            return;

        if (type == 0)
        {
            if (_woodSeen && _amounts.TryGetValue(0, out long before) && amount > before) WoodGained = true;
            _woodSeen = true;
        }
        if (_received.Contains(type) && _amounts.TryGetValue(type, out long previous) && amount > previous && HasRate(type))
        {
            if (!_gains.TryGetValue(type, out var gains)) _gains[type] = gains = new();
            gains.Enqueue((Time.GetTicksMsec(), amount - previous));
        }
        _received.Add(type);
        _amounts[type] = amount;
        Refresh();
    }

    public void Clear()
    {
        _amounts.Clear();
        _gains.Clear();
        _received.Clear();
        _woodSeen = WoodGained = false;
        // 서버의 전체 목록에서 생략된 자원은 0입니다.
        foreach (uint type in ResourceNames.Keys) _amounts[type] = 0;
        Refresh();
    }

    private void Refresh()
    {
        if (_resources == null) return;
        foreach (uint type in new List<uint>(_rows.Keys))
            if (!_amounts.ContainsKey(type))
            {
                _resources.RemoveChild(_rows[type]);
                _rows[type].QueueFree();
                _rows.Remove(type);
            }
        int index = 0;
        foreach (var (type, amount) in _amounts)
        {
            if (!_rows.TryGetValue(type, out HBoxContainer row))
            {
                row = new HBoxContainer { Name = $"Resource{type}", MouseFilter = MouseFilterEnum.Ignore };
                row.AddThemeConstantOverride("separation", 5);
                row.AddChild(new TextureRect { Name = "Icon", Texture = type switch { 0 => _woodIcon, 2 => _oilIcon, 3 => _magicStoneIcon, 4 => _etherIcon, _ => _genericIcon },
                    CustomMinimumSize = IconSize, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Pass,
                    TooltipText = ResourceNames.TryGetValue(type, out string resourceName) ? Lang.T(resourceName) : Lang.F("자원 {0}", type) });
                if (type is not (0 or 2 or 3 or 4)) row.AddChild(AmountLabel("Type", type.ToString(CultureInfo.InvariantCulture), 13));
                Label amountLabel = AmountLabel("Amount", "", AmountSize);
                row.AddChild(amountLabel);
                if (HasRate(type))
                {
                    amountLabel.VerticalAlignment = VerticalAlignment.Top;
                    amountLabel.CustomMinimumSize = new Vector2(44, 34);
                    Label rate = AmountLabel("Rate", "", RateSize);
                    rate.AddThemeColorOverride("font_color", Hud.Muted);
                    rate.Position = new Vector2(1, 21);
                    amountLabel.AddChild(rate);
                }
                _resources.AddChild(row);
                _rows.Add(type, row);
            }
            _resources.MoveChild(row, index++);
            row.GetNode<Label>("Amount").Text = amount.ToString("N0", CultureInfo.InvariantCulture);
        }
        RefreshRates();
    }

    private static bool HasRate(uint type) => type is 0 or 2;

    public override void _Process(double delta)
    {
        _rateClock += delta;
        if (_rateClock < 1) return;
        _rateClock = 0;
        RefreshRates();
    }

    private void RefreshRates()
    {
        ulong now = Time.GetTicksMsec();
        foreach (var (type, row) in _rows)
        {
            if (row.GetNodeOrNull<Label>("Amount/Rate") is not Label rate) continue;
            long sum = 0;
            if (_gains.TryGetValue(type, out var gains))
            {
                while (gains.Count > 0 && now - gains.Peek().At > RateWindowMs) gains.Dequeue();
                foreach (var gain in gains) sum += gain.Gain;
            }
            rate.Text = Lang.F("+{0}/분", sum.ToString("N0", CultureInfo.InvariantCulture));
        }
    }

    private static Label AmountLabel(string name, string text, int size)
    {
        var label = new Label { Name = name, Text = text, MouseFilter = MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center };
        Hud.Paint(label, size, Hud.Text);
        return label;
    }
}
