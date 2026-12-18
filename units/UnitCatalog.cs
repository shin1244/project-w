using Godot;

// 서버 타입 번호: 용병 0~99 / 하수인 100~199 / 영웅 200~299 / 이벤트 유닛 300~.
// 소유권과 유닛 종류는 별개다.
public static class UnitCatalog
{
    public const uint Worker = 0;
    public const uint Knight = 1;
    public const uint Archer = 2;
    public const uint Medic = 3; // ASH. 지운 치유사의 번호를 서버와 함께 이어 쓴다.
    public const uint FlameAutomaton = 4;
    public const uint SteamArtillery = 5;
    // 6: 2026-12-10에 지운 급유 기계. 서버도 비워 둔다.
    public const uint MinionMelee = 100;
    public const uint MinionRanged = 101;
    public const uint MinionHealer = 102;
    public const uint MinionFurnace = 103; // 2티어 근접
    public const uint MinionWarden = 104;  // 2티어 근접
    public const uint MinionArc = 105;     // 2티어 원거리
    public const uint HeroTest = 200;
    public const uint HeroGolem = 201;
    public const uint HeroMarshal = 202;
    public const uint HeroRanger = 203;
    public const uint SiegeRam = 300;
    public const uint JungleBoar = 400;
    public const uint JungleTreant = 401;

    public static bool IsMinion(uint type) => type is MinionMelee or MinionRanged or MinionHealer or MinionFurnace or MinionWarden or MinionArc;
    // 현장 모드(SIEGE)가 있는 건설 회사 헤비. 규칙은 서버 hasSiteMode가 정한다.
    public static bool HasSiteMode(uint type) => type is SteamArtillery or Archer or Knight;
    public static bool IsHero(uint type) => type is HeroTest or HeroGolem or HeroMarshal or HeroRanger;
    public static bool IsTrainable(uint type) => type is Worker or Knight or Archer or Medic or FlameAutomaton or SteamArtillery;
    public static bool IsWorkshopUnit(uint type) => type is FlameAutomaton or SteamArtillery;
    public static bool IsBarracksUnit(uint type) => type is Knight or Archer or Medic;
    // 서버 TraitMechanical과 같다. ASH는 기계를 고치지 못한다.
    public static bool IsMechanical(uint type) => type is FlameAutomaton or SteamArtillery or SiegeRam;
    public static bool HasMana(uint type) => type == Medic || IsHero(type);
    public static bool IsObjective(uint type) => type == SiegeRam;
    // 정글몹: 팀 0. 먼저 맞기 전에는 공격하지 않는다.
    public static bool IsNeutral(uint type) => type is JungleBoar or JungleTreant;
    public static bool IsAutonomous(uint type) => IsMinion(type) || IsObjective(type) || IsNeutral(type);

    // 화면 모델 크기(docs/art-direction.md#크기와-겹침). 모델이 서버 몸(반지름)의 두 배쯤이라 무리가 한 덩어리로
    // 겹쳐 보였으므로, 수가 많은 노동자·병력·미니언은 몸에 가깝게 줄인다. 영웅·공성추·정글 몬스터는 그대로
    // 두어 크기만으로도 중요한 유닛이 먼저 보인다. 보이는 모습만 바뀌고 선택 범위·충돌·사거리는 같다.
    // 기체(오토마타)는 멀리서도 육중해 보이게 1.2배(포격차는 원래 커서 1.1배)로 키우고 무게감 연출을 붙인다
    // (2026-12-15 사용자 결정, MachineWeight). 미니언도 잘 보이게 살짝 키웠다.
    public static float ModelScale(uint type) => type switch
    {
        // 크루(노동자)는 장면 자체를 작고 길쭉하게(키 약 1, 원통 반지름 0.4) 만들어 줄이지 않는다(2026-12-15).
        Knight or Archer or Medic => 1.2f,
        FlameAutomaton => .9f,
        SteamArtillery => 1.1f,
        _ when IsMinion(type) => .95f,
        _ => 1f
    };

    // 무게감 연출(걸음 먼지)을 받는 기체.
    public static bool IsHeavyMachine(uint type) => type is Knight or Archer or Medic or SteamArtillery;

    // 영웅은 다른 AOS처럼 진영색을 입지 않고 영웅마다 고유색을 쓴다(진영은 체력바 색으로 구분).
    // 진영색(파랑·빨강)과 헷갈리지 않는 색만 고른다.
    public static Color HeroColor(uint type) => type switch
    {
        HeroTest => new Color("8fa83a"),    // 약품에 절은 돌연변이 늑대: 산성 초록
        HeroGolem => new Color("c58a3a"),   // 증기 골렘: 보일러 황동빛 호박색
        HeroMarshal => new Color("6b4f9a"), // 귀족 사령관: 가문 보라
        HeroRanger => new Color("b09a6a"),  // 현상금 사냥꾼: 바랜 모래색
        _ => new Color("9a9a9a")
    };
    public static string Description(uint type) => type switch
    {
        Archer => Lang.T("철근을 발사하는 레일건을 든 원거리 기체"),
        Knight => Lang.T("윈치 쇠공을 휘두르는 근접 기체\n현장 모드에서 쇠공을 떨어뜨리며 사거리가 늘고 움직이지 못함"),
        Medic => Lang.T("정비 워커를 모는 무면허 정비공 · 마나를 써서 사거리 안 아군 한 명을 고치며 공격도 함\n영웅 > 병력 > 미니언 순 · 기계도 고침, 노동자는 못 고침 · 비허가 실험실 필요"),
        FlameAutomaton => Lang.T("전방 부채꼴 화염 공격 · 공장 생산"),
        SteamArtillery => Lang.T("일반 모드 단일 공격 · 전개 시 장거리 범위 포격\n전개 중 이동·근접 표적 공격 불가 · 전환 중 이동·공격 불가\n포격은 내 병력도 맞힘 · 자동 포격은 내 병력 곁의 적을 건너뜀"),
        MinionFurnace => Lang.T("2티어 근접 미니언 · 등에 진 화로로 주변 적 유닛을 계속 태움"),
        MinionWarden => Lang.T("2티어 근접 미니언 · 주변 아군 영웅·병력이 받는 피해 일부를 대신 받음\n여러 기가 있어도 가장 가까운 한 기만 받음"),
        MinionArc => Lang.T("2티어 원거리 미니언 · 맞힌 공격이 주변의 다른 적에게 줄어든 피해로 튕김"),
        SiegeRam => Lang.T("자동 행군 · 마석 수집 횟수에 따른 건물 충돌 피해\n기절·넉백 면역 · 치유·보호막·포식 불가"),
        JungleBoar => Lang.T("중립 정글몹 · 먼저 공격받으면 반격\n처치 시 작은 금덩어리(수집한 영웅에게 골드·경험치) · 수집 2분 20초 뒤 더 강해져 부활"),
        JungleTreant => Lang.T("강한 중립 정글몹 · 먼저 공격받으면 반격\n처치 시 큰 금덩어리(골드·경험치 + 팀에 미니언 무료권) · 수집 2분 20초 뒤 더 강해져 부활"),
        _ => ""
    };
    public static string Name(uint type) => type switch
    {
        Worker => Lang.T("노동자"), Knight => Lang.T("램머"), Archer => Lang.T("타카"), Medic => Lang.T("ASH"), FlameAutomaton => Lang.T("화염기계"), SteamArtillery => Lang.T("타설포"),
        MinionMelee => Lang.T("근접 미니언"), MinionRanged => Lang.T("원거리 미니언"), MinionHealer => Lang.T("생명의 미니언"),
        MinionFurnace => Lang.T("화로 미니언"), MinionWarden => Lang.T("호위 미니언"), MinionArc => Lang.T("전격 미니언"),
        HeroTest => Lang.T("돌연변이 늑대"), HeroGolem => Lang.T("증기 골렘"), HeroMarshal => Lang.T("사령관"), HeroRanger => Lang.T("현상금 사냥꾼"), SiegeRam => Lang.T("공성추"),
        JungleBoar => Lang.T("가시 멧돼지"), JungleTreant => Lang.T("고목 수호자"), _ => Lang.T("유닛")
    };
}
