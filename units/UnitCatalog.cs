using Godot;

// 서버 타입 번호: 헤비 0~99 / 기어 100~199 / 파일럿 200~299 / 이벤트 유닛 300~.
// 소유권과 유닛 종류는 별개다.
public static class UnitCatalog
{
    public const uint Crew = 0;
    public const uint Rammer = 1;
    public const uint Nailer = 2;
    public const uint Ash = 3; // ASH. 지운 치유사의 번호를 서버와 함께 이어 쓴다.
    // 4: 2026-12-21에 지운 화염기계. 서버도 비워 둔다.
    public const uint PourCannon = 5;
    // 6: 2026-12-10에 지운 급유 기계. 서버도 비워 둔다.
    public const uint GearMelee = 100;
    public const uint GearRanged = 101;
    public const uint GearHealer = 102;
    public const uint GearFurnace = 103; // 2티어 근접
    public const uint GearWarden = 104;  // 2티어 근접
    public const uint GearArc = 105;     // 2티어 원거리
    public const uint PilotWolf = 200;
    public const uint PilotGolem = 201;
    public const uint PilotMarshal = 202;
    public const uint PilotRanger = 203;
    public const uint SiegeRam = 300;
    public const uint JungleBoar = 400;
    public const uint JungleTreant = 401;

    public static bool IsGear(uint type) => type is GearMelee or GearRanged or GearHealer or GearFurnace or GearWarden or GearArc;
    // 현장 모드(SIEGE)가 있는 헤비. 규칙은 서버 유닛 정의의 SiteMode가 정한다.
    public static bool HasSiteMode(uint type) => type is PourCannon or Nailer or Rammer or Ash;
    public static bool IsPilot(uint type) => type is PilotWolf or PilotGolem or PilotMarshal or PilotRanger;
    public static bool IsTrainable(uint type) => type is Crew or Rammer or Nailer or Ash or PourCannon;
    public static bool IsWorkshopUnit(uint type) => type is PourCannon;
    public static bool IsBarracksUnit(uint type) => type is Rammer or Nailer or Ash;
    // 서버 TraitMechanical과 같다. ASH는 기계를 고치지 못한다.
    public static bool IsMechanical(uint type) => type is PourCannon or SiegeRam;
    public static bool HasMana(uint type) => type == Ash || IsPilot(type);
    public static bool IsObjective(uint type) => type == SiegeRam;
    // 정글몹: 팀 0. 먼저 맞기 전에는 공격하지 않는다.
    public static bool IsNeutral(uint type) => type is JungleBoar or JungleTreant;
    public static bool IsAutonomous(uint type) => IsGear(type) || IsObjective(type) || IsNeutral(type);

    // 화면 모델 크기(docs/art-direction.md#크기와-겹침). 모델이 서버 몸(반지름)의 두 배쯤이라 무리가 한 덩어리로
    // 겹쳐 보였으므로, 수가 많은 크루·병력·기어는 몸에 가깝게 줄인다. 파일럿·공성추·정글 몬스터는 그대로
    // 두어 크기만으로도 중요한 유닛이 먼저 보인다. 보이는 모습만 바뀌고 선택 범위·충돌·사거리는 같다.
    // 기체(오토마타)는 멀리서도 육중해 보이게 1.08배(타설포는 .99배)로 키우고 무게감 연출을 붙인다
    // (2026-12-15 사용자 결정, MachineWeight). 기어도 잘 보이게 살짝 키웠다.
    public static float ModelScale(uint type) => type switch
    {
        // 크루(크루)는 장면 자체를 작고 길쭉하게(키 약 1, 원통 반지름 0.4) 만들어 줄이지 않는다(2026-12-15).
        Rammer or Nailer or Ash => 1.08f,
        PourCannon => .99f,
        _ when IsGear(type) => .95f,
        _ => 1f
    };

    // 무게감 연출(걸음 먼지)을 받는 기체.
    public static bool IsHeavyMachine(uint type) => type is Rammer or Nailer or Ash or PourCannon;

    // 파일럿은 다른 AOS처럼 진영색을 입지 않고 파일럿마다 고유색을 쓴다(진영은 체력바 색으로 구분).
    // 진영색(파랑·빨강)과 헷갈리지 않는 색만 고른다.
    public static Color PilotColor(uint type) => type switch
    {
        // 새 모델이 나오기 전까지 파일럿은 색만 다른 캡슐(PilotCapsule)이라, 넷이 서로 멀리 떨어진 색을 쓴다.
        PilotWolf => new Color("86b532"),    // 초록
        PilotGolem => new Color("e58a22"),   // 주황
        PilotMarshal => new Color("8a55c8"), // 보라
        PilotRanger => new Color("f0e6cc"),  // 상아
        _ => new Color("9a9a9a")
    };
    public static string Description(uint type) => type switch
    {
        Nailer => Lang.T("철근총과 등 뒤 철근 사출기를 단 원거리 기체"),
        Rammer => Lang.T("윈치 쇠공을 휘두르는 근접 기체\n현장 모드에서 쇠공을 떨어뜨리며 사거리가 늘고 움직이지 못함"),
        Ash => Lang.T("다친 아군을 고치는 정비 기체 · 마나를 써서 사거리 안 아군 한 명을 고침 · 공격하지 않음\n파일럿 > 병력 > 기어 순 · 기계도 고침, 크루는 못 고침 · 병기연구소 필요"),
        PourCannon => Lang.T("일반 모드 단일 공격 · 전개 시 장거리 범위 포격\n전개 중 이동·근접 표적 공격 불가 · 전환 중 이동·공격 불가\n포격은 내 병력도 맞힘 · 자동 포격은 내 병력 곁의 적을 건너뜀"),
        GearFurnace => Lang.T("2티어 근접 기어 · 등에 진 화로로 주변 적 유닛을 계속 태움"),
        GearWarden => Lang.T("2티어 근접 기어 · 주변 아군 파일럿·병력이 받는 피해 일부를 대신 받음\n여러 기가 있어도 가장 가까운 한 기만 받음"),
        GearArc => Lang.T("2티어 원거리 기어 · 맞힌 공격이 주변의 다른 적에게 줄어든 피해로 튕김"),
        SiegeRam => Lang.T("자동 행군 · 마석 수집 횟수에 따른 건물 충돌 피해\n기절·넉백 면역 · 치유·보호막·포식 불가"),
        JungleBoar => Lang.T("중립 정글몹 · 먼저 공격받으면 반격\n처치 시 작은 금덩어리(수집한 파일럿에게 골드·경험치) · 수집 2분 20초 뒤 더 강해져 부활"),
        JungleTreant => Lang.T("강한 중립 정글몹 · 먼저 공격받으면 반격\n처치 시 큰 금덩어리(골드·경험치 + 팀에 기어 무료권) · 수집 2분 20초 뒤 더 강해져 부활"),
        _ => ""
    };
    public static string Name(uint type) => type switch
    {
        Crew => Lang.T("크루"), Rammer => Lang.T("램머"), Nailer => Lang.T("타카"), Ash => Lang.T("ASH"), PourCannon => Lang.T("타설포"),
        GearMelee => Lang.T("근접 기어"), GearRanged => Lang.T("원거리 기어"), GearHealer => Lang.T("생명의 기어"),
        GearFurnace => Lang.T("화로 기어"), GearWarden => Lang.T("호위 기어"), GearArc => Lang.T("전격 기어"),
        PilotWolf => Lang.T("돌연변이 늑대"), PilotGolem => Lang.T("증기 골렘"), PilotMarshal => Lang.T("사령관"), PilotRanger => Lang.T("현상금 사냥꾼"), SiegeRam => Lang.T("공성추"),
        JungleBoar => Lang.T("가시 멧돼지"), JungleTreant => Lang.T("고목 수호자"), _ => Lang.T("유닛")
    };
}
