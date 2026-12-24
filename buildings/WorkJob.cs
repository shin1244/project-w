// 작업판의 작업 하나(JOB). 건설은 건물 중심 좌표,
// 운반·줍기는 집을 더미(집은 뒤에는 나르는 크루) 좌표를 씁니다.
// Amount: 건설은 아직 오지 않은 자재, 운반·줍기는 짐 양, 그 밖은 0. 운반의 Target은 자원 종류, Building은 짐이 갈 생산 건물(0이면 공사 자리).
public readonly record struct WorkJob(uint Id, int Kind, uint Target, float X, float Z, uint Crew, uint Building, bool Danger = false, int Amount = 0)
{
    // 2는 다듬기(2026-12-16 없앰), 3은 그루터기 뽑기(2026-12-15 없앰)였습니다. 번호는 다시 쓰지 않습니다.
    public const int Build = 1, Haul = 4, Pickup = 5;

    public bool IsBuild => Kind == Build;
    public bool IsHaul => Kind == Haul;
    public bool IsPickup => Kind == Pickup;
    public bool AwaitingMaterials => IsBuild && !Placed && Amount > 0;
    public bool Placed => Building != 0;

    // JOB 작업ID 종류 대상 x z 크루ID 건물ID 위험(0|1) 양, 또는 끝난 작업 JOB 작업ID 0. 끝난 작업이면 job은 null.
    // 위험 1: 그 작업을 하던 크루가 방금 적에게 맞았습니다(하던 일은 계속합니다).
    public static bool TryRead(MessageReader fields, out uint id, out WorkJob? job)
    {
        job = null;
        id = fields.UInt();
        if (fields.Word(2) == 0) return fields.Done;
        int kind = (int)fields.UInt();
        uint target = fields.UInt();
        float x = fields.Float(), z = fields.Float();
        job = new WorkJob(id, kind, target, x, z, fields.UInt(), fields.UInt(), fields.Bool(), fields.Count());
        return fields.Done && kind is Build or Haul or Pickup;
    }
}
