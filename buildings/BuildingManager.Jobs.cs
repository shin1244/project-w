using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

// 우리 팀 작업판(JOB). 아직 세우지 않은 건설은 반투명 부지로, 길 조각은 지도의 계획 길로 보여 줍니다.
// 작업 취소 도구가 누른 자리의 작업을 찾습니다(JobAt).
public partial class BuildingManager
{
    private readonly Dictionary<uint, WorkJob> _jobs = new();
    private readonly Dictionary<uint, MeshInstance3D> _jobGhosts = new();
    private static Dictionary<uint, Vector2> _footprints;
    private static StandardMaterial3D _ghostWaiting, _ghostAssigned;
    private static BoxMesh _ghostBox;

    public IReadOnlyDictionary<uint, WorkJob> Jobs => _jobs;
    // 길 조각 작업이 생기거나(true) 없어질 때(false). 칸은 조각의 왼쪽 아래 칸입니다.
    public event Action<Vector2I, bool> RoadJobChanged;
    public event Action JobsChanged;

    public bool HandleJob(string[] parts)
    {
        if (!WorkJob.TryParse(parts, out uint id, out WorkJob? parsed)) return false;
        bool had = _jobs.TryGetValue(id, out WorkJob old);
        if (parsed is not WorkJob job)
        {
            if (!had) return true;
            _jobs.Remove(id);
            if (old.IsRoad) RoadJobChanged?.Invoke(old.Cell, false);
            RemoveGhost(id);
            JobsChanged?.Invoke();
            return true;
        }
        if (had && old.Kind != job.Kind) return false; // 같은 작업의 종류는 바뀌지 않습니다.
        _jobs[id] = job;
        if (job.IsRoad && !had) RoadJobChanged?.Invoke(job.Cell, true);
        if (job.IsBuild) UpdateGhost(job);
        JobsChanged?.Invoke();
        return true;
    }

    // 누른 칸이 든 길 조각 작업. 길 작업은 칸 번호라 지면 좌표를 칸으로 바꿔서 넘깁니다.
    public bool TryRoadJobAt(Vector2I cell, int roadPieceCells, out WorkJob found)
    {
        foreach (WorkJob job in _jobs.Values)
        {
            Vector2I c = job.Cell;
            if (job.IsRoad && cell.X >= c.X && cell.X < c.X + roadPieceCells && cell.Y >= c.Y && cell.Y < c.Y + roadPieceCells)
            {
                found = job;
                return true;
            }
        }
        found = default;
        return false;
    }

    // 누른 자리가 든 세우기 전 건설 작업. 세운 건물은 건물을 골라 건설 취소로 취소합니다.
    public bool TryBuildJobAt(Vector3 point, out WorkJob found)
    {
        foreach (WorkJob job in _jobs.Values)
        {
            if (job.IsBuild && !job.Placed && Footprint(job.Target) is Vector2 size &&
                Mathf.Abs(point.X - job.X) <= size.X / 2 && Mathf.Abs(point.Z - job.Z) <= size.Y / 2)
            {
                found = job;
                return true;
            }
        }
        found = default;
        return false;
    }

    public void ClearJobs()
    {
        foreach (WorkJob job in _jobs.Values)
            if (job.IsRoad) RoadJobChanged?.Invoke(job.Cell, false);
        _jobs.Clear();
        foreach (uint id in new List<uint>(_jobGhosts.Keys)) RemoveGhost(id);
        JobsChanged?.Invoke();
    }

    public bool HasJobGhost(uint id) => _jobGhosts.ContainsKey(id);

    private void UpdateGhost(WorkJob job)
    {
        if (job.Placed || Footprint(job.Target) is not Vector2 size)
        {
            RemoveGhost(job.Id); // 세운 건물은 공사 부지로 보입니다.
            return;
        }
        EnsureGhostResources();
        if (!_jobGhosts.TryGetValue(job.Id, out MeshInstance3D ghost))
        {
            ghost = new MeshInstance3D { Name = $"Job{job.Id}", Mesh = _ghostBox, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(ghost);
            _jobGhosts[job.Id] = ghost;
        }
        ghost.MaterialOverride = job.Worker != 0 ? _ghostAssigned : _ghostWaiting;
        ghost.Position = new Vector3(job.X, .04f, job.Z);
        ghost.Scale = new Vector3(size.X, .08f, size.Y);
    }

    private void RemoveGhost(uint id)
    {
        if (!_jobGhosts.Remove(id, out MeshInstance3D ghost)) return;
        if (GodotObject.IsInstanceValid(ghost)) ghost.QueueFree();
    }

    private static void EnsureGhostResources()
    {
        if (_ghostBox != null) return;
        _ghostBox = new BoxMesh { Size = Vector3.One };
        _ghostWaiting = GhostMaterial(new Color("edb959", .28f));
        _ghostAssigned = GhostMaterial(new Color("edb959", .5f));
    }

    private static StandardMaterial3D GhostMaterial(Color color) => new()
    {
        AlbedoColor = color, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = false
    };

    // 건물 미리보기 목록의 점유 크기(화면용 자산 정보). 모르는 타입이면 null
    public static Vector2? Footprint(uint type)
    {
        if (_footprints == null)
        {
            _footprints = new Dictionary<uint, Vector2>();
            using JsonDocument catalog = JsonDocument.Parse(FileAccess.GetFileAsString("res://ui/build-previews/catalog.json"));
            foreach (JsonElement entry in catalog.RootElement.EnumerateArray())
            {
                JsonElement footprint = entry.GetProperty("Footprint");
                _footprints[entry.GetProperty("Type").GetUInt32()] = new Vector2(footprint[0].GetSingle(), footprint[1].GetSingle());
            }
        }
        return _footprints.TryGetValue(type, out Vector2 size) ? size : null;
    }
}
