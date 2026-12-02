using UnityEngine;
using UnityEngine.EventSystems;
using System;
using System.Collections;
using System.Collections.Generic;

// 더미 결제(인앱 결제) SDK. 게임 씬의 빈 오브젝트에 붙이면 끝 (없으면 BugsBugsGame 이 자동으로 붙임)
// 실제 결제 SDK (Google Play 결제 / Unity IAP) 와 같은 순서로 동작:
//   초기화 → 상품 목록 받기 → 구매 요청 → 스토어 결제창 → 결과 (성공 / 취소 / 실패 + 영수증) → 게임이 아이템 지급
//   비소모성 상품은 스토어 계정이 기억 → "구매 복원" 으로 다시 받을 수 있음
// 사용법
//   DummyStore.Instance.Purchase("map_snow", result => { if (result.status == PurchaseStatus.Success) ... });
//   DummyStore.Instance.Restore()  → 이 계정이 산 비소모성 상품 id 목록
public enum ProductType { Consumable, NonConsumable }   // 소모성 (쓰면 없어짐) / 비소모성 (한 번 사면 계속)
public enum PurchaseStatus { Success, Cancelled, Failed, AlreadyOwned, NotReady }

[Serializable]
public class DummyProduct
{
    public string id;                              // 상품 id (스토어 콘솔에 등록하는 이름)
    public string title;                           // 결제창에 보이는 이름
    public int price;                              // 가격 (원)
    public ProductType type;
}

public class PurchaseResult
{
    public PurchaseStatus status;
    public DummyProduct product;
    public string transactionId;                   // 영수증 번호 (성공했을 때만)
    public string message;
}

public class DummyStore : MonoBehaviour
{
    public static DummyStore Instance;
    public DummyProduct[] products = {
        new DummyProduct { id = "map_desert", title = "사막 맵",   price = 1200, type = ProductType.NonConsumable },
        new DummyProduct { id = "map_snow",   title = "눈밭 맵",   price = 1200, type = ProductType.NonConsumable },
        new DummyProduct { id = "map_autumn", title = "가을 숲 맵", price = 1200, type = ProductType.NonConsumable },
        new DummyProduct { id = "remove_ads", title = "광고 제거", price = 3300, type = ProductType.NonConsumable },
    };
    [Range(0f, 1f)] public float failRate = 0f;   // 테스트용 : 결제가 실패할 확률 (카드 거절 등)
    public float initSeconds = 0.5f;               // 스토어 연결에 걸리는 시간
    public float paySeconds = 1.2f;                // "결제 중..." 시간

    public bool IsReady { get; private set; }      // 초기화가 끝났는가
    const string OwnedKey = "DummyStore_Owned";    // 스토어 "계정" 이 기억하는 비소모성 상품 (실제로는 구글 계정에 남음)

    enum Step { None, Confirm, Paying, Done }
    Step step;
    DummyProduct current;
    Action<PurchaseResult> callback;
    PurchaseResult result;
    float prevScale = 1f;
    EventSystem eventSystem;
    Font font;

    void Awake() { Instance = this; }
    void Start() { StartCoroutine(Init()); }

    IEnumerator Init()
    {
        Debug.Log("Store 초기화 요청");
        yield return new WaitForSecondsRealtime(initSeconds);
        IsReady = true;
        Debug.Log("Store 초기화 완료 : 상품 " + products.Length + "개");
    }

    public DummyProduct Get(string id) { return Array.Find(products, p => p.id == id); }
    public string PriceText(string id) { var p = Get(id); return p != null ? p.price.ToString("N0") + "원" : "-"; }   // ₩ 기호는 게임 글꼴에 없을 수 있어서 "원"

    // ---------- 구매
    public void Purchase(string id, Action<PurchaseResult> done)
    {
        var p = Get(id);
        if (!IsReady || p == null || step != Step.None) { done(new PurchaseResult { status = PurchaseStatus.NotReady, product = p, message = "스토어 준비 안 됨" }); return; }
        if (p.type == ProductType.NonConsumable && Owns(id)) { done(new PurchaseResult { status = PurchaseStatus.AlreadyOwned, product = p, message = "이미 구매함" }); return; }
        Debug.Log("구매 요청 : " + p.id + " " + p.price + "원");
        current = p; callback = done; result = null;
        step = Step.Confirm;                       // 결제창 띄움 → OnGUI 에서 결제 / 취소
        Pause(true);
    }

    IEnumerator Pay()
    {
        step = Step.Paying;
        yield return new WaitForSecondsRealtime(paySeconds);
        if (UnityEngine.Random.value < failRate)
            result = new PurchaseResult { status = PurchaseStatus.Failed, product = current, message = "결제가 거절되었어요" };
        else
        {
            string tx = "TX-" + DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + UnityEngine.Random.Range(1000, 10000);
            if (current.type == ProductType.NonConsumable) AddOwned(current.id);
            result = new PurchaseResult { status = PurchaseStatus.Success, product = current, transactionId = tx, message = "결제 완료" };
        }
        Debug.Log("구매 결과 : " + current.id + " " + result.status + (result.transactionId != null ? " " + result.transactionId : ""));
        step = Step.Done;
        yield return new WaitForSecondsRealtime(0.9f);   // 결과를 잠깐 보여 주고 닫음
        Finish();
    }

    void Cancel()
    {
        Debug.Log("구매 취소 : " + current.id);
        result = new PurchaseResult { status = PurchaseStatus.Cancelled, product = current, message = "결제를 취소했어요" };
        Finish();
    }

    void Finish()
    {
        step = Step.None;
        Pause(false);
        var cb = callback; var r = result;
        callback = null; current = null;
        if (cb != null) cb(r);                     // 게임 쪽 함수를 부름 (성공이면 게임이 아이템 지급)
    }

    // ---------- 계정이 가진 비소모성 상품 (구매 복원)
    public bool Owns(string id) { return OwnedList().Contains(id); }
    public List<string> Restore()
    {
        var list = OwnedList();
        Debug.Log("구매 복원 : " + (list.Count > 0 ? string.Join(", ", list) : "없음"));
        return list;
    }

    List<string> OwnedList()
    {
        string s = PlayerPrefs.GetString(OwnedKey, "");
        return s == "" ? new List<string>() : new List<string>(s.Split(','));
    }

    void AddOwned(string id)
    {
        var list = OwnedList();
        if (list.Contains(id)) return;
        list.Add(id);
        PlayerPrefs.SetString(OwnedKey, string.Join(",", list));
        PlayerPrefs.Save();
    }

    // 테스트용 : Inspector 에서 DummyStore 컴포넌트 이름 우클릭 → 구매 기록 지우기
    [ContextMenu("구매 기록 지우기 (테스트)")]
    void ClearOwned() { PlayerPrefs.DeleteKey(OwnedKey); PlayerPrefs.Save(); Debug.Log("스토어 구매 기록 지움"); }

    void Pause(bool on)
    {
        if (on) { prevScale = Time.timeScale; Time.timeScale = 0f; eventSystem = EventSystem.current; }
        else Time.timeScale = prevScale;
        if (eventSystem != null) eventSystem.enabled = !on;    // 결제창 뒤의 게임 버튼이 눌리지 않게
    }

    // ---------- 결제창 (실제로도 게임 밖의 스토어 화면이라 게임 UI 와 다르게 코드로 직접 그림)
    void OnGUI()
    {
        if (step == Step.None || current == null) return;
        GUI.depth = -1000;
        float W = Screen.width, H = Screen.height;
        int unit = Mathf.Max((int)(Mathf.Min(W, H * 0.56f) / 16f), 14);
        if (font == null) font = Resources.Load<Font>("BugsBugs/Font");   // 웹 빌드 기본 글꼴엔 한글이 없음

        // 뒤를 어둡게
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);

        // 아래에서 올라온 결제 시트
        float sheetH = unit * 11f;
        Rect sheet = new Rect(0, H - sheetH, W, sheetH);
        GUI.color = new Color(0.96f, 0.97f, 0.98f, 1f);
        GUI.DrawTexture(sheet, Texture2D.whiteTexture);
        GUI.color = Color.white;

        var small = new GUIStyle(GUI.skin.label) { font = font, fontSize = (int)(unit * 0.75f), alignment = TextAnchor.MiddleLeft };
        small.normal.textColor = new Color(0.4f, 0.42f, 0.45f);
        var big = new GUIStyle(small) { fontSize = unit };
        big.normal.textColor = new Color(0.1f, 0.1f, 0.12f);
        var center = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter };
        float pad = unit * 1.2f, y = sheet.y + unit * 0.8f, cw = W - pad * 2f;

        GUI.Label(new Rect(pad, y, cw, unit * 1.2f), "Dummy Store  ·  테스트 결제", small); y += unit * 1.8f;
        GUI.Label(new Rect(pad, y, cw, unit * 1.4f), current.title, big);
        var priceStyle = new GUIStyle(big) { alignment = TextAnchor.MiddleRight };
        GUI.Label(new Rect(pad, y, cw, unit * 1.4f), current.price.ToString("N0") + "원", priceStyle); y += unit * 1.6f;
        GUI.Label(new Rect(pad, y, cw, unit * 1.2f), "BugsBugs  ·  " + (current.type == ProductType.NonConsumable ? "한 번 구매" : "소모성"), small); y += unit * 1.4f;
        GUI.Label(new Rect(pad, y, cw, unit * 1.2f), "결제 수단 : 테스트 카드 (실제 청구 없음)", small); y += unit * 1.8f;

        Rect area = new Rect(pad, y, cw, unit * 2.4f);
        if (step == Step.Confirm)
        {
            var btn = new GUIStyle(GUI.skin.button) { font = font, fontSize = unit };
            float bw = (cw - unit) / 2f;
            if (GUI.Button(new Rect(area.x, area.y, bw, area.height), "취소", btn)) Cancel();
            GUI.backgroundColor = new Color(0.3f, 0.75f, 0.45f);
            if (GUI.Button(new Rect(area.x + bw + unit, area.y, bw, area.height), "결제", btn)) StartCoroutine(Pay());
            GUI.backgroundColor = Color.white;
        }
        else if (step == Step.Paying)
            GUI.Label(area, "결제 중" + new string('.', 1 + (int)(Time.unscaledTime * 3f) % 3), center);
        else if (result != null)
        {
            center.normal.textColor = result.status == PurchaseStatus.Success ? new Color(0.15f, 0.6f, 0.3f) : new Color(0.8f, 0.25f, 0.2f);
            GUI.Label(area, result.message, center);
        }
    }
}
