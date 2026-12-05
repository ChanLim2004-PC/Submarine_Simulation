using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public class ReportPhoto
{
    public string file;     // photos 폴더 안의 파일 이름
    public string label;    // 사진 이름 (스캔 대상)
}

[Serializable]
public class ReportMission
{
    public string id;
    public string title;
    public string description;
}

[Serializable]
public class ExpeditionStats
{
    public float durationSec;
    public float horizontalMeters;
    public float verticalMeters;
    public float maxDepthMeters;
    public float averageSpeed;
    public float maxSpeed;
    public float batteryUsedPercent;
    public float lightSeconds;
    public float finalBatteryPercent = -1f;
    public float secPhotic, secTwilight, secMidnight;
    public int scanCount;
    public int speciesCount;
    public int pingCount;
    public int missionsCompleted;
    public int missionsTotal;
}

[Serializable]
public class ExpeditionReport
{
    public int number;
    public string dateDisplay;
    public ExpeditionStats stats = new ExpeditionStats();
    public List<ReportMission> missions = new List<ReportMission>();
    public List<ReportPhoto> photos = new List<ReportPhoto>();
}

[Serializable]
public class MissionCount
{
    public string id;
    public int count;
}

[Serializable]
public class SaveData
{
    public int expeditionCount;
    public List<ExpeditionReport> reports = new List<ExpeditionReport>();
    public List<MissionCount> missionCounts = new List<MissionCount>();

    public int GetCount(string id)
    {
        foreach (MissionCount c in missionCounts)
            if (c.id == id) return c.count;
        return 0;
    }

    public void AddCount(string id)
    {
        foreach (MissionCount c in missionCounts)
            if (c.id == id) { c.count++; return; }
        missionCounts.Add(new MissionCount { id = id, count = 1 });
    }
}

public static class SaveSystem
{
    static SaveData data;

    static string Dir => Path.Combine(Application.persistentDataPath, "ExpeditionData");
    static string FilePath => Path.Combine(Dir, "save.json");
    public static string PhotoDir => Path.Combine(Dir, "photos");

    public static SaveData Data
    {
        get { if (data == null) Load(); return data; }
    }

    public static void Load()
    {
        data = null;
        try
        {
            if (File.Exists(FilePath))
                data = JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] 저장 파일을 읽지 못했습니다: " + e.Message);
        }

        if (data == null) data = new SaveData();
        if (data.reports == null) data.reports = new List<ExpeditionReport>();
        if (data.missionCounts == null) data.missionCounts = new List<MissionCount>();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] 저장하지 못했습니다: " + e.Message);
        }
    }

    public static string PhotoPath(string file) => Path.Combine(PhotoDir, file);

    // 모든 기록 삭제 (테스트용)
    public static void DeleteAll()
    {
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); }
        catch (Exception e) { Debug.LogWarning(e.Message); }
        data = new SaveData();
    }
}