using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 탐사 중 통계를 모은다. GameFlow가 Begin/End를 부른다.
public class ExpeditionTracker : MonoBehaviour
{
    public static ExpeditionTracker Instance { get; private set; }

    public class PhotoData
    {
        public byte[] png;
        public string label;
    }

    // 이번 탐사에서 찍은 사진 (CodexManager가 AddPhoto로 넣는다)
    public static readonly List<PhotoData> Photos = new List<PhotoData>();

    public bool Running { get; private set; }
    public ExpeditionStats Stats { get; private set; } = new ExpeditionStats();

    readonly HashSet<string> speciesIds = new HashSet<string>();
    SubmarineController sub;
    Transform subT;
    MemberAccessor batteryAcc, maxBatteryAcc, lightAcc;

    Vector3 lastPos;
    bool hasLast;
    float prevBattery = -1f;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    #region 외부 보고

    public static void NoteScan(Scannable s)
    {
        if (Instance == null || !Instance.Running || s == null) return;
        Instance.Stats.scanCount++;
        Instance.speciesIds.Add(s.Id != null ? s.Id.ToString() : s.gameObject.name);
        Instance.Stats.speciesCount = Instance.speciesIds.Count;
    }

    public static void NotePing()
    {
        if (Instance != null && Instance.Running) Instance.Stats.pingCount++;
    }

    // CodexManager에서 스캔 사진을 만들 때 호출
    public static void AddPhoto(Texture2D tex, string label)
    {
        if (Instance == null || !Instance.Running || tex == null) return;
        try
        {
            Photos.Add(new PhotoData { png = tex.EncodeToPNG(), label = label });
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Expedition] 사진을 저장용으로 변환하지 못했습니다: " + e.Message);
        }
    }

    #endregion

    public void Begin()
    {
        Stats = new ExpeditionStats();
        speciesIds.Clear();
        Photos.Clear();
        hasLast = false;
        prevBattery = -1f;

        if (sub == null) sub = FindAnyObjectByType<SubmarineController>();
        subT = sub != null ? sub.transform : null;

        SubmarineSystems systems = FindAnyObjectByType<SubmarineSystems>();
        if (systems != null)
        {
            batteryAcc = new MemberAccessor(systems, "battery", "currentBattery", "Battery", "CurrentBattery");
            maxBatteryAcc = new MemberAccessor(systems, "maxBattery", "MaxBattery");
            lightAcc = new MemberAccessor(systems, "isLightOn", "IsLightOn", "lightOn", "LightOn");
        }

        Running = true;
    }

    public void End()
    {
        Running = false;
        Stats.averageSpeed = Stats.durationSec > 0f ? Stats.horizontalMeters / Stats.durationSec : 0f;
    }

    void Update()
    {
        if (!Running || subT == null) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;      // 일시정지 중에는 기록하지 않음

        MissionManager mm = MissionManager.Instance;
        Stats.durationSec += dt;

        // 이동 거리
        Vector3 p = subT.position;
        if (hasLast)
        {
            float k = mm != null ? mm.metersPerUnitY : 5f;
            float h = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(lastPos.x, lastPos.z));
            float v = Mathf.Abs(p.y - lastPos.y);
            if (h < 100f) Stats.horizontalMeters += h;
            if (v < 50f) Stats.verticalMeters += v * k;
        }
        lastPos = p;
        hasLast = true;

        if (sub != null) Stats.maxSpeed = Mathf.Max(Stats.maxSpeed, sub.CurrentSpeed);

        // 수심, 수층별 체류 시간
        float depth = GetDepth(p, mm);
        Stats.maxDepthMeters = Mathf.Max(Stats.maxDepthMeters, depth);

        float twilight = mm != null && mm.profile != null ? mm.profile.photicBottom : (mm != null ? mm.twilightTopMeters : 200f);
        float midnight = mm != null && mm.profile != null ? mm.profile.twilightBottom : (mm != null ? mm.midnightTopMeters : 1000f);
        if (depth >= midnight) Stats.secMidnight += dt;
        else if (depth >= twilight) Stats.secTwilight += dt;
        else Stats.secPhotic += dt;

        // 배터리, 탐조등
        if (batteryAcc != null && batteryAcc.Valid)
        {
            float b = Convert.ToSingle(batteryAcc.Get());
            float max = (maxBatteryAcc != null && maxBatteryAcc.Valid) ? Convert.ToSingle(maxBatteryAcc.Get()) : 100f;
            float pct = max > 0f ? b / max * 100f : b;

            if (prevBattery >= 0f && pct < prevBattery) Stats.batteryUsedPercent += prevBattery - pct;
            prevBattery = pct;
            Stats.finalBatteryPercent = pct;
        }
        if (lightAcc != null && lightAcc.Valid && Convert.ToBoolean(lightAcc.Get()))
            Stats.lightSeconds += dt;
    }

    static float GetDepth(Vector3 p, MissionManager mm)
    {
        if (mm != null && mm.depthSettings != null) return mm.depthSettings.ToDisplayDepth(p.y);
        float surfaceY = mm != null ? mm.surfaceY : 0f;
        float k = mm != null ? mm.metersPerUnitY : 5f;
        return Mathf.Max(0f, (surfaceY - p.y) * k);
    }
}

// 변수 이름을 몰라도 후보 이름 중 있는 것을 읽어오는 도우미
public class MemberAccessor
{
    readonly object target;
    readonly MemberInfo member;
    public bool Valid => member != null;

    public MemberAccessor(object target, params string[] names)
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