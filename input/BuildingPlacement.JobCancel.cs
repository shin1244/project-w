using Godot;

// 작업 취소 도구: 작업판 버튼(V)을 누른 뒤 아직 세우지 않은 부지나 깔지 않은 길 조각을 누르면 JOB_CANCEL을 보냅니다.
// 시작 전 작업은 서버가 비용을 모두 돌려줍니다. 도구는 우클릭·Esc까지 계속 쥐고 있습니다.
public partial class BuildingPlacement
{
    public bool CancellingJobs => Active && _jobCancel;
    private bool _jobCancel;

    public bool BeginJobCancel()
    {
        Cancel();
        if (!Map.IsSynchronized || !Units.CommanderControl)
        {
            Notice(Lang.T("지휘관만 작업을 취소할 수 있습니다."), true);
            return false;
        }
        Active = true;
        _jobCancel = true;
        _worker = _tunnel = 0;
        UpdatePreview(GetViewport().GetMousePosition());
        return true;
    }

    private void UpdateJobCancelPreview(Vector2 screenPosition)
    {
        _preview.Hide();
        if (!GroundPoint(screenPosition, out Vector3 point))
        {
            BlockReason = Lang.T("취소할 부지나 다듬기 조각을 누르세요.");
            SetStatus(BlockReason, false);
            return;
        }
        CanPlace = FindJob(point, out WorkJob job);
        BlockReason = CanPlace ? null : Lang.T("취소할 부지나 다듬기 조각을 누르세요.");
        string what = job.IsRoad ? Lang.T("다듬기 조각") : BuildingCatalog.Name(job.Target);
        SetStatus(CanPlace ? Lang.F("{0} 취소 · 좌클릭: 취소 · 우클릭/Esc: 끝내기", what) : Lang.F("{0} · 우클릭/Esc: 끝내기", BlockReason), false);
    }

    private bool TryCancelJob(Vector2 screenPosition)
    {
        if (!GroundPoint(screenPosition, out Vector3 point) || !FindJob(point, out WorkJob job)) return false;
        if (!Units.RequestCancelJob(job.Id)) { Cancel(); return false; }
        return true;
    }

    private bool FindJob(Vector3 point, out WorkJob job)
    {
        if (Buildings.TryBuildJobAt(point, out job)) return true;
        return Buildings.RoadTerms is RoadDefinition terms && Buildings.TryRoadJobAt(CellAt(point), terms.PieceCells, out job);
    }

    private void EndJobCancel() => _jobCancel = false;
}
