using UnityEngine;
using UnityEngine.Networking;
using System.Collections;

// 11강 실습 12 : 광고를 몇 번 보여 줬는지 세어 Firebase 의 adstats/{uid}/{종류} 에 올림
public class AdStats : MonoBehaviour
{
    public string dbUrl;                                   // Realtime Database 주소 (ScoreSaver 와 같은 주소)
    public static AdStats Instance;

    void Awake() { Instance = this; }

    public void Count(string kind)                         // "interstitial" 또는 "rewarded"
    {
        int n = PlayerPrefs.GetInt("ad_" + kind, 0) + 1;   // 기기에 누적
        PlayerPrefs.SetInt("ad_" + kind, n); PlayerPrefs.Save();
        if (AuthManager.Uid != "") StartCoroutine(Put(kind, n));
    }

    IEnumerator Put(string kind, int n)
    {
        // 주소 끝에 / 가 있어도 //adstats 가 되지 않게
        string url = dbUrl.TrimEnd('/') + "/adstats/" + AuthManager.Uid + "/" + kind + ".json?auth=" + AuthManager.IdToken;
        UnityWebRequest req = UnityWebRequest.Put(url, n.ToString());         // 본문은 숫자 하나
        req.SetRequestHeader("Content-Type", "application/json");
        yield return req.SendWebRequest();
        Debug.Log(req.result == UnityWebRequest.Result.Success ? "adstats " + kind + " = " + n : "adstats failed " + req.error);
    }
}
