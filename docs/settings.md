# 설정: 언어, 전체 화면, 화면 흔들림, 블록 그래픽, 선명한 화면, 소리 크기, 가장자리 스크롤 속도, 생산 패널 단축키

로비 화면(입장·방 목록·방) 오른쪽 위 **설정**(영어로는 **Settings**) 버튼이 설정 창을 엽니다. 바꾼 값은 바로 적용되고 `user://settings.cfg`(Windows는 `%APPDATA%\Godot\app_userdata\Burn Quarter\settings.cfg`)에 저장되어 다시 켜도 유지됩니다. 처음 실행하면 시스템 언어와 상관없이 **영어**로 시작합니다. 경기 중에는 설정 창이 없고, 소리 크기만 왼쪽 위 `소리` 버튼으로 바꿀 수 있습니다. 같은 파일의 `guide` 칸은 마친 [첫 판 안내](game-modes.md#첫-판-안내)의 역할(`commander`, `hero`)을 기억합니다. 다시 보려면 그 줄을 지웁니다.

![설정 창](images/lobby-settings.png)

- 닫기 버튼, Esc, 창 바깥 클릭으로 닫습니다.
- 저장과 적용은 자동 로드 `Settings`(`settings/Settings.cs`)가 맡고, 창은 `lobby/SettingsPanel.cs`입니다. `Lobby`·`Room`이 `SettingsPanel.Attach(this)`로 머리줄에 버튼을 붙입니다.
- `Settings`는 자동 로드 맨 앞이라, 다른 자동 로드(`MatchSession`의 기본 이름 `Guest1234` 등)도 고른 언어로 시작합니다.

## 전체 화면

게임 창이 지금 모니터 전체를 덮습니다(테두리 없는 전체 화면이라 Alt+Tab이 빠릅니다). 기본은 꺼짐(창 모드)이고 파일의 `display` 칸 `fullscreen`에 저장되어 다음 실행에도 그 모드로 켜집니다. 바꾸면 바로 적용됩니다. 로비든 경기 중이든 **Alt+Enter**로도 켜고 끌 수 있고, 이것도 저장되며 열린 설정 창 스위치에 바로 반영됩니다. 끌 때는 전체 화면이었던 경우에만 창 모드로 돌리므로, 최대화해 둔 창은 그대로입니다. 편집기 안에 붙여 실행한 게임(Game 탭)은 Godot가 창 모드만 허용해 바뀌지 않습니다. 창 모드에서도 경기 중에는 마우스가 창 밖으로 나가지 않습니다([조작](controls.md)).

## 화면 흔들림

공성추 충돌·포격 사망 때의 짧은 카메라 흔들림([피격 연출](combat-feedback.md#피격))을 켜고 끕니다. 기본은 켜짐이고, 파일의 `display` 칸 `camera_shake`에 저장됩니다. 경기 중에는 설정 창이 없으므로 로비에서 바꾼 값이 다음 경기에 적용됩니다.

## 블록 그래픽

경기 화면의 모델과 바닥을 네모 블록으로 바꿔 그립니다([아트 디렉션 · 블록 그래픽](art-direction.md#블록-그래픽)). 기본은 꺼짐이고(2026-12-10부터, 그 전에는 켜짐), 파일의 `display` 칸 `block_graphics`에 저장됩니다. 블록이 기본이던 때 저장된 옛 `block_look` 값은 읽지 않으므로, 전에 켜 두었던 플레이어도 한 번은 꺼진 채로 시작합니다. 켜면 모델과 지면이 블록이 되고, 끄면 매끈한 원래 모델과 지면입니다. 경기 중에는 설정 창이 없으므로 로비에서 바꾼 값이 다음 경기부터 적용됩니다. 보이는 모습만 바뀌고 선택 범위·충돌·사거리는 그대로입니다.


## 선명한 화면

3D 화면을 `Settings.SharpRenderScale`배로 크게 그린 뒤 창 크기로 줄여, MSAA만으로는 남는 가는 부품·금속 반사광의 계단을 줄입니다. 기본은 켜짐이고 파일의 `display` 칸 `sharp_render`에 저장됩니다. 바꾸면 바로 적용됩니다(창의 `Scaling3DScale`). 그리는 픽셀이 약 2.25배라 느린 그래픽 카드에서는 끄면 1배로 그립니다. HUD 글자는 영향을 받지 않습니다.

## 소리 크기

전체·전투·알림·조작음의 크기를 0~100%로 따로 정합니다. 각각 [소리 버스](sound.md#재생-규칙) `Master`·`World`·`Alerts`·`Interface`에 바로 적용되고, 0%는 음소거입니다. 막대를 놓으면 그 갈래의 소리를 하나 들려줍니다. 기본은 모두 100%(만든 크기 그대로)입니다.

- 교전을 들으면서 맞출 수 있게 경기 중에도 왼쪽 위 `방으로 나가기` 옆 **소리** 버튼이 같은 막대(`settings/VolumeSliders.cs`)를 엽니다. 이 버튼과 막대는 키보드 입력을 가져가지 않습니다.
- 파일의 `sound` 칸 `master`·`world`·`alerts`·`interface`에 0~1로 저장되고, 범위를 벗어난 값은 범위 안으로 맞춥니다. 귀는 크기를 비율로 듣기 때문에 실제 음량은 막대 값의 제곱입니다.

## 화면 가장자리 스크롤 속도

경기 중 마우스를 화면 가장자리에 댔을 때 카메라가 움직이는 속도입니다. 0.5배~2.5배를 0.1 단위로 고르고(`Settings.EdgeScrollMin`·`EdgeScrollMax`), 기본은 1배입니다. 파일의 `camera` 칸 `edge_scroll_speed`에 저장되고, 범위를 벗어난 값은 범위 안으로 맞춥니다. 경기 중에는 설정 창이 없으므로 로비에서 바꾼 값이 다음 경기부터 적용됩니다(`Main`이 카메라의 `edge_speed_scale`에 넣음).

## 생산 패널 쪽 단축키

지휘관 [생산 패널](command-panel.md#생산-패널)의 생산·건물·업그레이드·구역 쪽을 여는 키입니다. 기본은 Ctrl+Q·W·E·R입니다(`Shortcut.DefaultPages`). 쪽 칸을 누르고 새 키를 누르면 바로 저장되고, Esc나 마우스 클릭은 취소, `기본값`은 네 개를 모두 되돌립니다.

- Ctrl·Shift·Alt를 함께 쓸 수 있습니다. 키는 자판의 자리(미국 배열)로 기억해 한글 입력 상태에서도 같습니다.
- 경기에서 이미 쓰는 키는 거절하고 이유를 보여 줍니다(`Shortcut.Usable`): 그냥 누르는 명령 칸 키(Q~V)·G·`` ` ``·Home, 부대 저장·호출(숫자와 Ctrl+숫자), 언제나 쓰는 Esc·TAB·Space·Enter, 창을 닫는 Alt+F4.
- 다른 쪽이 쓰는 키를 고르면 두 쪽의 키를 서로 바꿉니다.
- 여기서 다른 쪽에 준 키가 아니면 F1~F4도 같은 순서로 쪽을 엽니다.
- 파일의 `keys` 칸 `page_units`·`page_build`·`page_upgrades`·`page_zones`에 `Ctrl+Q`처럼 저장됩니다. 읽을 수 없거나 겹치는 값이 있으면 네 개 모두 기본값을 씁니다. 경기 중에는 설정 창이 없으므로 로비에서 바꾼 키가 다음 경기부터 적용됩니다.

## 언어

English(기본)와 한국어 중에서 고릅니다. 고르는 즉시 열려 있는 로비·방 화면의 글자가 바뀝니다.

### 번역 방식

- Godot `TranslationServer`와 gettext PO 파일을 씁니다. 코드에는 지금처럼 **한국어**를 쓰고 `Lang.T("방 목록")`·`Lang.F("{0}초 후 시작", n)`으로 감싸며(`settings/Lang.cs`), `locale/en.po`에 그 한국어를 `msgid`로, 영어를 `msgstr`로 적습니다. 원문이 한국어라 `ko.po`는 없고, `project.godot`의 대체 로케일(`internationalization/locale/fallback`)을 `ko`로 두어 영어가 없는 문장은 한국어 그대로 나옵니다.
- 같은 한국어가 영어에서 둘로 갈리면 문맥을 붙입니다: `Lang.T("입장", "lobby")` = Enter, `Lang.T("입장", "room")` = Join (`msgctxt`).
- 컨트롤이 자기 글자를 스스로 번역하는 Godot 자동 번역은 루트에서 껐습니다. 번역은 `Lang`을 거친 곳에서만 일어나므로, 플레이어·방 이름이 번역 문장과 같아도 그대로 보입니다.
- 화면은 `Settings.LanguageChanged`를 받아 한 번만 넣는 글자(`ApplyText`)를 다시 넣고 `Refresh`합니다. 매 갱신마다 글자를 다시 만드는 곳은 따로 할 일이 없습니다.
- 용어: 대표 = Director, 파일럿 = Pilot, 크루 = Crew, 기어 = Gear, 마석 = Mana Stone. 지역은 Korea·US·Germany·Australia입니다. 경기 화면의 `지휘관`도 같은 자리라 Director입니다. 대표가 격납고·공장에서 뽑는 유닛은 한국어 **병력**, 영어 **troops**입니다(연구 툴팁 `병력 기본 공격력 +n%`, 스킬·유닛 설명의 `기어·병력` 등). 서버 코드에서는 이 병력의 등급을 헤비(`ClassHeavy`, 크루 포함)라고 부릅니다. 파일럿 아이템은 기어와 헷갈리지 않게 영어로 equipment라고 씁니다.
- 건물 영어 이름은 [건물 문서의 추천 이름](../buildings/README.md#영어-이름-추천)을 따르고(브랜치 = Supply Depot, 숙소 = House, 격납고 = Barracks, 병기연구소 = Ordnance Lab, 감시탑 = Watchtower, 시추탑 = Oil Derrick), HQ는 두 언어 모두 HQ입니다. 표에 없는 건물·유닛·스킬 이름은 `locale/en.po`의 이름 묶음에 있습니다.
- 한 번만 넣는 글자를 다시 넣을 일은 로비 화면에만 있습니다. 언어를 고르는 창은 로비에만 있어 경기 중에는 언어가 바뀌지 않으므로, 경기 HUD는 만들 때 한 번 번역하면 됩니다.

### 번역한 범위

| 범위 | 상태 |
| --- | --- |
| 입장·방 목록·방·로딩·경기 결과 화면 (`lobby/`) | 번역함 |
| 로비 세션 안내와 재접속 화면, `방으로 나가기` 버튼 (`network/MatchSession.cs`), 게임 서버 연결 오류 (`network/NetClient.cs`) | 번역함 |
| 로비가 보내는 거절 (`MatchSession.Describe`) | 오류 코드로 번역함. 모르는 코드는 로비 문장 그대로 |
| 로비가 보내는 지역 이름, 방 화면의 파일럿 이름 | 알려진 이름만 번역함 (`en.po`) |
| 경기 중 HUD: 명령창·선택 정보·기어 편성·파일럿 스킬과 상점·팀 창·관전 창·마석·건설 배치·유닛/건물 이름과 설명·스킬 설명, 맵 확인 문구와 맵 동기화 오류(로딩 화면에도 나옴) (`ui/`, `game/Main.cs`, `units/`, `buildings/`, `input/`, `maps/`, `events/`) | 번역함 |
| 상점·장비 칸·배송 상자의 아이템 이름과 효과 (`ITEM_CATALOG`, `network/PilotEconomySnapshot.cs`) | 이름은 서버가 보내는 `key`로 `en.po`의 `msgctxt "item"`을 찾고, 없으면 서버의 한국어 이름. 효과는 서버 `effects`의 종류·값으로 클라이언트가 적고, `effects`가 없는 예전 서버나 모르는 종류가 섞이면 서버의 한국어 `description` |
| 서버가 보내는 문장: 경기 중 `ERR` 거절(건설·구매·편성 등), 방 채팅의 회색 안내 줄(입장·방장 변경·카운트다운 등) | 한국어 그대로. 바꾸려면 서버가 코드나 키를 보내도록 프로토콜을 바꿔야 함 |
| 맵 파일의 라인 이름(`maps/test.json`의 `top`·`bottom`) | `top`·`bottom`은 기어 편성에서 `윗길`·`아랫길`(영어 `Top lane`·`Bottom lane`)로 보임. 다른 이름은 맵 데이터 그대로, 이름이 없으면 `라인 n` (`GearPanel.LaneLabel`) |
| 개발용 경고(`GD.PushWarning`·`GD.Print`) | 한국어 그대로 |

한국어 문구를 비교하는 검사(`CommandPanelChecks` 등)는 기대값도 `Lang.T(...)`·`Lang.F(...)`로 만들어, 플레이어의 `settings.cfg`가 어느 언어든 통과합니다.

## 새 문장 넣기

1. 코드에 한국어로 쓰고 `Lang.T`나 `Lang.F`로 감쌉니다. 숫자·이름은 `{0}` 자리로 넘깁니다(문장 안에서 이어 붙이지 않음).
2. `locale/en.po`의 해당 화면 묶음에 `msgid`(코드와 똑같은 한국어)와 `msgstr`(영어)을 더합니다. 줄바꿈은 `\n`입니다. 주석에 `fuzzy`라는 단어를 쓰면 Godot가 다음 항목을 건너뛰므로 쓰지 않습니다.
3. 변수로 넘기는 문장(지역·파일럿 이름, `NetClient`의 연결 오류처럼 호출 자리에 글자가 없는 것)은 `tests/SettingsChecks.cs`의 `Indirect`에도 적습니다.
4. 새 파일럿 아이템은 서버 `hero_item_defs.go`의 `Key`를 `msgid`로, 문맥 `item`을 붙여 `en.po`의 아이템 이름 묶음에 영어 이름을 더합니다(위 주석에 서버의 한국어 이름). 장비 칸은 이름의 마지막 단어만 보여 주므로 물건 이름으로 끝냅니다. 서버가 새 효과 종류를 보내기 시작하면 `PilotItemEffect.Text`에 문장을 더합니다. 빠뜨려도 서버의 한국어가 나올 뿐 검사는 실패하지 않습니다.

## 확인

`./tests/run.ps1 -Check SettingsChecks`가 서버 없이 처음 실행 기본값(영어, 전체 화면 꺼짐, 화면 흔들림 켜짐, 블록 그래픽 꺼짐), 옛 `block_look` 값을 무시하는지, 언어 변경 알림, 버스별 소리 크기, 저장 후 다시 읽기(재시작), 마친 첫 판 안내 기억, 잘못된 파일의 기본값 복귀, 로비 화면의 설정 버튼·창과 언어 즉시 반영을 확인합니다. 소스의 `Lang.T`·`Lang.F` 문장과 `Indirect` 목록이 모두 `en.po`에 영어를 가지고, `{0}` 같은 자리를 그대로 지키는지도 봅니다. 모의 `ITEM_CATALOG`로 아이템 이름이 `key`의 영어로, 효과가 서버 숫자로 적히는지, 모르는 `key`·효과와 `effects` 없는 카탈로그는 서버의 한국어가 나오는지, 한국어에서는 서버 이름이 나오는지도 확인합니다. 검사는 `user://settings-checks.cfg`만 쓰고 플레이어의 `settings.cfg`는 건드리지 않습니다.

```powershell
& $env:GODOT_BIN --path . --resolution 1600x900 res://tests/SettingsChecks.tscn -- --capture
```

위 실행은 같은 검사를 화면 렌더로 돌리며 설정 창을 `docs/images/lobby-settings.png`에 저장합니다.
