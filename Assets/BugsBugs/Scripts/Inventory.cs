using UnityEngine;
using UnityEngine.Networking;
using System.Collections;
using System.Collections.Generic;

// 게임이 가진 유료 아이템 (맵, 광고 제거) + 구매 기록을 Firebase 의 purchases/{uid}/{영수증 번호} 에 올림
// DummyStore 가 "결제 성공" 을 알려 주면 Grant 로 아이템을 지급함 (스토어 = 돈, 게임 = 아이템)
public class Inventory : MonoBehaviour
{
    public string dbUrl;                                    // Realtime Database 주소 (ScoreSaver 와 같은 주소)
    public static Inventory Instance;
    const string OwnedKey = "BugsBugs_Owned";               // PlayerPrefs : 가진 아이템 id (쉼표로 구분)

    void Awake() { Instance = this; }

    public static bool Has(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;          // id 가 없는 것 = 무료 (기본 숲 맵)
        return List().Contains(id);
    }

    // 결제 성공 → 아이템 지급 + 서버에 구매 기록
    public void Grant(PurchaseResult r)
    {
        Add(r.product.id);
        Debug.Log("지급 : " + r.product.id);
        if (AuthManager.Uid != "" && !string.IsNullOrEmpty(dbUrl)) StartCoroutine(Put(r));
    }

    // 구매 복원 : 스토어 계정이 가진 상품을 다시 지급 (돈은 안 나감, 기록도 새로 안 남김). 새로 받은 개수를 돌려줌
    public int RestoreFrom(List<string> ids)
    {
        int added = 0;
        foreach (string id in ids) if (!Has(id)) { Add(id); added++; }
        Debug.Log("복원 지급 " + added + "개");
        return added;
    }

    static List<string> List()
    {
        string s = PlayerPrefs.GetString(OwnedKey, "");
        return s == "" ? new List<string>() : new List<string>(s.Split(','));
    }

    static void Add(string id)
    {
        var list = List();
        if (list.Contains(id)) return;
        list.Add(id);
        PlayerPrefs.SetString(OwnedKey, string.Join(",", list));
        PlayerPrefs.Save();
    }

    IEnumerator Put(PurchaseResult r)
    {
        string url = dbUrl.TrimEnd('/') + "/purchases/" + AuthManager.Uid + "/" + r.transactionId + ".json?auth=" + AuthManager.IdToken;
        // 서버 시각은 Firebase 가 채움 ({".sv":"timestamp"})
        string body = "{\"product\":\"" + r.product.id + "\",\"price\":" + r.product.price + ",\"time\":{\".sv\":\"timestamp\"}}";
        UnityWebRequest req = UnityWebRequest.Put(url, body);
        req.SetRequestHeader("Content-Type", "application/json");
        yield return req.SendWebRequest();
        Debug.Log(req.result == UnityWebRequest.Result.Success ? "purchase saved " + r.transactionId : "purchase save failed " + req.error);
    }
}
