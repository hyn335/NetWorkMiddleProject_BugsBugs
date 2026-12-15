using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

// ===================================================================================
// 잎사귀 (게임 안에서 버는 재화) · 아이템 강화 · 주인공 스킨
//  - 잎사귀 : 플레이 중 떨어지는 잎을 줍고 + 판이 끝나면 점수 40점당 1장. 유료 "코인" 과는 이름·모양이 다름
//  - 강화   : 잎사귀로 아이템 4종을 5단계까지 (꽃 / 콩벌레 / 민들레 / 꿀벌). 돈으로는 못 삼 → 랭킹이 돈으로 기울지 않음
//  - 스킨   : 상점(DummyIAP)에서 파는 주인공 모습. 능력치는 같고 그림만 다름
//  - 저장   : 서버 progress/{uid} + 기기 PlayerPrefs (rev 가 큰 쪽을 믿음)
// ===================================================================================
public partial class BugsBugsGame
{
    // ------------------------------------------------------------ 스킨
    class SkinDef { public string id, name, desc, product; public int art; }
    static readonly SkinDef[] Skins = {
        new SkinDef { id = "basic",   name = "노란 무당벌레", desc = "기본 스킨",          product = null,           art = 0 },
        new SkinDef { id = "bee",     name = "꿀벌",       desc = "복슬복슬, 날개가 파닥파닥", product = "skin_bee",     art = 4 },
        new SkinDef { id = "firefly", name = "반딧불이",   desc = "꼬리에서 빛이 나요",       product = "skin_firefly", art = 2 },
        new SkinDef { id = "stag",    name = "사슴벌레",   desc = "커다란 집게턱",           product = "skin_stag",    art = 1 },
        new SkinDef { id = "gold",    name = "황금 풍뎅이", desc = "번쩍이는 금속 갑옷",       product = "skin_gold",    art = 3 },
        new SkinDef { id = "rhino",   name = "장수풍뎅이", desc = "거대한 뿔, 숲의 왕",       product = "skin_rhino",   art = 5 },
    };
    bool customPlayerArt;                                   // Resources/BugsBugs/Player.png 를 쓰면 스킨 없음
    int appliedSkinArt;                                     // 지금 구워 둔 그림 번호 (Awake 에서 기본 0)
    readonly List<Image> heroImages = new List<Image>();    // 주인공 그림을 쓰는 UI (프로필, 결과 화면 장식)
    readonly Dictionary<string, Sprite> skinThumbs = new Dictionary<string, Sprite>();

    SkinDef SelectedSkin()
    {
        string id = PlayerPrefs.GetString("BugsBugs_Skin", "basic");
        var k = System.Array.Find(Skins, s => s.id == id);
        return k != null && Owns(k.product) ? k : Skins[0];
    }

    void ApplySkin(SkinDef k)
    {
        PlayerPrefs.SetString("BugsBugs_Skin", k.id);
        PlayerPrefs.Save();
        if (customPlayerArt || appliedSkinArt == k.art) return;
        appliedSkinArt = k.art;
        BugsArt.LadybugSkin = k.art;
        playerFrames = BugsArt.BakeWalk(128, BugsArt.Ladybug);
        playerSr.sprite = playerFrames[0];
        foreach (var img in heroImages) if (img != null) img.sprite = playerFrames[0];
        if (titleBug != null) titleBug.sprite = playerFrames[0];
    }

    // 산 스킨이 아니면 기본으로 (다른 계정으로 들어온 경우 등)
    void ApplySelectedSkin() { ApplySkin(SelectedSkin()); }

    Sprite SkinThumb(SkinDef k)
    {
        Sprite s;
        if (skinThumbs.TryGetValue(k.id, out s)) return s;
        int prev = BugsArt.LadybugSkin;
        BugsArt.LadybugSkin = k.art;
        s = BugsArt.Bake(96, 96, (x, y, w, h) => BugsArt.Ladybug(x, y, w, h, 0f), 96f);
        BugsArt.LadybugSkin = prev;
        skinThumbs[k.id] = s;
        return s;
    }

    // ------------------------------------------------------------ 진행 정보 (잎사귀 + 강화 단계)
    [System.Serializable]
    class ProgressData { public int leaves, up_flower, up_shot, up_roll, up_speed, up_bee, rev; } // up_flower = 분홍 꽃, up_shot = 보라 꽃
    ProgressData prog = new ProgressData();
    string ProgKey { get { return "BugsBugs_Prog_" + AuthManager.Uid; } }
    string ProgUrl { get { return (ScoreSaver.Instance != null ? ScoreSaver.Instance.dbUrl : "").TrimEnd('/') + "/progress/" + AuthManager.Uid + ".json?auth=" + AuthManager.IdToken; } }

    void LoadProgress()
    {
        string local = PlayerPrefs.GetString(ProgKey, "");
        if (local != "") JsonUtility.FromJsonOverwrite(local, prog);
        RefreshLeafUI();
        if (AuthManager.Uid != "" && ScoreSaver.Instance != null) StartCoroutine(LoadProgressServer());
    }

    IEnumerator LoadProgressServer()
    {
        using (var req = UnityWebRequest.Get(ProgUrl))
        {
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("progress load failed " + req.error); yield break; }
            string text = req.downloadHandler.text;
            if (!text.StartsWith("{")) { if (prog.rev > 0) SaveProgress(); yield break; } // 서버에 아직 없음 → 기기 것을 올림
            var server = JsonUtility.FromJson<ProgressData>(text);
            if (server.rev >= prog.rev) { prog = server; PlayerPrefs.SetString(ProgKey, JsonUtility.ToJson(prog)); PlayerPrefs.Save(); }
            else SaveProgress();                    // 기기 쪽이 더 새것 (지난번 서버 저장 실패 등)
            Debug.Log("progress loaded: leaves " + prog.leaves);
            RefreshLeafUI();
        }
    }

    void SaveProgress()
    {
        PlayerPrefs.SetString(ProgKey, JsonUtility.ToJson(prog));
        PlayerPrefs.Save();
        RefreshLeafUI();
        if (AuthManager.Uid != "" && ScoreSaver.Instance != null) StartCoroutine(PutProgress(JsonUtility.ToJson(prog)));
    }

    IEnumerator PutProgress(string json)
    {
        using (var req = UnityWebRequest.Put(ProgUrl, json))
        {
            req.SetRequestHeader("Content-Type", "application/json");
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) Debug.LogWarning("progress save failed " + req.error + " (Firebase 규칙에 progress 블록이 있는지 확인)");
        }
    }

    // ------------------------------------------------------------ 강화
    static readonly int[] UpgradeCost = { 20, 40, 70, 110, 160 };   // 1→2 ... 5단계까지 (한 아이템 400장)
    const int MaxUpgrade = 5;
    static readonly string[] SkillKeys = { "flower", "shot", "roll", "speed", "bee" }; // 꽃 두 종류는 따로 강화

    int SkillLv(string key)
    {
        switch (key) { case "flower": return prog.up_flower; case "shot": return prog.up_shot; case "roll": return prog.up_roll; case "speed": return prog.up_speed; default: return prog.up_bee; }
    }
    void SetSkillLv(string key, int v)
    {
        switch (key) { case "flower": prog.up_flower = v; break; case "shot": prog.up_shot = v; break; case "roll": prog.up_roll = v; break; case "speed": prog.up_speed = v; break; default: prog.up_bee = v; break; }
    }

    // 강화가 반영된 아이템 값 (아이템을 먹을 때 씀)
    float OrbitDur(int lv) { return orbitDuration + 0.5f * lv; }
    float ShotDur(int lv) { return shotDuration + 0.4f * lv; }
    float RollDur(int lv) { return rollDuration + 0.4f * lv; }
    float SpeedDur(int lv) { return speedDuration + 0.8f * lv; }
    float BeeSpeedAt(int lv) { return beeSpeed * (1f - 0.08f * lv); }   // 꿀벌은 강화할수록 천천히 = 화면에 오래 남음
    float OrbitDurNow() { return OrbitDur(prog.up_flower); }
    float ShotDurNow() { return ShotDur(prog.up_shot); }
    float RollDurNow() { return RollDur(prog.up_roll); }
    float SpeedDurNow() { return SpeedDur(prog.up_speed); }
    float BeeSpeedNow() { return BeeSpeedAt(prog.up_bee); }

    string SkillName(string key)
    {
        switch (key) { case "flower": return "분홍 꽃"; case "shot": return "보라 꽃"; case "roll": return "콩벌레"; case "speed": return "민들레 씨앗"; default: return "꿀벌 친구"; }
    }
    // 지금 값 → 다음 값
    string SkillEffect(string key, int lv)
    {
        bool max = lv >= MaxUpgrade;
        string a, b;
        switch (key)
        {
            case "flower": a = OrbitDur(lv).ToString("0.#") + "초"; b = max ? "" : OrbitDur(lv + 1).ToString("0.#") + "초"; return "도는 꽃잎 " + a + (max ? "" : " → " + b);
            case "shot": a = ShotDur(lv).ToString("0.#") + "초"; b = max ? "" : ShotDur(lv + 1).ToString("0.#") + "초"; return "날아가는 꽃잎 " + a + (max ? "" : " → " + b);
            case "roll": a = RollDur(lv).ToString("0.#") + "초"; b = max ? "" : RollDur(lv + 1).ToString("0.#") + "초"; return "굴러다니는 시간 " + a + (max ? "" : " → " + b);
            case "speed": a = SpeedDur(lv).ToString("0.#") + "초"; b = max ? "" : SpeedDur(lv + 1).ToString("0.#") + "초"; return "빨라지는 시간 " + a + (max ? "" : " → " + b);
            default: a = Mathf.RoundToInt((1f - 0.08f * lv) * 100f) + "%"; b = max ? "" : Mathf.RoundToInt((1f - 0.08f * (lv + 1)) * 100f) + "%"; return "날아가는 빠르기 " + a + (max ? "" : " → " + b);
        }
    }
    Sprite SkillIcon(string key)
    {
        switch (key) { case "flower": return itemOrbitSprite; case "shot": return itemShotSprite; case "roll": return pillbugSprite; case "speed": return dandelionSprite; default: return beeFrames[0]; }
    }

    bool CanUpgradeAny()
    {
        foreach (var k in SkillKeys) { int lv = SkillLv(k); if (lv < MaxUpgrade && prog.leaves >= UpgradeCost[lv]) return true; }
        return false;
    }

    void TryUpgrade(string key)
    {
        int lv = SkillLv(key);
        if (lv >= MaxUpgrade) return;
        int cost = UpgradeCost[lv];
        if (prog.leaves < cost) { upgradeStatusText.text = "잎사귀가 " + (cost - prog.leaves) + "장 모자라요"; return; }
        prog.leaves -= cost;
        SetSkillLv(key, lv + 1);
        prog.rev++;
        SaveProgress();
        DummyAnalytics.Log("upgrade", "skill", key, "level", lv + 1); // 14강: 무엇을 강화하는가
        upgradeStatusText.text = SkillName(key) + " " + (lv + 1) + "단계!";
        sound.Play(BugsSound.Sfx.LevelUp);
        RefreshUpgrade();
    }

    // ------------------------------------------------------------ 잎사귀 줍기 (플레이 중)
    [Header("Leaves (게임 재화)")]
    public float leafEveryMin = 4f;     // 잎이 떨어지는 간격 (초)
    public float leafEveryMax = 7f;
    public float leafSize = 0.5f;
    public int leafScoreStep = 200;     // 판이 끝나면 이 점수마다 잎사귀 1장 (40 은 줍는 것보다 훨씬 많아서 줄임)

    class LeafPick { public Transform tr; public SpriteRenderer sr; public float baseX, t; }
    readonly List<LeafPick> leafPicks = new List<LeafPick>();
    readonly Stack<LeafPick> leafPool = new Stack<LeafPick>();
    Sprite leafCoinSprite;
    float leafTimer;
    int runPicked, runBanked;           // 이번 판에 주운 잎 / 이번 판에 이미 적립한 잎
    Text hudLeafText, titleLeafText, upgradeLeafText, upgradeStatusText;
    GameObject upgradePanel, upgradeDot;
    readonly List<UpgradeRow> upgradeRows = new List<UpgradeRow>();
    class UpgradeRow { public string key; public Text lvText, effect, label; public Button btn; public Image btnImg, leafIcon; }

    Sprite LeafCoinSprite()
    {
        if (leafCoinSprite == null) leafCoinSprite = BugsArt.Bake(64, 64, BugsArt.LeafCoin, 64f);
        return leafCoinSprite;
    }

    void ResetRunLeaves()
    {
        runPicked = 0; runBanked = 0;
        leafTimer = Random.Range(leafEveryMin, leafEveryMax);
        RefreshLeafUI();
    }

    void UpdateLeafPicks(float dt)
    {
        leafTimer -= dt;
        if (leafTimer <= 0f)
        {
            leafTimer = Random.Range(leafEveryMin, leafEveryMax);
            LeafPick l = leafPool.Count > 0 ? leafPool.Pop() : null;
            if (l == null)
            {
                var go = new GameObject("LeafPick");
                l = new LeafPick { tr = go.transform, sr = go.AddComponent<SpriteRenderer>() };
                l.sr.sprite = LeafCoinSprite();
                l.sr.sortingOrder = 11;
                go.transform.localScale = Vector3.one * (leafSize / l.sr.sprite.bounds.size.x);
            }
            l.baseX = Random.Range(-halfW + 0.6f, halfW - 0.6f);
            l.t = Random.value * 6f;
            l.tr.position = new Vector3(l.baseX, halfH + leafSize, 0f);
            l.tr.gameObject.SetActive(true);
            leafPicks.Add(l);
        }

        Vector2 pc = player.position;
        float pickR = playerSize * 0.5f + leafSize * 0.45f;
        for (int i = leafPicks.Count - 1; i >= 0; i--)
        {
            var l = leafPicks[i];
            l.t += dt;
            Vector3 p = l.tr.position;
            p.y -= itemFallSpeed * 0.8f * dt;
            p.x = l.baseX + Mathf.Sin(l.t * 2.2f) * 0.5f;          // 나뭇잎처럼 팔랑팔랑
            l.tr.position = p;
            l.tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(l.t * 2.2f) * 35f);
            if (((Vector2)p - pc).sqrMagnitude < pickR * pickR)
            {
                runPicked++;
                sound.Play(BugsSound.Sfx.Item);
                RefreshLeafUI();
                RecycleLeafPick(i);
                continue;
            }
            if (p.y < -halfH - leafSize) RecycleLeafPick(i);
        }
    }

    void RecycleLeafPick(int i)
    {
        var l = leafPicks[i];
        leafPicks.RemoveAt(i);
        l.tr.gameObject.SetActive(false);
        leafPool.Push(l);
    }

    void ClearLeafPicks() { for (int i = leafPicks.Count - 1; i >= 0; i--) RecycleLeafPick(i); }

    int RunLeafTotal() { return runPicked + score / Mathf.Max(1, leafScoreStep); }

    // 결과 화면이 뜰 때마다 이번 판 몫을 적립 (이어하기 후 다시 죽으면 늘어난 만큼만 더함) → 결과 화면에서 탭을 닫아도 잎은 안 사라짐
    void BankRunLeaves()
    {
        int total = RunLeafTotal();
        int d = total - runBanked;
        if (d <= 0) return;
        prog.leaves += d;
        runBanked = total;
        prog.rev++;
        SaveProgress();
    }

    void RefreshLeafUI()
    {
        if (hudLeafText != null) hudLeafText.text = runPicked.ToString();
        if (titleLeafText != null) titleLeafText.text = prog.leaves.ToString();
        if (upgradeDot != null) upgradeDot.SetActive(CanUpgradeAny());
        if (upgradePanel != null && upgradePanel.activeSelf) RefreshUpgrade();
    }

    // ------------------------------------------------------------ UI
    // HUD : 점수 아래 잎 아이콘 + 이번 판에 주운 수
    void BuildLeafHud(Transform hudRoot)
    {
        var icon = NewRect("LeafIcon", hudRoot);
        Place(icon, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -62), new Vector2(30, 30));
        var img = icon.gameObject.AddComponent<Image>();
        img.sprite = LeafCoinSprite();
        img.raycastTarget = false;
        hudLeafText = MakeText(hudRoot, "0", 24, TextDark, TextAnchor.MiddleLeft);
        Place(hudLeafText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(52, -60), new Vector2(120, 34));
    }

    // 로비 : BEST 팻말 아래 가진 잎사귀
    void BuildLeafTitle(Transform panel)
    {
        HorizontalLayoutGroup lg;
        var box = LeafRow(panel, "Leaves", new Vector2(0, 8), new Vector2(240, 34), out lg); // 아이콘 + 숫자 묶음을 가운데에
        LeafIconIn(box, 30f);
        titleLeafText = MakeText(box, "0", 24, Cream, TextAnchor.MiddleLeft);
        AddOutline(titleLeafText, IconBrown, 2f);
    }


    // 잎 아이콘 + 숫자를 가운데 정렬로 한 줄에 (글자 길이가 바뀌어도 가운데에 옴)
    RectTransform LeafRow(Transform parent, string name, Vector2 pos, Vector2 size, out HorizontalLayoutGroup lg)
    {
        var row = NewRect(name, parent);
        Place(row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
        lg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        lg.childAlignment = TextAnchor.MiddleCenter;
        lg.childControlWidth = true; lg.childControlHeight = true;
        lg.childForceExpandWidth = false; lg.childForceExpandHeight = false;
        lg.spacing = 6f;
        return row;
    }

    Image LeafIconIn(Transform row, float px)
    {
        var icon = NewRect("LeafIcon", row);
        var img = icon.gameObject.AddComponent<Image>();
        img.sprite = LeafCoinSprite();
        img.raycastTarget = false;
        var le = icon.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = px; le.preferredHeight = px;
        return img;
    }

    Text resultLeafText;

    // 결과 화면 : "BEST n" 옆에 잎 아이콘 + "+N" (글자 "잎사귀" 대신 아이콘)
    void BuildResultLeaf(Transform card)
    {
        HorizontalLayoutGroup lg;
        var row = LeafRow(card, "ResultBestRow", Vector2.zero, new Vector2(360, 30), out lg);
        Place(row, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -234), new Vector2(360, 30));
        resultBestText.transform.SetParent(row, false);
        var gap = NewRect("Gap", row);
        gap.gameObject.AddComponent<LayoutElement>().preferredWidth = 14f;
        LeafIconIn(row, 26f);
        resultLeafText = MakeText(row, "+0", 22, Cream, TextAnchor.MiddleLeft);
        AddOutline(resultLeafText, DeepGreen, 1.5f);
    }
    // 강화 버튼 위 빨간 점 (지금 잎사귀로 올릴 수 있는 게 있으면)
    void AddUpgradeDot(RectTransform button)
    {
        var dot = NewRect("Dot", button);
        Place(dot, new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-8, -8), new Vector2(18, 18));
        var img = dot.gameObject.AddComponent<Image>();
        img.sprite = uiCircle;
        img.color = new Color(0.9f, 0.22f, 0.2f, 1f);
        img.raycastTarget = false;
        upgradeDot = dot.gameObject;
        upgradeDot.SetActive(false);
    }

    void ShowUpgrade()
    {
        upgradeStatusText.text = "";
        RefreshUpgrade();
        upgradePanel.SetActive(true);
    }

    void RefreshUpgrade()
    {
        upgradeLeafText.text = "가진 잎사귀 " + prog.leaves + "장";
        foreach (var r in upgradeRows)
        {
            int lv = SkillLv(r.key);
            bool max = lv >= MaxUpgrade;
            r.lvText.text = SkillName(r.key) + "  <size=15><color=#FFD54A>Lv " + lv + "/" + MaxUpgrade + "</color></size>"; // 이름 바로 뒤에 붙여 안 겹치게
            r.effect.text = SkillEffect(r.key, lv);
            bool afford = !max && prog.leaves >= UpgradeCost[lv];
            r.label.text = max ? "최고" : UpgradeCost[lv].ToString();   // 잎 아이콘 + 숫자
            r.leafIcon.gameObject.SetActive(!max);
            r.label.rectTransform.offsetMin = new Vector2(max ? 0f : 24f, 4f);
            r.btnImg.color = max ? new Color(0.72f, 0.74f, 0.66f, 1f) : afford ? LeafGreen : new Color(0.72f, 0.74f, 0.66f, 1f);
            r.btn.interactable = !max;                   // 모자라도 눌러서 몇 장 모자란지 볼 수 있게
        }
        if (upgradeDot != null) upgradeDot.SetActive(CanUpgradeAny());
    }

    void BuildUpgrade(Transform root)
    {
        var panel = Stretch(NewRect("UpgradePanel", root));
        upgradePanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.12f, 0.04f, 0.6f);

        var card = NewRect("LeafCard", panel);
        Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(430, 700)); // 강화 5줄
        card.gameObject.AddComponent<Image>().sprite = leafSprite;

        var title = MakeText(card, "강화", 42, AccentYellow, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -95), new Vector2(400, 56));
        AddOutline(title, new Color(0.25f, 0.15f, 0f, 1f), 3f);

        upgradeLeafText = MakeText(card, "", 20, Cream, TextAnchor.MiddleCenter);
        Place(upgradeLeafText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -140), new Vector2(380, 28));
        AddOutline(upgradeLeafText, DeepGreen, 1.5f);

        for (int i = 0; i < SkillKeys.Length; i++) UpgradeRowUI(card, -195f - i * 72f, SkillKeys[i]);

        upgradeStatusText = MakeText(card, "", 20, Cream, TextAnchor.MiddleCenter);
        Place(upgradeStatusText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -550), new Vector2(380, 28));
        AddOutline(upgradeStatusText, DeepGreen, 1.5f);

        Image unused;
        var ok = MakeChunkyButton(card, "UpgradeOk", "확인", null, 28, new Vector2(200, 60), LeafGreen, () => upgradePanel.SetActive(false), out unused);
        Place(ok, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 72), new Vector2(200, 60));
        upgradePanel.SetActive(false);
    }

    // 강화 한 줄 : 아이템 그림 + 이름·단계 + 효과 (지금 → 다음) + 오른쪽 버튼 (잎 N / MAX)
    void UpgradeRowUI(Transform card, float y, string key)
    {
        var row = NewRect("UpgradeRow", card);
        Place(row, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(340, 70));
        var r = new UpgradeRow { key = key };

        var icon = NewRect("Icon", row);
        Place(icon, new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(28, 0), new Vector2(50, 50));
        var img = icon.gameObject.AddComponent<Image>();
        img.sprite = SkillIcon(key);
        img.preserveAspect = true;
        img.raycastTarget = false;

        // 이름 + 단계는 한 글자 상자에 이어 붙임 (따로 두면 긴 이름과 겹쳤음)
        r.lvText = MakeText(row, SkillName(key), 20, Cream, TextAnchor.MiddleLeft);
        r.lvText.supportRichText = true;
        r.lvText.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(r.lvText.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, 14), new Vector2(172, 28));
        AddOutline(r.lvText, DeepGreen, 1.5f);
        r.effect = MakeText(row, "", 13, new Color(1f, 0.97f, 0.86f, 0.9f), TextAnchor.MiddleLeft);
        Place(r.effect.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, -14), new Vector2(172, 22));
        AddOutline(r.effect, DeepGreen, 1f);

        Image leafImg;
        var b = MakeChunkyButton(row, "Up", "-", LeafCoinSprite(), 22, new Vector2(100, 48), LeafGreen, () => TryUpgrade(key), out leafImg);
        Place(b, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-2, 0), new Vector2(100, 48));
        leafImg.color = Color.white;                     // 잎 아이콘은 원래 색 그대로
        r.leafIcon = leafImg;
        r.btn = b.GetComponent<Button>();
        r.btnImg = b.GetComponent<Image>();
        r.label = b.GetComponentInChildren<Text>();
        var cb = r.btn.colors; cb.disabledColor = Color.white; r.btn.colors = cb;
        upgradeRows.Add(r);
    }
}
