// 칸 하나의 구역 종류. 한 칸은 구역 하나에만 속하며 서버가 정합니다.
//   Gather 채집 구역(LOG_ZONE): 나무를 베고 그루터기는 다시 자랍니다.
//   Clear  벌목 구역(CLEAR_ZONE): 나무를 베고 그루터기까지 뽑아 공터로 만듭니다.
//   Store  저장 구역(STORE_ZONE): 노동자가 목재·기름을 더미로 내려놓습니다. 어느 칸에나 칠해지고, 더미는 빈 칸에만 놓입니다.
public enum ZoneKind : byte { None = 0, Gather = 1, Clear = 2, Store = 3 }
