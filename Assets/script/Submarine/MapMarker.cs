using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public enum MapMarkerType { Creature, Structure, Mission }

/// 지도에 표시할 대상에 붙인다.
public class MapMarker : MonoBehaviour
{
    public static readonly List<MapMarker> All = new List<MapMarker>();

    public MapMarkerType type = MapMarkerType.Structure;
    public string displayName = "구조물";
    [Tooltip("비워 두면 종류별 기본 모양(●◆★)을 쓴다")]
    public Sprite iconOverride;

    [Header("표시 조건")]
    [Tooltip("true면 항상 표시. false면 revealDistance 안에 들어와야 표시")]
    public bool alwaysVisible = true;
    public float revealDistance = 150f;

    void OnEnable()  { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public bool IsRevealed(Vector3 submarinePos)
    {
        // 생물: 해당 종을 스캔한 뒤에만 표시
        if (type == MapMarkerType.Creature && !IsScanned()) return false;

        if (alwaysVisible) return true;
        return (transform.position - submarinePos).sqrMagnitude <= revealDistance * revealDistance;
    }

    #region 스캔 여부 (Scannable의 목록 이름을 몰라도 동작하도록 리플렉션 사용)

    static MemberInfo scannedMember;
    static bool searched;

    bool IsScanned()
    {
        Scannable s = GetComponent<Scannable>();
        if (s == null) return false;

        IEnumerable set = GetScannedSet();
        if (set == null) return false;

        object id = s.Id;
        foreach (object o in set)
            if (Equals(o, id)) return true;
        return false;
    }

    static IEnumerable GetScannedSet()
    {
        if (!searched)
        {
            searched = true;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            // 이름에 "scan"이 들어간 static 목록(필드/프로퍼티)을 찾는다
            foreach (FieldInfo f in typeof(Scannable).GetFields(flags))
                if (IsScannedList(f.Name, f.FieldType)) { scannedMember = f; break; }

            if (scannedMember == null)
                foreach (PropertyInfo p in typeof(Scannable).GetProperties(flags))
                    if (IsScannedList(p.Name, p.PropertyType)) { scannedMember = p; break; }

            if (scannedMember == null)
                Debug.LogWarning("[MapMarker] Scannable에서 스캔 완료 목록을 찾지 못했습니다. 생물 마커가 표시되지 않습니다.");
            else
                Debug.Log($"[MapMarker] 스캔 목록 사용: Scannable.{scannedMember.Name}");
        }

        if (scannedMember is FieldInfo fi) return fi.GetValue(null) as IEnumerable;
        if (scannedMember is PropertyInfo pi) return pi.GetValue(null) as IEnumerable;
        return null;
    }

    static bool IsScannedList(string name, System.Type t)
    {
        return name.ToLower().Contains("scan")
            && typeof(IEnumerable).IsAssignableFrom(t)
            && t != typeof(string);
    }

    #endregion
}