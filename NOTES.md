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
- Firebase (Realtime Database + 익명 로그인). 주소는 Game 씬 ScoreSaver 의 dbUrl. 규칙: `scores` 는 읽기 모두 / 쓰기 내 칸만, `adstats` 는 읽기·쓰기 내 칸만

## 기획 요약
- 장애물(벌레)이 위에서 떨어지고, 시간이 지날수록 떨어지는 속도와 생성 빈도가 증가
- 레벨 (점수 기준, `Levels` 배열): LV2 150점 지그재그(노랑, 상단 아무 곳에서 나와 벽에 닿으면 튕김) 30% / LV3 350점 "EARTHWORMS!" 지렁이(빨간 경고 구역 1초 후 꿈틀거리며 가로로 지나감, 크기 wormSize 1.7, 판정은 몸을 따라 원 3개) 8초마다 / LV4 600점 추적(보라) 15%, 돌진 6.5초 / LV5 900점 BUG STORM: 돌진 5초, 그중 40%는 세로 거미(플레이어 x 근처로 거미줄 타고 내려와 플레이어보다 0.8 아래에서 0.6초 대롱대롱 → 다시 올라가 사라짐, 줄도 같이 짧아짐). 레벨업 시 화면 위에 "LEVEL n" 알림 2초 (숫자만)
- 플로우: 로그인 화면 → 로비(터치하면 시작) → 플레이 → 결과 화면(점수, CONTINUE / RETRY / HOME)
- 조작 (과제: 조이스틱 + 클릭 + 홀드/탭/스와이프 중 하나)
  - 이동: 다이내믹 조이스틱 (`useDragControl = false`). 항상 안 보임(hideWhenIdle=true, activeAlpha=0, 조작은 됨), 화면 전체(버튼 제외, zone 은 HUD 첫 번째 자식) 어디든 누르면 그 자리가 중심이 되고 손가락을 따라감. 레이디버그식 드래그(`DragPad.cs`)는 써보고 조이스틱으로 되돌림 (true 로 바꾸면 다시 사용). PC: WASD/방향키
  - 대시: 사용자 요청으로 완전히 제거함 (버튼, Shift 키 모두)
  - Click + Hold (실드 버튼 하나, `HoldButton.cs`, PC 는 스페이스바): 누르는 순간 무적. 0.25초 안에 떼면(톡) "방패 쾅" = 주변 1.3 안 벌레 전부 처치(+20점씩, 충격파 고리, 쿵 소리). 꾹 누르면 누르는 동안 무적, 최대 2.5초(shieldMaxEnergy). 손을 떼거나 다 쓰면 15초 쿨타임(shieldCooldown) → 끝나면 게이지 꽉 참. 쿨타임 중엔 회색 링이 차오르고 버튼 가운데 남은 초 표시. 쿨타임 끝날 때 누르고 있었다면 한 번 떼야 켜짐
  - 과제 조건 충족: 이동 Stick, 실드 버튼 톡 = Click, 꾹 = Hold. 버튼 아래 "TAP / HOLD" 안내
- 아이템 (3.5~7초 랜덤 간격, 점수 100점마다 간격 4%씩 줄어 최대 60%까지. 좌우로 흔들리며 낙하. 3종은 섞은 주머니에서 꺼내서 3개마다 한 번씩 꼭 나옴). 꽃잎에 닿은 적은 사라지고 +20점
  - 분홍 꽃(Orbit): 꽃잎 3장이 3.5초간 플레이어 주위를 돎. 그라데이션 꽃잎, 톡 튀어나오는 등장(EaseOutBack), 마지막 0.5초 페이드, 살랑 흔들림
  - 보라 꽃(Shot): 2.5초간 0.35초마다 꽃잎이 위쪽 3갈래로 날아감 (맞으면 꽃잎도 사라짐)
  - 콩벌레(Roll): 몸 만 콩벌레 4마리가 X자 대각선으로 굴러가며 벽에 튕김, 2.5초, 적 관통
  - 그림 교체: `ItemOrbit.png`, `ItemShot.png`, `Petal.png`, `Pillbug.png`
- 빛·반짝이 파티클(오라, 꼬리, 처치 시 터짐)은 넣어봤다가 사용자가 빼달라고 해서 제거함
- 속도 (피드백 반영해 낮춤): 이동 3.0, 낙하 시작 2.0 + 초당 0.04 (최대 6), 생성 간격 0.9→0.3 (120초), 돌진 7, 추적 1.1. 조이스틱 130 (반경 42)
- HUD: 좌측 상단 점수, 우측 상단 나무 버튼 2개(사운드 + 일시정지). HOME 은 일시정지 화면 안에만 있음(실수로 판 종료 방지). ESC/P 로 일시정지. 시작 때 "DRAG ANYWHERE TO MOVE" 안내(움직이면 사라짐). 적 처치 시 납작하게 찌그러지며 사라지는 연출(SpawnSquash). 사운드 상태는 PlayerPrefs `BugsBugs_Mute`. 기준 해상도 480x854
- 로비(타이틀): 옅은 숲 그늘 + 걷는 무당벌레 + 노란 로고 + 나무 팻말 BEST + TAP TO START + HOW TO PLAY 버튼(초록) + 사운드 버튼 + 왼쪽 위 LOGOUT 버튼과 손님 이름 + 왼쪽 아래 버전 `GameVersion` (**"v1.1"**, 발표 자료 표지와 같게 유지, 빌드 올릴 때 올리기)
- 조작 안내(How to Play, 과제 필수 "첫 판 조작 안내"): 나뭇잎 카드에 그림+한글 설명 4줄(DRAG 이동 / TAP 방패 쾅 / HOLD 무적 / ITEM 꽃·콩벌레) + "벌레를 피해 오래 버티세요!". 처음 하는 사람은 로비 터치 시 자동으로 먼저 뜨고 START 로 시작(PlayerPrefs `BugsBugs_Tutorial`), 이후엔 HOW TO PLAY 버튼으로 열고 OK 로 닫음. 숫자(2.5초/15초)는 문구에 직접 써 있으니 밸런스 바꾸면 같이 고칠 것
- 일시정지 화면: 작은 나뭇잎 카드 + PAUSED + PLAY(초록) / HOME(나무) + 카드 아래 LOGOUT
- UI 스타일 ("AI 같은 납작한 둥근 사각형" 싫어함 → 숲 컨셉): 결과 화면 = 커다란 나뭇잎 카드(BugsArt.Leaf) + 무당벌레 장식 + 노란 GAME OVER(갈색 외곽선) + 큰 흰 점수. 최고 기록이면 "SCORE" 자리에 노란 NEW BEST!. 아이템 이름 알림은 사용자가 별로라 해서 뺌. 버튼 = 도톰한 9-slice 버튼(BugsArt.ChunkyButton, 흰색으로 그려 색을 입힘: 잎 초록 RETRY, 나무색 HOME, 노랑 CONTINUE) + 갈색 아이콘. 실드 버튼 = 나무색 도톰한 원형 버튼(BugsArt.ChunkyCircle) + 큰 방패(BugsArt.Shield) + 둘레 파란 게이지 링(BugsArt.Ring, Filled Radial). 누르면 0.93배로 눌리고, 켜지면 하늘빛 + 방패가 두근거림, 못 켤 만큼 비면 링 회색 + 방패 흐림

## 코드 구조 (`Assets/BugsBugs/Scripts`)
- `BugsBugsGame.cs` — 카메라, 스프라이트(코드로 생성), 플레이어, 장애물(오브젝트 풀), UI 전부를 코드로 만듦. 상태: Title / Playing / Paused / Dying / Result. 최고 점수는 PlayerPrefs `BugsBugs_Best`
- `AuthManager.cs` — 강의 코드(10강). 게스트 로그인(Firebase 익명 가입 / refreshToken 으로 같은 손님 유지). 로그인 성공 시 Game 씬으로 감. `Logout()` 은 Login 씬으로. 로그인/로그아웃 Debug.Log. **이 파일은 가능하면 건드리지 않기**
- `ScoreSaver.cs` — 매 판 `Save(score)`: 서버의 내 기록을 먼저 읽고 더 높을 때만 `scores/{uid}` 에 `{name, score}` PUT (낮으면 "not saved" 로그). dbUrl 끝의 / 는 TrimEnd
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
- **로그인 화면 꾸미기**: Login 씬이 열리면(처음 + 로그아웃으로 돌아올 때, sceneLoaded) BugsBugsGame 을 "로그인 모드"(isLogin)로 하나 만들어 로비와 같은 숲 바닥·걷는 무당벌레·노란 로고 + 초록 **GUEST LOGIN 버튼 하나** + 상태 글자 + 사운드 버튼 + 버전을 보여줌 (나뭇잎 카드·WELCOME·안내 문구는 사용자가 어색하다/잎자루 거슬린다 해서 뺌). 씬의 원래 TMP 로그인 UI 는 Canvas 만 꺼서 숨김 (statusText 는 AuthManager 가 계속 씀 → UpdateLogin 이 따라 보여 주고 "로그인 중" 동안 버튼 막음). 로그인 모드 오브젝트는 게임 싱글톤(instance)과 따로라 Game 씬과 안 부딪힘

## 11강 — 광고 (DummyAds)
- 씬에 DummyAds / AdStats 오브젝트가 없으면 BugsBugsGame.Start 가 자기 오브젝트에 자동으로 붙임 (AdStats 는 ScoreSaver 의 dbUrl 사용)
- **보상형 = 결과 화면 노란 CONTINUE (광고 보고 이어하기)**: 한 판 1번, 하루 `continuePerDay` = 3번 (PlayerPrefs `BugsBugs_AdDate` / `BugsBugs_AdCount`). 끝까지 보면 Revive: 점수·레벨 유지, 화면 벌레 쾅 정리, 2초 무적(반투명 깜빡임), 실드 꽉 참. 중간에 닫으면 보상 없음·버튼 그대로. 콜백이 두 번 와도 한 번만
  - 버튼은 항상 자리에 있고 못 쓸 때는 **회색 비활성화 + 이유 글자** (USED THIS RUN / NO MORE TODAY 0/3 / NO AD RIGHT NOW). 숨기면 카드가 비어 보인다는 사용자 피드백. 결과 화면에서 매 프레임 확인 (광고가 늦게 들어와도 켜짐). 결과 카드 높이 470→560
- **전면 = RETRY / HOME 누른 뒤 AfterGameOver**: 첫 판 제외, `adEveryPlays` = 3판마다, `adCooldown` = 60초, 광고 준비됨, 이번 판에 이어하기 안 봤을 때만. 닫히면 StartGame / GoTitle
- 광고 X 버튼과 일시정지 버튼이 같은 자리라 광고를 닫으면 일시정지되던 버그 → 광고가 닫힌 뒤 0.5초 동안 일시정지 막음 (`pauseBlockUntil`, 988ab9f)
- Firebase 규칙에 `adstats` 블록은 사용자가 콘솔에서 추가함

## 발표 자료 / 노션 (claude.ai)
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

## 지금까지 한 것 (2026-12-02 기준)
- 마지막 커밋 `988ab9f` (광고 X → 일시정지 버그 수정), push 됨
- 10강(로그인·점수 저장), 11강(보상형·전면 광고, adstats) 구현 완료
- 로그인 화면 숲 테마, 이어하기 버튼 회색 비활성화
- 게임 버전 v1.1 로 올림 (코드만. **배포된 web 빌드는 아직 v1.0**)
- 11강 발표 덱 (간단) 완성, 실제 게임 화면 캡처 넣음

## 남은 할 일
1. **WebGL 다시 빌드 → web 커밋 → push** (v1.1 표시 + 광고 X 버그 수정이 배포본에 아직 없음). 씬 목록 Login → Game 순서 확인
2. **랭킹 시스템** (사용자가 물어봐서 제안만 함, 진행 여부 답 기다리는 중):
   - `Leaderboard.cs` 로 `scores.json?orderBy="score"&limitToLast=10` 받아오기
   - 로비에 나무색 RANKING 버튼 → 나뭇잎 카드에 1~10위 (1~3위 노랑, 내 줄 강조, 10위 밖이면 맨 아래 내 기록)
   - Firebase 규칙 `scores` 안에 `".indexOn": "score"` 추가 필요 (사용자가 콘솔에서)
   - 정할 것: 닉네임 입력 넣을지 (지금은 "손님 ab12cd"), 결과 화면에 "현재 n위" 넣을지
3. 발표 전: 덱의 QR 이 workers.dev 로 열리는지 폰으로 확인, 덱 공유 설정 (지금 나만 보기)
4. 노션 페이지 커버·아이콘: Notion MCP 는 외부 URL 만 받음. 예전에 `web/notion/` 에 올렸던 이미지는 다시 빌드하면서 지워짐 → 직접 업로드하거나, 다시 web 에 올려 URL 로 설정
5. (선택) 자세한 덱의 Firebase `scores` / `adstats` 화면 캡처 칸 채우기
6. **13강: push 후 GitHub 저장소 Settings → Pages 가 main /docs 인지 확인**, 주소가 열리는지 PC·휴대폰 확인. 다음 시간 피드백 → 노션 "받은 피드백" 토글에 적고 반영
7. 게임 배경음악(커닝시티, 넥슨 저작권) 공개 전 무료 음원으로 교체 검토
