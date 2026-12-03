using System.Collections.Generic;
using UnityEngine;

// 잠수정 탐조등. Searchlight 프리팹 루트에 붙어 있고, 잠수정 앞쪽에 자식으로 달아서 쓴다
// 조작 파트는 키 입력에서 Toggle()/SetOn()을 부르고, 배터리 계산 때 PowerDraw를 읽으면 된다
[ExecuteAlways]
public class SearchlightController : MonoBehaviour
{
    static readonly List<SearchlightController> active = new List<SearchlightController>();

    // 씬에 켜져 있는 탐조등 목록 (LightingQuery가 조명 판정에 사용)
    public static IReadOnlyList<SearchlightController> Active => active;

    [SerializeField] bool isOn = true;

    [Tooltip("켜져 있을 때 초당 배터리 소모량 (단위는 배터리 쪽에서 정함)")]
    [SerializeField] float powerWhenOn = 0.5f;

    [Tooltip("비워 두면 자식의 Light를 전부 사용")]
    public Light[] Lights;

    [Header("먼 곳까지 비추기")]
    [Tooltip("이 거리(m) 너머부터 밝기를 보정해 먼 지형까지 완만하게 어두워지게 한다")]
    [SerializeField] float reachStart = 8f;

    [Tooltip("보정으로 밝기를 올리는 최대 배율 (1 = 보정 없음)")]
    [SerializeField] float reachMaxGain = 6f;

    static readonly int PosId = Shader.PropertyToID("_UW_SearchlightPos");
    static readonly int DirId = Shader.PropertyToID("_UW_SearchlightDir");
    static readonly int ParamsId = Shader.PropertyToID("_UW_SearchlightParams");

    public bool IsOn => isOn;
    public float PowerDraw => isOn ? powerWhenOn : 0f;

    void Awake()
    {
        CollectLights();
        ApplyState();
    }

    void OnEnable()
    {
        if (!active.Contains(this)) active.Add(this);
    }

    void OnDisable()
    {
        active.Remove(this);
        Shader.SetGlobalVector(PosId, Vector4.zero);   // 거리 보정 끄기
    }

    void OnValidate()
    {
        // 인스펙터 체크박스로 바로 켜고 끌 수 있게
        CollectLights();
        ApplyState();
    }

    public void SetOn(bool on)
    {
        isOn = on;
        ApplyState();
    }

    public void Toggle() => SetOn(!isOn);

    // 수중 안개 셰이더에 탐조등 위치·방향을 넘긴다 (거리 보정용)
    void LateUpdate()
    {
        Vector3 pos = Vector3.zero;
        float widest = 0f;
        float range = 0f;
        int count = 0;
        if (isOn && Lights != null)
        {
            foreach (var l in Lights)
            {
                if (l == null || !l.isActiveAndEnabled || l.type != LightType.Spot) continue;
                pos += l.transform.position;
                widest = Mathf.Max(widest, l.spotAngle);
                range = Mathf.Max(range, l.range);
                count++;
            }
        }
        if (count == 0)
        {
            Shader.SetGlobalVector(PosId, Vector4.zero);
            return;
        }
        pos /= count;

        // 햇빛이 닿는 얕은 곳에서는 보정을 줄인다 (햇빛 받은 지형까지 밝아지지 않게)
        float gain = reachMaxGain;
        var sys = DepthZoneSystem.Instance;
        if (sys != null && sys.profile != null)
        {
            float sun = Mathf.Clamp01(sys.CurrentSunIntensity / Mathf.Max(0.0001f, sys.profile.sunSurfaceIntensity));
            gain = Mathf.Lerp(reachMaxGain, 1f, sun);
        }

        Vector3 dir = transform.forward;
        float cosOuter = Mathf.Cos(widest * 0.5f * Mathf.Deg2Rad);
        Shader.SetGlobalVector(PosId, new Vector4(pos.x, pos.y, pos.z, 1f));
        Shader.SetGlobalVector(DirId, new Vector4(dir.x, dir.y, dir.z, cosOuter));
        Shader.SetGlobalVector(ParamsId, new Vector4(reachStart, gain, 0.25f, range));
    }

    void CollectLights()
    {
        if (Lights == null || Lights.Length == 0)
            Lights = GetComponentsInChildren<Light>(true);
    }

    void ApplyState()
    {
        if (Lights == null) return;
        foreach (var l in Lights)
            if (l != null) l.enabled = isOn;
    }
}
