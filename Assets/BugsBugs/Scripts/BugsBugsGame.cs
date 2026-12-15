using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

// =====================================================================
//  BugsBugs - 2D 세로 화면 장애물 피하기 (아케이드)
//
//  이 스크립트 하나가 카메라, UI, 플레이어, 장애물을 전부 코드로 만듭니다.
//  -> Assets 폴더에 스크립트 3개만 넣고 Play 를 누르면 바로 실행됩니다.
//     (씬에 아무것도 배치하지 않아도 자동으로 생성됨)
//
//  플로우 : 시작 화면(터치) -> 플레이 -> 결과 화면(다시 하기 / 홈)
//  조작   : Stick(좌하단 조이스틱 이동) / Tap(우하단 대시 버튼, 쿨타임 10초) / Click(실드 버튼, 쿨타임 40초)
//  PC 테스트 : WASD·방향키 이동, Shift 대시, Space 실드, 마우스 클릭 = 터치
// =====================================================================
public partial class BugsBugsGame : MonoBehaviour // 잎사귀·강화·스킨은 BugsBugsGame.Progress.cs
{
    // false 로 바꾸면 자동 생성이 꺼집니다 (직접 빈 오브젝트에 붙여서 쓰고 싶을 때)
    public static bool AutoCreate = false;
    static BugsBugsGame instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        // Login 씬 : 씬에 만들어 둔 로그인 UI 대신 게임 로비와 같은 숲 테마 로그인 화면을 띄움 (로그아웃으로 돌아올 때도)
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), UnityEngine.SceneManagement.LoadSceneMode.Single);
        if (!AutoCreate || instance != null) return;
        new GameObject("BugsBugsGame").AddComponent<BugsBugsGame>();
    }

    static bool loginMode;      // Login 씬에서 로그인 화면으로 쓰는 중
    AuthManager auth;
    TMPro.TMP_Text authStatus;  // AuthManager 가 쓰는 상태 글자 (씬의 원래 UI, 숨겨 둠)
    Text loginStatusText;
    Button loginButton;
    InputField loginNickInput; // 로그인 화면의 닉네임 칸 (비어 있으면 START 가 안 눌림)

    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (scene.name != "Login" || Object.FindFirstObjectByType<BugsBugsGame>() != null) return;
        var a = Object.FindFirstObjectByType<AuthManager>();
        if (a == null) return;
        loginMode = true;
        var go = new GameObject("BugsBugsLogin");
        var g = go.AddComponent<BugsBugsGame>();   // Awake 가 바로 불림 (loginMode 로)
        loginMode = false;
        g.auth = a;
        g.authStatus = a.statusText;
        // 씬의 원래 로그인 UI 는 숨김 (statusText 는 AuthManager 가 계속 쓰므로 지우지 않고 화면에만 안 보이게)
        if (a.statusText != null && a.statusText.canvas != null) a.statusText.canvas.rootCanvas.enabled = false;
    }

    // ------------------------------------------------------------ 밸런스 값
    [Header("Player")]
    public float moveSpeed = 3.0f;      // 조이스틱 이동 속도 (유닛/초). 화면 폭 약 5.6
    public float playerSize = 0.7f;     // 캐릭터 지름

    [Header("Obstacles")]
    public float startFallSpeed = 2f;   // 처음 낙하 속도
    public float fallSpeedGain = 0.03f; // 1초마다 늘어나는 낙하 속도 (2026-12-04 0.04 -> 0.03 : 레벨 10단계에 맞춰 천천히 빨라지게)
    public float maxFallSpeed = 5f;   // 후반 낙하 속도 상한 (2026-12-07 6 -> 5 : LV7~8 에서 너무 빨라진다는 피드백)
    public float startSpawnInterval = 0.9f;
    public float minSpawnInterval = 0.36f; // 2026-12-07 0.3 -> 0.36 : 후반 벌레 수도 조금 줄임
    public float rampSeconds = 120f;    // 이 시간 동안 생성 간격이 점점 짧아짐
    public float minObstacleSize = 0.6f; // 그림 크기 (몸통 길이는 약 80%, 폭은 약 50%)
    public float maxObstacleSize = 1.0f;

    [Header("Special Bugs")]
    public float zigzagAmplitude = 1.1f; // 지그재그 좌우 폭
    public float zigzagFrequency = 3f;   // 지그재그 속도
    public float chaserTurnSpeed = 1.1f; // 추적 벌레가 좌우로 따라오는 속도 (유닛/초)
    public float chargerWarnTime = 1f;   // 돌진 벌레 경고선 시간
    public float chargerSpeed = 7f;      // 돌진 벌레 가로 속도
    public float chargerSize = 0.9f;     // 거미 크기 (경고 구역 폭)
    public float wormSize = 1.7f;        // 지렁이 그림 크기 (몸 길이는 약 80%)
    // 쇠똥구리 : 큰 똥공을 굴리며 비스듬히 내려오고 벽에 튕김. 꽃잎·콩벌레로는 안 부서짐 (방패 쾅·꿀벌로는 처치)
    public float dungSize = 1.7f;        // 그림 크기 (공 지름은 약 54%)
    public float dungSpeed = 1.3f;       // 내려오는 속도
    public float dungSideSpeed = 0.9f;   // 옆으로 가는 속도
    // 개미 행렬 : 개미 여러 마리가 한 줄로 S자를 그리며 내려옴
    public int antCount = 7;
    public float antSize = 0.6f;
    public float antSpacing = 0.5f;      // 개미 사이 간격
    public float antSpeed = 1.5f;
    public float antWave = 1.2f;         // S자 좌우 폭 (최대)

    // ------------------------------------------------------------ 레벨 디자인
    //  점수가 기준을 넘으면 다음 레벨. (점수 = 1초에 10점 + 꽃잎 처치 보너스)
    //  zigzag / chaser : 떨어지는 벌레 중 해당 종류가 나올 확률
    //  chargerEvery    : 돌진 벌레가 나오는 간격(초), 0 이면 안 나옴
    //  vertical        : 돌진 벌레 중 세로(위에서 아래로) 돌진 확률
    //  dungEvery       : 쇠똥구리가 나오는 간격(초), 0 이면 안 나옴
    //  antEvery        : 개미 행렬이 나오는 간격(초), 0 이면 안 나옴
    struct Level
    {
        public int score;
        public string title;
        public float zigzag, chaser, chargerEvery, vertical, dungEvery, antEvery;
        public Level(int score, string title, float zigzag, float chaser, float chargerEvery, float vertical, float dungEvery = 0f, float antEvery = 0f)
        {
            this.score = score; this.title = title;
            this.zigzag = zigzag; this.chaser = chaser; this.chargerEvery = chargerEvery; this.vertical = vertical;
            this.dungEvery = dungEvery; this.antEvery = antEvery;
        }
    }

    // 2026-12-04 : 5단계 -> 10단계. 새 벌레를 하나씩 천천히 보여 주고, 같은 벌레도 뒤로 갈수록 자주
    static readonly Level[] Levels =
    {
        //          점수  이름              지그재그 추적   지렁이·거미 세로  쇠똥   개미
        new Level(   0, "",                0f,    0f,    0f,   0f),             // LV1  : 기본 벌레만. 조작 익히기
        new Level( 150, "ZIGZAG BUGS!",    0.25f, 0f,    0f,   0f),             // LV2  : 지그재그
        new Level( 300, "DUNG BEETLE!",    0.25f, 0f,    0f,   0f,   10f),      // LV3  : 쇠똥구리 (큰 공, 꽃잎으로 안 부서짐)
        new Level( 500, "EARTHWORMS!",     0.25f, 0f,    9f,   0f,   12f),      // LV4  : 지렁이
        new Level( 750, "ANT PARADE!",     0.28f, 0f,    10f,  0f,   12f,  13f),// LV5  : 개미 행렬
        new Level(1000, "CHASER BUGS!",    0.3f,  0.12f, 9f,   0f,   12f,  13f),// LV6  : 추적 벌레
        new Level(1300, "SPIDERS!",        0.3f,  0.12f, 7.5f, 0.35f, 11f, 12f),// LV7  : 거미
        new Level(1650, "BIG PARADE!",     0.32f, 0.15f, 7f,   0.35f, 8f,  10f),// LV8  : 쇠똥구리·개미 자주
        new Level(2000, "BUG STORM!",      0.35f, 0.18f, 6f,   0.4f,  7f,  9f), // LV9  : 전부 자주
        new Level(2500, "BUG KING!",       0.4f,  0.2f,  5f,   0.45f, 6f,  8f), // LV10 : 마지막
    };

    [Header("Shield")]
    public float shieldMaxEnergy = 2.5f;   // 게이지가 꽉 찼을 때 버틸 수 있는 무적 시간 (초)
    public float shieldCooldown = 15f;     // 한 번 쓰고 나면 못 쓰는 시간 (초)
    public float shieldTapTime = 0.25f;    // 이 시간 안에 떼면 "톡" = 방패 쾅!
    public float slamRadius = 1.3f;        // 방패 쾅이 벌레를 날려버리는 범위

    [Header("Items (Flower)")]
    public float itemIntervalMin = 3.5f; // 아이템 간격 3.5~7초 중 랜덤 (첫 아이템도)
    public float itemIntervalMax = 7f;
    public float itemShrinkPer100 = 0.04f; // 점수 100점마다 간격 4% 줄어듦
    public float itemMinScale = 0.6f;      // 최대 60%(약 2~4초)까지만 줄어듦
    public float itemFallSpeed = 2f;
    public float itemSize = 0.7f;
    public float petalSize = 0.45f;     // 꽃잎 크기
    public int killBonus = 20;          // 꽃잎으로 적을 없앴을 때 보너스 점수
    // 분홍 꽃 : 꽃잎이 플레이어 주위를 돎
    public float orbitDuration = 3.5f;
    public int orbitCount = 3;
    public float orbitRadius = 1.05f;
    public float orbitSpeed = 280f;     // 도/초
    // 보라 꽃 : 꽃잎이 3갈래로 날아감
    public float shotDuration = 2.5f;
    public float shotInterval = 0.35f;
    public float shotSpeed = 9f;
    public float shotSpreadAngle = 22f; // 갈래 사이 각도
    // 콩벌레 : 몸을 말고 X자 대각선 4방향으로 굴러가며 벽에 튕김
    public int rollCount = 4;           // 4 = X자 대각선, 2 = 위쪽 대각선만
    public float rollDuration = 2.5f;
    public float rollSpeed = 6.5f;
    public float rollSize = 0.6f;
    // 민들레 씨앗 : 먹으면 잠깐 빨라짐 (등에 씨앗이 붙어 나풀거림)
    public float speedDuration = 5f;
    public float speedBoost = 1.5f;     // 이동 속도 배수
    // 꿀벌 친구 : 화면 아래에서 무당벌레 두 배만 한 꿀벌이 나와 천천히 위로 날아가며 닿는 벌레를 전부 처치
    public float beeSize = 1.5f;        // 그림 크기 (무당벌레 0.7 의 약 2배)
    public float beeSpeed = 0.85f;      // 위로 올라가는 속도 (2026-12-07 1.1 -> 0.85, 화면 끝까지 약 10초)
    public float beeFollow = 0f;        // 무당벌레 x 쪽으로 따라가는 속도. 0 = 나온 자리에서 일직선으로 올라감 (사용자 요청)
    public float beeKillRadius = 0.62f; // 처치 범위

    // ------------------------------------------------------------ 색상
    static readonly Color BgColor       = new Color32(0xD8, 0xEE, 0xC0, 0xFF);
    static readonly Color ObstacleFill  = new Color32(0xEE, 0x5A, 0x4C, 0xFF); // 기본 : 빨강
    static readonly Color ObstacleBorder= new Color32(0x7A, 0x24, 0x20, 0xFF);
    static readonly Color ZigzagFill    = new Color32(0x72, 0xC9, 0x6B, 0xFF); // 지그재그 : 초록 + 지그재그 무늬
    static readonly Color ZigzagBorder  = new Color32(0x2E, 0x6B, 0x33, 0xFF);


    static readonly Color ChaserFill    = new Color32(0xAE, 0x82, 0xE0, 0xFF); // 추적 : 보라 날벌레 (날개)
    static readonly Color ChaserBorder  = new Color32(0x4E, 0x2E, 0x7A, 0xFF);
    static readonly Color TextDark      = new Color32(0x22, 0x2B, 0x22, 0xFF);
    static readonly Color ShieldBlue    = new Color32(0x9C, 0xC8, 0xF0, 0xFF);
    static readonly Color OrbitPink     = new Color32(0xFF, 0xB3, 0xD1, 0xFF);
    static readonly Color OrbitEdge     = new Color32(0xC2, 0x4E, 0x84, 0xFF);
    static readonly Color ShotPurple    = new Color32(0xC9, 0xB6, 0xFF, 0xFF);
    static readonly Color ShotEdge      = new Color32(0x6A, 0x4F, 0xC0, 0xFF);
    static readonly Color AccentYellow  = new Color32(0xFF, 0xD8, 0x4A, 0xFF);

    // ------------------------------------------------------------ 상태
    enum State { Title, Playing, Paused, Dying, Result }
    State state;

    enum BugKind { Basic, Zigzag, Chaser, Charger, ChargerDown, Dung, Ant }

    class Obstacle
    {
        public Transform tr;
        public SpriteRenderer sr;
        public BugKind kind;
        public float half;
        public float speed;   // 낙하 속도 (돌진 벌레는 가로 속도, 부호 = 방향)
        public float baseX, t; // 지그재그용
        public SpriteRenderer thread; // 거미줄 (거미만 사용)
        public Vector2 origin;        // 거미줄이 시작되는 곳 (화면 밖)
        public float walkOffset;      // 걸음 박자 어긋나게
        public int phase;             // 거미 : 0 내려옴, 1 매달림, 2 올라감
        public float targetY, hangT;  // 거미가 멈출 높이, 매달린 시간
        public float vx;              // 쇠똥구리 : 옆으로 가는 속도 (벽에 닿으면 부호가 바뀜)
        public float pathS, wave, waveFreq, wavePhase; // 개미 : 줄을 따라 간 거리, S자 폭·빠르기·시작 위치
    }

    // 돌진 벌레 경고선
    class Warning
    {
        public SpriteRenderer sr;
        public float y, x, t;
        public int dir; // +1 : 왼쪽에서 오른쪽으로, -1 : 반대
        public bool vertical; // true : 위에서 아래로 돌진 (x 사용)
        public SpriteRenderer thread; // 미리 쳐지는 거미줄 한 가닥
    }

    readonly List<Obstacle> obstacles = new List<Obstacle>();
    readonly Stack<Obstacle> pool = new Stack<Obstacle>();
    readonly List<Warning> warnings = new List<Warning>();
    readonly Stack<Warning> warningPool = new Stack<Warning>();
    Sprite[][] bugFrames; // BugKind 순서, 종류마다 걸음 그림 3장
    Sprite whiteSprite;
    int level;           // Levels 배열 인덱스
    float chargerTimer, levelBannerTimer, dungTimer, antTimer;

    enum ItemType { Orbit, Shot, Roll, Speed, Bee }

    // 굴러가는 콩벌레 (적에 닿아도 안 사라지고 관통)
    class Roller
    {
        public Transform tr;
        public SpriteRenderer sr;
        public Vector2 vel;
        public float t;
    }

    readonly List<Roller> rollers = new List<Roller>();
    readonly Stack<Roller> rollerPool = new Stack<Roller>();
    Sprite pillbugSprite;
    static readonly Color PillbugFill   = new Color32(0x9A, 0xA8, 0xB8, 0xFF);
    static readonly Color PillbugBorder = new Color32(0x3E, 0x4A, 0x5A, 0xFF);

    class Item
    {
        public Transform tr;
        public SpriteRenderer sr;
        public ItemType type;
        public float baseX, t;
    }

    class Bullet
    {
        public Transform tr;
        public Vector2 vel;
        public float t; // 날아간 시간 (흔들림 애니메이션용)
    }

    readonly List<Item> items = new List<Item>();
    readonly Stack<Item> itemPool = new Stack<Item>();
    readonly List<ItemType> itemBag = new List<ItemType>(); // 아이템 순서 주머니 (5종을 한 번씩 섞어서 꺼냄)
    // 민들레 (빨라짐) / 꿀벌 친구
    Sprite dandelionSprite, seedSprite;
    Sprite[] beeFrames;
    SpriteRenderer[] speedSeeds; // 빨라진 동안 무당벌레 등에 붙는 씨앗
    float speedTimer;
    class BeeBuddy { public Transform tr; public SpriteRenderer sr; public float t; }
    readonly List<BeeBuddy> bees = new List<BeeBuddy>();
    readonly Stack<BeeBuddy> beePool = new Stack<BeeBuddy>();
    readonly List<Bullet> bullets = new List<Bullet>();
    readonly Stack<Bullet> bulletPool = new Stack<Bullet>();
    SpriteRenderer[] orbitPetals;
    Sprite itemOrbitSprite, itemShotSprite, petalSprite, shotPetalSprite;
    float itemTimer, orbitTimer, orbitAngle, shotTimer, shotFireTimer;
    int bonusScore;

    Camera cam;
    Vector3 camBasePos = new Vector3(0f, 0f, -10f);
    float halfW, halfH;
    const float HudTop = 0.9f; // 상단 점수/홈 영역만큼 캐릭터가 못 올라가게

    Transform player;

    // 숲 바닥 배경 (두 장을 이어 붙여 아래로 계속 흐름)
    public float groundScrollSpeed = 0.6f;
    readonly Transform[] groundTiles = new Transform[2];
    float groundTileH;
    Vector2 groundSpriteSize;
    float groundFitHalfW; // 배경을 마지막으로 맞춘 화면 반폭
    SpriteRenderer playerSr;
    SpriteRenderer shieldSr;
    Sprite[] playerFrames;  // 무당벌레 걸음 그림 3장
    float playerWalkT;

    float elapsed, spawnTimer, shieldEnergy, shieldCdTimer, dyingTimer, shakeTimer;
    bool shieldOn, shieldNeedRelease;
    float shieldPressT; // 실드 버튼을 누른 뒤 지난 시간 (톡 / 꾹 구분)
    int score, best;
    Vector2 lastMoveDir = Vector2.up; // 멈춰 있을 때 대시 방향

    // ---- 11강 광고 (DummyAds)
    [Header("Ads (11강)")]
    public int adEveryPlays = 3;           // 전면 광고 : 몇 판마다 (첫 판은 항상 제외)
    public float adCooldown = 60f;         // 전면 광고 사이 최소 간격 (초)
    public int continuePerDay = 3;         // 보상형 이어하기 : 하루 최대 횟수
    public float reviveInvincible = 2f;    // 이어하기 직후 무적 시간
    static int playCount;                  // 끝난 판 수. static : 씬을 다시 불러도 남음
    static float lastAdTime = -999f;       // 마지막 전면 광고를 띄운 시각
    bool continuedThisRun;                 // 이번 판에 이어하기를 이미 썼는가 (한 판에 한 번)
    bool rewardGiven;                      // 보상 콜백이 두 번 와도 한 번만 주기
    float reviveTimer;                     // 이어하기 무적 남은 시간
    float pauseBlockUntil;                 // 광고가 닫힌 직후 잠깐 일시정지 막기
    GameObject continueButton;
    Button continueBtn;
    Image continueImg;
    CanvasGroup continueGroup;
    Text continueInfoText;

    // UI
    Font font;
    bool customFont; // Resources 의 폰트 파일을 쓰는 중인지
    Sprite uiCircle;
    GameObject hud, titlePanel, resultPanel, pausePanel, howToPanel;
    Text howToButtonLabel;
    // 랭킹 (로비의 RANKING 버튼) + 닉네임 입력
    GameObject rankingPanel, nickPanel;
    Text titleNameText, rankingStatusText;
    const int RankRows = 10;
    readonly Text[] rankNo = new Text[RankRows + 1], rankName = new Text[RankRows + 1], rankScore = new Text[RankRows + 1]; // 마지막 줄 = 10위 밖일 때 내 기록
    readonly GameObject[] rankRow = new GameObject[RankRows + 1];
    readonly Image[] rankHighlight = new Image[RankRows + 1];
    int rankingRequest; // 응답이 늦게 와도 마지막 요청 것만 보여 주려고
    InputField nickInput;

    // ---- 맵 (상점에서 사서 바꿈, 더미 결제). product 가 null 이면 무료
    // weather : 맵마다 날리는 것 (보기만 바뀜, 난이도는 그대로). bugTint : 벌레 색을 맵 분위기에 살짝 맞춤
    enum Weather { None, Sand, Snow, Leaves }
    class MapDef { public string id, name, desc, product; public BugsArt.GroundTheme theme; public Color bg; public Weather weather; public Color bugTint = Color.white; }
    static readonly MapDef[] Maps = {
        new MapDef { id = "forest", name = "숲",     desc = "기본 맵",          product = null,         theme = BugsArt.Forest, bg = BgColor },
        new MapDef { id = "desert", name = "사막",   desc = "모래바람 부는 사막", product = "map_desert", theme = BugsArt.Desert, bg = new Color32(0xF3, 0xE3, 0xBC, 0xFF),
                     weather = Weather.Sand,   bugTint = new Color(1f, 0.93f, 0.8f, 1f) },
        new MapDef { id = "snow",   name = "눈밭",   desc = "눈 내리는 겨울 숲", product = "map_snow",   theme = BugsArt.Snow,   bg = new Color32(0xF2, 0xF7, 0xFB, 0xFF),
                     weather = Weather.Snow,   bugTint = new Color(0.86f, 0.93f, 1f, 1f) },
        new MapDef { id = "autumn", name = "가을 숲", desc = "낙엽 흩날리는 숲",  product = "map_autumn", theme = BugsArt.Autumn, bg = new Color32(0xE6, 0xC3, 0x8A, 0xFF),
                     weather = Weather.Leaves, bugTint = new Color(1f, 0.88f, 0.76f, 1f) },
    };
    // 날씨 조각 (눈송이 / 낙엽 / 모래 줄). 미리 만들어 두고 화면 밖으로 나가면 반대편에서 다시 나옴
    class Flake { public Transform tr; public SpriteRenderer sr; public Vector2 vel; public float spin, sway, phase; }
    const int FlakeCount = 34;
    readonly List<Flake> flakes = new List<Flake>();
    Weather weatherNow = Weather.None;
    Color bugTint = Color.white;
    Sprite snowSprite, fallLeafSprite, sandSprite;
    const string RemoveAdsId = "no_ads";   // 13강 DummyIAP 상품 id (비소모성)
    const string CoinPackId = "coin_100";  // 소모성 : 코인 100개
    const int CoinContinueCost = 30;       // 결과 화면에서 코인 30개로 이어하기 (보상형 광고와 같은 보상)
    // 산 것인가 (product 가 null = 무료 맵). 보유 목록은 DummyIAP 가 서버(purchases)에서 읽어 옴
    static bool Owns(string product) { return string.IsNullOrEmpty(product) || DummyIAP.IsOwned(product); }
    readonly Dictionary<string, Sprite> groundSprites = new Dictionary<string, Sprite>(); // 맵 배경 (한 번 그린 건 재사용)

    // ---- 상점
    class ShopRow { public MapDef map; public SkinDef skin; public string product; public Button btn; public Image btnImg; public Text label; public RawImage thumb; public Text coinText; }
    GameObject[] shopTabs; Image[] shopTabImgs; // 상점 탭 : 맵 / 스킨 / 기타
    readonly List<ShopRow> shopRows = new List<ShopRow>();
    GameObject shopPanel;
    Text shopStatusText;
    GameObject coinContinueButton;  // 결과 화면 : 코인 30개로 이어하기
    Button coinContinueBtn;
    Image coinContinueImg;
    CanvasGroup coinContinueGroup;
    Text coinContinueText;
    bool coinSpending;              // 서버에서 코인을 깎는 중 (그동안 RETRY / HOME 막음)
    bool howToStartsGame; // 조작 안내의 버튼이 게임을 시작하는지 (첫 판) / 그냥 닫는지 (로비에서 열었을 때)
    Text hintText;      // 조작 안내 (게임 시작 때)
    Text resultScoreLabel;
    float hintTimer;
    Image titleBug;              // 타이틀의 걷는 무당벌레
    readonly List<Image> soundIcons = new List<Image>(); // 타이틀·게임 화면 사운드 아이콘 (같이 바뀜)
    Text levelText;
    RectTransform titlePlayButton; // 로비의 큰 PLAY 버튼 (살짝 두근거림)
    Text scoreText, titleBestText, resultScoreText, resultBestText, newBestText;
    // true : 레이디버그식 드래그 조작 (화면 아무 데나 끌면 그만큼 이동) / false : 가상 조이스틱
    public bool useDragControl = false;
    VirtualJoystick joystick; // useDragControl = false 일 때만 생성
    DragPad dragPad;          // useDragControl = true 일 때만 생성
    BugsSound sound;
    Image shieldButtonImg, shieldGauge, shieldIconImg;
    Text shieldCdText; // 쿨타임 남은 초
    HoldButton shieldHold;
    Sprite chunkySprite, chunkyCircleSprite, ringSprite, leafSprite, shieldIcon, iconHome, iconRetry, iconSoundOn, iconSoundOff, iconPause, iconPlay;
    static readonly Color Wood       = new Color32(0xD0, 0x95, 0x5C, 0xFF);
    static readonly Color LeafGreen  = new Color32(0x84, 0xCF, 0x5E, 0xFF);
    static readonly Color Cream      = new Color32(0xFF, 0xF6, 0xDC, 0xFF);
    static readonly Color IconBrown  = new Color32(0x4A, 0x2E, 0x1A, 0xFF);
    static readonly Color DeepGreen  = new Color32(0x24, 0x4A, 0x1A, 0xFF);
    static readonly Color CoinOrange = new Color32(0xF0, 0x9A, 0x3C, 0xFF);

    // =================================================================
    bool isLogin; // 이 오브젝트가 로그인 화면용인가 (게임 싱글톤과 따로)

    void Awake()
    {
        isLogin = loginMode;
        if (!isLogin)
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        // WebGL 은 -1 이어야 브라우저 화면 갱신(requestAnimationFrame)에 맞춰 돌아감.
        // 60 으로 고정하면 타이머 방식으로 바뀌어 프레임이 들쭉날쭉해지고 입력이 늦게 느껴짐
        Application.targetFrameRate = -1;
#else
        Application.targetFrameRate = 60;
#endif
        best = PlayerPrefs.GetInt("BugsBugs_Best", 0);

        SetupCamera();
        CreateSprites();
        CreateGround();
        CreatePlayer();
        CreateOrbitPetals();
        sound = gameObject.AddComponent<BugsSound>();
        CreateUI();
        GoTitle();
    }

    // 11강 : 씬에 DummyAds / AdStats 오브젝트를 깜빡해도 NullReference 가 나지 않게 없으면 여기에 붙임
    void Start()
    {
        if (isLogin) return;
        if (DummyAds.Instance == null) { Debug.LogWarning("DummyAds 오브젝트가 씬에 없어서 자동으로 붙임"); gameObject.AddComponent<DummyAds>(); }
        if (AdStats.Instance == null && ScoreSaver.Instance != null)
        {
            Debug.LogWarning("AdStats 오브젝트가 씬에 없어서 자동으로 붙임 (ScoreSaver 의 dbUrl 사용)");
            gameObject.AddComponent<AdStats>().dbUrl = ScoreSaver.Instance.dbUrl;
        }
        if (Leaderboard.Instance == null && ScoreSaver.Instance != null)
            gameObject.AddComponent<Leaderboard>().dbUrl = ScoreSaver.Instance.dbUrl; // 랭킹도 같은 주소
        // 13강 결제 : DummyIAP (배포된 모듈). 씬이 바뀌어도 유지되는 모듈이라 따로 오브젝트를 만들어 붙임 (이 오브젝트에 붙이면 게임까지 안 지워짐)
        if (FindAnyObjectByType<DummyIAP>() == null)
        {
            var iap = new GameObject("DummyIAP").AddComponent<DummyIAP>();
            iap.dbUrl = ScoreSaver.Instance != null ? ScoreSaver.Instance.dbUrl : "";
            iap.products = new DummyProduct[] {
                new DummyProduct { id = CoinPackId,   title = "코인 100개",   price = "1,200원", type = ProductType.Consumable,    coins = 100 },
                new DummyProduct { id = "map_desert", title = "사막 맵",      price = "1,200원", type = ProductType.NonConsumable, coins = 0 },
                new DummyProduct { id = "map_snow",   title = "눈밭 맵",      price = "1,200원", type = ProductType.NonConsumable, coins = 0 },
                new DummyProduct { id = "map_autumn", title = "가을 숲 맵",   price = "1,200원", type = ProductType.NonConsumable, coins = 0 },
                new DummyProduct { id = RemoveAdsId,  title = "광고 제거",    price = "3,300원", type = ProductType.NonConsumable, coins = 0 },
                // 주인공 스킨 (그림만 다름, 능력치 같음)
                new DummyProduct { id = "skin_seven",   title = "칠성 무당벌레", price = "1,200원", type = ProductType.NonConsumable, coins = 0 },
                new DummyProduct { id = "skin_bee",     title = "꿀벌 무당벌레", price = "1,200원", type = ProductType.NonConsumable, coins = 0 },
                new DummyProduct { id = "skin_firefly", title = "반딧불이",     price = "2,500원", type = ProductType.NonConsumable, coins = 0 },
                new DummyProduct { id = "skin_gold",    title = "황금 무당벌레", price = "2,500원", type = ProductType.NonConsumable, coins = 0 },
                new DummyProduct { id = "skin_rhino",   title = "장수풍뎅이",   price = "3,300원", type = ProductType.NonConsumable, coins = 0 },
            };
        }
        DummyIAP.OnChanged = OnIapChanged;                                   // 코인·보유 상품이 바뀌면 (대기 결제가 나중에 끝날 때 포함) 화면 갱신
        StartIapInit();

        // 14강 데이터 추적 : DummyAnalytics (배포된 모듈). 이 게임은 Menu 씬을 안 거치므로 DummyIAP 처럼 여기서 따로 오브젝트를 만듦 (씬이 바뀌어도 유지됨)
        if (FindAnyObjectByType<DummyAnalytics>() == null)
            new GameObject("DummyAnalytics").AddComponent<DummyAnalytics>().dbUrl = ScoreSaver.Instance != null ? ScoreSaver.Instance.dbUrl : "";
        DummyAnalytics.Init(AuthManager.Uid, AuthManager.IdToken);           // 로그인 뒤 한 번. session_start 자동 기록. 같은 손님이 로그아웃 없이 다시 오면 세션을 이어 감
        LoadProgress();                                                     // 잎사귀·강화 단계 (기기 → 서버)
    }

    // ---- 14강 데이터 추적 : 기록하는 이벤트 (이름은 소문자·밑줄, 차이는 매개변수로)
    //   session_start (모듈 자동, first)          몇 명이 들어오는가
    //   game_start  map                           판을 시작하는가, 어느 맵에서
    //   game_over   score, level                  어디까지 가고 몇 점인가 (한 판에 한 번, 이어하기까지 끝난 뒤)
    //   ad_show     kind = interstitial|rewarded  광고가 얼마나 뜨는가
    //   ad_reward   reward = continue             보상형 광고를 끝까지 보는가
    //   shop_open                                 상점까지 오는가 (구매 퍼널)
    //   purchase    product, state                무엇을 사고 얼마나 취소·실패하는가
    //   coin_spend  amount, where = continue      코인을 어디에 쓰는가
    bool overLogged; // 이번 판의 game_over 를 이미 기록했는가

    // 판이 정말 끝났을 때 한 번만: 결과 화면을 떠날 때 (RETRY / HOME) 또는 이어하기를 쓰고 다시 죽었을 때
    void LogGameOver()
    {
        if (overLogged) return;
        overLogged = true;
        DummyAnalytics.Log("game_over", "score", score, "level", level + 1);
        DummyAnalytics.Log("leaf_earn", "amount", runBanked); // 14강: 한 판에 잎사귀를 얼마나 버는가
    }

    float iapInitTime;  // 마지막으로 초기화를 시작한 시각 (오래 걸리면 실패로 보고 다시 시도)
    const float IapTimeout = 5f;

    void StartIapInit()
    {
        iapInitTime = Time.unscaledTime;
        DummyIAP.Init(AuthManager.Uid, AuthManager.IdToken, OnIapReady);      // 서버에서 코인과 보유 상품을 읽어 옴 (구매 복원)
    }

    // 상점이 열려 있는데 스토어가 준비 안 됐으면 이유를 보여 줌. 실패한 채로 상점을 다시 열면 초기화를 다시 시도
    void UpdateShopStatus()
    {
        if (!shopPanel.activeSelf || DummyIAP.IsReady) return;
        string s = Time.unscaledTime - iapInitTime < IapTimeout ? "스토어 연결 중..." : "스토어에 연결하지 못했어요. 상점을 다시 열어 주세요";
        if (shopStatusText.text != s) shopStatusText.text = s;
    }

    void OnDestroy()
    {
        if (!isLogin && instance == this) DummyIAP.OnChanged = null;         // 씬을 떠날 때 연결 해제
    }

    // 초기화 끝 : 산 맵을 다시 적용 (읽기 전엔 보유 목록이 비어 있어서 숲으로 시작함) + 상점 버튼 열기
    void OnIapReady()
    {
        var m = SelectedMap();
        if (m != Maps[0]) ApplyMap(m);
        if (shopStatusText != null && shopStatusText.text.StartsWith("스토어")) shopStatusText.text = ""; // "연결 중" 안내 지우기
        OnIapChanged();
    }

    void OnIapChanged() // 구매 복원·대기 결제 완료 등 → 화면과 스킨을 맞춤
    {
        ApplySelectedSkin();
        if (shopPanel != null && shopPanel.activeSelf) RefreshShop();
        if (state == State.Result) RefreshContinueButton();
    }

    // ================================================================= 카메라
    void SetupCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            cam = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
        }
        cam.orthographic = true;
        cam.orthographicSize = 5f;          // 화면 세로 = 10 유닛
        cam.transform.position = camBasePos;
        cam.transform.rotation = Quaternion.identity;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = BgColor;
        UpdateBounds();
    }

    void UpdateBounds()
    {
        halfH = cam.orthographicSize;
        halfW = halfH * cam.aspect;
    }

    // ================================================================= 스프라이트 (코드로 생성)
    void CreateSprites()
    {
        uiCircle = MakeSprite(128, (x, y, s) => CirclePixel(x, y, s, Color.white, Color.white, 0f), Vector4.zero);
        // 숲 느낌 UI : 도톰한 버튼(9-slice, 색은 Image.color 로), 나뭇잎 카드, 아이콘들
        chunkySprite = BugsArt.BakeSliced(96, 96, BugsArt.ChunkyButton, new Vector4(30, 30, 30, 30));
        chunkyCircleSprite = BugsArt.Bake(128, 128, BugsArt.ChunkyCircle, 100f);
        ringSprite = BugsArt.Bake(128, 128, BugsArt.Ring, 100f);
        leafSprite = BugsArt.Bake(304, 376, BugsArt.Leaf, 100f);
        shieldIcon = BugsArt.Bake(128, 128, BugsArt.Shield, 100f);
        iconHome = BugsArt.Bake(64, 64, BugsArt.IconHome, 100f);
        iconRetry = BugsArt.Bake(64, 64, BugsArt.IconRetry, 100f);
        iconSoundOn = BugsArt.Bake(64, 64, (x, y, w, h) => BugsArt.IconSound(x, y, w, h, true), 100f);
        iconSoundOff = BugsArt.Bake(64, 64, (x, y, w, h) => BugsArt.IconSound(x, y, w, h, false), 100f);
        iconPause = BugsArt.Bake(64, 64, BugsArt.IconPause, 100f);
        iconPlay = BugsArt.Bake(64, 64, BugsArt.IconPlay, 100f);

        // Assets/Resources/BugsBugs/Obstacle.png 를 넣으면 그 그림으로 교체됨 (그림 파일은 다리 움직임 없이 한 장)
        // ObstacleZigzag.png / ObstacleChaser.png / ObstacleCharger.png(지렁이) / ObstacleSpider.png 도 같은 방식
        bugFrames = new[]
        {
            LoadOrMake("BugsBugs/Obstacle",        ObstacleFill, ObstacleBorder, BugsArt.BeetleStyle.Plain),
            LoadOrMake("BugsBugs/ObstacleZigzag",  ZigzagFill,   ZigzagBorder,   BugsArt.BeetleStyle.Zigzag),
            LoadOrMake("BugsBugs/ObstacleChaser",  ChaserFill,   ChaserBorder,   BugsArt.BeetleStyle.Wings),
            LoadOrBakeFrames("BugsBugs/ObstacleCharger", BugsArt.BakeWiggle(96, BugsArt.Worm)), // 가로 돌진 = 지렁이 (꿈틀 4장)
            LoadOrBake("BugsBugs/ObstacleSpider", BugsArt.Spider),                             // 세로 돌진 = 거미
            LoadOrBakeFrames("BugsBugs/ObstacleDung", BugsArt.BakeWiggle(128, BugsArt.DungBeetle)), // 쇠똥구리 (공이 굴러가는 4장)
            LoadOrBake("BugsBugs/ObstacleAnt", BugsArt.Ant),                                   // 개미 행렬
        };
        whiteSprite = MakeSprite(4, (x, y, s) => Color.white, Vector4.zero);

        // ItemOrbit.png / ItemShot.png / Petal.png 도 같은 폴더에 넣으면 교체됨
        itemOrbitSprite = Resources.Load<Sprite>("BugsBugs/ItemOrbit");
        if (itemOrbitSprite == null)
            itemOrbitSprite = MakeSprite(96, (x, y, s) => FlowerPixel(x, y, s, OrbitPink, OrbitEdge), Vector4.zero);
        itemShotSprite = Resources.Load<Sprite>("BugsBugs/ItemShot");
        if (itemShotSprite == null)
            itemShotSprite = MakeSprite(96, (x, y, s) => FlowerPixel(x, y, s, ShotPurple, ShotEdge), Vector4.zero);
        petalSprite = Resources.Load<Sprite>("BugsBugs/Petal");
        if (petalSprite == null)
            petalSprite = BugsArt.Bake(64, 64, (x, y, w, h) => BugsArt.Petal(x, y, w, h, new Color(1f, 0.84f, 0.91f), new Color32(0xFF, 0x7E, 0xB6, 0xFF), OrbitEdge), 64f);
        shotPetalSprite = Resources.Load<Sprite>("BugsBugs/ShotPetal");
        if (shotPetalSprite == null)
            shotPetalSprite = BugsArt.Bake(64, 64, (x, y, w, h) => BugsArt.Petal(x, y, w, h, new Color(0.9f, 0.86f, 1f), new Color32(0xA0, 0x7E, 0xFF, 0xFF), ShotEdge), 64f);
        // Pillbug.png : 콩벌레 아이템 + 굴러가는 콩벌레 그림
        pillbugSprite = Resources.Load<Sprite>("BugsBugs/Pillbug");
        if (pillbugSprite == null)
            pillbugSprite = MakeSprite(96, PillbugPixel, Vector4.zero);
        // ItemSpeed.png : 민들레 아이템 / Bee.png : 꿀벌 (아이템 + 날아가는 꿀벌, 파일이면 날갯짓 없음)
        dandelionSprite = Resources.Load<Sprite>("BugsBugs/ItemSpeed");
        if (dandelionSprite == null)
            dandelionSprite = BugsArt.Bake(96, 96, BugsArt.Dandelion, 96f);
        Sprite beeFile = Resources.Load<Sprite>("BugsBugs/Bee");
        beeFrames = beeFile != null ? new[] { beeFile, beeFile, beeFile } : BugsArt.BakeWalk(128, BugsArt.Bee);
    }

    // 몸을 만 콩벌레: 회색 공 + 등껍질 마디 줄무늬 + 하이라이트
    static Color PillbugPixel(int x, int y, int size)
    {
        Color col = CirclePixel(x, y, size, PillbugFill, PillbugBorder, 5f);
        if (col.a < 0.99f) return col;
        float c = (size - 1) * 0.5f;
        float r = size * 0.5f - 6f;
        float dx = x - c, dy = y - c;
        // 마디 : 가운데가 볼록한 곡선 줄 4개
        for (int k = -2; k <= 1; k++)
        {
            float lineY = (k + 0.5f) * r * 0.42f - dx * dx / (r * 2.2f);
            if (Mathf.Abs(dy - lineY) < 2.2f) return PillbugBorder;
        }
        // 왼쪽 위 하이라이트
        if (Vector2.Distance(new Vector2(dx, dy), new Vector2(-r * 0.4f, r * 0.45f)) < r * 0.18f)
            return new Color(1f, 1f, 1f, 1f);
        return col;
    }

    // 꽃 아이템: 꽃잎 5장 + 노란 가운데
    static Color FlowerPixel(int x, int y, int size, Color petal, Color edge)
    {
        float c = (size - 1) * 0.5f;
        Vector2 p = new Vector2(x, y), ctr = new Vector2(c, c);
        float centerR = size * 0.15f;
        float dc = Vector2.Distance(p, ctr);
        if (dc < centerR) return dc > centerR - 2.5f ? edge : AccentYellow;

        float dist = float.MaxValue; // 가장 가까운 꽃잎 원까지의 거리 (<0 이면 안쪽)
        for (int k = 0; k < 5; k++)
        {
            float a = (90f + k * 72f) * Mathf.Deg2Rad;
            Vector2 pc = ctr + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * size * 0.25f;
            dist = Mathf.Min(dist, Vector2.Distance(p, pc) - size * 0.2f);
        }
        Color col = dist > -3f ? edge : petal;
        col.a *= Mathf.Clamp01(0.5f - dist);
        return col;
    }

    delegate Color PixelFunc(int x, int y, int size);

    static Sprite MakeSprite(int size, PixelFunc f, Vector4 border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = f(x, y, size);
        tex.SetPixels(px);
        tex.Apply();
        // pixelsPerUnit = size  ->  월드에서 1 x 1 유닛 크기
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect, border);
    }

    static Color CirclePixel(int x, int y, int size, Color fill, Color border, float borderPx)
    {
        float c = (size - 1) * 0.5f;
        float r = size * 0.5f - 1f;
        float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
        float a = Mathf.Clamp01(r - d + 0.5f);
        Color col = d > r - borderPx ? border : fill;
        col.a *= a;
        return col;
    }

    // 걸음 그림 3장. Resources 에 그림 파일이 있으면 그 한 장을 3번 씀 (다리 움직임 없음)
    // 이미 구운 그림 여러 장. Resources 에 그림 파일이 있으면 그 한 장으로 대신함
    static Sprite[] LoadOrBakeFrames(string path, Sprite[] baked)
    {
        Sprite s = Resources.Load<Sprite>(path);
        return s != null ? new[] { s, s, s, s } : baked;
    }

    static Sprite[] LoadOrBake(string path, BugsArt.PhasePixelFunc f)
    {
        Sprite s = Resources.Load<Sprite>(path);
        return s != null ? new[] { s, s, s } : BugsArt.BakeWalk(96, f);
    }

    // 적 벌레 그림 : Resources 에 그림이 있으면 그걸, 없으면 BugsArt 로 그림
    static Sprite[] LoadOrMake(string path, Color fill, Color border, BugsArt.BeetleStyle style)
    {
        return LoadOrBake(path, (x, y, w, h, ph) => BugsArt.Beetle(x, y, w, h, fill, border, style, ph));
    }

    // ================================================================= 플레이어
    void CreatePlayer()
    {
        var go = new GameObject("Player");
        player = go.transform;
        playerSr = go.AddComponent<SpriteRenderer>();
        playerSr.sortingOrder = 10;

        // Assets/Resources/BugsBugs/Player.png 를 넣으면 그 그림으로 교체됨 (다리 움직임 없이 한 장)
        Sprite custom = Resources.Load<Sprite>("BugsBugs/Player");
        customPlayerArt = custom != null; // 그림 파일을 쓰면 상점 스킨은 적용 안 됨
        playerFrames = custom != null ? new[] { custom, custom, custom } : BugsArt.BakeWalk(128, BugsArt.Ladybug);
        playerSr.sprite = playerFrames[0];
        float spriteSize = Mathf.Max(playerSr.sprite.bounds.size.x, playerSr.sprite.bounds.size.y);
        player.localScale = Vector3.one * (playerSize / spriteSize);

        // 실드 이펙트 (플레이어 자식)
        var sh = new GameObject("Shield");
        sh.transform.SetParent(player, false);
        shieldSr = sh.AddComponent<SpriteRenderer>();
        shieldSr.sprite = MakeSprite(128, (x, y, s) =>
            CirclePixel(x, y, s, new Color(0.6f, 0.85f, 1f, 0.35f), new Color(1f, 1f, 1f, 0.9f), 5f), Vector4.zero);
        shieldSr.sortingOrder = 11;
        sh.transform.localScale = Vector3.one * spriteSize * 1.8f; // 부모 스케일 기준
        sh.SetActive(false);

        // 민들레로 빨라진 동안 등(꼬리 쪽)에 붙어 나풀거리는 씨앗 3개 (플레이어 자식이라 같이 회전)
        if (seedSprite == null) seedSprite = Resources.Load<Sprite>("BugsBugs/Seed");
        if (seedSprite == null) seedSprite = BugsArt.Bake(64, 64, BugsArt.DandelionSeed, 64f);
        speedSeeds = new SpriteRenderer[3];
        for (int i = 0; i < speedSeeds.Length; i++)
        {
            var sg = new GameObject("SpeedSeed");
            sg.transform.SetParent(player, false);
            var sr = sg.AddComponent<SpriteRenderer>();
            sr.sprite = seedSprite;
            sr.sortingOrder = 9; // 무당벌레 바로 뒤
            float seedSize = Mathf.Max(seedSprite.bounds.size.x, seedSprite.bounds.size.y);
            sg.transform.localScale = Vector3.one * (spriteSize * 0.55f / seedSize);
            sg.SetActive(false);
            speedSeeds[i] = sr;
        }
    }

    void CreateOrbitPetals()
    {
        orbitPetals = new SpriteRenderer[orbitCount];
        for (int i = 0; i < orbitCount; i++)
        {
            orbitPetals[i] = NewPetal("OrbitPetal", petalSprite);
            orbitPetals[i].gameObject.SetActive(false);
        }
    }

    SpriteRenderer NewPetal(string name, Sprite sprite)
    {
        var go = new GameObject(name);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = 12;
        float spriteSize = Mathf.Max(sr.sprite.bounds.size.x, sr.sprite.bounds.size.y);
        go.transform.localScale = Vector3.one * (petalSize / spriteSize);
        return sr;
    }

    // ================================================================= 배경
    void CreateGround()
    {
        var map = SelectedMap();
        Sprite sprite = GroundSprite(map);
        groundSpriteSize = sprite.bounds.size;
        cam.backgroundColor = map.bg;
        for (int i = 0; i < groundTiles.Length; i++)
        {
            var go = new GameObject("Ground" + i);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = -10;
            groundTiles[i] = go.transform;
        }
        FitGround();
        SetWeather(map);
    }

    // ----------------------------------------------------------------- 맵 날씨
    void SetWeather(MapDef m)
    {
        weatherNow = m.weather;
        bugTint = m.bugTint;
        foreach (var o in obstacles) o.sr.color = bugTint;
        if (flakes.Count == 0 && weatherNow != Weather.None)
        {
            // 그림은 코드로 구움 (흰색으로 그려서 SpriteRenderer.color 로 색칠)
            snowSprite = BugsArt.Bake(32, 32, (x, y, w, h) =>
            {
                float r = new Vector2(x + 0.5f - w * 0.5f, y + 0.5f - h * 0.5f).magnitude / (w * 0.5f);
                return new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 3f));
            }, 32f);
            fallLeafSprite = BugsArt.Bake(32, 32, (x, y, w, h) =>
            {
                // 대각선으로 누운 뾰족한 잎 + 가운데 잎맥
                float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                float a = (u + v) * 0.7071f, b = (u - v) * 0.7071f;
                float half = 0.42f * (1f - a * a);                     // 양 끝이 뾰족
                float edge = Mathf.Clamp01((half - Mathf.Abs(b)) * 14f) * Mathf.Clamp01((0.98f - Mathf.Abs(a)) * 14f);
                float shade = Mathf.Abs(b) < 0.05f && Mathf.Abs(a) < 0.85f ? 0.7f : 1f;
                return new Color(shade, shade, shade, edge);
            }, 32f);
            sandSprite = BugsArt.Bake(32, 8, (x, y, w, h) =>
            {
                float u = Mathf.Abs((x + 0.5f) / w * 2f - 1f), v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                return new Color(1f, 1f, 1f, Mathf.Pow(1f - u, 1.5f) * (1f - v));
            }, 32f);
            for (int i = 0; i < FlakeCount; i++)
            {
                var go = new GameObject("Flake");
                var f = new Flake { tr = go.transform, sr = go.AddComponent<SpriteRenderer>() };
                f.sr.sortingOrder = -5; // 바닥 위, 벌레·경고 구역 아래 (벌레를 가리지 않게)
                flakes.Add(f);
            }
        }
        foreach (var f in flakes)
        {
            f.tr.gameObject.SetActive(weatherNow != Weather.None);
            if (weatherNow != Weather.None) RespawnFlake(f, true);
        }
    }

    void RespawnFlake(Flake f, bool anywhere)
    {
        float size;
        f.phase = Random.Range(0f, 10f);
        f.tr.rotation = Quaternion.identity;
        f.spin = 0f; f.sway = 0f;
        Vector3 p;
        switch (weatherNow)
        {
            case Weather.Snow:
                f.sr.sprite = snowSprite;
                size = Random.Range(0.07f, 0.17f);
                f.vel = new Vector2(Random.Range(-0.15f, 0.15f), -Random.Range(0.5f, 1.1f));
                f.sway = Random.Range(0.15f, 0.35f);
                f.sr.color = new Color(1f, 1f, 1f, Random.Range(0.7f, 0.95f));
                p = new Vector3(Random.Range(-halfW, halfW), anywhere ? Random.Range(-halfH, halfH) : halfH + 0.3f, 0f);
                break;
            case Weather.Leaves:
                f.sr.sprite = fallLeafSprite;
                size = Random.Range(0.2f, 0.32f);
                f.vel = new Vector2(Random.Range(-0.35f, 0.35f), -Random.Range(0.6f, 1.0f));
                f.sway = Random.Range(0.3f, 0.6f);
                f.spin = Random.Range(-140f, 140f);
                Color[] leafCols = { new Color(0.93f, 0.45f, 0.15f), new Color(0.85f, 0.25f, 0.12f), new Color(0.96f, 0.72f, 0.2f), new Color(0.7f, 0.42f, 0.18f) };
                Color c = leafCols[Random.Range(0, leafCols.Length)]; c.a = 0.9f;
                f.sr.color = c;
                f.tr.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                p = new Vector3(Random.Range(-halfW, halfW), anywhere ? Random.Range(-halfH, halfH) : halfH + 0.3f, 0f);
                break;
            default: // Sand : 왼쪽에서 오른쪽으로 휙 지나가는 모래 줄
                f.sr.sprite = sandSprite;
                size = Random.Range(0.35f, 0.8f);
                f.vel = new Vector2(Random.Range(2.2f, 3.8f), -Random.Range(0.1f, 0.4f));
                f.sr.color = new Color(0.78f, 0.6f, 0.36f, Random.Range(0.3f, 0.55f));
                p = new Vector3(anywhere ? Random.Range(-halfW, halfW) : -halfW - Random.Range(0.5f, 3f), Random.Range(-halfH, halfH + 0.5f), 0f);
                break;
        }
        f.tr.localScale = Vector3.one * size;   // 그림 32px = 1유닛 → 폭이 size 유닛
        f.tr.position = p;
    }

    void UpdateWeather(float dt)
    {
        if (weatherNow == Weather.None || state == State.Paused) return;
        foreach (var f in flakes)
        {
            f.phase += dt;
            Vector3 p = f.tr.position;
            p.x += (f.vel.x + Mathf.Sin(f.phase * 1.6f) * f.sway) * dt;
            p.y += f.vel.y * dt;
            f.tr.position = p;
            if (f.spin != 0f) f.tr.Rotate(0f, 0f, f.spin * dt);
            if (p.y < -halfH - 0.4f || p.x > halfW + 0.6f || (weatherNow != Weather.Sand && p.x < -halfW - 0.6f)) RespawnFlake(f, false);
        }
    }

    // 고른 맵 (PlayerPrefs BugsBugs_Map). 안 산 맵이면 기본 숲
    MapDef SelectedMap()
    {
        string id = PlayerPrefs.GetString("BugsBugs_Map", "forest");
        var m = System.Array.Find(Maps, x => x.id == id);
        return m != null && Owns(m.product) ? m : Maps[0];
    }

    // 맵 배경 그림. 숲은 Resources/BugsBugs/Ground.png 가 있으면 그 그림 (위아래가 이어지는 그림이어야 자연스러움)
    Sprite GroundSprite(MapDef m)
    {
        Sprite s;
        if (groundSprites.TryGetValue(m.id, out s)) return s;
        if (m.product == null) s = Resources.Load<Sprite>("BugsBugs/Ground");
        if (s == null) s = BugsArt.Bake(192, 384, BugsArt.GroundOf(m.theme), 192f); // 가로 1유닛짜리
        groundSprites[m.id] = s;
        return s;
    }

    void ApplyMap(MapDef m)
    {
        PlayerPrefs.SetString("BugsBugs_Map", m.id);
        PlayerPrefs.Save();
        var s = GroundSprite(m);
        foreach (var t in groundTiles) t.GetComponent<SpriteRenderer>().sprite = s;
        groundSpriteSize = s.bounds.size;
        cam.backgroundColor = m.bg;
        FitGround();
        SetWeather(m);
    }

    // 배경을 지금 화면 폭에 맞춤.
    // 웹에서는 처음 480x854 비율로 켜졌다가 휴대폰 화면 비율로 바뀌므로, 폭이 바뀔 때마다 다시 맞춰야
    // 양옆에 빈 띠(카메라 바탕색)가 안 생김
    void FitGround()
    {
        float scale = halfW * 2f / groundSpriteSize.x * 1.02f;
        float oldTileH = groundTileH;
        groundTileH = groundSpriteSize.y * scale;
        for (int i = 0; i < groundTiles.Length; i++)
        {
            var t = groundTiles[i];
            if (t == null) continue;
            t.localScale = Vector3.one * scale;
            // 흐르던 위치는 비율대로 유지 (처음엔 0, 1칸 위)
            float y = oldTileH > 0f ? t.position.y / oldTileH * groundTileH : i * groundTileH;
            t.position = new Vector3(0f, y, 0f);
        }
        groundFitHalfW = halfW;
    }

    void UpdateGround(float dt)
    {
        if (Mathf.Abs(halfW - groundFitHalfW) > 0.001f) FitGround(); // 화면 폭이 바뀌었으면 다시 맞춤
        if (state != State.Title && state != State.Playing) return;
        foreach (var t in groundTiles)
        {
            if (t == null) return; // Play 중에 스크립트가 다시 컴파일되면 비어 있을 수 있음
            Vector3 p = t.position;
            p.y -= groundScrollSpeed * dt;
            if (p.y < -groundTileH) p.y += groundTileH * groundTiles.Length; // 아래로 빠지면 위로 올림
            t.position = p;
        }
    }

    Vector3 ClampToField(Vector3 p)
    {
        float r = playerSize * 0.5f;
        p.x = Mathf.Clamp(p.x, -halfW + r, halfW - r);
        p.y = Mathf.Clamp(p.y, -halfH + r, halfH - HudTop - r);
        p.z = 0f;
        return p;
    }

    // ================================================================= 게임 흐름
    void GoTitle()
    {
        state = State.Title;
        ClearField();
        ResetPlayer();
        player.gameObject.SetActive(false); // 로비에선 필드의 무당벌레를 숨김 (메뉴 버튼 뒤로 삐져나와 보였음). StartGame 의 ResetPlayer 가 다시 켬
        hud.SetActive(false);
        resultPanel.SetActive(false);
        pausePanel.SetActive(false);
        howToPanel.SetActive(false);
        rankingPanel.SetActive(false);
        nickPanel.SetActive(false);
        shopPanel.SetActive(false);
        sound.SetBgmDucked(false);
        titlePanel.SetActive(true);
        titleBestText.text = "BEST " + best;
        titleNameText.text = NameWithTag(Leaderboard.DisplayName, AuthManager.Uid);
    }

    // 일시정지 (HUD 의 일시정지 버튼 / ESC 키). HOME 은 일시정지 화면 안에서만 → 실수로 판이 끝나지 않음
    void PauseGame()
    {
        if (state != State.Playing) return;
        if (Time.unscaledTime < pauseBlockUntil) return; // 광고 X 버튼과 일시정지 버튼이 같은 자리 → 광고를 닫는 클릭이 일시정지로 이어지지 않게
        state = State.Paused;
        ResetMoveInput();
        if (shieldHold != null) shieldHold.Release();
        pausePanel.SetActive(true);
        sound.SetBgmDucked(true);
    }

    void ResumeGame()
    {
        if (state != State.Paused) return;
        pausePanel.SetActive(false);
        sound.SetBgmDucked(false);
        ResetMoveInput();
        state = State.Playing;
    }

    void StartGame()
    {
        ClearField();
        ResetPlayer();
        elapsed = 0f;
        score = 0;
        overLogged = false;
        DummyAnalytics.Log("game_start", "map", SelectedMap().id); // 14강: 판 시작, 어느 맵에서
        ResetRunLeaves();
        bonusScore = 0;
        level = 0;
        chargerTimer = 0f;
        dungTimer = 0f;
        antTimer = 0f;
        levelBannerTimer = 0f;
        levelText.gameObject.SetActive(false);
        itemBag.Clear();
        itemTimer = NextItemInterval();
        spawnTimer = 0.6f;
        shieldEnergy = shieldMaxEnergy;
        shieldCdTimer = 0f;
        shieldOn = false;
        shieldNeedRelease = false;
        lastMoveDir = Vector2.up;
        continuedThisRun = false;
        reviveTimer = 0f;
        scoreText.text = "SCORE 0";
        titlePanel.SetActive(false);
        resultPanel.SetActive(false);
        pausePanel.SetActive(false);
        hud.SetActive(true);
        // 조작 안내 : 처음 움직일 때까지 (최대 5초) 보여줌
        hintTimer = 5f;
        hintText.gameObject.SetActive(true);
        ResetMoveInput();
        state = State.Playing;
        sound.Play(BugsSound.Sfx.Start);
    }

    void ResetPlayer()
    {
        UpdateBounds();
        player.gameObject.SetActive(true);
        player.position = ClampToField(new Vector3(0f, -halfH + 2.3f, 0f));
        player.rotation = Quaternion.identity;
        playerSr.color = Color.white;
        playerSr.enabled = true; // Dying 중 깜빡이다가 홈으로 나가도 다시 보이게
        shakeTimer = 0f;
        shieldSr.gameObject.SetActive(false);
    }

    void Die()
    {
        state = State.Dying;
        sound.Play(BugsSound.Sfx.Die);
        dyingTimer = 0.7f;
        shakeTimer = 0.35f;
        playerSr.color = new Color(1f, 0.45f, 0.45f, 1f);
        ResetMoveInput();
    }

    void ShowResult()
    {
        state = State.Result;
        bool isNewBest = score > best;
        if (isNewBest)
        {
            best = score;
            PlayerPrefs.SetInt("BugsBugs_Best", best);
            PlayerPrefs.Save();
        }
        // 로그인했으면 이번 판 점수를 서버로 보냄 (매 판). ScoreSaver 가 서버의 내 기록과 비교해서 더 높을 때만 저장.
        // 이 브라우저의 최고 기록(PlayerPrefs)은 손님마다 따로가 아니라서, 그걸 넘을 때만 보내면 새 손님 기록이 안 올라감
        if (ScoreSaver.Instance != null) ScoreSaver.Instance.Save(score);
        hud.SetActive(false);
        resultPanel.SetActive(true);
        resultScoreText.text = score.ToString();
        resultBestText.text = "BEST " + best;
        newBestText.gameObject.SetActive(isNewBest);
        resultScoreLabel.gameObject.SetActive(!isNewBest);
        if (isNewBest) sound.Play(BugsSound.Sfx.NewBest);
        BankRunLeaves(); // 이번 판 잎사귀 적립 (이어하기 뒤엔 늘어난 만큼만)
        resultBestText.text = "BEST " + best + "    잎사귀 +" + runBanked;
        if (continuedThisRun) LogGameOver(); // 14강: 이어하기를 쓰고 다시 죽으면 이번 판은 끝
        RefreshContinueButton();
    }

    // ================================================================= 11강 광고
    // 전면 광고 (2.7) : 결과 화면에서 RETRY / HOME 을 누르면 조건을 보고 광고 → 닫히면 next.
    // 조건 : 첫 판이 아님 + adEveryPlays 판마다 + 마지막 광고 뒤 adCooldown 초 + 광고 준비됨
    //        + 이번 판에 보상형(이어하기)을 안 봤음 (광고 두 번 연속 방지)
    void AfterGameOver(System.Action next)
    {
        playCount++;
        bool enoughPlays = playCount >= 2 && playCount % Mathf.Max(1, adEveryPlays) == 0;
        bool enoughTime = Time.realtimeSinceStartup - lastAdTime > adCooldown;
        bool noAds = DummyIAP.IsOwned(RemoveAdsId); // 광고 제거를 샀으면 전면 광고 없음 (이어하기 보상형 광고는 원할 때만 보는 거라 그대로)
        if (DummyAds.Instance != null && !noAds && enoughPlays && enoughTime && !continuedThisRun && DummyAds.Instance.IsInterstitialReady())
        {
            lastAdTime = Time.realtimeSinceStartup;
            if (AdStats.Instance != null) AdStats.Instance.Count("interstitial");
            DummyAnalytics.Log("ad_show", "kind", "interstitial"); // 14강
            Debug.Log("interstitial ad (play " + playCount + ")");
            DummyAds.Instance.ShowInterstitial(() => { pauseBlockUntil = Time.unscaledTime + 0.5f; next(); });   // 닫히면 next (+ 닫는 클릭이 일시정지로 새지 않게)
        }
        else next();
    }

    void Retry() { if (!coinSpending) { LogGameOver(); AfterGameOver(StartGame); } }      // 코인을 깎는 중엔 막음 (코인만 나가고 이어하기를 못 받는 일 방지)
    void ResultHome() { if (!coinSpending) { LogGameOver(); AfterGameOver(GoTitle); } }

    // 보상형 광고 (2.8) : 결과 화면의 CONTINUE 버튼. 한 판에 한 번, 하루 continuePerDay 번, 광고가 준비됐을 때만 보임
    int ContinueLeftToday()
    {
        string today = System.DateTime.Now.ToString("yyyyMMdd");
        if (PlayerPrefs.GetString("BugsBugs_AdDate", "") != today) return continuePerDay; // 날짜가 바뀌면 다시 꽉 참
        return Mathf.Max(0, continuePerDay - PlayerPrefs.GetInt("BugsBugs_AdCount", 0));
    }

    void UseContinueToday()
    {
        string today = System.DateTime.Now.ToString("yyyyMMdd");
        int used = PlayerPrefs.GetString("BugsBugs_AdDate", "") == today ? PlayerPrefs.GetInt("BugsBugs_AdCount", 0) : 0;
        PlayerPrefs.SetString("BugsBugs_AdDate", today);
        PlayerPrefs.SetInt("BugsBugs_AdCount", used + 1);
        PlayerPrefs.Save();
    }

    // 결과 화면에 있는 동안 계속 확인 (광고가 늦게 로드돼도 버튼이 나타나게). 광고가 없으면 버튼 숨김 (실습 8)
    void RefreshContinueButton()
    {
        // 버튼은 항상 자리에 두고 (사라지면 카드 가운데가 비어 어색함), 못 쓸 때는 회색으로 비활성화 + 이유 표시
        int left = ContinueLeftToday();
        bool ready = DummyAds.Instance != null && DummyAds.Instance.IsRewardedReady();
        bool can = !continuedThisRun && left > 0 && ready;
        string info;
        if (continuedThisRun) info = "이번 판엔 이미 이어했어요";
        else if (left <= 0) info = "오늘 광고 이어하기를 다 썼어요";
        else if (!ready) info = "지금은 광고가 없어요";   // 광고 없음 (No Fill) : 누를 수 없게 막음 (실습 8)
        else info = "광고 보고 이어하기 · 오늘 " + left + "/" + continuePerDay;
        if (continueBtn.interactable != can)
        {
            continueBtn.interactable = can;
            continueImg.color = can ? AccentYellow : new Color(0.66f, 0.66f, 0.6f, 1f);
            continueGroup.alpha = can ? 1f : 0.6f;
        }
        if (continueInfoText.text != info) continueInfoText.text = info;

        // 코인 이어하기 : 초기화 끝 + 코인 30개 이상 + 이번 판에 아직 안 이어함
        bool coinCan = !continuedThisRun && !coinSpending && DummyIAP.IsReady && DummyIAP.Coins >= CoinContinueCost;
        if (coinContinueBtn.interactable != coinCan)
        {
            coinContinueBtn.interactable = coinCan;
            coinContinueImg.color = coinCan ? CoinOrange : new Color(0.66f, 0.66f, 0.6f, 1f);
            coinContinueGroup.alpha = coinCan ? 1f : 0.6f;
        }
        string coinLabel = !DummyIAP.IsReady ? "코인 불러오는 중" : "코인 " + CoinContinueCost + "개로 이어하기 (" + DummyIAP.Coins + ")";
        if (coinContinueText.text != coinLabel) coinContinueText.text = coinLabel;
    }

    // 코인 쓰기 (13강 실습 9) : 서버에서 코인을 깎은 뒤, 성공했다는 답을 받고 나서 이어하기
    void SpendCoinsForContinue()
    {
        if (state != State.Result || continuedThisRun || coinSpending) return;
        coinSpending = true;
        RefreshContinueButton();
        DummyIAP.Spend(CoinContinueCost, ok =>
        {
            coinSpending = false;
            if (!ok || state != State.Result || continuedThisRun) { RefreshContinueButton(); return; } // 코인 부족, 저장 실패 → 아무 일 없음
            continuedThisRun = true;   // 한 판에 한 번 (광고 이어하기와 합쳐서)
            Debug.Log("coin continue (-" + CoinContinueCost + ", left " + DummyIAP.Coins + ")");
            DummyAnalytics.Log("coin_spend", "amount", CoinContinueCost, "where", "continue"); // 14강: 코인을 어디에 쓰는가
            Revive();
        });
    }

    void WatchAdForContinue()
    {
        if (state != State.Result || DummyAds.Instance == null) return;
        rewardGiven = false;
        DummyAnalytics.Log("ad_show", "kind", "rewarded"); // 14강
        DummyAds.Instance.ShowRewarded(earned => { pauseBlockUntil = Time.unscaledTime + 0.5f; OnRewardClosed(earned); });
    }

    void OnRewardClosed(bool earned)
    {
        if (!earned) { Debug.Log("rewarded closed early: no reward"); return; } // 중간에 닫으면 보상 없음, 버튼은 그대로
        if (rewardGiven || continuedThisRun) return;                            // 두 번 와도 한 번만
        rewardGiven = true;
        continuedThisRun = true;
        UseContinueToday();
        if (AdStats.Instance != null) AdStats.Instance.Count("rewarded");
        DummyAnalytics.Log("ad_reward", "reward", "continue"); // 14강: 끝까지 보고 보상(이어하기)을 받음
        Debug.Log("rewarded: continue (" + ContinueLeftToday() + " left today)");
        Revive();
    }

    // 이어하기 : 점수·레벨·시간 그대로, 화면의 벌레를 쾅 치우고 잠깐 무적 + 실드 꽉 채움
    void Revive()
    {
        resultPanel.SetActive(false);
        hud.SetActive(true);
        Vector2 pc = player.position;
        for (int i = obstacles.Count - 1; i >= 0; i--) { SpawnSquash(obstacles[i]); Recycle(i); }
        for (int i = warnings.Count - 1; i >= 0; i--) RecycleWarning(i);
        StartShockwave(pc);
        sound.Play(BugsSound.Sfx.Slam);
        playerSr.color = Color.white;
        playerSr.enabled = true;
        shieldEnergy = shieldMaxEnergy;
        shieldCdTimer = 0f;
        shieldOn = false;
        shieldNeedRelease = true;   // 누르고 있던 손 때문에 바로 켜지지 않게
        spawnTimer = 0.8f;
        reviveTimer = reviveInvincible;
        ResetMoveInput();
        state = State.Playing;
    }

    // ================================================================= Update
    void Update()
    {
        UpdateBounds();
        float dt = Time.deltaTime;

        switch (state)
        {
            case State.Title:
                if (isLogin) UpdateLogin();
                else UpdateShopStatus();
                titlePlayButton.localScale = Vector3.one * (1f + 0.035f * Mathf.Sin(Time.unscaledTime * 4f)); // PLAY 버튼 두근두근
                // 타이틀 무당벌레 : 제자리에서 걷듯 다리를 움직이며 살랑
                titleBug.sprite = playerFrames[BugsArt.WalkCycle[(int)(Time.unscaledTime * 8f) % 4]];
                titleBug.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 2f) * 12f);
                break;
            case State.Playing:
                if (KeyboardPausePressed()) { PauseGame(); break; }
                UpdatePlaying(dt);
                UpdateSquash(dt);
                break;
            case State.Paused:
                if (KeyboardPausePressed()) ResumeGame();
                break;
            case State.Dying:
                dyingTimer -= dt;
                playerSr.enabled = Mathf.Repeat(dyingTimer, 0.16f) > 0.08f; // 깜빡임
                UpdateSquash(dt);
                if (dyingTimer <= 0f) { playerSr.enabled = true; ShowResult(); }
                break;
            case State.Result:
                RefreshContinueButton();
                break;
        }

        UpdateGround(dt);
        UpdateWeather(dt);

        // 화면 흔들림
        if (shakeTimer > 0f)
        {
            shakeTimer -= dt;
            float k = Mathf.Clamp01(shakeTimer / 0.35f) * 0.18f;
            cam.transform.position = camBasePos + (Vector3)(Random.insideUnitCircle * k);
        }
        else cam.transform.position = camBasePos;
    }

    void UpdatePlaying(float dt)
    {
        elapsed += dt;
        if (reviveTimer > 0f) // 이어하기 무적 : 반투명하게 깜빡임
        {
            reviveTimer -= dt;
            playerSr.color = reviveTimer > 0f && Mathf.Repeat(reviveTimer, 0.2f) > 0.1f ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
        }
        int newScore = Mathf.FloorToInt(elapsed * 10f) + bonusScore; // 1초 = 10점 + 꽃잎 처치 보너스
        if (newScore != score) { score = newScore; scoreText.text = "SCORE " + score; }
        UpdateLevel(dt);

        // ---- 이동 (Stick, PC 는 WASD/방향키)
        Vector2 input = joystick != null ? joystick.Value : Vector2.zero;
        Vector2 kb = KeyboardAxis();
        if (kb.sqrMagnitude > 0.01f) input = Vector2.ClampMagnitude(kb, 1f);
        Vector2 drag = dragPad != null ? dragPad.ConsumeWorldDelta(cam) : Vector2.zero;
        if (input.sqrMagnitude > 0.01f) lastMoveDir = input.normalized;
        else if (drag.sqrMagnitude > 0.0001f) lastMoveDir = drag.normalized;

        Vector3 p = player.position;
        float speedNow = moveSpeed * (speedTimer > 0f ? speedBoost : 1f); // 민들레 : 잠깐 빨라짐
        p += (Vector3)(input * speedNow * dt + drag); // 드래그는 손가락이 움직인 만큼 그대로
        player.position = ClampToField(p);

        // ---- 조작 안내 : 한 번 움직이면 곧 사라짐
        if (hintTimer > 0f)
        {
            if (input.sqrMagnitude > 0.01f || drag.sqrMagnitude > 0.0001f) hintTimer = Mathf.Min(hintTimer, 0.4f);
            hintTimer -= dt;
            var hc = hintText.color;
            hc.a = Mathf.Clamp01(hintTimer / 0.4f) * (0.75f + 0.25f * Mathf.Sin(Time.time * 5f));
            hintText.color = hc;
            if (hintTimer <= 0f) hintText.gameObject.SetActive(false);
        }

        // 무당벌레가 움직이는 방향을 바라보게 (부드럽게 회전)
        if (input.sqrMagnitude > 0.01f || drag.sqrMagnitude > 0.0001f)
        {
            float target = Mathf.Atan2(lastMoveDir.y, lastMoveDir.x) * Mathf.Rad2Deg - 90f;
            float z = Mathf.MoveTowardsAngle(player.eulerAngles.z, target, 720f * dt);
            player.rotation = Quaternion.Euler(0f, 0f, z);
            playerWalkT += dt * 14f; // 다리 걸음
        }
        else playerWalkT = 0f; // 멈추면 다리도 멈춤
        playerSr.sprite = playerFrames[BugsArt.WalkCycle[(int)playerWalkT % 4]];

        // ---- 실드 (Hold) : 누르고 있는 동안만 무적, 게이지가 닳고 떼면 다시 참
        UpdateShield(dt);
        UpdateShieldButton();

        // ---- 꽃 아이템 / 꽃잎
        UpdateItems(dt);
        UpdateLeafPicks(dt); // 잎사귀 (게임 재화)
        UpdatePetals(dt);

        // ---- 장애물 생성 (시간이 지날수록 자주, 빠르게)
        float t01 = Mathf.Clamp01(elapsed / rampSeconds);
        float interval = Mathf.Lerp(startSpawnInterval, minSpawnInterval, t01);
        spawnTimer -= dt;
        if (spawnTimer <= 0f)
        {
            SpawnObstacle();
            spawnTimer = interval;
        }

        // ---- 돌진 벌레 (경고선 -> 가로 돌진)
        float chargerEvery = Levels[level].chargerEvery;
        if (chargerEvery > 0f)
        {
            chargerTimer -= dt;
            if (chargerTimer <= 0f)
            {
                StartChargerWarning(Random.value < Levels[level].vertical);
                chargerTimer = chargerEvery * Random.Range(0.8f, 1.2f);
            }
        }
        UpdateWarnings(dt);

        // ---- 쇠똥구리 / 개미 행렬 (레벨마다 간격이 정해져 있음)
        float dungEvery = Levels[level].dungEvery;
        if (dungEvery > 0f)
        {
            dungTimer -= dt;
            if (dungTimer <= 0f) { SpawnDung(); dungTimer = dungEvery * Random.Range(0.8f, 1.2f); }
        }
        float antEvery = Levels[level].antEvery;
        if (antEvery > 0f)
        {
            antTimer -= dt;
            if (antTimer <= 0f) { SpawnAntLine(); antTimer = antEvery * Random.Range(0.8f, 1.2f); }
        }

        // ---- 장애물 이동 + 충돌
        Vector2 pc = player.position;
        float pr = playerSize * 0.5f * 0.85f; // 판정은 살짝 너그럽게
        for (int i = obstacles.Count - 1; i >= 0; i--)
        {
            var o = obstacles[i];
            Vector3 op = o.tr.position;
            o.t += dt;
            switch (o.kind)
            {
                case BugKind.Basic:
                    op.y -= o.speed * dt;
                    break;
                case BugKind.Zigzag:
                    op.y -= o.speed * dt;
                    op.x = ZigzagX(o);
                    break;
                case BugKind.Chaser:
                    op.y -= o.speed * dt;
                    if (op.y > pc.y) // 플레이어를 지나치면 더 이상 안 따라감
                        op.x = Mathf.MoveTowards(op.x, pc.x, chaserTurnSpeed * dt);
                    break;
                case BugKind.Charger: // 지렁이 : 가로로 지나감
                    op.x += o.speed * dt;
                    break;
                case BugKind.ChargerDown: // 거미 : 줄 타고 내려옴 -> 대롱대롱 -> 다시 올라감
                    if (o.phase == 0)
                    {
                        op.y -= o.speed * dt;
                        if (op.y <= o.targetY) { op.y = o.targetY; o.phase = 1; o.hangT = 0.6f; }
                    }
                    else if (o.phase == 1)
                    {
                        o.hangT -= dt;
                        op.y = o.targetY + Mathf.Sin(o.hangT * 18f) * 0.06f; // 줄 끝에서 살짝 출렁
                        if (o.hangT <= 0f) o.phase = 2;
                    }
                    else op.y += o.speed * 0.75f * dt;
                    break;
                case BugKind.Dung: // 쇠똥구리 : 비스듬히 내려오다 벽에 닿으면 튕김
                {
                    op.y -= o.speed * dt;
                    op.x += o.vx * dt;
                    float lim = halfW - o.half * 0.55f;
                    if (op.x < -lim) { op.x = -lim; o.vx = Mathf.Abs(o.vx); }
                    if (op.x > lim) { op.x = lim; o.vx = -Mathf.Abs(o.vx); }
                    break;
                }
                case BugKind.Ant: // 개미 : 앞 개미가 간 S자 길을 그대로 따라감
                    o.pathS += o.speed * dt;
                    op = AntPos(o);
                    break;
            }
            // 벌레 머리(그림의 아래쪽)가 움직이는 방향을 보게 회전
            Vector2 move = op - o.tr.position;
            bool hanging = o.kind == BugKind.ChargerDown && o.phase == 1; // 매달려 출렁일 땐 방향 유지
            if (move.sqrMagnitude > 1e-8f && !hanging)
                o.tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(move.y, move.x) * Mathf.Rad2Deg + 90f);
            o.tr.position = op;
            // 다리 걸음 : 빨리 움직일수록 다리도 빨리 (지렁이는 그림 4장을 차례로 = 꿈틀)
            var frames = bugFrames[(int)o.kind];
            if (o.kind == BugKind.Charger)
                o.sr.sprite = frames[(int)(o.t * 10f + o.walkOffset) % frames.Length];
            else if (o.kind == BugKind.Dung) // 공이 굴러가는 4장
                o.sr.sprite = frames[(int)(o.t * 7f + o.walkOffset) % frames.Length];
            else
            {
                float legFps = Mathf.Min(20f, 7f + Mathf.Abs(o.speed) * 1.6f);
                if (o.kind == BugKind.ChargerDown && o.phase == 1) legFps = 4f; // 매달려 있을 땐 다리를 천천히
                o.sr.sprite = frames[BugsArt.WalkCycle[(int)(o.t * legFps + o.walkOffset) % 4]];
            }
            // 거미는 위에서부터 거미줄에 매달려 있음
            if (o.thread != null && o.thread.gameObject.activeSelf) PlaceThread(o.thread, o.origin, op);

            bool gone;
            if (o.kind == BugKind.Charger) gone = Mathf.Abs(op.x) > halfW + o.half + 0.5f;
            else if (o.kind == BugKind.ChargerDown) gone = o.phase == 2 && op.y > halfH + o.half + 0.3f;
            else gone = op.y < -halfH - o.half - 0.5f;
            if (gone) { Recycle(i); continue; }

            // 꿀벌은 전부 처치. 쇠똥구리 똥공은 단단해서 꽃잎·콩벌레로는 안 부서짐 (날아가는 꽃잎은 공에 막혀 사라짐)
            bool killed;
            if (BeeHits(op, o.half)) killed = true;
            else if (o.kind == BugKind.Dung) { BlockBullets(DungBallPos(o, op), o.half * 0.54f); killed = false; }
            else killed = PetalHits(op, o.half * (o.kind == BugKind.Ant ? 0.45f : 0.6f));
            if (killed)
            {
                SpawnSquash(o);
                Recycle(i);
                bonusScore += killBonus;
                sound.Play(BugsSound.Sfx.Kill);
                continue;
            }

            if (!shieldOn && reviveTimer <= 0f && BugHitsPlayer(o, op, pc, pr))
            {
                Die();
                return;
            }
        }
    }

    void ResetMoveInput()
    {
        if (joystick != null) joystick.ResetStick();
        if (dragPad != null) dragPad.ResetPad();
    }

    // 벌레와 플레이어 충돌. 보통은 몸통 원 하나(반지름 half * 0.5),
    // 지렁이는 몸이 길어서 머리-가운데-꼬리 원 3개로 판정
    bool BugHitsPlayer(Obstacle o, Vector2 op, Vector2 pc, float pr)
    {
        if (o.kind == BugKind.Dung) // 쇠똥구리 : 앞의 똥공(큰 원) + 뒤의 쇠똥구리 몸(작은 원)
        {
            float size = o.half * 2f;
            float rb = pr + size * 0.27f * 0.9f;
            float rbody = pr + size * 0.13f;
            Vector2 body = op + (Vector2)o.tr.up * (size * 0.3f);
            return (DungBallPos(o, op) - pc).sqrMagnitude < rb * rb
                || (body - pc).sqrMagnitude < rbody * rbody;
        }
        if (o.kind == BugKind.Ant) // 개미는 몸이 가늘어서 작게
        {
            float ra = pr + o.half * 0.38f;
            return (op - pc).sqrMagnitude < ra * ra;
        }
        if (o.kind == BugKind.Charger)
        {
            float r = pr + o.half * 0.17f;
            Vector2 along = o.tr.up * (o.half * 0.6f); // 그림의 위아래 = 지렁이 몸 방향
            return ((op - pc).sqrMagnitude < r * r)
                || ((op + along - pc).sqrMagnitude < r * r)
                || ((op - along - pc).sqrMagnitude < r * r);
        }
        float hitR = pr + o.half * 0.5f;
        return (op - pc).sqrMagnitude < hitR * hitR;
    }

    static bool CircleHitsBox(Vector2 c, float r, Vector2 b, float half)
    {
        float dx = Mathf.Max(Mathf.Abs(c.x - b.x) - half, 0f);
        float dy = Mathf.Max(Mathf.Abs(c.y - b.y) - half, 0f);
        return dx * dx + dy * dy < r * r;
    }

    // 위에서 떨어지는 벌레 (현재 레벨 확률에 따라 기본/지그재그/추적)
    void SpawnObstacle()
    {
        var lv = Levels[level];
        float r = Random.value;
        BugKind kind = r < lv.zigzag ? BugKind.Zigzag
                     : r < lv.zigzag + lv.chaser ? BugKind.Chaser
                     : BugKind.Basic;

        float size = Random.Range(minObstacleSize, maxObstacleSize);
        float baseSpeed = Mathf.Min(maxFallSpeed, startFallSpeed + elapsed * fallSpeedGain);
        float speed = baseSpeed * Random.Range(0.85f, 1.15f);
        if (kind == BugKind.Zigzag) speed *= 0.85f; // 옆으로 움직이는 만큼 조금 느리게
        if (kind == BugKind.Chaser) speed *= 0.7f;

        var o = NewObstacle(kind, size);
        o.speed = speed;
        o.baseX = Random.Range(-halfW + o.half, halfW - o.half); // 상단 어디서나
        float x = o.baseX;
        if (kind == BugKind.Zigzag)
        {
            o.t = Random.Range(0f, Mathf.PI * 2f / zigzagFrequency); // 흔들리는 시작 방향도 랜덤
            x = ZigzagX(o);
        }
        o.tr.position = new Vector3(x, halfH + o.half + 0.1f, 0f);
    }

    // 지그재그 x 좌표. 화면 벽에 닿으면 튕겨서 반대로 (PingPong)
    float ZigzagX(Obstacle o)
    {
        float limit = Mathf.Max(0.01f, halfW - o.half);
        float x = o.baseX + Mathf.Sin(o.t * zigzagFrequency) * zigzagAmplitude;
        return Mathf.PingPong(x + limit, limit * 2f) - limit;
    }

    // ================================================================= 쇠똥구리
    // 화면 위 아무 곳에서 큰 똥공을 굴리며 비스듬히 내려옴. 뒤로 갈수록 조금 빨라짐
    void SpawnDung()
    {
        var o = NewObstacle(BugKind.Dung, dungSize);
        float k = Mathf.Min(1.4f, 1f + elapsed / 300f);
        o.speed = dungSpeed * k * Random.Range(0.9f, 1.1f);
        o.vx = dungSideSpeed * (Random.value < 0.5f ? -1f : 1f) * Random.Range(0.7f, 1.2f);
        float lim = Mathf.Max(0f, halfW - o.half * 0.55f);
        o.tr.position = new Vector3(Random.Range(-lim, lim), halfH + o.half + 0.1f, 0f);
        sound.Play(BugsSound.Sfx.Dung);
    }

    // 똥공의 가운데 (그림의 아래쪽 = 움직이는 방향 앞)
    Vector2 DungBallPos(Obstacle o, Vector2 op)
    {
        return op - (Vector2)o.tr.up * (o.half * 2f * 0.17f);
    }

    // ================================================================= 개미 행렬
    // 개미 antCount 마리가 같은 S자 길을 줄지어 따라 내려옴. 맨 앞 개미가 화면에 들어올 때 발소리
    void SpawnAntLine()
    {
        float wave = Mathf.Min(antWave * Random.Range(0.7f, 1f), Mathf.Max(0f, halfW - 0.6f));
        float lim = Mathf.Max(0f, halfW - antSize * 0.5f - wave);
        float baseX = Random.Range(-lim, lim);
        float freq = Random.Range(0.9f, 1.3f);
        float phase = Random.Range(0f, Mathf.PI * 2f);
        float speed = antSpeed * Mathf.Min(1.35f, 1f + elapsed / 300f);
        for (int i = 0; i < antCount; i++)
        {
            var o = NewObstacle(BugKind.Ant, antSize);
            o.speed = speed;
            o.baseX = baseX;
            o.wave = wave;
            o.waveFreq = freq;
            o.wavePhase = phase;
            o.pathS = -i * antSpacing; // 뒤 개미는 화면 위에서 기다렸다가 같은 길로
            o.walkOffset = i * 1.3f;    // 걸음 박자를 조금씩 어긋나게
            Vector3 pos = AntPos(o);
            o.tr.position = pos;
            // 처음 방향 : 조금 앞의 위치를 바라봄
            o.pathS += 0.05f;
            Vector3 next = AntPos(o);
            o.pathS -= 0.05f;
            Vector2 d = next - pos;
            o.tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg + 90f);
        }
        sound.Play(BugsSound.Sfx.Ants);
    }

    // 개미가 길을 pathS 만큼 갔을 때의 위치 (화면 위에서 시작해 아래로, 좌우로 S자)
    Vector3 AntPos(Obstacle o)
    {
        float y = halfH + o.half + 0.1f - o.pathS;
        float x = o.baseX + Mathf.Sin(o.pathS * o.waveFreq + o.wavePhase) * o.wave;
        return new Vector3(x, y, 0f);
    }

    Obstacle NewObstacle(BugKind kind, float size)
    {
        Obstacle o;
        if (pool.Count > 0) o = pool.Pop();
        else
        {
            var go = new GameObject("Obstacle");
            o = new Obstacle { tr = go.transform, sr = go.AddComponent<SpriteRenderer>() };
            o.sr.sortingOrder = 0;
        }
        o.kind = kind;
        o.half = size * 0.5f;
        o.t = 0f;
        o.sr.sprite = bugFrames[(int)kind][0];
        o.sr.color = bugTint; // 맵 분위기에 맞춘 벌레 색 (아주 살짝)
        o.walkOffset = Random.Range(0f, 4f); // 벌레마다 걸음 박자가 다르게
        o.tr.rotation = Quaternion.identity;
        if (o.thread != null) o.thread.gameObject.SetActive(false); // 풀에서 재사용할 때 거미줄 끄기
        float spriteSize = Mathf.Max(o.sr.sprite.bounds.size.x, o.sr.sprite.bounds.size.y);
        o.tr.localScale = Vector3.one * (size / spriteSize);
        o.tr.gameObject.SetActive(true);
        obstacles.Add(o);
        return o;
    }

    // ================================================================= 레벨
    void UpdateLevel(float dt)
    {
        while (level + 1 < Levels.Length && score >= Levels[level + 1].score)
        {
            level++;
            levelText.text = "LEVEL " + (level + 1); // 레벨 숫자만 (벌레 이름 문구는 뺌)
            levelText.gameObject.SetActive(true);
            levelBannerTimer = 2f;
            sound.Play(BugsSound.Sfx.LevelUp);
            if (Levels[level].chargerEvery > 0f && chargerTimer <= 0f) chargerTimer = 1.5f; // 첫 돌진은 바로 보여주기
            if (Levels[level].dungEvery > 0f && dungTimer <= 0f) dungTimer = 1.5f;          // 새 벌레도 레벨업하자마자 한 번
            if (Levels[level].antEvery > 0f && antTimer <= 0f) antTimer = 2f;
        }

        if (levelBannerTimer > 0f)
        {
            levelBannerTimer -= dt;
            var c = levelText.color;
            c.a = Mathf.Clamp01(levelBannerTimer / 0.5f); // 마지막 0.5초 동안 사라짐
            levelText.color = c;
            if (levelBannerTimer <= 0f) levelText.gameObject.SetActive(false);
        }
    }

    // ================================================================= 돌진 벌레
    void StartChargerWarning(bool vertical)
    {
        Warning w;
        if (warningPool.Count > 0) w = warningPool.Pop();
        else
        {
            var go = new GameObject("SpiderWarning");
            w = new Warning { sr = go.AddComponent<SpriteRenderer>() };
            w.sr.sprite = whiteSprite;
            w.sr.sortingOrder = -2; // 장애물 뒤 (흐린 빨간 위험 구역)
            w.thread = NewThread();
        }
        float r = chargerSize * 0.5f;
        float spriteSize = w.sr.sprite.bounds.size.x;
        w.vertical = vertical;
        w.t = chargerWarnTime;
        if (vertical)
        {
            // 거미 : 플레이어 x 근처로, 플레이어보다 조금 아래까지 내려옴. 위험 구역 = 위에서 그 높이까지
            w.x = Mathf.Clamp(player.position.x + Random.Range(-0.8f, 0.8f), -halfW + r, halfW - r);
            w.y = Mathf.Clamp(player.position.y - 0.8f, -halfH + 1f, halfH - HudTop - 1.5f); // 멈출 높이
            float top = halfH + 0.5f, bottom = w.y - r;
            w.sr.transform.position = new Vector3(w.x, (top + bottom) * 0.5f, 0f);
            w.sr.transform.localScale = new Vector3(chargerSize / spriteSize, (top - bottom) / spriteSize, 1f);
            PlaceThread(w.thread, new Vector2(w.x, top), new Vector2(w.x, w.y));
            w.thread.gameObject.SetActive(true);
            sound.Play(BugsSound.Sfx.Warn); // 거미줄 소리
        }
        else
        {
            // 지렁이 : 플레이어 높이 근처를 노림 (너무 정확하진 않게)
            w.y = Mathf.Clamp(player.position.y + Random.Range(-1.2f, 1.2f), -halfH + r, halfH - HudTop - r);
            w.dir = Random.value < 0.5f ? 1 : -1;
            w.sr.transform.position = new Vector3(0f, w.y, 0f);
            w.sr.transform.localScale = new Vector3(halfW * 2f / spriteSize, chargerSize / spriteSize, 1f);
            w.thread.gameObject.SetActive(false); // 지렁이는 거미줄 없음
            sound.Play(BugsSound.Sfx.Worm); // 흙 속에서 꿈틀대는 소리
        }
        w.sr.gameObject.SetActive(true);
        warnings.Add(w);
    }

    void UpdateWarnings(float dt)
    {
        for (int i = warnings.Count - 1; i >= 0; i--)
        {
            var w = warnings[i];
            w.t -= dt;
            bool on = Mathf.Repeat(w.t, 0.2f) > 0.1f;
            w.sr.color = new Color(1f, 0.25f, 0.2f, on ? 0.22f : 0.1f);          // 흐린 위험 구역
            w.thread.color = new Color(1f, 1f, 1f, on ? 0.95f : 0.55f);        // 반짝이는 거미줄
            if (w.t > 0f) continue;

            if (w.vertical)
            {
                // 거미가 줄을 타고 위에서 쭉 내려옴 (UpdatePlaying 에서 내려옴 -> 매달림 -> 올라감)
                var o = NewObstacle(BugKind.ChargerDown, chargerSize);
                o.speed = chargerSpeed;
                o.phase = 0;
                o.targetY = w.y;
                o.tr.position = new Vector3(w.x, halfH + o.half + 0.2f, 0f);
                o.origin = new Vector2(w.x, halfH + 1f);
                if (o.thread == null) o.thread = NewThread();
                o.thread.color = new Color(1f, 1f, 1f, 0.85f);
                o.thread.gameObject.SetActive(true);
                PlaceThread(o.thread, o.origin, o.tr.position);
            }
            else
            {
                // 지렁이가 옆에서 꿈틀거리며 지나감
                var o = NewObstacle(BugKind.Charger, wormSize);
                o.speed = chargerSpeed * w.dir;
                o.tr.position = new Vector3(-w.dir * (halfW + o.half + 0.2f), w.y, 0f);
            }
            RecycleWarning(i);
        }
    }

    void RecycleWarning(int index)
    {
        var w = warnings[index];
        warnings.RemoveAt(index);
        w.sr.gameObject.SetActive(false);
        w.thread.gameObject.SetActive(false);
        warningPool.Push(w);
    }

    // 거미줄 한 가닥 (가늘고 하얀 선)
    SpriteRenderer NewThread()
    {
        var go = new GameObject("SpiderThread");
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = whiteSprite;
        sr.sortingOrder = -1;
        go.SetActive(false);
        return sr;
    }

    // a 에서 b 까지 이어지는 선으로 배치
    void PlaceThread(SpriteRenderer sr, Vector2 a, Vector2 b)
    {
        Vector2 d = b - a;
        float spriteSize = sr.sprite.bounds.size.x;
        sr.transform.position = (Vector3)((a + b) * 0.5f);
        sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        sr.transform.localScale = new Vector3(d.magnitude / spriteSize, 0.045f / spriteSize, 1f);
    }

    void Recycle(int index)
    {
        var o = obstacles[index];
        obstacles.RemoveAt(index);
        o.tr.gameObject.SetActive(false);
        if (o.thread != null) o.thread.gameObject.SetActive(false);
        pool.Push(o);
    }

    void ClearObstacles()
    {
        for (int i = obstacles.Count - 1; i >= 0; i--) Recycle(i);
    }

    // 장애물 + 아이템 + 꽃잎 전부 정리
    void ClearField()
    {
        ClearObstacles();
        for (int i = warnings.Count - 1; i >= 0; i--) RecycleWarning(i);
        for (int i = items.Count - 1; i >= 0; i--) RecycleItem(i);
        for (int i = bullets.Count - 1; i >= 0; i--) RecycleBullet(i);
        for (int i = rollers.Count - 1; i >= 0; i--) RecycleRoller(i);
        for (int i = bees.Count - 1; i >= 0; i--) RecycleBee(i);
        orbitTimer = 0f;
        shotTimer = 0f;
        speedTimer = 0f;
        foreach (var p in orbitPetals) p.gameObject.SetActive(false);
        if (speedSeeds != null) foreach (var sd in speedSeeds) sd.gameObject.SetActive(false);
        ClearSquash();
        ClearLeafPicks();
    }

    // ================================================================= 꽃 아이템
    void UpdateItems(float dt)
    {
        itemTimer -= dt;
        if (itemTimer <= 0f)
        {
            SpawnItem();
            itemTimer = NextItemInterval();
        }

        Vector2 pc = player.position;
        float pickR = playerSize * 0.5f + itemSize * 0.4f;
        for (int i = items.Count - 1; i >= 0; i--)
        {
            var it = items[i];
            it.t += dt;
            Vector3 p = it.tr.position;
            p.y -= itemFallSpeed * dt;
            p.x = it.baseX + Mathf.Sin(it.t * 2f) * 0.4f; // 살랑살랑
            it.tr.position = p;
            // 꽃·콩벌레는 빙글빙글, 꿀벌·민들레는 기우뚱 (뒤집혀 보이지 않게)
            bool spin = it.type == ItemType.Orbit || it.type == ItemType.Shot || it.type == ItemType.Roll;
            it.tr.rotation = Quaternion.Euler(0f, 0f, spin ? it.t * 60f : Mathf.Sin(it.t * 3f) * 15f);

            if (((Vector2)p - pc).sqrMagnitude < pickR * pickR)
            {
                sound.Play(BugsSound.Sfx.Item);
                if (it.type == ItemType.Orbit) orbitTimer = OrbitDurNow();          // 강화 반영
                else if (it.type == ItemType.Shot) { shotTimer = ShotDurNow(); shotFireTimer = 0f; }
                else if (it.type == ItemType.Speed) { speedTimer = SpeedDurNow(); sound.Play(BugsSound.Sfx.Puff); }
                else if (it.type == ItemType.Bee) LaunchBee();
                else LaunchRollers();
                RecycleItem(i);
                continue;
            }
            if (p.y < -halfH - itemSize) RecycleItem(i);
        }
    }

    // 5~10초 중 랜덤. 점수가 오를수록 조금씩 짧아짐
    float NextItemInterval()
    {
        float scale = Mathf.Max(itemMinScale, 1f - score / 100f * itemShrinkPer100);
        return Random.Range(itemIntervalMin, itemIntervalMax) * scale;
    }

    // 완전 랜덤이면 같은 아이템이 연달아 나올 수 있어서,
    // 5종을 한 번씩 넣은 주머니를 섞어서 하나씩 꺼냄 (5개마다 5종이 꼭 한 번씩 나옴)
    ItemType NextItemType()
    {
        if (itemBag.Count == 0)
        {
            itemBag.Add(ItemType.Orbit);
            itemBag.Add(ItemType.Shot);
            itemBag.Add(ItemType.Roll);
            itemBag.Add(ItemType.Speed);
            itemBag.Add(ItemType.Bee);
            for (int i = itemBag.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                var tmp = itemBag[i]; itemBag[i] = itemBag[j]; itemBag[j] = tmp;
            }
        }
        var t = itemBag[itemBag.Count - 1];
        itemBag.RemoveAt(itemBag.Count - 1);
        return t;
    }

    void SpawnItem()
    {
        Item it;
        if (itemPool.Count > 0) it = itemPool.Pop();
        else
        {
            var go = new GameObject("Item");
            it = new Item { tr = go.transform, sr = go.AddComponent<SpriteRenderer>() };
            it.sr.sortingOrder = 5;
        }
        it.type = NextItemType();
        it.sr.sprite = it.type == ItemType.Orbit ? itemOrbitSprite
                     : it.type == ItemType.Shot ? itemShotSprite
                     : it.type == ItemType.Speed ? dandelionSprite
                     : it.type == ItemType.Bee ? beeFrames[0]
                     : pillbugSprite;
        float spriteSize = Mathf.Max(it.sr.sprite.bounds.size.x, it.sr.sprite.bounds.size.y);
        it.tr.localScale = Vector3.one * (itemSize / spriteSize);
        float margin = itemSize * 0.5f + 0.4f;
        it.baseX = Random.Range(-halfW + margin, halfW - margin);
        it.t = 0f;
        it.tr.position = new Vector3(it.baseX, halfH + itemSize, 0f);
        it.tr.gameObject.SetActive(true);
        items.Add(it);
    }

    void RecycleItem(int index)
    {
        var it = items[index];
        items.RemoveAt(index);
        it.tr.gameObject.SetActive(false);
        itemPool.Push(it);
    }

    // ================================================================= 꽃잎
    void UpdatePetals(float dt)
    {
        // 분홍 꽃 : 플레이어 주위를 도는 꽃잎
        if (orbitTimer > 0f)
        {
            orbitTimer -= dt;
            orbitAngle += orbitSpeed * dt;
        }
        bool orbitOn = orbitTimer > 0f;
        // 등장 : 톡 튀어나오듯 커짐 / 퇴장 : 마지막 0.5초 동안 작아지며 투명해짐
        float since = OrbitDurNow() - orbitTimer;
        float appear = EaseOutBack(Mathf.Clamp01(since / 0.3f));
        float fade = Mathf.Clamp01(orbitTimer / 0.5f);
        float k01 = appear * Mathf.Lerp(0.5f, 1f, fade);
        float petalScale = petalSize * 1.45f / petalSprite.bounds.size.y; // 보이는 꽃잎은 판정보다 살짝 크게
        for (int i = 0; i < orbitPetals.Length; i++)
        {
            var sr = orbitPetals[i];
            sr.gameObject.SetActive(orbitOn);
            if (!orbitOn) continue;
            float a = orbitAngle + 360f / orbitPetals.Length * i;
            float rad = a * Mathf.Deg2Rad;
            Vector3 pos = player.position + new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f) * orbitRadius * Mathf.Lerp(0.4f, 1f, appear);
            sr.transform.position = pos;
            // 꽃잎 끝이 바깥을 향하고, 살랑살랑 흔들림
            sr.transform.rotation = Quaternion.Euler(0f, 0f, a - 90f + Mathf.Sin(Time.time * 10f + i) * 12f);
            sr.transform.localScale = Vector3.one * petalScale * k01;
            sr.color = new Color(1f, 1f, 1f, fade);
        }

        // 보라 꽃 : 3갈래로 날아가는 꽃잎
        if (shotTimer > 0f)
        {
            shotTimer -= dt;
            shotFireTimer -= dt;
            if (shotFireTimer <= 0f)
            {
                for (int k = -1; k <= 1; k++) FireBullet(90f + k * shotSpreadAngle);
                shotFireTimer = shotInterval;
            }
        }

        for (int i = bullets.Count - 1; i >= 0; i--)
        {
            var b = bullets[i];
            b.t += dt;
            Vector3 p = b.tr.position + (Vector3)(b.vel * dt);
            b.tr.position = p;
            // 날아가면서 살짝 비틀거림
            float ang = Mathf.Atan2(b.vel.y, b.vel.x) * Mathf.Rad2Deg - 90f + Mathf.Sin(b.t * 25f) * 10f;
            b.tr.rotation = Quaternion.Euler(0f, 0f, ang);
            if (p.y > halfH + 1f || p.y < -halfH - 1f || Mathf.Abs(p.x) > halfW + 1f) RecycleBullet(i);
        }

        UpdateRollers(dt);
        UpdateBees(dt);
        UpdateSpeedSeeds(dt);
    }

    // ================================================================= 꿀벌 친구
    // 화면 아래(무당벌레 x)에서 나와 천천히 위로 날아감. 무당벌레 쪽으로 살짝 따라가며 닿는 벌레를 전부 처치
    void LaunchBee()
    {
        sound.Play(BugsSound.Sfx.Bee);
        BeeBuddy b;
        if (beePool.Count > 0) b = beePool.Pop();
        else
        {
            var go = new GameObject("BeeBuddy");
            b = new BeeBuddy { tr = go.transform, sr = go.AddComponent<SpriteRenderer>() };
            b.sr.sortingOrder = 11; // 벌레 위, 콩벌레·꽃잎 아래
        }
        b.sr.sprite = beeFrames[0];
        b.t = 0f;
        b.tr.position = new Vector3(player.position.x, -halfH - beeSize * 0.5f, 0f);
        b.tr.rotation = Quaternion.identity;
        b.tr.gameObject.SetActive(true);
        bees.Add(b);
        UpdateBeeScale(b);
    }

    void UpdateBeeScale(BeeBuddy b)
    {
        float spriteSize = Mathf.Max(b.sr.sprite.bounds.size.x, b.sr.sprite.bounds.size.y);
        float pop = EaseOutBack(Mathf.Clamp01(b.t / 0.35f)); // 톡 커지며 등장
        b.tr.localScale = Vector3.one * (beeSize / spriteSize) * Mathf.Lerp(0.6f, 1f, pop);
    }

    void UpdateBees(float dt)
    {
        for (int i = bees.Count - 1; i >= 0; i--)
        {
            var b = bees[i];
            b.t += dt;
            Vector3 p = b.tr.position;
            p.y += BeeSpeedNow() * dt; // 강화할수록 천천히
            if (beeFollow > 0f) p.x = Mathf.MoveTowards(p.x, player.position.x, beeFollow * dt); // 기본은 일직선
            float lim = halfW - beeSize * 0.35f;
            p.x = Mathf.Clamp(p.x, -lim, lim);
            b.tr.position = p;
            // 날갯짓 (빠르게 파닥) + 살짝 좌우로 기우뚱
            b.sr.sprite = beeFrames[BugsArt.WalkCycle[(int)(b.t * 24f) % 4]];
            b.tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(b.t * 3f) * 6f);
            UpdateBeeScale(b);
            if (p.y > halfH + beeSize) RecycleBee(i);
        }
    }

    void RecycleBee(int index)
    {
        var b = bees[index];
        bees.RemoveAt(index);
        b.tr.gameObject.SetActive(false);
        beePool.Push(b);
    }

    // 꿀벌 몸에 닿았는지 (쇠똥구리 포함 모든 벌레)
    bool BeeHits(Vector2 pos, float half)
    {
        foreach (var b in bees)
        {
            float r = beeKillRadius + half * 0.5f;
            if (((Vector2)b.tr.position - pos).sqrMagnitude < r * r) return true;
        }
        return false;
    }

    // 날아가는 꽃잎이 똥공에 맞으면 막혀서 사라짐
    void BlockBullets(Vector2 ball, float r)
    {
        float br = petalSize * 0.45f;
        for (int j = bullets.Count - 1; j >= 0; j--)
        {
            float rr = r + br;
            if (((Vector2)bullets[j].tr.position - ball).sqrMagnitude < rr * rr) RecycleBullet(j);
        }
    }

    // ================================================================= 민들레 : 빨라진 동안 등에 씨앗 3개가 나풀거림
    void UpdateSpeedSeeds(float dt)
    {
        if (speedTimer > 0f) speedTimer -= dt;
        bool on = speedTimer > 0f;
        // 마지막 0.8초는 깜빡이며 곧 끝난다고 알려 줌
        bool visible = on && (speedTimer > 0.8f || Mathf.Repeat(speedTimer, 0.2f) > 0.1f);
        for (int i = 0; i < speedSeeds.Length; i++)
        {
            var sr = speedSeeds[i];
            sr.gameObject.SetActive(on);
            if (!on) continue;
            sr.enabled = visible;
            // 꼬리 쪽에 부채꼴로 (플레이어 그림 기준 : 아래가 꼬리), 바람에 살랑
            float side = i - 1f;
            float sway = Mathf.Sin(Time.time * 9f + i * 1.7f) * 10f;
            sr.transform.localPosition = new Vector3(side * 0.22f, -0.42f - (1f - Mathf.Abs(side)) * 0.08f, 0f);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, 180f + side * 28f + sway);
        }
    }

    // ================================================================= 콩벌레
    void LaunchRollers()
    {
        sound.Play(BugsSound.Sfx.Roll);
        int n = rollCount >= 4 ? 4 : 2;
        for (int i = 0; i < n; i++)
        {
            float angle = 45f + 90f * i; // 45, 135, (225, 315)
            Roller r;
            if (rollerPool.Count > 0) r = rollerPool.Pop();
            else
            {
                var go = new GameObject("Pillbug");
                r = new Roller { tr = go.transform, sr = go.AddComponent<SpriteRenderer>() };
                r.sr.sprite = pillbugSprite;
                r.sr.sortingOrder = 12;
                float spriteSize = Mathf.Max(r.sr.sprite.bounds.size.x, r.sr.sprite.bounds.size.y);
                go.transform.localScale = Vector3.one * (rollSize / spriteSize);
            }
            float rad = angle * Mathf.Deg2Rad;
            r.vel = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * rollSpeed;
            r.t = RollDurNow();
            r.sr.enabled = true;
            r.tr.position = player.position;
            r.tr.gameObject.SetActive(true);
            rollers.Add(r);
        }
    }

    void UpdateRollers(float dt)
    {
        float rad = rollSize * 0.5f;
        float minX = -halfW + rad, maxX = halfW - rad;
        float minY = -halfH + rad, maxY = halfH - HudTop - rad;
        for (int i = rollers.Count - 1; i >= 0; i--)
        {
            var r = rollers[i];
            r.t -= dt;
            if (r.t <= 0f) { RecycleRoller(i); continue; }

            Vector3 p = r.tr.position + (Vector3)(r.vel * dt);
            // 벽에 닿으면 튕김
            if (p.x < minX) { p.x = minX; r.vel.x = Mathf.Abs(r.vel.x); }
            if (p.x > maxX) { p.x = maxX; r.vel.x = -Mathf.Abs(r.vel.x); }
            if (p.y < minY) { p.y = minY; r.vel.y = Mathf.Abs(r.vel.y); }
            if (p.y > maxY) { p.y = maxY; r.vel.y = -Mathf.Abs(r.vel.y); }
            r.tr.position = p;
            // 굴러가는 방향으로 회전
            r.tr.Rotate(0f, 0f, -Mathf.Sign(r.vel.x) * rollSpeed / rad * Mathf.Rad2Deg * dt);
            r.sr.enabled = r.t > 0.6f || Mathf.Repeat(r.t, 0.2f) > 0.1f; // 끝나기 직전 깜빡임
        }
    }

    void RecycleRoller(int index)
    {
        var r = rollers[index];
        rollers.RemoveAt(index);
        r.tr.gameObject.SetActive(false);
        rollerPool.Push(r);
    }

    void FireBullet(float angleDeg)
    {
        Bullet b;
        if (bulletPool.Count > 0) b = bulletPool.Pop();
        else
        {
            var sr = NewPetal("ShotPetal", shotPetalSprite);
            sr.transform.localScale *= 1.15f;
            b = new Bullet { tr = sr.transform };
        }
        float rad = angleDeg * Mathf.Deg2Rad;
        Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        b.vel = dir * shotSpeed;
        b.t = Random.value; // 비틀거림 박자가 서로 다르게
        b.tr.position = player.position + (Vector3)(dir * 0.3f);
        b.tr.rotation = Quaternion.Euler(0f, 0f, angleDeg - 90f);
        b.tr.gameObject.SetActive(true);
        bullets.Add(b);
    }

    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    void RecycleBullet(int index)
    {
        var b = bullets[index];
        bullets.RemoveAt(index);
        b.tr.gameObject.SetActive(false);
        bulletPool.Push(b);
    }

    // 꽃잎이 장애물에 닿았는지 (날아가는 꽃잎은 맞으면 사라짐)
    bool PetalHits(Vector2 boxPos, float half)
    {
        float r = petalSize * 0.45f;
        if (orbitTimer > 0f)
            foreach (var p in orbitPetals)
                if (CircleHitsBox(p.transform.position, r * 1.3f, boxPos, half)) return true; // 회전 꽃잎은 크게 그려지므로 판정도 맞춤

        float rr = rollSize * 0.45f;
        foreach (var roller in rollers)
            if (CircleHitsBox(roller.tr.position, rr, boxPos, half)) return true;

        for (int j = bullets.Count - 1; j >= 0; j--)
        {
            if (CircleHitsBox(bullets[j].tr.position, r, boxPos, half))
            {
                RecycleBullet(j);
                return true;
            }
        }
        return false;
    }

    // ================================================================= 실드 (Click = 쾅 / Hold = 무적)
    // 버튼(또는 스페이스바)을 누르는 순간 무적이 켜짐.
    //  - 짧게 톡 (shieldTapTime 초 안에 뗌) = 방패 쾅! 주변 벌레를 한 번에 날려버림 (Click)
    //  - 꾹 누르기 = 누르고 있는 동안 무적, 최대 shieldMaxEnergy 초 (Hold)
    // 어느 쪽이든 끝나면 shieldCooldown 초 동안 못 씀 -> 쿨타임이 끝나면 게이지가 다시 꽉 참.
    // 쿨타임이 끝났을 때 아직 누르고 있으면 한 번 뗐다가 다시 눌러야 켜짐 (실수로 바로 켜지는 것 방지)
    void UpdateShield(float dt)
    {
        bool want = (shieldHold != null && shieldHold.IsHeld) || KeyboardShieldHeld();
        if (!want) shieldNeedRelease = false;

        if (shieldCdTimer > 0f)
        {
            shieldCdTimer -= dt;
            if (shieldCdTimer <= 0f) { shieldCdTimer = 0f; shieldEnergy = shieldMaxEnergy; }
        }

        if (shieldOn)
        {
            shieldPressT += dt;
            shieldEnergy -= dt;
            if (!want)
            {
                if (shieldPressT < shieldTapTime) Slam(); // 짧게 톡 = 쾅
                EndShield();
            }
            else if (shieldEnergy <= 0f) EndShield(); // 꾹 누르다가 다 씀
        }
        else if (want && !shieldNeedRelease && shieldCdTimer <= 0f)
        {
            shieldOn = true;
            shieldPressT = 0f;
            sound.Play(BugsSound.Sfx.Shield);
        }

        shieldSr.gameObject.SetActive(shieldOn);
        // 게이지가 거의 바닥나면 깜빡임
        shieldSr.enabled = !shieldOn || shieldEnergy > 0.5f || Mathf.Repeat(shieldEnergy, 0.16f) > 0.08f;
    }

    void EndShield()
    {
        shieldOn = false;
        shieldEnergy = 0f;
        shieldCdTimer = shieldCooldown;
        shieldNeedRelease = true;
    }

    // 방패 쾅! : 플레이어 주변 slamRadius 안의 벌레를 전부 날려버림 + 퍼지는 충격파
    void Slam()
    {
        Vector2 pc = player.position;
        int kills = 0;
        for (int i = obstacles.Count - 1; i >= 0; i--)
        {
            var o = obstacles[i];
            float r = slamRadius + o.half * 0.4f;
            if (((Vector2)o.tr.position - pc).sqrMagnitude < r * r)
            {
                SpawnSquash(o);
                Recycle(i);
                kills++;
            }
        }
        bonusScore += kills * killBonus;
        sound.Play(BugsSound.Sfx.Slam);
        shakeTimer = Mathf.Max(shakeTimer, 0.2f);
        StartShockwave(pc);
    }

    // ---- 충격파 고리 (흙빛 고리가 퍼지며 사라짐)
    SpriteRenderer shockwave;
    float shockT;

    void StartShockwave(Vector2 pos)
    {
        if (shockwave == null)
        {
            var go = new GameObject("Shockwave");
            shockwave = go.AddComponent<SpriteRenderer>();
            shockwave.sprite = BugsArt.Bake(128, 128, BugsArt.Ring, 128f);
            shockwave.sortingOrder = 9;
        }
        shockwave.transform.position = pos;
        shockwave.gameObject.SetActive(true);
        shockT = 0f;
        UpdateShockwave(0f);
    }

    void UpdateShockwave(float dt)
    {
        if (shockwave == null || !shockwave.gameObject.activeSelf) return;
        shockT += dt;
        float k = Mathf.Clamp01(shockT / 0.35f);
        shockwave.transform.position = player.position;
        shockwave.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, slamRadius * 2.2f, 1f - (1f - k) * (1f - k));
        shockwave.color = new Color(0.98f, 0.92f, 0.75f, 0.9f * (1f - k));
        if (k >= 1f) shockwave.gameObject.SetActive(false);
    }

    // ================================================================= 처치 연출 : 납작하게 찌그러지며 사라짐
    class Squash { public SpriteRenderer sr; public Vector3 baseScale; public float t; }
    readonly List<Squash> squashes = new List<Squash>();
    readonly Stack<Squash> squashPool = new Stack<Squash>();

    void SpawnSquash(Obstacle o)
    {
        Squash s;
        if (squashPool.Count > 0) s = squashPool.Pop();
        else
        {
            var go = new GameObject("Squash");
            s = new Squash { sr = go.AddComponent<SpriteRenderer>() };
            s.sr.sortingOrder = 1;
        }
        s.sr.sprite = o.sr.sprite;
        s.sr.transform.position = o.tr.position;
        s.sr.transform.rotation = o.tr.rotation;
        s.baseScale = o.tr.localScale;
        s.t = 0f;
        s.sr.gameObject.SetActive(true);
        squashes.Add(s);
    }

    void UpdateSquash(float dt)
    {
        UpdateShockwave(dt);
        for (int i = squashes.Count - 1; i >= 0; i--)
        {
            var s = squashes[i];
            s.t += dt;
            float k = Mathf.Clamp01(s.t / 0.3f);
            // 옆으로 퍼지고 위아래로 납작해짐 (그림 기준), 색은 어두워지며 투명해짐
            s.sr.transform.localScale = new Vector3(s.baseScale.x * (1f + 0.45f * k), s.baseScale.y * (1f - 0.75f * k), 1f);
            s.sr.color = new Color(1f - 0.4f * k, 1f - 0.4f * k, 1f - 0.4f * k, 1f - k);
            if (k >= 1f)
            {
                squashes.RemoveAt(i);
                s.sr.gameObject.SetActive(false);
                squashPool.Push(s);
            }
        }
    }

    void ClearSquash()
    {
        foreach (var s in squashes) { s.sr.gameObject.SetActive(false); squashPool.Push(s); }
        squashes.Clear();
        if (shockwave != null) shockwave.gameObject.SetActive(false);
    }

    void UpdateShieldButton()
    {
        bool ready = shieldOn || shieldCdTimer <= 0f;
        if (ready)
        {
            // 파란 링 = 남은 무적 시간
            shieldGauge.fillAmount = shieldEnergy / shieldMaxEnergy;
            shieldGauge.color = new Color32(0x6F, 0xC3, 0xFF, 0xFF);
            shieldCdText.text = "";
        }
        else
        {
            // 쿨타임 중 : 회색 링이 다시 차오르고 가운데에 남은 초
            shieldGauge.fillAmount = 1f - shieldCdTimer / shieldCooldown;
            shieldGauge.color = new Color32(0xD8, 0xDE, 0xE2, 0xFF);
            shieldCdText.text = Mathf.CeilToInt(shieldCdTimer).ToString();
        }

        bool pressed = shieldHold != null && shieldHold.IsHeld;
        // 누르고 있으면 버튼이 살짝 눌려 들어감
        shieldButtonImg.rectTransform.localScale = Vector3.one * (pressed ? 0.93f : 1f);
        if (shieldOn)
        {
            // 켜져 있으면 방패가 숨 쉬듯 반짝이고 버튼이 하늘빛
            shieldButtonImg.color = Color.Lerp(Wood, new Color(0.62f, 0.86f, 1f, 1f), 0.6f);
            shieldIconImg.color = Color.white;
            shieldIconImg.rectTransform.localScale = Vector3.one * (1.06f + Mathf.Sin(Time.time * 14f) * 0.05f);
        }
        else
        {
            shieldButtonImg.color = Wood;
            // 쿨타임 중이면 방패를 흐리게
            shieldIconImg.color = ready ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.75f);
            shieldIconImg.rectTransform.localScale = Vector3.one;
        }
    }

    // PC 테스트용 키보드 입력 (구/신 Input System 모두 지원)
    static Vector2 KeyboardAxis()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var k = Keyboard.current;
        if (k == null) return Vector2.zero;
        float x = ((k.dKey.isPressed || k.rightArrowKey.isPressed) ? 1f : 0f) - ((k.aKey.isPressed || k.leftArrowKey.isPressed) ? 1f : 0f);
        float y = ((k.wKey.isPressed || k.upArrowKey.isPressed) ? 1f : 0f) - ((k.sKey.isPressed || k.downArrowKey.isPressed) ? 1f : 0f);
        return new Vector2(x, y);
#else
        return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
    }

    // ESC 또는 P : 일시정지 / 계속하기
    static bool KeyboardPausePressed()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var k = Keyboard.current;
        return k != null && (k.escapeKey.wasPressedThisFrame || k.pKey.wasPressedThisFrame);
#else
        return Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
#endif
    }

    // 스페이스바를 누르고 있는지 (실드 홀드)
    static bool KeyboardShieldHeld()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        return Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#else
        return Input.GetKey(KeyCode.Space);
#endif
    }

    // ================================================================= UI 생성
    void CreateUI()
    {
        // Assets/Resources/BugsBugs/Font.ttf (또는 .otf) 를 넣으면 그 폰트를 씀. 없으면 유니티 기본 폰트
        font = Resources.Load<Font>("BugsBugs/Font");
        customFont = font != null;
        if (font == null)
        {
#if UNITY_2022_2_OR_NEWER
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
        }

        // EventSystem (없으면 생성)
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        // Canvas : 기획서 기준 480 x 854 세로 화면
        var canvasGo = new GameObject("Canvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480, 854);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        Transform root = canvasGo.transform;

        BuildHud(root);
        BuildTitle(root);
        BuildResult(root);
        BuildPause(root);
        BuildHowTo(root);
        BuildRanking(root);
        BuildShop(root);
        BuildUpgrade(root);
        BuildNickname(root); // 랭킹 카드 위에 뜨도록 나중에 만듦
        if (isLogin) // 로그인 화면 : 로비 대신 로그인 패널을 "타이틀" 로 씀
        {
            titlePanel.SetActive(false);
            titlePanel = BuildLogin(root);
        }

        // 받아 온 폰트는 이미 굵은 글꼴이라, 유니티가 억지로 한 번 더 굵게 하면 글자가 뭉개짐 -> 굵게 끄기
        if (customFont)
            foreach (var t in canvasGo.GetComponentsInChildren<Text>(true)) t.fontStyle = FontStyle.Normal;
    }

    void BuildHud(Transform root)
    {
        hud = Stretch(NewRect("HUD", root)).gameObject;

        // 점수 (좌측 상단)
        scoreText = MakeText(hud.transform, "SCORE 0", 30, TextDark, TextAnchor.MiddleLeft);
        Place(scoreText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -14), new Vector2(300, 50));
        scoreText.fontStyle = FontStyle.Bold;
        BuildLeafHud(hud.transform); // 점수 아래 이번 판에 주운 잎사귀

        // 레벨 업 알림 (화면 위쪽 가운데, 2초 뒤 사라짐)
        levelText = MakeText(hud.transform, "", 38, AccentYellow, TextAnchor.MiddleCenter);
        Place(levelText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -190), new Vector2(460, 110));
        levelText.fontStyle = FontStyle.Bold;
        AddOutline(levelText, new Color(0.25f, 0.15f, 0f, 1f), 2.5f);
        levelText.gameObject.SetActive(false);

        // 일시정지 버튼 (우측 상단). HOME 은 일시정지 화면 안에 있어서 실수로 판이 끝나지 않음
        Image unused;
        var pause = MakeChunkyButton(hud.transform, "Pause", null, iconPause, 0, new Vector2(58, 58), Wood, PauseGame, out unused);
        Place(pause, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -12), new Vector2(58, 58));

        // 사운드 켜기/끄기 (일시정지 버튼 왼쪽, 간격을 넉넉히)
        MakeSoundButton(hud.transform, new Vector2(-84, -12));

        // 조작 안내 (게임 시작 때 화면 아래쪽, 한 번 움직이면 사라짐)
        hintText = MakeText(hud.transform, "화면 아무 곳이나 끌어서 움직여요", 26, Cream, TextAnchor.MiddleCenter);
        Place(hintText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 250), new Vector2(460, 40));
        AddOutline(hintText, IconBrown, 2.5f);
        hintText.gameObject.SetActive(false);

        // 레이디버그식 드래그 조작 : 화면 전체가 터치 영역 (맨 뒤에 깔아서 버튼이 먼저 눌리게)
        if (useDragControl)
        {
            var pad = Stretch(NewRect("DragPad", hud.transform));
            pad.SetAsFirstSibling();
            pad.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            dragPad = pad.gameObject.AddComponent<DragPad>();
        }
        else
            BuildJoystick();

        // 실드 버튼 (우측 하단, Hold) : 누르고 있는 동안만 무적
        //  도톰한 나무 원형 버튼 + 큰 방패 그림 + 둘레의 파란 게이지 링(남은 양)
        var shieldRt = NewRect("ShieldButton", hud.transform);
        Place(shieldRt, new Vector2(1, 0), new Vector2(0.5f, 0.5f), new Vector2(-72, 104), new Vector2(118, 118));

        var track = NewRect("GaugeTrack", shieldRt); // 게이지 바탕 (어두운 고리)
        Stretch(track);
        var trackImg = track.gameObject.AddComponent<Image>();
        trackImg.sprite = ringSprite;
        trackImg.color = new Color(0f, 0f, 0f, 0.3f);
        trackImg.raycastTarget = false;

        var ring = NewRect("Gauge", shieldRt);       // 남은 게이지 (파란 고리, 위에서부터 줄어듦)
        Stretch(ring);
        shieldGauge = ring.gameObject.AddComponent<Image>();
        shieldGauge.sprite = ringSprite;
        shieldGauge.type = Image.Type.Filled;
        shieldGauge.fillMethod = Image.FillMethod.Radial360;
        shieldGauge.fillOrigin = (int)Image.Origin360.Top;
        shieldGauge.fillClockwise = false;
        shieldGauge.color = new Color32(0x6F, 0xC3, 0xFF, 0xFF);
        shieldGauge.raycastTarget = false;

        var body = NewRect("Body", shieldRt);          // 누르는 부분 (나무 원형 버튼)
        Place(body, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(94, 94));
        shieldButtonImg = body.gameObject.AddComponent<Image>();
        shieldButtonImg.sprite = chunkyCircleSprite;
        shieldButtonImg.color = Wood;
        shieldHold = body.gameObject.AddComponent<HoldButton>();

        var icon = NewRect("ShieldIcon", body);
        Place(icon, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(66, 66));
        shieldIconImg = icon.gameObject.AddComponent<Image>();
        shieldIconImg.sprite = shieldIcon;
        shieldIconImg.raycastTarget = false;

        // 쿨타임 숫자 (방패 위에 크게)
        shieldCdText = MakeText(body, "", 36, Color.white, TextAnchor.MiddleCenter);
        Stretch(shieldCdText.rectTransform);
        shieldCdText.rectTransform.offsetMin = new Vector2(0f, 6f);
        AddOutline(shieldCdText, IconBrown, 2.5f);

        // 조작 안내 : 톡 = 쾅 / 꾹 = 무적 (버튼 바로 아래 작게)
        var how = MakeText(shieldRt, "톡 쾅 / 꾹 무적", 15, Cream, TextAnchor.MiddleCenter);
        Place(how.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(160, 22));
        AddOutline(how, IconBrown, 1.5f);
    }

    // 가상 조이스틱 (useDragControl = false 일 때)
    void BuildJoystick()
    {
        // 조이스틱 터치 영역 : 화면 전체 (투명). 어디를 눌러도 조이스틱이 그 자리로 옴 (다이내믹 조이스틱)
        // HUD 맨 뒤에 깔아서 HOME / SHIELD 버튼이 먼저 눌리게 함
        var zone = NewRect("JoystickZone", hud.transform);
        zone.SetAsFirstSibling();
        zone.anchorMin = Vector2.zero;
        zone.anchorMax = Vector2.one;
        zone.pivot = Vector2.zero;
        zone.offsetMin = Vector2.zero;
        zone.offsetMax = Vector2.zero;
        zone.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);

        // 조이스틱 그림 : 평소엔 좌측 하단에 흐리게, 누르면 그 자리로 와서 진해지고 손가락을 따라감.
        // 손을 떼면 기본 위치로 돌아감 (모바일 게임에서 흔히 쓰는 다이내믹 조이스틱)
        var stickBase = NewRect("Joystick", zone);
        Place(stickBase, new Vector2(0, 0), new Vector2(0.5f, 0.5f), new Vector2(90, 105), new Vector2(130, 130));
        var baseImg = stickBase.gameObject.AddComponent<Image>();
        baseImg.sprite = uiCircle;
        baseImg.color = new Color(1f, 1f, 1f, 0.4f);
        baseImg.raycastTarget = false;
        var knob = NewRect("Knob", stickBase);
        Place(knob, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56, 56));
        var knobImg = knob.gameObject.AddComponent<Image>();
        knobImg.sprite = uiCircle;
        knobImg.color = new Color(0.45f, 0.5f, 0.55f, 0.85f);
        knobImg.raycastTarget = false;
        joystick = zone.gameObject.AddComponent<VirtualJoystick>();
        joystick.stickBase = stickBase;
        joystick.knob = knob;
        joystick.radius = 42f;
        joystick.followFinger = true;
        joystick.hideWhenIdle = true;
        joystick.activeAlpha = 0f;    // 누르고 있어도 안 보이게 (조작은 그대로 됨). 보이게 하려면 1
        joystick.ResetStick(); // 처음부터 숨긴 상태로
    }

    void BuildTitle(Transform root)
    {
        var panel = Stretch(NewRect("TitlePanel", root));
        titlePanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.1f, 0.07f, 0.03f, 0.12f); // 아주 옅은 그늘 (밝은 맵이 탁해 보이지 않게)
        bg.raycastTarget = false;

        // 걷는 무당벌레 (로고 위)
        var bug = NewRect("TitleLadybug", panel);
        Place(bug, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 270), new Vector2(130, 130));
        titleBug = bug.gameObject.AddComponent<Image>();
        titleBug.sprite = playerFrames[0];
        titleBug.raycastTarget = false;

        // 로고
        var title = MakeText(panel, "BugsBugs", 88, AccentYellow, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 150), new Vector2(460, 120));
        AddOutline(title, new Color(0.25f, 0.15f, 0f, 1f), 4f);

        // 최고 점수 : 나무 팻말
        var plank = NewRect("BestPlank", panel);
        Place(plank, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 55), new Vector2(230, 56));
        var plankImg = plank.gameObject.AddComponent<Image>();
        plankImg.sprite = chunkySprite;
        plankImg.type = Image.Type.Sliced;
        plankImg.pixelsPerUnitMultiplier = 100f / 56f;
        plankImg.color = Wood;
        plankImg.raycastTarget = false;
        titleBestText = MakeText(plank, "BEST 0", 26, Cream, TextAnchor.MiddleCenter);
        Stretch(titleBestText.rectTransform);
        titleBestText.rectTransform.offsetMin = new Vector2(0f, 4f);
        AddOutline(titleBestText, IconBrown, 2f);
        BuildLeafTitle(panel); // 팻말 아래 가진 잎사귀

        // 시작 = 큰 초록 PLAY 버튼 하나 (화면 아무 데나 눌러 시작하던 것 대신 → 메뉴를 누르려다 판이 시작되지 않음)
        // 처음 하는 사람이면 조작 안내부터
        Image unused;
        titlePlayButton = MakeChunkyButton(panel, "Play", "PLAY", iconPlay, 40, new Vector2(260, 88), LeafGreen, OnTitleTap, out unused);
        Place(titlePlayButton, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -80), new Vector2(260, 88));

        // 아래 메뉴 : 같은 크기·같은 나무색 3개 한 줄 (PLAY 만 눈에 띄게)
        // HOW TO PLAY 은 처음 한 판 전에 자동으로 나오므로 위쪽 작은 ? 버튼으로 옮기고, 그 자리에 강화(UPGRADE)
        string[] menuLabels = { "SHOP", "UPGRADE", "RANKING" };
        UnityEngine.Events.UnityAction[] menuActions = { ShowShop, ShowUpgrade, ShowRanking };
        for (int i = 0; i < 3; i++)
        {
            var m = MakeChunkyButton(panel, menuLabels[i], menuLabels[i], null, 18, new Vector2(146, 62), Wood, menuActions[i], out unused);
            Place(m, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 154f, 105), new Vector2(146, 62));
            if (menuLabels[i] == "UPGRADE") AddUpgradeDot(m); // 올릴 수 있는 게 있으면 빨간 점
        }
        var help = MakeChunkyButton(panel, "Help", "?", null, 30, new Vector2(52, 52), Wood, () => ShowHowTo(false), out unused);
        Place(help, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-198, -15), new Vector2(52, 52));

        // 위 오른쪽 : 로그아웃 + 사운드
        MakeSoundButton(panel, new Vector2(-12, -12));
        var logout = MakeChunkyButton(panel, "Logout", "LOGOUT", null, 18, new Vector2(110, 52), Wood, Logout, out unused);
        Place(logout, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-80, -15), new Vector2(110, 52));

        // 위 왼쪽 : 프로필 팻말 (무당벌레 + 이름 #꼬리표). 누르면 닉네임 바꾸기
        var profile = MakeChunkyButton(panel, "Profile", null, null, 0, new Vector2(210, 52), Wood, ShowNickname, out unused);
        Place(profile, new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -15), new Vector2(210, 52));
        var face = NewRect("Face", profile);
        Place(face, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(27, 2), new Vector2(36, 36));
        var faceImg = face.gameObject.AddComponent<Image>();
        faceImg.sprite = playerFrames[0];
        heroImages.Add(faceImg);
        faceImg.raycastTarget = false;
        var who = MakeText(profile, NameWithTag(Leaderboard.DisplayName, AuthManager.Uid), 19, Cream, TextAnchor.MiddleLeft);
        Place(who.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(50, 3), new Vector2(150, 40));
        who.horizontalOverflow = HorizontalWrapMode.Wrap; // 이름이 길면 글자를 줄여 팻말 안에
        who.verticalOverflow = VerticalWrapMode.Truncate;
        who.resizeTextForBestFit = true;
        who.resizeTextMinSize = 11;
        who.resizeTextMaxSize = 19;
        AddOutline(who, IconBrown, 1.5f);
        titleNameText = who;

        // 버전 (발표 자료의 버전과 같게 유지, 왼쪽 아래 작게)
        var ver = MakeText(panel, GameVersion, 20, Cream, TextAnchor.MiddleLeft);
        Place(ver.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(16, 12), new Vector2(160, 28));
        AddOutline(ver, IconBrown, 1.5f);
    }

    // ================================================================= 로그인 화면 (Login 씬)
    // 로비와 같은 숲 바닥 + 걷는 무당벌레 + 노란 로고, 아래에 닉네임 칸과 START 버튼 (누르면 게스트 로그인).
    // 로그인 자체는 강의 코드 AuthManager.GuestLogin() 이 그대로 함 (상태 글자도 AuthManager 의 statusText 를 따라 보여 줌)
    GameObject BuildLogin(Transform root)
    {
        var panel = Stretch(NewRect("LoginPanel", root));
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.3f);

        var bug = NewRect("LoginLadybug", panel);
        Place(bug, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 270), new Vector2(130, 130));
        titleBug = bug.gameObject.AddComponent<Image>();
        titleBug.sprite = playerFrames[0];
        titleBug.raycastTarget = false;

        var title = MakeText(panel, "BugsBugs", 88, AccentYellow, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 150), new Vector2(460, 120));
        AddOutline(title, new Color(0.25f, 0.15f, 0f, 1f), 4f);

        // 닉네임 입력 칸 + START (닉네임을 넣어야 눌림). 전에 정한 닉네임이 있으면 미리 채움
        loginNickInput = MakeNickInput(panel, new Vector2(0.5f, 0.5f), new Vector2(0, -35));
        loginNickInput.text = Leaderboard.Nickname;
        Image unused;
        var btn = MakeChunkyButton(panel, "Start", "START", iconPlay, 30, new Vector2(250, 70), LeafGreen, OnLoginButton, out unused);
        Place(btn, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -115), new Vector2(250, 70));
        loginButton = btn.GetComponent<Button>();

        // 상태 (닉네임 안내 / 로그인 중... / 오류)
        loginStatusText = MakeText(panel, "", 22, Cream, TextAnchor.MiddleCenter);
        Place(loginStatusText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -180), new Vector2(460, 40));
        AddOutline(loginStatusText, IconBrown, 2f);

        MakeSoundButton(panel, new Vector2(-12, -12));

        var ver = MakeText(panel, GameVersion, 20, Cream, TextAnchor.MiddleLeft);
        Place(ver.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(16, 12), new Vector2(160, 28));
        AddOutline(ver, IconBrown, 1.5f);

        return panel.gameObject;
    }

    void OnLoginButton()
    {
        if (auth == null) { Debug.LogWarning("AuthManager 가 없음"); return; }
        if (Leaderboard.CleanNickname(loginNickInput.text) == "") return;
        Leaderboard.SetNickname(loginNickInput.text); // 기기에 저장 → Game 씬에 들어가면 서버 기록 이름도 맞춤
        sound.Play(BugsSound.Sfx.Start);
        auth.GuestLogin();                            // 실제 로그인은 강의 코드 그대로 (Firebase 익명 로그인)
    }

    // AuthManager 의 상태 글자를 따라 보여 주고, 로그인 중이거나 닉네임이 비어 있으면 버튼을 막음
    void UpdateLogin()
    {
        string s = authStatus != null ? authStatus.text : "";
        if (s == "Login") s = "";                        // 씬에 처음 적혀 있던 글자
        bool busy = s.StartsWith("로그인 중");
        if (busy) s = "로그인 중" + new string('.', 1 + (int)(Time.unscaledTime * 3f) % 3);
        bool hasNick = Leaderboard.CleanNickname(loginNickInput.text) != "";
        if (s == "" && !hasNick) s = "닉네임을 입력하고 시작하세요";
        if (loginStatusText.text != s) loginStatusText.text = s;
        bool canStart = !busy && hasNick;
        if (loginButton != null && loginButton.interactable != canStart) loginButton.interactable = canStart;
        if (loginNickInput.interactable == busy) loginNickInput.interactable = !busy;
    }

    // 빌드를 새로 올릴 때마다 올려 주면, 폰 화면에서 최신 빌드인지 바로 확인 가능
    const string GameVersion = "v1.1";

    // ================================================================= 조작 안내 (How to Play)
    // 로비 PLAY 버튼 : 처음 하는 사람이면 조작 안내부터, 본 적 있으면 바로 시작
    void OnTitleTap()
    {
        if (PlayerPrefs.GetInt("BugsBugs_Tutorial", 0) == 0) ShowHowTo(true);
        else StartGame();
    }

    void ShowHowTo(bool startsGame)
    {
        howToStartsGame = startsGame;
        howToButtonLabel.text = startsGame ? "START" : "OK";
        howToPanel.SetActive(true);
    }

    void CloseHowTo()
    {
        howToPanel.SetActive(false);
        PlayerPrefs.SetInt("BugsBugs_Tutorial", 1); // 한 번 봤으면 다음부터는 바로 시작
        PlayerPrefs.Save();
        if (howToStartsGame) StartGame();
    }

    // 나뭇잎 카드에 그림 + 한 줄 설명 4가지 + 확인 버튼
    void BuildHowTo(Transform root)
    {
        var panel = Stretch(NewRect("HowToPanel", root));
        howToPanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.6f);

        var card = NewRect("LeafCard", panel);
        Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(430, 620));
        card.gameObject.AddComponent<Image>().sprite = leafSprite;

        var title = MakeText(card, "HOW TO PLAY", 42, AccentYellow, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -100), new Vector2(400, 56));
        AddOutline(title, new Color(0.25f, 0.15f, 0f, 1f), 3f);

        // 줄마다 : 왼쪽 그림 (작은 글자 꼬리표) + 오른쪽 설명
        HowToRow(card, -175, new[] { playerFrames[0] }, "끌기", "화면 아무 곳이나 끌어서\n무당벌레를 움직여요");
        HowToRow(card, -255, new[] { shieldIcon }, "톡", "방패를 톡! 누르면\n주변 벌레를 쾅 날려요");
        HowToRow(card, -335, new[] { shieldIcon }, "꾹", "방패를 꾹 누르는 동안 무적!\n(최대 2.5초, 이후 15초 대기)");
        HowToRow(card, -415, new[] { itemOrbitSprite, pillbugSprite, beeFrames[0], dandelionSprite }, "아이템", "꽃·콩벌레·꿀벌은 벌레를 물리치고\n민들레는 잠깐 빨라져요");

        var goal = MakeText(card, "벌레를 피해 오래 버티세요!", 24, AccentYellow, TextAnchor.MiddleCenter);
        Place(goal.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -478), new Vector2(400, 36));
        AddOutline(goal, new Color(0.25f, 0.15f, 0f, 1f), 2f);

        Image unused;
        var ok = MakeChunkyButton(card, "HowToOk", "START", null, 28, new Vector2(200, 60), LeafGreen, CloseHowTo, out unused);
        Place(ok, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 75), new Vector2(200, 60));
        howToButtonLabel = ok.GetComponentInChildren<Text>();

        howToPanel.SetActive(false);
    }

    void HowToRow(Transform card, float y, Sprite[] icons, string tag, string desc)
    {
        // 그림 (여러 개면 작게 나란히)
        float iconSize = icons.Length > 3 ? 28f : icons.Length > 1 ? 34f : 54f;
        float startX = 95f - (icons.Length - 1) * iconSize * 0.5f;
        for (int i = 0; i < icons.Length; i++)
        {
            var ic = NewRect("Icon", card);
            Place(ic, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(startX + i * iconSize, y + 8f), new Vector2(iconSize, iconSize));
            var img = ic.gameObject.AddComponent<Image>();
            img.sprite = icons[i];
            img.raycastTarget = false;
        }
        // 꼬리표 (DRAG / TAP / HOLD / ITEM)
        var t = MakeText(card, tag, 17, AccentYellow, TextAnchor.MiddleCenter);
        Place(t.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(95f, y - 30f), new Vector2(90, 22));
        AddOutline(t, new Color(0.25f, 0.15f, 0f, 1f), 1.5f);
        // 설명
        var d = MakeText(card, desc, 19, Cream, TextAnchor.MiddleLeft);
        Place(d.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(150f, y), new Vector2(260, 64));
        d.lineSpacing = 1.05f;
        AddOutline(d, DeepGreen, 1.5f);
    }

    // 일시정지 화면 : 작은 나뭇잎 카드 + 계속하기 / 홈
    void BuildPause(Transform root)
    {
        var panel = Stretch(NewRect("PausePanel", root));
        pausePanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.55f);

        var card = NewRect("LeafCard", panel);
        Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(320, 396));
        card.gameObject.AddComponent<Image>().sprite = leafSprite;

        var t = MakeText(card, "PAUSED", 50, AccentYellow, TextAnchor.MiddleCenter);
        Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(300, 64));
        AddOutline(t, new Color(0.25f, 0.15f, 0f, 1f), 3f);

        Image unused;
        var resume = MakeChunkyButton(card, "Resume", "PLAY", iconPlay, 26, new Vector2(210, 60), LeafGreen, ResumeGame, out unused);
        Place(resume, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 128), new Vector2(210, 60));
        var home = MakeChunkyButton(card, "Home", "HOME", iconHome, 26, new Vector2(210, 60), Wood, GoTitle, out unused);
        Place(home, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 54), new Vector2(210, 60));

        // 로그아웃 (나뭇잎 카드 아래)
        var logout = MakeChunkyButton(panel, "Logout", "LOGOUT", null, 22, new Vector2(160, 52), Wood, Logout, out unused);
        Place(logout, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -245), new Vector2(160, 52));

        pausePanel.SetActive(false);
    }

    // ================================================================= 랭킹 (로비 RANKING 버튼)
    // 나뭇잎 카드에 1~10위 (1~3위 노랑, 내 줄은 밝게). 10위 밖이면 맨 아래 줄에 내 순위·기록
    void ShowRanking()
    {
        rankingPanel.SetActive(true);
        for (int i = 0; i <= RankRows; i++) rankRow[i].SetActive(false);
        rankingStatusText.text = "불러오는 중...";
        int req = ++rankingRequest;
        if (Leaderboard.Instance == null) { rankingStatusText.text = "랭킹을 불러오지 못했어요"; return; }
        Leaderboard.Instance.Load((top, me, myRank, error) =>
        {
            if (req != rankingRequest || rankingPanel == null || !rankingPanel.activeSelf) return; // 닫았거나 새로 연 뒤의 늦은 응답
            if (error != null) { rankingStatusText.text = "랭킹을 불러오지 못했어요"; return; }
            rankingStatusText.text = top.Count == 0 ? "아직 기록이 없어요" : "";
            for (int i = 0; i < top.Count && i < RankRows; i++)
                SetRankRow(i, (i + 1).ToString(), NameWithTag(top[i].name, top[i].uid), top[i].score, top[i].uid == AuthManager.Uid, i < 3);
            if (me != null && (myRank == 0 || myRank > RankRows))
                SetRankRow(RankRows, myRank > 0 ? myRank.ToString() : "-", NameWithTag(me.name, me.uid), me.score, true, false);
        });
    }

    // 이름 + 작고 흐린 꼬리표 (#uid 앞 4글자). 이름은 CleanNickname 으로 꺾쇠를 뺐으므로 서식 태그를 써도 안전
    // "손님 ab12cd" 같은 손님 이름은 이미 uid 가 들어 있어서 꼬리표 생략
    static string NameWithTag(string name, string uid)
    {
        string tag = Leaderboard.Tag(uid);
        if (tag == "" || name.StartsWith("손님 ")) return name;
        return name + "<size=15><color=#FFF6DCA0> " + tag + "</color></size>";
    }

    void SetRankRow(int i, string no, string name, int score, bool mine, bool podium)
    {
        rankRow[i].SetActive(true);
        rankNo[i].text = no;
        rankName[i].text = name;
        rankScore[i].text = score.ToString();
        Color c = podium ? AccentYellow : Cream;
        rankNo[i].color = c;
        rankName[i].color = c;
        rankScore[i].color = c;
        rankHighlight[i].enabled = mine;
    }

    void CloseRanking()
    {
        rankingPanel.SetActive(false);
        rankingRequest++;
    }

    void BuildRanking(Transform root)
    {
        var panel = Stretch(NewRect("RankingPanel", root));
        rankingPanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.6f);

        var card = NewRect("LeafCard", panel);
        Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(430, 640));
        card.gameObject.AddComponent<Image>().sprite = leafSprite;

        var title = MakeText(card, "RANKING", 42, AccentYellow, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -95), new Vector2(400, 56));
        AddOutline(title, new Color(0.25f, 0.15f, 0f, 1f), 3f);

        for (int i = 0; i <= RankRows; i++)
        {
            float y = i < RankRows ? -148f - i * 32f : -148f - RankRows * 32f - 12f; // 내 기록 줄은 조금 띄움
            var row = NewRect("Row" + (i + 1), card);
            Place(row, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(310, 30));
            rankRow[i] = row.gameObject;

            var hl = row.gameObject.AddComponent<Image>(); // 내 줄 강조 (밝은 띠)
            hl.sprite = chunkySprite;
            hl.type = Image.Type.Sliced;
            hl.pixelsPerUnitMultiplier = 100f / 30f;
            hl.color = new Color(1f, 0.97f, 0.86f, 0.3f);
            hl.raycastTarget = false;
            rankHighlight[i] = hl;

            rankNo[i] = MakeText(row, "", 21, Cream, TextAnchor.MiddleCenter);
            Place(rankNo[i].rectTransform, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26, 1), new Vector2(46, 30));
            AddOutline(rankNo[i], DeepGreen, 1.5f);

            rankName[i] = MakeText(row, "", 21, Cream, TextAnchor.MiddleLeft);
            Place(rankName[i].rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(56, 1), new Vector2(158, 30));
            // 이름 + 꼬리표가 길면 글자를 줄여서 점수 칸과 안 겹치게
            rankName[i].horizontalOverflow = HorizontalWrapMode.Wrap;
            rankName[i].verticalOverflow = VerticalWrapMode.Truncate;
            rankName[i].resizeTextForBestFit = true;
            rankName[i].resizeTextMinSize = 12;
            rankName[i].resizeTextMaxSize = 21;
            AddOutline(rankName[i], DeepGreen, 1.5f);

            rankScore[i] = MakeText(row, "", 21, Cream, TextAnchor.MiddleRight);
            Place(rankScore[i].rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-12, 1), new Vector2(80, 30));
            AddOutline(rankScore[i], DeepGreen, 1.5f);

            row.gameObject.SetActive(false);
        }

        rankingStatusText = MakeText(card, "", 22, Cream, TextAnchor.MiddleCenter);
        Place(rankingStatusText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -290), new Vector2(380, 36));
        AddOutline(rankingStatusText, DeepGreen, 1.5f);

        Image unused;
        var ok = MakeChunkyButton(card, "RankOk", "OK", null, 28, new Vector2(200, 60), LeafGreen, CloseRanking, out unused);
        Place(ok, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 75), new Vector2(200, 60));

        rankingPanel.SetActive(false);
    }

    // ================================================================= 상점 (더미 결제)
    // 맵 4개 (숲 무료 + 유료 3개) + 광고 제거 + 코인 100개 (소모성).
    // 결제 창·지급·서버 기록·복원은 DummyIAP 가 맡고, 게임은 이름·가격 표시, 구매 요청, 결과 처리, 산 것 적용만 함 (13강 2.17)
    void ShowShop()
    {
        DummyAnalytics.Log("shop_open"); // 14강: 상점까지 오는가 (구매 퍼널)
        foreach (var r in shopRows)
            if (r.map != null && r.thumb.texture == null) r.thumb.texture = GroundSprite(r.map).texture; // 처음 열 때 맵 그림을 그림
        shopStatusText.text = "";
        if (!DummyIAP.IsReady && Time.unscaledTime - iapInitTime >= IapTimeout) StartIapInit(); // 전에 실패했으면 다시 시도
        RefreshShop();
        shopPanel.SetActive(true);
    }

    void RefreshShop()
    {
        bool ready = DummyIAP.IsReady;   // 초기화(서버에서 코인·보유 상품 읽기)가 끝나야 버튼을 엶
        string selected = SelectedMap().id;
        foreach (var r in shopRows)
        {
            var p = DummyIAP.GetProduct(r.product ?? "");
            string price = p != null ? p.price : "-";                    // 가격은 코드에 적지 않고 모듈에서 받음
            if (r.coinText != null) r.coinText.text = ready ? "가진 코인 " + DummyIAP.Coins + "개" : "불러오는 중";
            bool consumable = p != null && p.type == ProductType.Consumable;
            bool owned = !consumable && Owns(r.product);
            string text; Color col; bool clickable;
            if (!owned) { text = price; col = ready ? AccentYellow : new Color(0.72f, 0.74f, 0.66f, 1f); clickable = ready; } // 안 삼 / 코인 : 가격 (스토어 준비 전엔 회색)
            else if (r.skin != null) { bool on = r.skin.id == SelectedSkin().id; text = on ? "사용 중" : "사용"; col = on ? new Color(0.72f, 0.74f, 0.66f, 1f) : LeafGreen; clickable = !on; } // 가진 스킨
            else if (r.map == null) { text = "구매 완료"; col = new Color(0.72f, 0.74f, 0.66f, 1f); clickable = false; }     // 광고 제거 삼
            else if (r.map.id == selected) { text = "사용 중"; col = new Color(0.72f, 0.74f, 0.66f, 1f); clickable = false; } // 지금 쓰는 맵
            else { text = "사용"; col = LeafGreen; clickable = true; }                                                        // 산 맵 : 바꾸기
            r.label.text = text;
            r.btnImg.color = col;
            r.btn.interactable = clickable;
        }
    }

    void OnShopRow(ShopRow r)
    {
        if (r.skin != null && Owns(r.product))
        {
            ApplySkin(r.skin); shopStatusText.text = r.skin.name + "(으)로 바꿨어요";
            RefreshShop();
            return;
        }
        if (r.map != null && Owns(r.product))
        {
            ApplyMap(r.map); shopStatusText.text = r.map.name + " 맵으로 바꿨어요";
            RefreshShop();
            return;
        }
        if (!DummyIAP.IsReady) { shopStatusText.text = "스토어 연결 중이에요"; return; }
        shopStatusText.text = "";
        DummyIAP.Buy(r.product, result => OnPurchaseResult(r, result));
    }

    // 결제가 끝나면 모듈이 부름. 지급과 서버 기록은 모듈이 이미 끝냄 → 게임은 결과마다 다르게 보여 주고, 산 것을 적용
    void OnPurchaseResult(ShopRow r, PurchaseResult result)
    {
        DummyAnalytics.Log("purchase", "product", result.productId, "state", result.state.ToString()); // 14강: 성공만이 아니라 취소·실패·대기도 기록
        switch (result.state)
        {
            case PurchaseState.Success:
                if (r.map != null) ApplyMap(r.map);                                       // 산 맵은 바로 적용
                if (r.skin != null) ApplySkin(r.skin);                                    // 산 스킨도 바로 적용
                shopStatusText.text = r.product == CoinPackId ? "코인 100개를 받았어요!" : "구매 완료!";
                sound.Play(BugsSound.Sfx.Start);
                break;
            case PurchaseState.Pending:   shopStatusText.text = "결제 대기 중. 완료되면 자동으로 들어와요"; break; // 나중에 OnChanged 로 갱신
            case PurchaseState.Cancelled: shopStatusText.text = "결제를 취소했어요"; break;
            case PurchaseState.AlreadyOwned: shopStatusText.text = "이미 가진 상품이에요"; break;
            default: shopStatusText.text = "결제 실패 : " + result.message; break;               // 결제 실패, 서버 기록 실패, 초기화 전
        }
        RefreshShop();
    }


    void BuildShop(Transform root)
    {
        var panel = Stretch(NewRect("ShopPanel", root));
        shopPanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.6f);

        var card = NewRect("LeafCard", panel);
        Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(430, 760)); // 스킨 6줄이 들어가게
        card.gameObject.AddComponent<Image>().sprite = leafSprite;

        var title = MakeText(card, "SHOP", 42, AccentYellow, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -95), new Vector2(400, 56));
        AddOutline(title, new Color(0.25f, 0.15f, 0f, 1f), 3f);

        // 탭 : 맵 / 스킨 / 기타 (상품이 많아져 한 장에 다 안 들어가서 나눔)
        string[] tabNames = { "MAP", "SKIN", "ETC" };
        shopTabs = new GameObject[3];
        shopTabImgs = new Image[3];
        Image unusedTab;
        for (int t = 0; t < 3; t++)
        {
            int tab = t;
            var tb = MakeChunkyButton(card, "Tab" + tabNames[t], tabNames[t], null, 18, new Vector2(104, 42), Wood, () => ShowShopTab(tab), out unusedTab);
            Place(tb, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2((t - 1) * 112f, -150), new Vector2(104, 42));
            shopTabImgs[t] = tb.GetComponent<Image>();
            shopTabs[t] = Stretch(NewRect("Tab" + tabNames[t] + "Rows", card)).gameObject;
        }
        for (int i = 0; i < Maps.Length; i++)
            ShopRowUI(shopTabs[0].transform, -215f - i * 70f, Maps[i], Maps[i].product, Maps[i].name, Maps[i].desc);
        for (int i = 0; i < Skins.Length; i++)
            ShopRowUI(shopTabs[1].transform, -215f - i * 70f, null, Skins[i].product, Skins[i].name, Skins[i].desc, Skins[i]);
        ShopRowUI(shopTabs[2].transform, -215f, null, RemoveAdsId, "광고 제거", "판 사이 광고가 안 나와요");
        ShopRowUI(shopTabs[2].transform, -285f, null, CoinPackId, "코인 100개", "");     // 소모성 : 여러 번 살 수 있음
        ShowShopTab(0);

        shopStatusText = MakeText(card, "", 20, Cream, TextAnchor.MiddleCenter);
        Place(shopStatusText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -628), new Vector2(380, 28));
        AddOutline(shopStatusText, DeepGreen, 1.5f);

        Image unused;
        // 복원 버튼은 뺌 : DummyIAP 가 들어올 때마다 서버에서 자동 복원하고, 게스트 계정은 브라우저마다 달라서 따로 되살릴 것이 없음
        var ok = MakeChunkyButton(card, "ShopOk", "OK", null, 28, new Vector2(200, 60), LeafGreen, () => shopPanel.SetActive(false), out unused);
        Place(ok, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 72), new Vector2(200, 60));

        shopPanel.SetActive(false);
    }

    // 상점 한 줄 : 왼쪽 그림 (맵 미리보기 / 광고 제거 표시) + 이름·설명 + 오른쪽 버튼 (가격 / 사용 / 사용 중 / 구매 완료)
    void ShowShopTab(int tab)
    {
        for (int t = 0; t < shopTabs.Length; t++)
        {
            shopTabs[t].SetActive(t == tab);
            shopTabImgs[t].color = t == tab ? LeafGreen : Wood;
        }
    }

    void ShopRowUI(Transform card, float y, MapDef map, string product, string title, string desc, SkinDef skin = null)
    {
        var row = NewRect("ShopRow", card);
        Place(row, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(330, 64));
        var r = new ShopRow { map = map, skin = skin, product = product };

        // 둥근 네모 그림 (맵은 배경 그림 윗부분을 잘라서 보여 줌)
        var frame = NewRect("Thumb", row);
        Place(frame, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(30, 0), new Vector2(54, 54));
        var frameImg = frame.gameObject.AddComponent<Image>();
        frameImg.sprite = chunkySprite;
        frameImg.type = Image.Type.Sliced;
        frameImg.pixelsPerUnitMultiplier = 100f / 54f;
        frameImg.raycastTarget = false;
        if (map != null)
        {
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var thumb = Stretch(NewRect("Map", frame)).gameObject.AddComponent<RawImage>();
            thumb.uvRect = new Rect(0f, 0f, 1f, 0.5f); // 세로로 긴 그림의 아래 절반 = 정사각형
            thumb.raycastTarget = false;
            r.thumb = thumb;
        }
        else if (skin != null)
        {
            frameImg.color = new Color(0.98f, 0.95f, 0.84f, 1f);          // 밝은 바탕에 스킨 모습
            var pic = NewRect("Skin", frame);
            Place(pic, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(50, 50));
            var picImg = pic.gameObject.AddComponent<Image>();
            picImg.sprite = SkinThumb(skin);
            picImg.raycastTarget = false;
        }
        else
        {
            bool coin = product == CoinPackId;
            frameImg.color = coin ? AccentYellow : Wood;
            var ad = MakeText(frame, coin ? "100" : "광고\n제거", coin ? 18 : 14, Cream, TextAnchor.MiddleCenter);
            Stretch(ad.rectTransform);
            ad.lineSpacing = 0.85f;
            AddOutline(ad, IconBrown, 1.5f);
        }

        var n = MakeText(row, title, 22, Cream, TextAnchor.MiddleLeft);
        Place(n.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(66, 10), new Vector2(140, 30));
        AddOutline(n, DeepGreen, 1.5f);
        var d = MakeText(row, desc, 14, new Color(1f, 0.97f, 0.86f, 0.85f), TextAnchor.MiddleLeft);
        Place(d.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(66, -14), new Vector2(150, 20));
        AddOutline(d, DeepGreen, 1f);
        if (product == CoinPackId) r.coinText = d; // 코인 줄의 설명 자리에 가진 코인 수를 보여 줌

        Image unused;
        var b = MakeChunkyButton(row, "Buy", "-", null, 20, new Vector2(116, 48), AccentYellow, () => OnShopRow(r), out unused);
        Place(b, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-4, 0), new Vector2(116, 48));
        r.btn = b.GetComponent<Button>();
        r.btnImg = b.GetComponent<Image>();
        r.label = b.GetComponentInChildren<Text>();
        var cb = r.btn.colors; cb.disabledColor = Color.white; r.btn.colors = cb; // 회색은 직접 칠함
        shopRows.Add(r);
    }

    // ================================================================= 닉네임 입력
    // 로비 왼쪽 위 이름을 누르면 열림. 빈 이름은 저장 못 함 (로그인 때도 필수)
    void ShowNickname()
    {
        nickInput.text = Leaderboard.Nickname;
        nickInput.onValueChanged.Invoke(nickInput.text); // SAVE 버튼 켜기/끄기 맞춤
        nickPanel.SetActive(true);
    }

    void SaveNickname()
    {
        if (Leaderboard.CleanNickname(nickInput.text) == "") return;
        Leaderboard.SetNickname(nickInput.text);
        titleNameText.text = NameWithTag(Leaderboard.DisplayName, AuthManager.Uid);
        nickPanel.SetActive(false);
        if (rankingPanel.activeSelf) ShowRanking(); // 랭킹을 보던 중이면 새 이름으로 다시 불러옴
    }

    void BuildNickname(Transform root)
    {
        var panel = Stretch(NewRect("NicknamePanel", root));
        nickPanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.6f);

        var card = NewRect("LeafCard", panel);
        Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(340, 400));
        card.gameObject.AddComponent<Image>().sprite = leafSprite;

        var title = MakeText(card, "NICKNAME", 40, AccentYellow, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -88), new Vector2(320, 54));
        AddOutline(title, new Color(0.25f, 0.15f, 0f, 1f), 3f);

        nickInput = MakeNickInput(card, new Vector2(0.5f, 1), new Vector2(0, -168));

        var hint = MakeText(card, "최대 " + Leaderboard.MaxNickLength + "글자", 18, Cream, TextAnchor.MiddleCenter);
        Place(hint.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -222), new Vector2(320, 26));
        AddOutline(hint, DeepGreen, 1.5f);

        Image unused;
        var cancel = MakeChunkyButton(card, "NickCancel", "CANCEL", null, 22, new Vector2(130, 56), Wood, () => nickPanel.SetActive(false), out unused);
        Place(cancel, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(-72, 78), new Vector2(130, 56));
        var save = MakeChunkyButton(card, "NickSave", "SAVE", null, 24, new Vector2(130, 56), LeafGreen, SaveNickname, out unused);
        Place(save, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(72, 78), new Vector2(130, 56));
        var saveBtn = save.GetComponent<Button>();
        nickInput.onValueChanged.AddListener(v => saveBtn.interactable = Leaderboard.CleanNickname(v) != ""); // 빈 이름은 저장 못 함

        nickPanel.SetActive(false);
    }

    // 닉네임 입력 칸 (크림색 도톰한 칸, 로그인 화면·닉네임 카드 공용). 글자에는 자간 효과를 붙이지 않음 (커서 위치가 어긋남)
    InputField MakeNickInput(Transform parent, Vector2 anchor, Vector2 pos)
    {
        var box = NewRect("NickInput", parent);
        Place(box, anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(250, 58));
        var boxImg = box.gameObject.AddComponent<Image>();
        boxImg.sprite = chunkySprite;
        boxImg.type = Image.Type.Sliced;
        boxImg.pixelsPerUnitMultiplier = 100f / 58f;
        boxImg.color = Cream;

        Text MakeInputText(string n, Color col)
        {
            var rt = Stretch(NewRect(n, box));
            rt.offsetMin = new Vector2(14, 4);
            rt.offsetMax = new Vector2(-14, 0);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = 26;
            t.color = col;
            t.alignment = TextAnchor.MiddleCenter;
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }
        var placeholder = MakeInputText("Placeholder", new Color(IconBrown.r, IconBrown.g, IconBrown.b, 0.4f));
        placeholder.text = "닉네임 입력";
        var inputText = MakeInputText("Text", IconBrown);

        var input = box.gameObject.AddComponent<InputField>();
        input.targetGraphic = boxImg;
        input.textComponent = inputText;
        input.placeholder = placeholder;
        input.characterLimit = Leaderboard.MaxNickLength;
        input.lineType = InputField.LineType.SingleLine;
        input.caretColor = IconBrown;
        input.customCaretColor = true;
        return input;
    }

    // 로그아웃 : 로그인 정보를 지우고 Login 씬으로 (AuthManager 가 처리)
    void Logout()
    {
        AuthManager.Logout();
    }

    // 사운드 버튼 (타이틀·게임 화면 둘 다). 아이콘은 soundIcons 에 모아서 같이 바꿈
    void MakeSoundButton(Transform parent, Vector2 pos)
    {
        Image icon;
        var b = MakeChunkyButton(parent, "Sound", null, sound.Muted ? iconSoundOff : iconSoundOn, 0, new Vector2(58, 58), Wood, ToggleSound, out icon);
        Place(b, new Vector2(1, 1), new Vector2(1, 1), pos, new Vector2(58, 58));
        soundIcons.Add(icon);
    }

    void BuildResult(Transform root)
    {
        var panel = Stretch(NewRect("ResultPanel", root));
        resultPanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.55f); // 숲 그늘처럼 어두운 초록

        // 커다란 나뭇잎 카드
        var card = NewRect("LeafCard", panel);
        Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(380, 630)); // 이어하기 버튼 두 개 (광고 / 코인) 자리만큼 키움
        var cardImg = card.gameObject.AddComponent<Image>();
        cardImg.sprite = leafSprite;

        // 잎 위에 앉아 있는 무당벌레 (살짝 기울어짐)
        var bug = NewRect("Ladybug", card);
        Place(bug, new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-55, -40), new Vector2(60, 60));
        bug.localRotation = Quaternion.Euler(0f, 0f, -28f);
        var bugImg = bug.gameObject.AddComponent<Image>();
        bugImg.sprite = playerFrames[0];
        heroImages.Add(bugImg);
        bugImg.raycastTarget = false;

        var over = MakeText(card, "GAME OVER", 50, AccentYellow, TextAnchor.MiddleCenter);
        Place(over.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -68), new Vector2(360, 64));
        AddOutline(over, new Color(0.25f, 0.15f, 0f, 1f), 3f);

        resultScoreLabel = MakeText(card, "SCORE", 22, Cream, TextAnchor.MiddleCenter);
        Place(resultScoreLabel.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -138), new Vector2(360, 30));
        AddOutline(resultScoreLabel, DeepGreen, 1.5f);

        // 최고 기록이면 "SCORE" 자리에 대신 나옴 (줄을 따로 쓰지 않아 버튼과 겹치지 않음)
        newBestText = MakeText(card, "NEW BEST!", 26, AccentYellow, TextAnchor.MiddleCenter);
        Place(newBestText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -136), new Vector2(360, 34));
        AddOutline(newBestText, new Color(0.45f, 0.2f, 0f, 1f), 2f);

        resultScoreText = MakeText(card, "0", 60, Color.white, TextAnchor.MiddleCenter);
        Place(resultScoreText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -166), new Vector2(360, 66));
        AddOutline(resultScoreText, DeepGreen, 3f);

        resultBestText = MakeText(card, "BEST 0", 22, Cream, TextAnchor.MiddleCenter);
        Place(resultBestText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -234), new Vector2(360, 30));
        AddOutline(resultBestText, DeepGreen, 1.5f);


        Image unused;
        // 보상형 광고 : 광고 보고 이어하기 (못 쓸 때는 회색으로 비활성화)
        var cont = MakeChunkyButton(card, "Continue", "CONTINUE", iconPlay, 26, new Vector2(230, 60), AccentYellow, WatchAdForContinue, out unused);
        Place(cont, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 264), new Vector2(230, 60));
        continueButton = cont.gameObject;
        continueBtn = cont.GetComponent<Button>();
        continueImg = cont.GetComponent<Image>();
        continueGroup = cont.gameObject.AddComponent<CanvasGroup>();
        var cb = continueBtn.colors; cb.disabledColor = Color.white; continueBtn.colors = cb; // 회색은 직접 칠함 (기본 비활성 색과 겹쳐 너무 어두워지지 않게)
        continueInfoText = MakeText(card, "", 17, Cream, TextAnchor.MiddleCenter);
        Place(continueInfoText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 326), new Vector2(360, 24));
        AddOutline(continueInfoText, DeepGreen, 1.5f);

        // 13강 코인 쓰기 : 코인 30개로 이어하기 (광고와 같은 보상). 코인이 모자라면 회색
        var coinCont = MakeChunkyButton(card, "CoinContinue", "코인 30개로 이어하기", null, 20, new Vector2(230, 50), CoinOrange, SpendCoinsForContinue, out unused);
        Place(coinCont, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 202), new Vector2(230, 50));
        coinContinueButton = coinCont.gameObject;
        coinContinueBtn = coinCont.GetComponent<Button>();
        coinContinueImg = coinCont.GetComponent<Image>();
        coinContinueGroup = coinCont.gameObject.AddComponent<CanvasGroup>();
        coinContinueText = coinCont.GetComponentInChildren<Text>();
        var ccb = coinContinueBtn.colors; ccb.disabledColor = Color.white; coinContinueBtn.colors = ccb;

        // 전면 광고는 RETRY / HOME 뒤에 (조건이 맞을 때만)
        var retry = MakeChunkyButton(card, "Retry", "RETRY", iconRetry, 26, new Vector2(230, 60), LeafGreen, Retry, out unused);
        Place(retry, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 128), new Vector2(230, 60));

        var home = MakeChunkyButton(card, "Home", "HOME", iconHome, 26, new Vector2(230, 60), Wood, ResultHome, out unused);
        Place(home, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 58), new Vector2(230, 60));
    }

    // ----------------------------------------------------------------- UI 도우미
    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static RectTransform Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    Text MakeText(Transform parent, string s, int size, Color color, TextAnchor align)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = s;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        rt.gameObject.AddComponent<LetterSpacing>(); // 자간 (외곽선보다 먼저 붙여야 함)
        return t;
    }

    static void AddOutline(Text t, Color c, float dist)
    {
        var o = t.gameObject.AddComponent<SoftOutline>(); // 매끈한 외곽선 (기본 Outline 은 모서리가 깨짐)
        o.effectColor = c;
        o.distance = dist;
    }

    // 도톰한 숲 버튼 (나무색 / 잎색). label 이 null 이면 아이콘만 가운데, 있으면 아이콘 왼쪽 + 글자
    RectTransform MakeChunkyButton(Transform parent, string name, string label, Sprite icon, int fontSize, Vector2 size, Color color,
        UnityEngine.Events.UnityAction onClick, out Image iconImg)
    {
        var rt = NewRect(name + "Button", parent);
        rt.sizeDelta = size;
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = chunkySprite;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 100f / size.y; // 9-slice 모서리 크기를 버튼 높이의 약 30% 로
        img.color = color;
        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var cb = btn.colors;
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(() => sound.Play(BugsSound.Sfx.Click));
        btn.onClick.AddListener(onClick);

        iconImg = null;
        float h = size.y;
        if (icon != null)
        {
            var ic = NewRect("Icon", rt);
            float isz = h * (label == null ? 0.6f : 0.52f);
            if (label == null) Place(ic, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(isz, isz));
            else Place(ic, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(h * 0.55f, 2), new Vector2(isz, isz));
            iconImg = ic.gameObject.AddComponent<Image>();
            iconImg.sprite = icon;
            iconImg.color = IconBrown;
            iconImg.raycastTarget = false;
        }
        if (label != null)
        {
            var t = MakeText(rt, label, fontSize, Cream, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(icon != null ? h * 0.5f : 0f, 4f);
            AddOutline(t, IconBrown, 2f);
        }
        return rt;
    }

    void ToggleSound()
    {
        sound.Muted = !sound.Muted;
        foreach (var icon in soundIcons) icon.sprite = sound.Muted ? iconSoundOff : iconSoundOn;
    }
}
