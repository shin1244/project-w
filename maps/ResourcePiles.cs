using Godot;
using System.Collections.Generic;

// 저장 구역의 자원 더미(PILE). 목재는 통나무 더미, 기름은 리벳 박은 철제 드럼으로, 양에 따라 개수가 늡니다.
// 저장 구역 밖에 흘린 더미는 조금 비뚤게 놓아 정리되지 않은 짐으로 보이게 합니다. 바닥 구역보다 눈에 띄지
// 않도록 낮고 수수한 색을 씁니다. 그 칸에 건물을 지을 수 없다는 판정(Covers)도 여기서 기억합니다.
// 적 더미는 시야 안에 있을 때만 서버가 보내고, 오른쪽 클릭으로 칠 수 있습니다(EnemyAt). 양이 줄면 작은 파편이 튑니다.
// 표시만 하며, 더미의 양과 자리는 서버가 정합니다.
public partial class ResourcePiles : Node3D
{
    private const uint Wood = 0, Oil = 2;
    private const int FullBlock = 100; // 2×2 묶음이 가득 찬 양: 이만큼일 때 가장 큰 더미를 그립니다.
    private const int MaxLogs = 10;    // 4 + 3 + 2 + 1단
    private const int MaxDrums = 6;    // 3 × 2줄

    private static readonly CylinderMesh LogMesh = new() { TopRadius = .11f, BottomRadius = .11f, Height = 1.1f, RadialSegments = 7, Rings = 1 };
    private static readonly CylinderMesh DrumMesh = new() { TopRadius = .19f, BottomRadius = .19f, Height = .5f, RadialSegments = 10, Rings = 1 };
    private static readonly CylinderMesh BandMesh = new() { TopRadius = .2f, BottomRadius = .2f, Height = .05f, RadialSegments = 10, Rings = 1 };
    private static readonly StandardMaterial3D Bark = new() { AlbedoColor = new Color("6b4a33"), Roughness = .92f };
    private static readonly StandardMaterial3D SootyBark = new() { AlbedoColor = new Color("4d3a2c"), Roughness = .95f };
    private static readonly StandardMaterial3D DrumIron = new() { AlbedoColor = new Color("2f3438"), Metallic = .6f, Roughness = .4f };
    private static readonly StandardMaterial3D DrumBrass = new() { AlbedoColor = new Color("a88349"), Metallic = .75f, Roughness = .35f };
    private static readonly BoxMesh ChipMesh = new() { Size = new Vector3(.12f, .05f, .08f) };
    private const ulong ChipCooldownMs = 300;

    private sealed class Pile
    {
        public uint Type, Team;
        public Rect2I Cells;
        public ulong ChipsAtMs;
        public int Amount, Shown = -1;
        public bool Loose;
        public Node3D Node;
    }

    private readonly Dictionary<uint, Pile> _piles = new();
    private readonly Dictionary<Vector2I, int> _covered = new();
    private Vector2 _origin;
    private float _cellSize = 1f;

    public int Count => _piles.Count;

    public void Configure(Vector2 origin, float cellSize, Vector2I gridSize)
    {
        _origin = origin;
        _cellSize = cellSize;
        Clear();
    }

    public bool Covers(Vector2I cell) => _covered.ContainsKey(cell);

    public bool TryGet(uint id, out uint type, out int amount, out bool loose)
    {
        type = 0; amount = 0; loose = false;
        if (!_piles.TryGetValue(id, out Pile pile)) return false;
        (type, amount, loose) = (pile.Type, pile.Amount, pile.Loose);
        return true;
    }

    // 팀 더미의 종류별 합 (team 0이면 모든 더미)
    public int Total(uint type, uint team = 0)
    {
        int total = 0;
        foreach (Pile pile in _piles.Values)
            if (pile.Type == type && (team == 0 || pile.Team == team)) total += pile.Amount;
        return total;
    }

    // 그 칸을 덮는 적 더미(localTeam이 아닌 팀). 없으면 0
    public uint EnemyAt(Vector2I cell, uint localTeam)
    {
        foreach ((uint id, Pile pile) in _piles)
            if (pile.Team != 0 && pile.Team != localTeam && pile.Cells.HasPoint(cell)) return id;
        return 0;
    }

    public void Set(uint id, uint type, Rect2I cells, int amount, bool loose, uint team = 0)
    {
        if (_piles.TryGetValue(id, out Pile pile) && (pile.Type != type || pile.Cells != cells))
        {
            Remove(id);
            pile = null;
        }
        if (pile == null)
        {
            pile = new Pile { Type = type, Cells = cells };
            _piles[id] = pile;
            Cover(cells, 1);
        }
        if (amount < pile.Amount) Chips(pile);
        pile.Amount = amount;
        pile.Loose = loose;
        pile.Team = team;
        Redraw(id, pile);
    }

    // 양이 줄면(맞거나 실어 가면) 작은 나무 조각·쇳조각이 잠깐 튑니다.
    private void Chips(Pile pile)
    {
        if (!IsInsideTree() || pile.Node == null) return;
        ulong now = Time.GetTicksMsec();
        if (now - pile.ChipsAtMs < ChipCooldownMs) return;
        pile.ChipsAtMs = now;
        Vector3 center = pile.Node.Position + Vector3.Up * .35f;
        StandardMaterial3D material = pile.Type == Oil ? DrumIron : Bark;
        for (int i = 0; i < 4; i++)
        {
            float angle = (i * 97 + (int)(now % 360)) * Mathf.Pi / 180f;
            var chip = new MeshInstance3D { Mesh = ChipMesh, MaterialOverride = material, Position = center,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(chip);
            Vector3 to = center + new Vector3(Mathf.Cos(angle) * .45f, .25f, Mathf.Sin(angle) * .45f);
            Tween tween = chip.CreateTween();
            tween.SetParallel();
            tween.TweenProperty(chip, "position", to, .35f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(chip, "scale", Vector3.One * .2f, .35f);
            tween.Chain().TweenCallback(Callable.From(chip.QueueFree));
        }
    }

    public void Remove(uint id)
    {
        if (!_piles.Remove(id, out Pile pile)) return;
        Cover(pile.Cells, -1);
        FreeNode(pile);
    }

    public void Clear()
    {
        foreach (uint id in new List<uint>(_piles.Keys)) Remove(id);
        _covered.Clear();
    }

    private void Cover(Rect2I cells, int delta)
    {
        for (int z = cells.Position.Y; z < cells.End.Y; z++)
            for (int x = cells.Position.X; x < cells.End.X; x++)
            {
                var cell = new Vector2I(x, z);
                int count = _covered.GetValueOrDefault(cell) + delta;
                if (count > 0) _covered[cell] = count;
                else _covered.Remove(cell);
            }
    }

    private static void FreeNode(Pile pile)
    {
        if (pile.Node == null) return;
        pile.Node.GetParent()?.RemoveChild(pile.Node);
        pile.Node.QueueFree();
        pile.Node = null;
        pile.Shown = -1;
    }

    // 양이 보이는 개수를 바꿀 때만 다시 만듭니다.
    private void Redraw(uint id, Pile pile)
    {
        int max = pile.Type == Oil ? MaxDrums : MaxLogs;
        int pieces = Mathf.Clamp(Mathf.CeilToInt((float)pile.Amount * max / FullBlock), 1, max);
        int shown = pieces * 2 + (pile.Loose ? 1 : 0);
        if (shown == pile.Shown) return;
        FreeNode(pile);
        pile.Shown = shown;

        Vector2 center = _origin + ((Vector2)pile.Cells.Position + (Vector2)pile.Cells.Size * .5f) * _cellSize;
        float scale = Mathf.Min(1f, pile.Cells.Size.X * _cellSize / 2f) * (pile.Loose ? .85f : 1f);
        var root = new Node3D { Name = $"Pile_{id}", Position = new Vector3(center.X, 0, center.Y), Scale = Vector3.One * Mathf.Max(.6f, scale) };
        // 저장 구역 더미는 칸에 맞춰 반듯하게, 흘린 더미는 ID마다 다르게 비뚤게 놓습니다.
        root.RotationDegrees = new Vector3(0, pile.Loose ? (id * 47 % 60) - 30 : 0, 0);
        if (pile.Type == Oil) AddDrums(root, pieces, id);
        else AddLogs(root, pieces, id);
        AddChild(root);
        pile.Node = root;
    }

    // 통나무를 아래 단부터 4·3·2·1개씩 쌓습니다.
    private static void AddLogs(Node3D root, int logs, uint id)
    {
        const float spacing = .23f, rise = .19f;
        int placed = 0;
        for (int row = 0; row < 4 && placed < logs; row++)
            for (int i = 0; i < 4 - row && placed < logs; i++, placed++)
            {
                float z = (i - (3 - row) * .5f) * spacing;
                var log = new MeshInstance3D
                {
                    Mesh = LogMesh,
                    MaterialOverride = (placed + id) % 3 == 0 ? SootyBark : Bark,
                    Position = new Vector3(((placed * 13 + id) % 5 - 2) * .02f, .11f + row * rise, z),
                    RotationDegrees = new Vector3(0, 0, 90),
                };
                root.AddChild(log);
            }
    }

    // 드럼을 3개씩 두 줄로 세우고 위아래에 황동 띠를 두릅니다.
    private static void AddDrums(Node3D root, int drums, uint id)
    {
        for (int i = 0; i < drums; i++)
        {
            var drum = new Node3D { Position = new Vector3((i % 3 - 1) * .42f, 0, (i / 3 - .5f) * .42f), RotationDegrees = new Vector3(0, (i * 31 + id) % 40, 0) };
            drum.AddChild(new MeshInstance3D { Mesh = DrumMesh, MaterialOverride = DrumIron, Position = new Vector3(0, .25f, 0) });
            drum.AddChild(new MeshInstance3D { Mesh = BandMesh, MaterialOverride = DrumBrass, Position = new Vector3(0, .12f, 0) });
            drum.AddChild(new MeshInstance3D { Mesh = BandMesh, MaterialOverride = DrumBrass, Position = new Vector3(0, .38f, 0) });
            root.AddChild(drum);
        }
    }
}
