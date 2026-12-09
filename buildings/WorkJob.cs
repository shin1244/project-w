using System.Globalization;
using Godot;

// 작업판의 작업 하나(JOB). 건설은 건물 중심 좌표, 다듬기는 조각의 왼쪽 아래 칸 번호, 그루터기 뽑기는 나무 중심 좌표,
// 운반·줍기는 집을 더미(집은 뒤에는 나르는 노동자) 좌표를 씁니다.
// Amount: 건설은 아직 오지 않은 자재, 운반·줍기는 짐 양, 그 밖은 0. 운반의 Target은 자원 종류, Building은 짐이 갈 생산 건물(0이면 공사 자리).
public readonly record struct WorkJob(uint Id, int Kind, uint Target, float X, float Z, uint Worker, uint Building, bool Danger = false, int Amount = 0)
{
    public const int Build = 1, Road = 2, Stump = 3, Haul = 4, Pickup = 5;

    public bool IsBuild => Kind == Build;
    public bool IsRoad => Kind == Road;
    public bool IsStump => Kind == Stump;
    public bool IsHaul => Kind == Haul;
    public bool IsPickup => Kind == Pickup;
    public bool AwaitingMaterials => IsBuild && !Placed && Amount > 0;
    public bool Placed => Building != 0;
    public Vector2I Cell => new((int)X, (int)Z);

    // JOB 작업ID 종류 대상 x z 노동자ID 건물ID 위험(0|1) 양, 또는 끝난 작업 JOB 작업ID 0. 끝난 작업이면 job은 null.
    // 위험 1: 그 작업을 하던 노동자가 방금 적에게 맞았습니다(하던 일은 계속합니다).
    public static bool TryParse(string[] parts, out uint id, out WorkJob? job)
    {
        job = null;
        id = 0;
        if (parts.Length < 3 || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int kind)) return false;
        if (kind == 0) return parts.Length == 3;
        if (parts.Length != 10 || kind is not (Build or Road or Stump or Haul or Pickup) || parts[8] is not ("0" or "1") ||
            !int.TryParse(parts[9], NumberStyles.None, CultureInfo.InvariantCulture, out int amount) ||
            !uint.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out uint target) ||
            !float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.IsFinite(x) ||
            !float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) || !float.IsFinite(z) ||
            !uint.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out uint worker) ||
            !uint.TryParse(parts[7], NumberStyles.None, CultureInfo.InvariantCulture, out uint building)) return false;
        if (kind == Road && (x != Mathf.Floor(x) || z != Mathf.Floor(z))) return false;
        job = new WorkJob(id, kind, target, x, z, worker, building, parts[8] == "1", amount);
        return true;
    }
}
