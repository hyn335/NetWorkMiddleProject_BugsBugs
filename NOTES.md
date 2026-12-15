# BugsBugs — 작업 메모 (집 ↔ 학교 이어서 하기용)

> 새 컴퓨터에서 Claude Code 를 켜면 **"NOTES.md 읽고 이어서 하자"** 라고 말하면 됩니다.
> 맨 아래 **[지금까지 한 것]** 과 **[남은 할 일]** 부터 보면 됩니다.

신구대학교 게임콘텐츠학과 2학년 과제 (은현우). 모바일 웹(WebGL)용 2D 세로 화면 벌레 피하기 아케이드 게임.

- 플레이: https://networkmiddleproject-bugsbugs.hyn335.workers.dev/
- 저장소: https://github.com/hyn335/NetWorkMiddleProject_BugsBugs

## 작업 규칙 (Claude 에게)
- 답변은 **한국어로**.
- **커밋까지만** 하고 push 는 사용자가 직접 함 (Fork 사용).
- 일을 크게 바꾸기 전에는 어떻게 할지 먼저 제안하고 확인받기.
- 한글이 든 파일을 PowerShell 5.1 의 `Get-Content | Set-Content` 로 고치지 말 것 (UTF-8 을 ANSI 로 읽어서 한글이 전부 깨짐. 실제로 CLAUDE.md 가 깨졌었음). Edit 도구나 bash `sed` 사용.
- 유니티 에디터가 이 프로젝트를 열고 있지 않을 때 컴파일 확인: 유니티의 Roslyn (`Editor/Data/DotNetSdkRoslyn/csc.dll`) 에 `Library/ScriptAssemblies` 와 `Managed/UnityEngine/*.dll` 을 참조로 넣어 `Assets/BugsBugs/Scripts/*.cs` 를 컴파일해 보면 됨.

## 환경
- Unity 6000.3.23f1, URP 2D 템플릿
- Input System **전용** (activeInputHandler: 1) → 구 `Input` 클래스를 쓰면 안 되고 `#if ENABLE_INPUT_SYSTEM` 분기 사용
- uGUI (legacy `Text`) 사용. 폰트는 `Assets/Resources/BugsBugs/Font.ttf` = 구글 폰트 "주아(Jua)" (OFL, 라이선스 Font-LICENSE-OFL.txt 같이 둠, 2.1MB). 한글 지원. 파일이 없으면 유니티 기본 폰트
- git 저장소, 유니티용 `.gitignore` (Library/Logs/UserSettings 제외, CLAUDE.md 제외)
- 씬: **Login → Game** 순서로 빌드 (Menu 씬은 지금 안 거침). `BugsBugsGame.AutoCreate = false`, Game 씬에 BugsBugsGame 오브젝트를 직접 둠
- 배포: Cloudflare Workers (`wrangler.jsonc`, assets = `./web`). **web 폴더 비우고 WebGL 빌드 → 커밋 → push** 하면 1~2분 뒤 workers.dev 에 반영. 해상도 480x854, Brotli + Decompression Fallback
- WebGL 빌드에서는 targetFrameRate = -1 (60 고정 시 setTimeout 방식이라 프레임이 끊김)
- Firebase (Realtime Database + 익명 로그인). 주소는 Game 씬 ScoreSaver 의 dbUrl. 규칙 전체는 `firebase_rules.json` (scores 읽기 모두·쓰기 내 칸 + indexOn score / adstats 내 칸 / wallets 내 칸, coins 0~100000 / purchases 내 칸, 같은 거래 번호 한 번만). 콘솔 규칙은 사용자가 직접 바꿈

## 기획 요약
- 장애물(벌레)이 위에서 떨어지고, 시간이 지날수록 떨어지는 속도와 생성 빈도가 증가
- 레벨 (점수 기준, `Levels` 배열): LV2 150점 지그재그(노랑, 상단 아무 곳에서 나와 벽에 닿으면 튕김) 30% / LV3 350점 "EARTHWORMS!" 지렁이(빨간 경고 구역 1초 후 꿈틀거리며 가로로 지나감, 크기 wormSize 1.7, 판정은 몸을 따라 원 3개) 8초마다 / LV4 600점 추적(보라) 15%, 돌진 6.5초 / LV5 900점 BUG STORM: 돌진 5초, 그중 40%는 세로 거미(플레이어 x 근처로 거미줄 타고 내려와 플레이어보다 0.8 아래에서 0.6초 대롱대롱 → 다시 올라가 사라짐, 줄도 같이 짧아짐). 레벨업 시 화면 위에 "LEVEL n" 알림 2초 (숫자만)
- 플로우: 로그인 화면 → 로비(터치하면 시작) → 플레이 → 결과 화면(점수, CONTINUE / RETRY / HOME)
- 조작 (과제: 조이스틱 + 클릭 + 홀드/탭/스와이프 중 하나)
  - 이동: 다이내믹 조이스틱 (`useDragControl = false`). 항상 안 보임(hideWhenIdle=true, activeAlpha=0, 조작은 됨), 화면 전체(버튼 제외, zone 은 HUD 첫 번째 자식) 어디든 누르면 그 자리가 중심이 되고 손가락을 따라감. 레이디버그식 드래그(`DragPad.cs`)는 써보고 조이스틱으로 되돌림 (true 로 바꾸면 다시 사용). PC: WASD/방향키
  - 대시: 사용자 요청으로 완전히 제거함 (버튼, Shift 키 모두)
  - Click + Hold (실드 버튼 하나, `HoldButton.cs`, PC 는 스페이스바): 누르는 순간 무적. 0.25초 안에 떼면(톡) "방패 쾅" = 주변 1.3 안 벌레 전부 처치(+20점씩, 충격파 고리, 쿵 소리). 꾹 누르면 누르는 동안 무적, 최대 2.5초(shieldMaxEnergy). 손을 떼거나 다 쓰면 15초 쿨타임(shieldCooldown) → 끝나면 게이지 꽉 참. 쿨타임 중엔 회색 링이 차오르고 버튼 가운데 남은 초 표시. 쿨타임 끝날 때 누르고 있었다면 한 번 떼야 켜짐
  - 과제 조건 충족: 이동 Stick, 실드 버튼 톡 = Click, 꾹 = Hold. 버튼 아래 "톡 쾅 / 꾹 무적" 안내
- 아이템 (3.5~7초 랜덤 간격, 점수 100점마다 간격 4%씩 줄어 최대 60%까지. 좌우로 흔들리며 낙하. 3종은 섞은 주머니에서 꺼내서 3개마다 한 번씩 꼭 나옴). 꽃잎에 닿은 적은 사라지고 +20점
  - 분홍 꽃(Orbit): 꽃잎 3장이 3.5초간 플레이어 주위를 돎. 그라데이션 꽃잎, 톡 튀어나오는 등장(EaseOutBack), 마지막 0.5초 페이드, 살랑 흔들림
  - 보라 꽃(Shot): 2.5초간 0.35초마다 꽃잎이 위쪽 3갈래로 날아감 (맞으면 꽃잎도 사라짐)
  - 콩벌레(Roll): 몸 만 콩벌레 4마리가 X자 대각선으로 굴러가며 벽에 튕김, 2.5초, 적 관통
  - 그림 교체: `ItemOrbit.png`, `ItemShot.png`, `Petal.png`, `Pillbug.png`
- 빛·반짝이 파티클(오라, 꼬리, 처치 시 터짐)은 넣어봤다가 사용자가 빼달라고 해서 제거함
- 속도 (피드백 반영해 낮춤): 이동 3.0, 낙하 시작 2.0 + 초당 0.04 (최대 6), 생성 간격 0.9→0.3 (120초), 돌진 7, 추적 1.1. 조이스틱 130 (반경 42)
- HUD: 좌측 상단 점수, 우측 상단 나무 버튼 2개(사운드 + 일시정지). HOME 은 일시정지 화면 안에만 있음(실수로 판 종료 방지). ESC/P 로 일시정지. 시작 때 "화면 아무 곳이나 끌어서 움직여요" 안내(움직이면 사라짐). 적 처치 시 납작하게 찌그러지며 사라지는 연출(SpawnSquash). 사운드 상태는 PlayerPrefs `BugsBugs_Mute`. 기준 해상도 480x854
- 로비(타이틀) — 2026-12-02 실제 게임처럼 정리: 위 왼쪽 **프로필 팻말**(무당벌레 + 닉네임 #꼬리표, 누르면 닉네임 변경) / 위 오른쪽 LOGOUT + 사운드 / 걷는 무당벌레 + 노란 로고 + 나무 팻말 BEST / **큰 초록 PLAY 버튼**(두근거림, 화면 아무 데나 터치로 시작하던 것 없앰) / 아래 같은 크기 나무 버튼 3개 한 줄 SHOP · RANKING · HOW TO PLAY / 왼쪽 아래 버전. 로비에선 필드 무당벌레 숨김. 그늘 덮개는 아주 옅게(0.12) `GameVersion` (**"v1.1"**, 발표 자료 표지와 같게 유지, 빌드 올릴 때 올리기)
- 조작 안내(How to Play, 과제 필수 "첫 판 조작 안내"): 나뭇잎 카드에 그림+한글 설명 4줄(DRAG 이동 / TAP 방패 쾅 / HOLD 무적 / ITEM 꽃·콩벌레) + "벌레를 피해 오래 버티세요!". 처음 하는 사람은 로비 터치 시 자동으로 먼저 뜨고 START 로 시작(PlayerPrefs `BugsBugs_Tutorial`), 이후엔 HOW TO PLAY 버튼으로 열고 OK 로 닫음. 숫자(2.5초/15초)는 문구에 직접 써 있으니 밸런스 바꾸면 같이 고칠 것
- 일시정지 화면: 작은 나뭇잎 카드 + PAUSED + PLAY(초록) / HOME(나무) + 카드 아래 LOGOUT
- UI 스타일 ("AI 같은 납작한 둥근 사각형" 싫어함 → 숲 컨셉): 결과 화면 = 커다란 나뭇잎 카드(BugsArt.Leaf) + 무당벌레 장식 + 노란 GAME OVER(갈색 외곽선) + 큰 흰 점수. 최고 기록이면 "SCORE" 자리에 노란 NEW BEST!. 아이템 이름 알림은 사용자가 별로라 해서 뺌. 버튼 = 도톰한 9-slice 버튼(BugsArt.ChunkyButton, 흰색으로 그려 색을 입힘: 잎 초록 RETRY, 나무색 HOME, 노랑 CONTINUE) + 갈색 아이콘. 실드 버튼 = 나무색 도톰한 원형 버튼(BugsArt.ChunkyCircle) + 큰 방패(BugsArt.Shield) + 둘레 파란 게이지 링(BugsArt.Ring, Filled Radial). 누르면 0.93배로 눌리고, 켜지면 하늘빛 + 방패가 두근거림, 못 켤 만큼 비면 링 회색 + 방패 흐림

## 코드 구조 (`Assets/BugsBugs/Scripts`)
- `BugsBugsGame.cs` — 카메라, 스프라이트(코드로 생성), 플레이어, 장애물(오브젝트 풀), UI 전부를 코드로 만듦. 상태: Title / Playing / Paused / Dying / Result. 최고 점수는 PlayerPrefs `BugsBugs_Best`
- `AuthManager.cs` — 강의 코드(10강). 게스트 로그인(Firebase 익명 가입 / refreshToken 으로 같은 손님 유지). 로그인 성공 시 Game 씬으로 감. `Logout()` 은 Login 씬으로. 로그인/로그아웃 Debug.Log. **이 파일은 가능하면 건드리지 않기**
- `ScoreSaver.cs` — 매 판 `Save(score)`: 서버의 내 기록을 먼저 읽고 더 높을 때만 `scores/{uid}` 에 `{name, score}` PUT (낮으면 "not saved" 로그). dbUrl 끝의 / 는 TrimEnd. name 은 `Leaderboard.DisplayName` (닉네임 있으면 닉네임)
- `Leaderboard.cs` — 랭킹. `scores.json?orderBy="score"&limitToLast=10` 로 상위 10명, 10위 밖이면 내 기록 + `startAt=내점수+1` 개수로 내 순위. 응답은 사전 모양이라 작은 JSON 파서 직접 씀. 닉네임 = PlayerPrefs `BugsBugs_Nick` (최대 8글자, 따옴표·꺾쇠 제거, 비우면 손님 이름). 닉네임 바꾸면 서버에 내 기록이 있을 때 `scores/{uid}/name` 도 바로 바꿈. BugsBugsGame.Start 가 자동으로 붙임 (ScoreSaver dbUrl)
- `DummyAds.cs` — 11강 실습파일 (가짜 광고 SDK). OnGUI 글꼴만 주아로 바꿈 (웹 기본 글꼴엔 한글이 없음)
- `AdStats.cs` — 11강 실습 12. 광고 횟수를 `adstats/{uid}/interstitial|rewarded` 에 기록
- `MenuUI.cs` — 강의용 Menu 씬 (지금 안 씀)
- `DragPad.cs` — 레이디버그식 상대 드래그 이동 (지금 안 씀)
- `VirtualJoystick.cs` — 터치 영역(zone)에 붙는 플로팅 조이스틱, uGUI 포인터 이벤트 (멀티터치 지원)
- `HoldButton.cs` — 실드 버튼 톡/꾹
- `SoftOutline.cs` — 매끈한 글자 외곽선 (12+6 방향 복사). AddOutline() 이 이걸 붙임
- `LetterSpacing.cs` — uGUI Text 자간 효과 (기본 글자 크기의 6%). Outline 보다 먼저 붙어야 함. 커스텀 폰트일 땐 FontStyle.Bold 를 꺼서 글자 뭉개짐 방지
- `PointerDownRelay.cs` — 포인터가 눌리는 순간을 콜백으로 넘겨주는 도우미
- `BugsSound.cs` — 벌레 컨셉 효과음을 코드로 합성 (귀뚜라미, 날갯짓, 말벌, 뾱, 껍질 톡, 이슬방울, 콩벌레 또르르). 사용자가 8비트 삑삑 소리는 "AI틱"하다고 싫어함. `Resources/BugsBugs/Sounds/<이름>.wav` 를 넣으면 교체. Kill 은 0.06초 안에 겹치면 생략
- 배경음악: `Assets/Resources/BugsBugs/Sounds/BGM.mp3` = 사용자가 넣은 메이플스토리 "커닝시티" (넥슨 저작권 — 공개 배포 시 신고 위험이 있다고 알려 둠. 바꾸려면 파일만 교체). 볼륨 0.35, 사운드 끄기에 같이 꺼짐, 일시정지 때 30% (SetBgmDucked)
- `BugsArt.cs` — 그림을 코드로 그림 (거리 함수 + 안티에일리어싱). 주인공 노란 무당벌레(위에서 본 모습, 이동 방향으로 회전), 적 벌레(위에서 본 모습, 머리가 아래: 기본 빨강 딱정벌레 / 지그재그 초록 / 추적 보라 날벌레 / 가로 돌진 = 지렁이(BakeWiggle 4장으로 꿈틀) / 세로 = 거미). 숲 바닥 배경(위아래 이어짐, 아래로 흐름, 화면 폭이 바뀌면 FitGround 로 다시 맞춤 — 카카오톡 인앱 브라우저 양옆 빈 띠 수정). 레이디버그 영상은 분위기만 참고, 베끼지 않음
- 그림 교체: `Assets/Resources/BugsBugs/` 에 `Player.png`, `Obstacle.png` 등을 넣으면 자동 적용 (그때는 걸음 애니메이션 없음)
- 다리 걸음 애니메이션: BugsArt.BakeWalk 로 다리 위치만 다른 그림 3장을 구워 WalkCycle {0,1,0,2} 순서로 바꿔 보여줌
- 적 충돌은 원-원 (등껍질 반지름 half*0.5 + 플레이어), 크기 0.6~1.0, 돌진 0.9

## 10강 — 로그인 + 점수 저장
- 로그인 성공 시 Menu 대신 Game 씬으로 감 (강의 과제의 "Menu 에 손님 번호" 역할은 로비 왼쪽 위 손님 이름)
- 로비 왼쪽 위 LOGOUT + 손님 이름, 일시정지 화면 카드 아래 LOGOUT → `AuthManager.Logout()`
- **로그인 화면 꾸미기**: Login 씬이 열리면(처음 + 로그아웃으로 돌아올 때, sceneLoaded) BugsBugsGame 을 "로그인 모드"(isLogin)로 하나 만들어 로비와 같은 숲 바닥·걷는 무당벌레·노란 로고 + **닉네임 입력 칸 + 초록 START 버튼** (닉네임 필수: 비어 있으면 START 회색 + "닉네임을 입력하고 시작하세요". 누르면 닉네임 저장 후 AuthManager.GuestLogin — 강의 코드는 그대로. 전에 정한 닉네임이 미리 채워짐) + 상태 글자 + 사운드 버튼 + 버전을 보여줌 (나뭇잎 카드·WELCOME·안내 문구는 사용자가 어색하다/잎자루 거슬린다 해서 뺌). 씬의 원래 TMP 로그인 UI 는 Canvas 만 꺼서 숨김 (statusText 는 AuthManager 가 계속 씀 → UpdateLogin 이 따라 보여 주고 "로그인 중" 동안 버튼 막음). 로그인 모드 오브젝트는 게임 싱글톤(instance)과 따로라 Game 씬과 안 부딪힘

## 11강 — 광고 (DummyAds)
- 씬에 DummyAds / AdStats 오브젝트가 없으면 BugsBugsGame.Start 가 자기 오브젝트에 자동으로 붙임 (AdStats 는 ScoreSaver 의 dbUrl 사용)
- **보상형 = 결과 화면 노란 CONTINUE (광고 보고 이어하기)**: 한 판 1번, 하루 `continuePerDay` = 3번 (PlayerPrefs `BugsBugs_AdDate` / `BugsBugs_AdCount`). 끝까지 보면 Revive: 점수·레벨 유지, 화면 벌레 쾅 정리, 2초 무적(반투명 깜빡임), 실드 꽉 참. 중간에 닫으면 보상 없음·버튼 그대로. 콜백이 두 번 와도 한 번만
  - 버튼은 항상 자리에 있고 못 쓸 때는 **회색 비활성화 + 이유 글자** (USED THIS RUN / NO MORE TODAY 0/3 / NO AD RIGHT NOW). 숨기면 카드가 비어 보인다는 사용자 피드백. 결과 화면에서 매 프레임 확인 (광고가 늦게 들어와도 켜짐). 결과 카드 높이 470→560
- **전면 = RETRY / HOME 누른 뒤 AfterGameOver**: 첫 판 제외, `adEveryPlays` = 3판마다, `adCooldown` = 60초, 광고 준비됨, 이번 판에 이어하기 안 봤을 때만. 닫히면 StartGame / GoTitle
- 광고 X 버튼과 일시정지 버튼이 같은 자리라 광고를 닫으면 일시정지되던 버그 → 광고가 닫힌 뒤 0.5초 동안 일시정지 막음 (`pauseBlockUntil`, 988ab9f)
- Firebase 규칙에 `adstats` 블록은 사용자가 콘솔에서 추가함

## 더미 결제 (2026-12-02 추가, 2026-12-03 13강 DummyIAP 로 교체)
- 처음엔 직접 만든 `DummyStore.cs` + `Inventory.cs` (기기 저장) 였는데, 13강 과제에 맞춰 **수업 배포 모듈 `DummyIAP.cs` 로 교체하고 둘은 지움** (결제 모듈이 두 개가 되지 않게). DummyIAP.cs 는 받은 파일 그대로 — 단 2026-12-08 결제 창(OnGUI) 글꼴만 주아로 바꿈 (웹 기본 글꼴엔 한글이 없어 "테스트 결제", 상품 이름, 취소/결제하기가 빈칸으로 나왔음. DummyAds 와 같은 처리)
- DummyIAP 는 BugsBugsGame.Start 가 없으면 **따로 오브젝트 "DummyIAP"** 를 만들어 붙임 (DontDestroyOnLoad 라 게임 오브젝트에 붙이면 안 됨). dbUrl = ScoreSaver 주소, 상품 목록도 코드에서 넣음. Start 마다 `DummyIAP.Init(uid, idToken, OnIapReady)` → 서버의 코인·보유 상품 읽기 (= 구매 복원, 계정 기준). `OnChanged = OnIapChanged`, OnDestroy 에서 null
- 상품: 소모성 `coin_100` (코인 100개, 1,200원) / 비소모성 `map_desert` · `map_snow` · `map_autumn` (각 1,200원), `no_ads` 3,300원 (예전 id `remove_ads` 는 안 씀). 가격·이름은 `DummyIAP.GetProduct` 에서 받아 표시
- 결과 처리 (`OnPurchaseResult`): Success (맵 바로 적용) / Pending ("결제 대기 중", 나중에 OnChanged 로 갱신) / Cancelled / AlreadyOwned / Failed
- 복원 버튼은 **뺌** (사용자 결정: 게스트 계정이 브라우저마다 달라서 의미 없음, DummyIAP 가 들어올 때마다 자동 복원). 스토어 준비 전엔 가격 버튼 회색 + "스토어 연결 중..." → 5초 넘으면 "연결하지 못했어요", 상점을 다시 열면 Init 재시도 (`StartIapInit`, `UpdateShopStatus`)
- 코인 쓰는 곳: 결과 화면 주황 버튼 **"코인 30개로 이어하기"** (`SpendCoinsForContinue` → `DummyIAP.Spend(30)` 성공 답을 받은 뒤 Revive). 광고 이어하기와 합쳐 한 판에 한 번, 광고 하루 횟수와는 별개. 깎는 중엔 RETRY/HOME 막음
- 테스트: 재생 중 Hierarchy 의 DontDestroyOnLoad > DummyIAP 의 Test Mode (Normal / AlwaysFail / Pending)
- **Firebase 규칙: `firebase_rules.txt` 의 `wallets` 추가 + `purchases` 블록을 그 파일 것으로 교체 (사용자가 콘솔에서)**
- 맵: `BugsArt.GroundTheme` (숲 Forest / 사막 Desert / 눈밭 Snow / 가을 숲 Autumn) — 같은 바닥 그림 함수에 색만 다르게. 고른 맵 PlayerPrefs `BugsBugs_Map` (안 산 맵이면 숲). 카메라 바탕색도 맵마다
- 상점 (로비 SHOP) → 나뭇잎 카드 430×740: 맵 4줄 (미리보기 그림 + 이름·설명 + 가격 / 사용 / 사용 중) + 광고 제거 줄 (구매 완료) + 코인 100개 줄 (설명 자리에 가진 코인) + 상태 글자 + OK. 산 맵은 바로 적용
- 광고 제거 = **전면 광고만** 없앰 (AfterGameOver). 이어하기 보상형 광고는 원할 때 보는 거라 그대로
- 맵 가치 (12강 피드백 "배경만 바뀌어 1,200원 가치가 약함" 반영, 2026-12-03): 맵마다 날씨 — 사막 모래바람 / 눈밭 눈송이 / 가을 숲 낙엽 (`Weather`, `SetWeather`, `UpdateWeather`, 조각 34개를 재사용, sortingOrder -5 라 벌레를 안 가림) + 벌레 색을 맵에 맞춰 살짝 (`MapDef.bugTint`). 난이도는 그대로 (돈 낸 사람이 랭킹에서 유리하지 않게). 숲(무료)은 날씨 없음
- 한글화 (같은 피드백): 큰 버튼·제목 (PLAY, SHOP, GAME OVER, CONTINUE 등) 은 영어 그대로, 안내 문구만 한글 — 조작 안내, 방패 버튼 아래, HOW TO PLAY 꼬리표, 이어하기 남은 횟수, 상점 광고 제거 그림
- **2026-12-16 교수님 요청으로 버튼·제목도 전부 한글**: 시작 / 상점·강화·랭킹 / 로그아웃 / 확인 / 조작 방법 / 일시정지·계속하기·홈 / 맵·스킨·기타 / 닉네임·취소·저장 / 게임 오버·점수·최고 기록!·최고 / 이어하기·다시하기 / 레벨 n. 로고 BugsBugs 만 영어
- 규칙이 없으면 DummyIAP 초기화가 실패해서 상점 버튼이 잠김 (2026-12-03 "1,200원 버튼이 안 눌림" 원인 = 콘솔 규칙에 `wallets` 가 없었음). **전체 규칙은 저장소의 `firebase_rules.json`** (scores + adstats + wallets + purchases) — 이걸 콘솔 규칙 탭에 통째로 붙여 넣고 게시

## 발표 자료 / 노션 (claude.ai)
- **역기획서 (Claude Docs)**: https://claude.ai/artifact/WJwcRjCe8KFjRGC24mYcq8 — 12개 장 (개요 ~ 향후 계획, 화면 흐름 도표)
- **기말 프로토타입 발표 덱 (7장)**: https://claude.ai/artifact/7p9LvehgnKexdUnM6QLc6W — 표지 / 소개 / 조작 / 프로토타입에 들어간 것 / 상점 / 시연(QR) / 감사. 사용자가 직접 고친 슬라이드가 있으니 고치기 전에 꼭 다시 읽기. 상점 슬라이드는 예전 구조 (DummyStore·현금 맵) 라 구조 바꾸면 같이 고칠 것
- **AI 활용 수업 기말 발표 덱 (랜딩페이지·기획노트, 10장, 2026-12-15)**: https://claude.ai/artifact/KkVtmxo44hTaNFUUwezhZd — 게임 시연 발표(네트워크 수업)와 다른 수업. 표지 / 제출물(기획노트 토글 7개) / 만든 순서 / AI 사용 기록 (AI가 준 것 → 고친 것 → 이유) / 피드백 전후 첫 화면 / 피드백 24·16·5 / 분류 표 / 벌레 도감·꾸미기 / 게임처럼 움직이는 효과 / 시연·감사. 슬라이드 → Share › Export 로 pptx
- 중간 발표 덱: https://claude.ai/artifact/BmyobsAHV2L38H5621s85o
- 11강 발표 덱 (자세한 버전, 11장→ 사용자가 과제 체크 슬라이드 지움): https://claude.ai/artifact/YFC96RgZNawg3Lx361uuRv
- **11강 발표 덱 (간단, 실제 발표용)**: https://claude.ai/artifact/R8HNTWcy7kEpopxrxxvD4j — 6장: 표지+QR / 이번에 한 것 / 광고 보고 이어하기 / 전면 광고·회색 버튼 / 빌드 시연+QR / 감사합니다. 사용자는 구조 설명 없이 "한 것 + 시연"만 원함
- 덱 캡처 방법: web 빌드를 로컬 서버로 띄우고 브라우저에서 `canvas.toDataURL` 을 requestAnimationFrame 안에서 불러 PNG 로 저장 (WebGL 버퍼가 지워지기 전)
- 노션 게임 소개 페이지 (AI활용 10·11·12강): https://app.notion.com/p/41c4cdabf9ef810384b8e4f4a98e1713. **학교 계정 노션 (hyn335@g.shingu.ac.kr, "VR/학생/은현우님의 워크스페이스")** 에 있음 — Claude 의 Notion 커넥터가 개인 계정에 연결돼 있으면 페이지가 안 보이니 학교 계정으로 다시 연결. 커버·아이콘은 사용자가 직접 올려 둠 (원본 `notion_images/`)
- 12강 (게임 스토리보드) 반영 (2026-12-06): 섹션 순서 첫 화면 → 소개 → 특징 → 한 판의 흐름(피한다 35초 LV3 / 막는다 60초 LV4 / 버틴다 90초 LV5) → 로드맵(지금 v1.1 / 다음 랭킹 준비 중 / 출시·이후 미정) + 개발자 한마디(담백) → 자주 묻는 질문 5개(무엇·한 판·기기·언제·가격 무료) → 플레이 버튼 상자. 뺀 것: 정보 상자 "개발 도구", 질문 "조작은 어렵나요?". 첫 화면 회색 보조 문장(반복) 삭제. 기획노트 토글에 점검표·스토리보드·사건 표·한마디 후보·7.8 점검표, AI 사용 기록에 "AI가 준 것 → 고친 것 → 이유" 표 추가

## 13강 — 랜딩페이지 (GitHub Pages, 2026-12-06)
- `docs/` 를 예전 GitHub Pages 용 게임 빌드에서 **게임 소개 랜딩페이지**로 교체 (게임 자체는 workers.dev). 주소: https://hyn335.github.io/NetWorkMiddleProject_BugsBugs/ (Pages 설정: main /docs)
- `docs/index.html` (CSS·JS 한 파일), `privacy.html` (개인정보 처리방침), `terms.html` (이용약관, 문의 = 학교 메일), `images/` (cover, icon, hero, dodge, shield, bugs, screen-lobby), `fonts/Jua-Regular.ttf` + `OFL.txt`
- 내용은 노션 페이지의 문구·순서 그대로. 화면 한 장에 섹션 하나(scroll-snap, 휴대폰은 풀림), 아래 고정 바(BugsBugs + 지금 플레이하기), 오른쪽 거미줄 섹션 표시(지금 섹션 점만 노랑), 한 판의 흐름 = 0~120초 시간 막대
- 규칙: 배경 #1F3518 / 글자 #FFF6DC / 흐린 #C9D8B4 / 선 #D0955C 1px / 노랑 #FFD54A 는 버튼·“쾅!”·섹션 점만. 모서리 직각, 둥근 건 버튼과 점. 글자 14/17/28/56/120px, 제목 주아 + 갈색 외곽선 #5A3A1E, 본문 맑은 고딕. 카드·이모지·그림자·그라디언트 없음, 왼쪽 정렬, word-break keep-all
- 노션: 맨 위 "랜딩페이지 주소" 한 줄. 기획노트 토글(13강 1.5 이름 그대로): 한 줄 정의 / 시각 규칙(랜딩페이지 색·글자·선 줄 추가) / 쓴 자료 / AI 사용 기록(13강 고친 기록 7줄) / 고치기 전 화면(첫 초안 캡처 2장) / 이 게임에만 있는 요소 / 받은 피드백(다음 시간에 채움)
- 첫 초안(고치기 전)은 scratchpad 에만 있었음 — 다시 필요하면 노션 "고치기 전 화면" 토글의 캡처 참고
- 자가 점검 반영 (2026-12-07, d1d45ae): 학교에서 넣은 랭킹·상점·코인에 맞춰 로드맵(지금 = 닉네임·랭킹·상점·코인 이어하기 / 다음 = 꾸미기·강화, 날짜 미정)·FAQ(가격 = 테스트 결제)·플레이 문구(닉네임을 정하면 시작) 수정 — 노션도 같은 문구로 맞춤. 첫 화면에 한 줄 정의, 시간 막대 LV1~5 눈금, 게임 화면 = 지금 첫 화면(screen-start.jpg), 이미지 JPG 로 0.45MB, og 미리보기 태그, 개인정보 처리방침·약관에 닉네임·코인·테스트 결제 추가. **게임 내용이 바뀌면 랜딩페이지·노션·개인정보 처리방침을 같이 고칠 것**
- **14강 피드백 반영 + 최신화 (2026-12-15)**: 피드백 시트 = `14강_피드백_모음_학생배포용.xlsx` 의 "은현우" 시트. 섹션 10개 (첫 화면 / 소개 / 특징 / **벌레 도감** 10단계 그림+설명 / **아이템과 강화** / **꾸미기** 스킨 6·맵 4 / 한 판의 흐름 / 로드맵 / FAQ / 플레이). 반영: 허전함 → 그림·움직임, 인게임 그림 없음 → 첫 화면에 게임 그림으로 만든 **미니 게임 캔버스** (움직여 피하고 눌러서 쾅, 분홍 꽃), 플레이 버튼이 아래에만 → 첫 화면에도, 아이템 4종/5종 불일치 → 5종으로 통일, 이미지 모서리 둥글게(18px, 예전 직각 규칙 바꿈), 의견 보낼 메일(FAQ·플레이·바닥글), 바로가기 잘림 → scroll-snap 없앰, 벌레 종류 설명 없음 → 도감, "슈팅 게임 같다" → 소개에 "총을 쏘는 게임이 아니다". 효과(참고 페이지의 ASCII 배경·CRT 와 다르게 숲 컨셉): 로고 글자가 떨어져 찌그러지며 착지, "쾅!" 도장 + 고리, 떨어지는 잎, 위쪽 덩굴 진행 막대를 무당벌레가 기어감, 아무 데나 누르면 "쾅!", 스크롤하면 시간 막대를 무당벌레가 따라감, 스킨 고르면 주인공이 바뀜, 맵 바닥이 흐름, 마지막에 스킨 행진. 그림은 `docs/images/sprites/` = BugsArt 로 구운 진짜 게임 그림 (걷기 3장·꿈틀 4장 가로 시트, JS 가 0,1,0,2 순서로 넘김). 그림 다시 굽기: scratchpad `skinprev/export.ps1 <docs/images/sprites>` (스크래치패드는 지워질 수 있음 — 없으면 BugsArt.cs + Export.cs 를 Roslyn 으로 다시 만들기). 윈도우 "애니메이션 효과" 가 꺼져 있으면(prefers-reduced-motion) 저절로 움직이는 효과는 꺼지고 미니 게임은 누르면 시작 — **확인할 땐 주소 끝에 `?motion=1`**. 로컬 확인은 docs 를 로컬 서버로 (file:// 은 그림이 안 뜸)

## 콘텐츠 추가 (2026-12-04, 클라우드 세션에서 작업 — 유니티에서 아직 안 돌려 봄)
- 휴대폰(클라우드 세션)에서 작업해 zip 으로 받은 것을 2026-12-07 집 PC 에 적용 (BugsArt / BugsBugsGame / BugsSound / Game.unity). 학교 작업(상점·결제·랭킹) 위에서 한 작업이라 기존 기능은 그대로. 집 PC 에서 Roslyn 컴파일 통과
- **난이도**: 처음엔 이동 3.3·낙하 1.7 등으로 크게 낮췄다가 사용자가 "너무 쉬움" → 전 값으로 되돌리고 **시간에 따라 빨라지는 것만** 낮춤 (fallSpeedGain 0.04 → 0.03, Game 씬 값도 0.03)
- **레벨 5→10단계** (`Levels`, 새 칸 dungEvery / antEvery): LV2 150 지그재그 / LV3 300 쇠똥구리 / LV4 500 지렁이 / LV5 750 개미 행렬 / LV6 1000 추적 / LV7 1300 거미 / LV8 1650 쇠똥·개미 자주 / LV9 2000 BUG STORM / LV10 2500 마지막
- **쇠똥구리** (`BugKind.Dung`, `BugsArt.DungBeetle` 공 굴러가는 4장): 큰 똥공을 굴리며 비스듬히 내려오고 벽에 튕김. 판정 = 앞의 공(큰 원) + 뒤의 몸(작은 원). **꽃잎·콩벌레로 안 부서짐** (날아가는 꽃잎은 공에 막혀 사라짐), 방패 쾅·꿀벌로는 처치. 나올 때 "구르릉"
- **개미 행렬** (`BugKind.Ant`, `BugsArt.Ant`): 7마리가 같은 S자 길을 줄지어 내려옴 (`AntPos`, pathS). 한 마리씩 처치 가능. 나올 때 "타다다닥"
- **민들레 씨앗** (`ItemType.Speed`, `BugsArt.Dandelion`): 5초 동안 이동 1.5배, 무당벌레 꼬리에 씨앗 3개 나풀 (`speedSeeds`, 마지막 0.8초 깜빡)
- **꿀벌 친구** (`ItemType.Bee`, `BugsArt.Bee` 날갯짓 3장): 화면 아래(무당벌레 x)에서 무당벌레 2배 크기 꿀벌이 나와 천천히 위로(1.1) 날아가며 닿는 벌레 전부 처치 (쇠똥구리 포함). 무당벌레 x 쪽으로 살짝 따라감. 사용자가 보여 준 레이디버그 영상의 벌 아이템 느낌 (그림은 새로 그림)
- 아이템 주머니 3종→5종, 조작 안내 ITEM 줄 문구·그림 바꿈. 효과음 4개 추가 (Bee / Ants / Puff / Dung, enum 끝에 붙임)
- 그림 교체 파일: `ObstacleDung.png`, `ObstacleAnt.png`, `ItemSpeed.png`, `Bee.png`, `Seed.png`
- **유니티에서 열어 한 판 돌려 보고 밸런스 확인 필요**
- 2026-12-07 사용자 피드백 반영: LV7~8 이 너무 빠름 → `maxFallSpeed` 6 → 5, `minSpawnInterval` 0.3 → 0.36 (Game 씬 값도 같이). 꿀벌이 빠름 → `beeSpeed` 1.1 → 0.85, `beeFollow` 0 = 무당벌레를 안 따라가고 나온 자리에서 일직선으로 올라감
- 랜딩페이지·노션을 새 게임 기준으로 고침 (2026-12-07, 51422d1): 특징 "열 단계의 벌레 떼" + 아이템 5종, 한 판의 흐름 = 0~260초 막대 (장면 30초 쇠똥구리 / 100초 날벌레·방패 / 200초 BUG STORM), FAQ "약 200초 BUG STORM, 약 250초 마지막", 로드맵 지금에 "벌레 10단계·아이템 5종", 노션 사건 표 10단계. **배포된 workers.dev 빌드는 아직 예전 5단계** → 빌드·push 해야 페이지와 맞음. 특징 3 그림(bugs.jpg)엔 쇠똥구리·개미·꿀벌이 아직 없음

## 14강 — 데이터 추적 (DummyAnalytics, 2026-12-15)
- 수업 배포 모듈 `Assets/BugsBugs/Scripts/DummyAnalytics/DummyAnalytics.cs` 는 받은 그대로 (같은 폴더에 firebase_rules.txt, 사용 설명서.txt). `analytics/지표 보기.html` + `sample_events.json` = 수업 지표 도구 (브라우저 안에서만 계산, 전송 없음)
- 이 게임은 Menu 씬을 안 거치므로 **BugsBugsGame.Start 가 "DummyAnalytics" 오브젝트를 따로 만들고** (DummyIAP 와 같은 방식, dbUrl = ScoreSaver 주소) `DummyAnalytics.Init(AuthManager.Uid, AuthManager.IdToken)` 호출 → session_start 자동
- 기록하는 이벤트 (질문 → 이벤트): session_start(first, 자동) / `game_start` map / `game_over` score, level / `ad_show` kind=interstitial·rewarded / `ad_reward` reward=continue / `shop_open` / `purchase` product, state (Success·Cancelled·Failed·Pending·AlreadyOwned 전부) / `coin_spend` amount=30, where=continue
- game_over 는 **한 판에 한 번, 판이 정말 끝났을 때** (`LogGameOver`, `overLogged`): 결과 화면에서 RETRY·HOME 을 누를 때, 또는 이어하기를 쓰고 다시 죽었을 때. 이어하기 전 첫 죽음엔 기록 안 함 (이어하면 같은 판). 일시정지 → HOME 으로 그만두면 game_over 없음 → game_start 와의 차이 = 중간에 그만둔 판. 결과 화면에서 탭을 닫으면 빠짐 (웹 한계)
- `firebase_rules.json` 에 `events` 블록 추가 (본인 것만 읽기, 추가만, name·time 필수) — **사용자가 콘솔 규칙 탭에 통째로 붙여 넣고 게시해야 저장됨** (안 하면 Console 에 "저장 거절 (401)")
- 개인정보 처리방침에 "플레이 기록" 줄 추가
- 15강 최종 발표: PDF 7장 (표지·QR / 게임 소개·조작 / 로그인과 저장 / 광고 위치와 이유 / 결제 상품과 쓰는 곳 / **지표 보기 화면 + 수집하고 싶은 지표·개선 방향** / 12강 피드백 반영) + workers.dev 주소, 마감 15강 수업 전
- (선택) 자기만의 지표 페이지 — 수업 지표 보기.html 을 고쳐 BugsBugs 용 (레벨별 game_over 분포, 맵별 플레이, 이어하기 방법 비율 등)

## 잎사귀 · 강화 · 스킨 (2026-12-15, 유니티에서 아직 안 돌려 봄)
- 새 파일 `BugsBugsGame.Progress.cs` (BugsBugsGame 을 partial 로 나눔). 기존 파일에는 연결 줄만
- **잎사귀 (게임 재화, 유료 코인과 별개)**: 플레이 중 4~7초마다 떨어지는 잎을 줍기 + 판이 끝나면 점수 200점당 1장 (처음 40점은 줍는 것보다 훨씬 많아서 줄임). HUD 점수 아래 이번 판에 주운 수, 로비 최고 팻말 아래 잎 아이콘 + 가진 수 (가운데 정렬, `LeafRow`), 결과 화면 "최고 n" 옆에 잎 아이콘 + "+N". 강화 버튼도 잎 아이콘 + 숫자. 결과 화면이 뜰 때마다 적립 (`BankRunLeaves`, 이어하기 뒤엔 늘어난 만큼만) → 결과 화면에서 탭을 닫아도 안 사라짐
- **강화 (UPGRADE)**: 잎사귀로 5종 × 5단계, 비용 20/40/70/110/160 (한 종 400장). 분홍 꽃 +0.5초 / 보라 꽃 +0.4초 (2026-12-16 사용자 요청으로 따로 강화, 카드 430×700) / 콩벌레 +0.4초 / 민들레 +0.8초 / 꿀벌 단계마다 8% 느리게 (= 화면에 오래 남음, 사용자 요청). 방패는 강화 안 함 (사용자 선택). 돈으로는 못 삼
- 로비 아래 버튼 = SHOP · UPGRADE · RANKING (올릴 수 있으면 UPGRADE 에 빨간 점), HOW TO PLAY 는 위쪽 작은 ? 버튼으로 옮김
- 저장: 서버 `progress/{uid}` {leaves, up_flower(분홍 꽃), up_shot(보라 꽃), up_roll, up_speed, up_bee, rev} — 규칙의 $other 가 false 라 새 칸을 넣으면 규칙도 같이 고쳐 게시해야 함 (안 하면 저장 전체가 거절) + 기기 PlayerPrefs `BugsBugs_Prog_{uid}`. rev 큰 쪽을 믿음. **firebase_rules.json 에 progress 블록 추가 → 콘솔에 게시해야 서버 저장됨**
- **주인공 스킨 (유료 상점)**: `BugsArt.LadybugSkin` 번호로 그림만 바꿈 (능력치·판정 같음). 2026-12-15 사용자 "너무 평범, 장수풍뎅이처럼 멋있게" → **다른 벌레로** 다시 그림 (`SkinStag/Firefly/Scarab/Bee/Rhino`, 반구 광택 `Gloss`, 전체 88%). 기본 그림체(동그란 무당벌레 모양)로 바꾸니 "다 비슷해서 매리트 없음", 실사 광택 버전은 "징그러워 호불호" → **2026-12-16 치비 스타일로 확정** (`Chibi*`: 굵은 갈색 테두리, 납작한 2단 색, 큰 눈 + 볼터치, 통통한 다리와 동글 발끝, 대신 몸 모양은 벌레마다 다르게, 전체 90%). 꿀벌 1,200 (노란 머리, 줄무늬 배, 반투명 동글 날개 파닥, 침) / 반딧불이 1,200 (남색 날개 + 크림 테, 주황 머리, 꼬리 등불이 일렁) / 사슴벌레 2,500 (몸만 한 집게턱) / 황금 풍뎅이 2,500 (왕관 + 하트 보석 + 금빛 후광) / 장수풍뎅이 3,300 (동글 Y자 큰 뿔). 실사 광택·관절 다리·날개맥·털은 쓰지 않기. 상품 id `skin_bee` `skin_firefly` `skin_stag` `skin_gold` `skin_rhino` (칠성 `skin_seven` 은 뺌). 고른 스킨 PlayerPrefs `BugsBugs_Skin`, 안 산 스킨이면 기본. 미리보기 `notion_images/skins_preview.png`
- 상점에 탭 MAP / SKIN / ETC (카드 430×760). SKIN 탭 = 기본 + 5종 (사용 / 사용 중 / 가격)
- 데이터 추적 이벤트 추가: `upgrade` skill, level / `leaf_earn` amount (game_over 와 함께)
- 개인정보 처리방침·약관에 잎사귀·강화·스킨 추가. 랜딩페이지·노션 모두 2026-12-15 반영 (노션: 벌레 도감·아이템과 강화·꾸미기 섹션, 로드맵, FAQ, 받은 피드백 토글에 14강 피드백 표)
- 유니티 밖에서 그림 확인하는 법: BugsArt.cs + 가짜 ColorUtility 를 Unity 의 Roslyn·NetCoreRuntime 으로 콘솔 프로그램을 만들어 RGBA 로 굽고 PowerShell System.Drawing 으로 PNG

## 지금까지 한 것 (2026-12-03 기준)
- 마지막 커밋은 이 메모를 고친 커밋 (그 전 `f9e4124` 상점 복원 버튼 제거). **push 는 사용자가 Fork 로** — 집에서 이어 하려면 학교에서 push 했는지 먼저 확인
- 10강(로그인·점수 저장), 11강(광고), 랭킹·닉네임, 13강 결제(DummyIAP, 코인, 코인 이어하기, 대기 결제) 코드 완료
- 12강 피드백 반영: 안내 문구 한글화, 맵 날씨 효과
- **배포된 web 빌드는 아직 예전 것 (v1.0)**. 유니티에서 직접 돌려 본 건 결제 일부뿐 — 빌드 전에 한 판 돌려 보기
- 기말 프로토타입 발표 덱 + 역기획서 완성 (아래 링크)

## 13강 과제 (결제) — 제출 조건
- 본인 게임에 맞는 상품 2개 이상 (소모성 1개 = `coin_100`, 한 번만 사는 상품 1개 = `no_ads`)
- 산 재화가 게임 안에서 쓰이는 곳 (지금: 코인 30개로 이어하기)
- 성공·취소·실패·대기가 구분되어 처리 (`OnPurchaseResult`)
- Cloudflare workers.dev 주소 1줄 + 상품 목록과 재화 쓰는 곳을 구글 클래스룸에 제출, 마감 = 다음 수업 시작 전

## 12강 피드백 요약 (구글 시트, 무기명)
- 시트: https://docs.google.com/spreadsheets/d/1lHLSPOd8FHxuS0c7-2uhQ13m1o9Vi4jBdCPwo0RcXAw — 은현우는 "요약" 시트의 은현우 줄, "서술 피드백" 시트 697~730행
- 전체 85% (평균 79%). 낮은 항목: 보상형 광고 보상 매력 69%, 데이터 추적 계획 72%, 다시 하고 싶은 이유 72%
- 많이 나온 의견: 영어 UI → 한글 (반영), 맵이 배경만 바뀌어 가치 약함 (날씨로 반영), 첫 판 목표 안내, 회색 공(아이템)이 좋은 걸로 안 보임, 조작감·이동속도, 스킨·캐릭터면 돈 쓸 것

## 다음에 할 일 — 합의한 구조 (2026-12-03, 아직 코드 안 함)
- **재화 구조** (사용자 결정, "진짜 출시할 생각으로"):
  - 현금 → **광고 제거** (3,300원, 그대로 현금 상품) / 현금 → **코인 묶음** (1,200원 = 100개)
  - 코인 (유료) → **맵, 캐릭터 스킨** 구매 + 이어하기 30개 (맵은 현금 대신 코인 가격으로 바꿈)
  - 플레이 중 줍는 **두 번째 재화** (이름 미정: 잎사귀 / 꿀방울 등, 코인과 모양·이름을 꼭 다르게) → **아이템 지속시간 강화** (꽃 2종 + 콩벌레, 각 5단계 정도). 강화는 무료 재화로만 → 돈 낸 사람이 랭킹에서 유리하지 않음
  - 코인으로 산 맵·스킨도 `purchases/{uid}/{거래번호}` 에 `{product, time}` 으로 남기면 DummyIAP 초기화 때 저절로 복원됨. 무료 재화·강화 단계는 새 경로 (예: `progress/{uid}`) + 규칙 블록 하나 추가 필요
- **로비 정리** (버튼이 많아지는 걱정 → 버튼 수는 오히려 줄임):
  - 위: 프로필(왼쪽) / 코인 [+] · 무료 재화 표시 / ⚙ 설정
  - 가운데: 로고 + 무당벌레 → **캐릭터를 누르면 꾸미기** (맵·스킨 고르기, 잠긴 건 자물쇠 + 코인 가격, 코인 모자라면 "코인 사러 가기")
  - 아래: 큰 PLAY + 보조 3개 **상점 (현금 상품만) · 강화 (살 수 있으면 빨간 점) · 랭킹**
  - HOW TO PLAY, LOGOUT, 소리 → ⚙ 설정 팝업 안으로 (첫 판 전 안내는 자동이라 로비에 필요 없음)
  - 결과 화면에 "잎사귀 N개 모았어요 → 강화" 연결
- **순서**: ① 사용자가 콘솔 규칙 확인 (`firebase_rules.json`) → 상점이 열리는지 확인 ② 설정 팝업 ③ 상점은 현금 상품만, 꾸미기 화면 (맵 = 코인) ④ 무료 재화 줍기 + 강화 ⑤ 스킨 (꾸미기에 칸만 추가, 시간 없으면 뺌)
- 스킨 후보: 기본 / 노랑 (기록 300점) / 칠성 (600점) / 반딧불이 (코인) / 황금 (코인) — 색·무늬만 바꿈
- 벌레 추가 (LV6~7: 메뚜기 점프, 개미 행렬 등) 는 그 다음 후보. 스킬 버튼 추가는 비추천 (조작 단순함이 가장 칭찬받은 점) → 대신 이동속도 꽃 아이템 정도

## 남은 할 일 (예전 것)
1. **WebGL 다시 빌드 → web 커밋 → push** (v1.1 표시 + 광고 X 버그 수정이 배포본에 아직 없음). 씬 목록 Login → Game 순서 확인
2. **랭킹 시스템 — 코드 완료 (2026-12-02), 확인 필요**:
   - 로비 아래 HOW TO PLAY(초록) 옆에 RANKING(나무색) → 나뭇잎 카드에 1~10위 (1~3위 노랑, 내 줄 밝은 띠, 10위 밖이면 맨 아래 내 순위·기록) + OK 버튼 (NAME 버튼은 사용자 요청으로 뺌)
   - 닉네임: 로그인 화면에서 필수로 입력 (Login 씬엔 Leaderboard 가 없어서 서버 이름은 Game 씬에 들어갈 때 `renamePending` 으로 맞춤). 나중에 바꾸려면 로비 왼쪽 위 이름을 누름 → NICKNAME 카드 (빈 이름은 SAVE 막힘)
   - 결과 화면 순위 표시는 안 넣기로 함 (로비만)
   - 닉네임 중복은 **허용** (사용자 결정). 대신 랭킹·로비 이름 뒤에 작고 흐린 꼬리표 `#uid앞4글자` (`Leaderboard.Tag`, `NameWithTag`). 손님 이름("손님 ab12cd")엔 생략. 이름이 길면 Best Fit 으로 글자 줄임. 이름은 CleanNickname 으로 꺾쇠를 빼서 서식 태그(rich text) 써도 안전
   - **Firebase 규칙 `scores` 안에 `".indexOn": "score"` 추가 필요 (사용자가 콘솔에서)** — 없으면 "랭킹을 불러오지 못했어요"
   - 아직 유니티 에디터·폰에서 직접 안 돌려 봄. Leaderboard.cs.meta 는 유니티가 열 때 만듦 → 같이 커밋
   - WebGL PC 브라우저에서는 InputField 한글 조합(IME)이 잘 안 될 수 있음. 폰은 기본 키보드라 괜찮을 것
3. 발표 전: 덱의 QR 이 workers.dev 로 열리는지 폰으로 확인, 덱 공유 설정 (지금 나만 보기)
4. 노션 페이지 커버·아이콘: Notion MCP 는 외부 URL 만 받음. 예전에 `web/notion/` 에 올렸던 이미지는 다시 빌드하면서 지워짐 → 직접 업로드하거나, 다시 web 에 올려 URL 로 설정
5. (선택) 자세한 덱의 Firebase `scores` / `adstats` 화면 캡처 칸 채우기
6. **13강: push 후 GitHub 저장소 Settings → Pages 가 main /docs 인지 확인**, 주소가 열리는지 PC·휴대폰 확인. 다음 시간 피드백 → 노션 "받은 피드백" 토글에 적고 반영
7. 게임 배경음악(커닝시티, 넥슨 저작권) 공개 전 무료 음원으로 교체 검토
