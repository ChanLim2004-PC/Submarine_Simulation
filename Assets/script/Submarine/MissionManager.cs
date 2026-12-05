using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

// ───────── 임무 데이터 ─────────
public class Mission
{
    public string id, title, description;
    public float target = 1f;
    public float progress;
    public string unit = "";        // "", "%", "m"
    public string format = "0";     // 숫자 표시 형식
    public bool completed;

    public float Ratio => target <= 0f ? 1f : Mathf.Clamp01(progress / target);

    public string ProgressText
    {
        get
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string p = Mathf.Min(progress, target).ToString(format, c);
            string t = target.ToString(format, c);
            return unit.Length == 0 ? $"{p}/{t}" : $"{p}/{t} {unit}";
        }
    }
}

[Serializable]
public class TreasureRule
{
    public string speciesName;      // 임무에 표시되는 이름
    public string[] keywords;       // Scannable의 Id / 이름 / 오브젝트 이름에 들어 있으면 같은 종으로 판정
}

// ───────── 임무 관리자 ─────────
public class MissionManager : MonoBehaviour
{
    public static MissionManager Instance { get; private set; }

    public event Action<Mission> MissionCompleted;
    public IReadOnlyList<Mission> Missions => missions;
    public int CompletedCount { get; private set; }

    [Header("참조 (비워두면 자동 탐색)")]
    public Transform submarine;
    public DepthSettings depthSettings;
    public UnderwaterProfile profile;

    [Header("수심 기준 (위 둘이 없을 때만 사용)")]
    public float surfaceY = 0f;
    public float metersPerUnitY = 5f;
    public float twilightTopMeters = 200f;     // 약광층 시작 수심
    public float midnightTopMeters = 1000f;    // 무광층 시작 수심

    [Header("조건")]
    [Tooltip("HUD에서 배터리 경고가 뜨는 기준(%)과 같게 맞출 것")]
    public float lowBatteryPercent = 20f;

    [Tooltip("홈 화면의 시작 버튼이 생기기 전까지, 씬이 시작되면 '새로운 출발'을 달성 처리")]
    public bool autoCompleteStart = true;

    [Tooltip("스캔할 때마다 Id/이름을 Console에 출력 (보물 임무 매칭 확인용)")]
    public bool logScans = true;

    public List<TreasureRule> treasureRules = new List<TreasureRule>();

    readonly List<Mission> missions = new List<Mission>();
    readonly Dictionary<string, Mission> byId = new Dictionary<string, Mission>();

    static readonly string[] TreasureNames =
    {
        "아기복어", "게", "소라껍데기", "문어", "진주조개", "해삼",
        "해마", "바다조개", "성게", "새우", "불가사리"
    };

    Accessor batteryAcc, maxBatteryAcc, lightAcc;
    float prevBatteryPercent = -1f;
    float lightUsedPercent;
    Vector2 lastXZ;
    bool hasLastXZ;

    #region 초기화

    void Awake()
    {
        Instance = this;
        BuildMissions();

        if (treasureRules == null || treasureRules.Count == 0)
        {
            treasureRules = new List<TreasureRule>();
            foreach (string n in TreasureNames)
                treasureRules.Add(new TreasureRule { speciesName = n, keywords = new[] { n } });
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (submarine == null)
        {
            SubmarineController sc = FindAnyObjectByType<SubmarineController>();
            if (sc != null) submarine = sc.transform;
        }
        if (depthSettings == null) depthSettings = FindAnyObjectByType<DepthSettings>();
        if (profile == null) profile = FindAnyObjectByType<UnderwaterProfile>();

        // 배터리/탐조등 값은 이름이 달라도 찾도록 후보 이름으로 읽는다
        SubmarineSystems systems = FindAnyObjectByType<SubmarineSystems>();
        if (systems != null)
        {
            batteryAcc = new Accessor(systems, "battery", "currentBattery", "Battery", "CurrentBattery");
            maxBatteryAcc = new Accessor(systems, "maxBattery", "MaxBattery");
            lightAcc = new Accessor(systems, "isLightOn", "IsLightOn", "lightOn", "LightOn");

            if (!batteryAcc.Valid) Debug.LogWarning("[Mission] SubmarineSystems에서 배터리 변수를 찾지 못했습니다. (배터리 임무 동작 안 함)");
            if (!lightAcc.Valid) Debug.LogWarning("[Mission] SubmarineSystems에서 탐조등 상태 변수를 찾지 못했습니다. (탐조등 임무 동작 안 함)");
        }

        if (autoCompleteStart) Complete("start");
    }

    void BuildMissions()
    {
        missions.Clear();
        byId.Clear();

        Add("start", "새로운 출발", "탐사를 시작하자!");
        Add("basics", "항해의 기초", "조작법을 확인하자!");
        Add("scan1", "첫 수확", "스캔을 1회 완료하자!", 1);
        Add("scan4", "탐사 입문자", "스캔을 4회 완료하자!", 4);
        Add("scan8", "탐사 숙련자", "스캔을 8회 완료하자!", 8);
        Add("scan15", "탐사 달인", "스캔을 15회 완료하자!", 15);
        Add("light", "길을 비추는 자", "탐조등으로 배터리를 10%이상 소모하자!", 10, "%", "0.#");
        Add("battery", "자원고갈", "배터리를 경고가 뜰때까지 소모하자!");
        Add("twilight", "깊은 곳으로...", "약광층으로 이동하자!");
        Add("midnight", "더 깊은 곳으로...", "무광층으로 이동하자!");
        Add("ping", "계획적인 사람", "미니맵에서 마커를 찍어보자!");
        Add("marathon", "잠수 마라톤", "4219.5m를 수평이동하자!", 4219.5f, "m", "0.#");

        string[] names =
        {
            "아기복어를 발견하자!", "게를 발견하자!", "소라껍데기를 발견하자!", "문어를 발견하자!",
            "진주조개를 발견하자!", "해삼을 발견하자!", "해마를 발견하자!", "바다조개를 발견하자!",
            "성게를 발견하자!", "새우를 발견하자!", "불가사리를 발견하자!"
        };
        for (int i = 0; i < names.Length; i++)
            Add("t" + (i + 1), $"바닷속 보물들 - {i + 1}", names[i]);

        Add("collector", "보물 수집가", "바닷속 보물들 임무를 전부 완료하자!", 11);
        Add("diligent", "성실한 사람", "임무를 10개 이상 완료하자!", 10);
        Add("return", "임무 완료", "임무 10개 이상을 완료하고 복귀하자!");
        Add("elite", "엘리트", "임무를 20개 이상 완료하자!", 20);
    }

    void Add(string id, string title, string desc, float target = 1f, string unit = "", string format = "0")
    {
        var m = new Mission { id = id, title = title, description = desc, target = target, unit = unit, format = format };
        missions.Add(m);
        byId[id] = m;
    }

    #endregion

    #region 외부에서 부르는 보고 함수

    // 스캔이 완료될 때 (SubmarineScanner에서 호출)
    public static void ReportScan(Scannable s)
    {
        if (Instance != null) Instance.OnScan(s);
        ExpeditionTracker.NoteScan(s);
    }

    // 미니맵에 핑이 찍힐 때 (SubmarineMinimap에서 호출)
    public static void ReportPing()
    {
        if (Instance != null) Instance.Complete("ping");
        ExpeditionTracker.NotePing();
    }

    // 홈 화면의 시작 버튼을 눌렀을 때 (홈 화면 만들면 호출)
    public static void ReportGameStart() { if (Instance != null) Instance.Complete("start"); }

    // esc 후 귀환 버튼을 눌렀을 때 (임시: 지금은 아무 데서도 부르지 않음)
    public static void ReportReturn()
    {
        if (Instance != null && Instance.CompletedCount >= 10) Instance.Complete("return");
    }

    #endregion

    #region 판정

    void Update()
    {
        // 조작법 창을 열면 달성
        if (ControlsHelp.IsOpen) Complete("basics");

        if (submarine == null) return;

        UpdateDepth();
        UpdateBattery();
        UpdateDistance();
        UpdateMeta();
    }

    void OnScan(Scannable s)
    {
        if (s == null) return;

        // 스캔 횟수 임무
        AddProgress("scan1", 1);
        AddProgress("scan4", 1);
        AddProgress("scan8", 1);
        AddProgress("scan15", 1);

        // 보물 임무 (종 매칭)
        string id = s.Id != null ? s.Id.ToString() : "";
        string disp = GetDisplayName(s);
        string objName = s.gameObject.name;

        if (logScans)
            Debug.Log($"[Mission] 스캔 완료: Id='{id}', 이름='{disp}', 오브젝트='{objName}'");

        for (int i = 0; i < treasureRules.Count; i++)
            if (Matches(treasureRules[i], id, disp, objName))
                Complete("t" + (i + 1));
    }

    static bool Matches(TreasureRule r, string id, string disp, string objName)
    {
        if (Has(id, r.speciesName) || Has(disp, r.speciesName) || Has(objName, r.speciesName)) return true;
        if (r.keywords == null) return false;
        foreach (string k in r.keywords)
            if (Has(id, k) || Has(disp, k) || Has(objName, k)) return true;
        return false;
    }

    static bool Has(string source, string key)
    {
        return !string.IsNullOrEmpty(source) && !string.IsNullOrEmpty(key)
            && source.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static string GetDisplayName(Scannable s)
    {
        foreach (string n in new[] { "displayName", "DisplayName" })
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo fi = typeof(Scannable).GetField(n, f);
            if (fi != null) return fi.GetValue(s) as string ?? "";
            PropertyInfo pi = typeof(Scannable).GetProperty(n, f);
            if (pi != null) return pi.GetValue(s) as string ?? "";
        }
        return "";
    }

    void UpdateDepth()
    {
        Vector3 p = submarine.position;
        float depth = depthSettings != null
            ? depthSettings.ToDisplayDepth(p.y)
            : Mathf.Max(0f, (surfaceY - p.y) * metersPerUnitY);

        float twilight = profile != null ? profile.photicBottom : twilightTopMeters;
        float midnight = profile != null ? profile.twilightBottom : midnightTopMeters;

        if (depth >= twilight) Complete("twilight");
        if (depth >= midnight) Complete("midnight");
    }

    void UpdateBattery()
    {
        if (batteryAcc == null || !batteryAcc.Valid) return;

        float b = Convert.ToSingle(batteryAcc.Get());
        float max = (maxBatteryAcc != null && maxBatteryAcc.Valid) ? Convert.ToSingle(maxBatteryAcc.Get()) : 100f;
        float pct = max > 0f ? b / max * 100f : b;

        // 탐조등이 켜져 있는 동안 줄어든 배터리 양을 누적
        // (주의: 추진 등 다른 소모도 같이 포함됨. 정확히 하려면 SubmarineSystems의 탐조등 소모식 사용)
        bool lightOn = lightAcc != null && lightAcc.Valid && Convert.ToBoolean(lightAcc.Get());
        if (prevBatteryPercent >= 0f && lightOn && pct < prevBatteryPercent)
        {
            lightUsedPercent += prevBatteryPercent - pct;
            SetProgress("light", lightUsedPercent);
        }
        prevBatteryPercent = pct;

        if (pct <= lowBatteryPercent) Complete("battery");
    }

    void UpdateDistance()
    {
        Vector3 p = submarine.position;
        Vector2 xz = new Vector2(p.x, p.z);

        if (hasLastXZ)
        {
            float d = Vector2.Distance(xz, lastXZ);
            if (d < 100f) AddProgress("marathon", d);   // 순간이동은 무시
        }
        lastXZ = xz;
        hasLastXZ = true;
    }

    void UpdateMeta()
    {
        int treasures = 0;
        for (int i = 1; i <= 11; i++)
            if (byId["t" + i].completed) treasures++;
        SetProgress("collector", treasures);

        SetProgress("diligent", CompletedCount);
        SetProgress("elite", CompletedCount);
    }

    #endregion

    #region 진행도

    void Complete(string id)
    {
        if (byId.TryGetValue(id, out Mission m)) Complete(m);
    }

    void Complete(Mission m)
    {
        if (m.completed) return;
        m.progress = m.target;
        m.completed = true;
        CompletedCount++;
        MissionCompleted?.Invoke(m);
    }

    void SetProgress(string id, float value)
    {
        if (!byId.TryGetValue(id, out Mission m) || m.completed) return;
        if (value >= m.target) Complete(m);
        else m.progress = Mathf.Max(0f, value);
    }

    void AddProgress(string id, float amount)
    {
        if (byId.TryGetValue(id, out Mission m) && !m.completed)
            SetProgress(id, m.progress + amount);
    }

    #endregion

    // 변수 이름을 몰라도 후보 이름 중 있는 것을 읽어오는 도우미
    class Accessor
    {
        readonly object target;
        readonly MemberInfo member;
        public bool Valid => member != null;

        public Accessor(object target, params string[] names)
        {
            this.target = target;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (string n in names)
            {
                FieldInfo fi = target.GetType().GetField(n, f);
                if (fi != null) { member = fi; return; }
                PropertyInfo pi = target.GetType().GetProperty(n, f);
                if (pi != null && pi.CanRead) { member = pi; return; }
            }
        }

        public object Get()
        {
            if (member is FieldInfo fi) return fi.GetValue(target);
            return ((PropertyInfo)member).GetValue(target);
        }
    }
}