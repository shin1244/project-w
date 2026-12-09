using System.Globalization;
using Godot;

// 작업판의 작업 하나(JOB). 건설은 건물 중심 좌표, 다듬기는 조각의 왼쪽 아래 칸 번호, 그루터기 뽑기는 나무 중심 좌표를 씁니다.
public readonly record struct WorkJob(uint Id, int Kind, uint Target, float X, float Z, uint Worker, uint Building, bool Danger = false)
{
    public const int Build = 1, Road = 2, Stump = 3;

    public bool IsBuild => Kind == Build;
    public bool IsRoad => Kind == Road;
    public bool IsStump => Kind == Stump;
    public bool Placed => Building != 0;
    public Vector2I Cell => new((int)X, (int)Z);

    // JOB 작업ID 종류 대상 x z 노동자ID 건물ID 위험(0|1), 또는 끝난 작업 JOB 작업ID 0. 끝난 작업이면 job은 null.
    // 위험 1: 맡았던 노동자가 맞고 피해서 서버가 잠시 아무에게도 맡기지 않습니다.
    public static bool TryParse(string[] parts, out uint id, out WorkJob? job)
    {
        job = null;
        id = 0;
        if (parts.Length < 3 || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int kind)) return false;
        if (kind == 0) return parts.Length == 3;
        if (parts.Length != 9 || kind is not (Build or Road or Stump) || parts[8] is not ("0" or "1") ||
            !uint.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out uint target) ||
            !float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.IsFinite(x) ||
            !float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) || !float.IsFinite(z) ||
            !uint.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out uint worker) ||
            !uint.TryParse(parts[7], NumberStyles.None, CultureInfo.InvariantCulture, out uint building)) return false;
        if (kind == Road && (x != Mathf.Floor(x) || z != Mathf.Floor(z))) return false;
        job = new WorkJob(id, kind, target, x, z, worker, building, parts[8] == "1");
        return true;
    }
}
