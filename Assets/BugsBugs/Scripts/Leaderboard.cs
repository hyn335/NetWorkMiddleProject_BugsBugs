using UnityEngine;
using UnityEngine.Networking;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// 랭킹 : Firebase 의 scores 에서 점수 높은 10명을 받아 오고, 닉네임을 저장함
// (Firebase 규칙의 scores 안에 ".indexOn": "score" 가 있어야 orderBy 가 됨)
public class Leaderboard : MonoBehaviour
{
    public string dbUrl;                            // ScoreSaver 와 같은 Realtime Database 주소
    public static Leaderboard Instance;
    public const int MaxNickLength = 8;             // 닉네임 최대 글자 수
    const string NickKey = "BugsBugs_Nick";         // PlayerPrefs : 내가 정한 닉네임 (없으면 손님 이름)

    public class Entry { public string uid, name; public int score; }

    static bool renamePending;                      // 로그인 화면에서 닉네임을 정함 → Game 씬에서 서버 이름 맞추기

    void Awake() { Instance = this; }

    void Start()
    {
        if (renamePending && AuthManager.Uid != "") { renamePending = false; StartCoroutine(RenameCo(DisplayName)); }
    }

    // ----------------------------------------------------------------- 닉네임
    public static string Nickname { get { return PlayerPrefs.GetString(NickKey, ""); } }

    // 랭킹·점수 저장에 쓰는 이름 : 닉네임을 정했으면 닉네임, 아니면 "손님 ab12cd"
    public static string DisplayName { get { string n = Nickname; return n != "" ? n : AuthManager.Name; } }

    // 닉네임은 겹쳐도 됨 → 랭킹·로비에서 uid 앞 4글자를 꼬리표로 붙여 구분 (예: 벌레왕 #a1b2)
    public static string Tag(string uid) { return uid != null && uid.Length >= 4 ? "#" + uid.Substring(0, 4) : ""; }

    // 앞뒤 공백·줄바꿈·따옴표·꺾쇠(서식 태그)를 빼고 최대 글자 수로 자름
    public static string CleanNickname(string s)
    {
        if (s == null) return "";
        var sb = new StringBuilder();
        foreach (char c in s)
        {
            if (char.IsControl(c) || c == '"' || c == '\\' || c == '<' || c == '>') continue;
            sb.Append(c);
        }
        string r = sb.ToString().Trim();
        return r.Length > MaxNickLength ? r.Substring(0, MaxNickLength).Trim() : r;
    }

    // 닉네임 저장 (빈 문자열이면 손님 이름으로 되돌림). 서버에 내 기록이 있으면 그 이름도 바로 바꿈
    public static void SetNickname(string nick)
    {
        nick = CleanNickname(nick);
        if (nick == "") PlayerPrefs.DeleteKey(NickKey); else PlayerPrefs.SetString(NickKey, nick);
        PlayerPrefs.Save();
        Debug.Log("nickname " + DisplayName);
        if (Instance != null && AuthManager.Uid != "") Instance.StartCoroutine(Instance.RenameCo(DisplayName));
        else renamePending = true;                  // 로그인 전 (Login 씬) → Game 씬에서 Start 가 처리
    }

    IEnumerator RenameCo(string name)
    {
        string mine = Base + "/" + AuthManager.Uid;
        var get = UnityWebRequest.Get(mine + ".json" + AuthQuery('?'));
        yield return get.SendWebRequest();
        if (get.result != UnityWebRequest.Result.Success || !get.downloadHandler.text.StartsWith("{")) yield break;  // 아직 기록이 없으면 다음 저장 때 같이 올라감
        var put = UnityWebRequest.Put(mine + "/name.json" + AuthQuery('?'), "\"" + Escape(name) + "\"");
        put.SetRequestHeader("Content-Type", "application/json");
        yield return put.SendWebRequest();
        Debug.Log(put.result == UnityWebRequest.Result.Success ? "rename saved" : "rename failed " + put.error);
    }

    // ----------------------------------------------------------------- 랭킹 불러오기
    // done(상위 10명 (점수 높은 순), 내 기록 (없으면 null), 내 순위 (모르면 0), 오류 (성공이면 null))
    public void Load(Action<List<Entry>, Entry, int, string> done) { StartCoroutine(LoadCo(done)); }

    IEnumerator LoadCo(Action<List<Entry>, Entry, int, string> done)
    {
        var req = UnityWebRequest.Get(Base + ".json?orderBy=%22score%22&limitToLast=10" + AuthQuery('&'));
        yield return req.SendWebRequest();
        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.Log("ranking load failed " + req.error + " " + req.downloadHandler.text);  // 규칙에 indexOn 이 없으면 400 "Index not defined"
            done(null, null, 0, req.error);
            yield break;
        }
        var top = ParseScores(req.downloadHandler.text);
        top.Sort((a, b) => b.score.CompareTo(a.score));

        Entry me = top.Find(e => e.uid == AuthManager.Uid);
        int myRank = me != null ? top.IndexOf(me) + 1 : 0;

        // 10위 안에 없으면 내 기록과 순위를 따로 구함
        if (me == null && AuthManager.Uid != "")
        {
            var mine = UnityWebRequest.Get(Base + "/" + AuthManager.Uid + ".json" + AuthQuery('?'));
            yield return mine.SendWebRequest();
            string t = mine.downloadHandler.text;
            if (mine.result == UnityWebRequest.Result.Success && t.StartsWith("{"))
            {
                var d = JsonUtility.FromJson<ScoreData>(t);
                me = new Entry { uid = AuthManager.Uid, name = d.name, score = d.score };
                // 나보다 점수가 높은 사람 수 + 1 = 내 순위
                var higher = UnityWebRequest.Get(Base + ".json?orderBy=%22score%22&startAt=" + (d.score + 1) + AuthQuery('&'));
                yield return higher.SendWebRequest();
                if (higher.result == UnityWebRequest.Result.Success)
                    myRank = ParseScores(higher.downloadHandler.text).Count + 1;
            }
        }
        done(top, me, myRank, null);
    }

    string Base { get { return dbUrl.TrimEnd('/') + "/scores"; } }
    static string AuthQuery(char sep) { return AuthManager.IdToken != "" ? sep + "auth=" + AuthManager.IdToken : ""; }

    public static string Escape(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    // ----------------------------------------------------------------- 작은 JSON 읽기
    // { "uid": { "name": "...", "score": 123 }, ... } 모양 (JsonUtility 는 이런 사전 모양을 못 읽음)
    static List<Entry> ParseScores(string json)
    {
        var list = new List<Entry>();
        int i = 0;
        Dictionary<string, object> root;
        try { root = ParseValue(json, ref i) as Dictionary<string, object>; }
        catch (Exception e) { Debug.LogWarning("ranking parse failed " + e.Message); return list; }
        if (root == null) return list;
        foreach (var kv in root)
        {
            var o = kv.Value as Dictionary<string, object>;
            object sc, nm;
            if (o == null || !o.TryGetValue("score", out sc) || !(sc is double)) continue;  // 점수 없는 칸은 건너뜀
            o.TryGetValue("name", out nm);
            list.Add(new Entry { uid = kv.Key, name = CleanNickname(nm as string ?? "") == "" ? "???" : CleanNickname((string)nm), score = (int)(double)sc });
        }
        return list;
    }

    static object ParseValue(string s, ref int i)
    {
        SkipWs(s, ref i);
        char c = s[i];
        if (c == '{')
        {
            var d = new Dictionary<string, object>();
            i++; SkipWs(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                SkipWs(s, ref i);
                string key = ParseString(s, ref i);
                SkipWs(s, ref i); i++;           // :
                d[key] = ParseValue(s, ref i);
                SkipWs(s, ref i);
                if (s[i++] == '}') return d;     // 아니면 ,
            }
        }
        if (c == '[')
        {
            var l = new List<object>();
            i++; SkipWs(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(ParseValue(s, ref i));
                SkipWs(s, ref i);
                if (s[i++] == ']') return l;
            }
        }
        if (c == '"') return ParseString(s, ref i);
        if (s.Substring(i).StartsWith("true")) { i += 4; return true; }
        if (s.Substring(i).StartsWith("false")) { i += 5; return false; }
        if (s.Substring(i).StartsWith("null")) { i += 4; return null; }
        int start = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
    }

    static string ParseString(string s, ref int i)
    {
        var sb = new StringBuilder();
        i++;                                     // 여는 "
        while (s[i] != '"')
        {
            char c = s[i++];
            if (c != '\\') { sb.Append(c); continue; }
            char e = s[i++];
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                default: sb.Append(e); break;
            }
        }
        i++;                                     // 닫는 "
        return sb.ToString();
    }

    static void SkipWs(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
}
