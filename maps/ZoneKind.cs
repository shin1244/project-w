// 칸 하나의 구역 종류. 한 칸은 구역 하나에만 속하며 서버가 정합니다.
//   Gather 채집 구역(LOG_ZONE): 노동자가 구역 안 나무를 캡니다. 다 캔 나무는 사라집니다.
//   Store  저장 구역(STORE_ZONE): 노동자가 목재·기름을 더미로 내려놓습니다. 나무·지형 칸만 빼고 어디든 칠해집니다.
// 2는 벌목 구역(CLEAR_ZONE)이었습니다(2026-12-15 그루터기와 함께 없앰).
public enum ZoneKind : byte { None = 0, Gather = 1, Store = 3 }
