using Godot;

// 서버 자원 ID와 선택 표시는 모든 외형이 공유합니다.
public partial class ResourceNode : Node3D
{
    // 외형 구분용 값이며 자원 종류나 채집 능력치를 뜻하지 않습니다.
    [Export] public uint VisualVariant { get; set; }
    public uint ResourceId { get; private set; }
    public int Amount { get; private set; }

    public void SetAmount(int amount) => Amount = amount;

    public void Initialize(uint resourceId) => ResourceId = resourceId;

    public void SetSelected(bool selected)
    {
        GetNode<MeshInstance3D>("SelectionRing").Visible = selected;
    }

    private Material _zoneOutline;

    // 우리 채집·벌목 구역에 걸친 나무는 그 구역 색 테두리를 씁니다(MapWorld.Overlays.cs). null이면 테두리 없음.
    // 블록 그래픽은 메시만 바꾸므로 덮개 재질은 그대로 남습니다.
    public void SetZoneOutline(Material outline)
    {
        if (_zoneOutline == outline) return;
        _zoneOutline = outline;
        if (GetNodeOrNull<Node3D>("Visual") is not Node3D visual) return;
        foreach (Node node in visual.FindChildren("*", nameof(MeshInstance3D), true, false))
            ((MeshInstance3D)node).MaterialOverlay = outline;
    }

    public Material ZoneOutline => _zoneOutline;
}
