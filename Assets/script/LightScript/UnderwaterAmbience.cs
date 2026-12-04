using UnityEngine;

// 수중 배경음. 반복 재생하면서 깊이 내려갈수록 소리를 먹먹하게(고음 차단) 만든다
// 수심은 DepthZoneSystem의 표시 수심을 그대로 쓴다
// 음원의 끝과 처음이 매끄럽게 이어지지 않아도 되도록, 두 개의 재생기를 겹쳐서 넘긴다
public class UnderwaterAmbience : MonoBehaviour
{
    [Tooltip("반복 재생할 배경음")]
    public AudioClip clip;

    [Range(0f, 1f)] public float volume = 0.5f;

    [Tooltip("수면 근처에서 통과시키는 최고 주파수 (Hz)")]
    public float shallowCutoff = 5000f;

    [Tooltip("깊은 곳에서 통과시키는 최고 주파수 (Hz). 낮을수록 먹먹하다")]
    public float deepestCutoff = 140f;

    [Tooltip("이 표시 수심(m)에서 가장 먹먹해진다")]
    public float fullDepth = 1000f;

    [Tooltip("깊은 곳에서 음높이를 얼마나 낮출지 (1 = 그대로)")]
    public float deepPitch = 0.85f;

    [Tooltip("반복될 때 끝과 처음을 겹치는 시간 (초)")]
    public float loopOverlap = 3f;

    readonly AudioSource[] sources = new AudioSource[2];
    readonly AudioLowPassFilter[] filters = new AudioLowPassFilter[2];
    int current;          // 지금 주로 들리는 재생기
    bool crossing;        // 다음 재생기로 넘어가는 중

    void Awake()
    {
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject("AmbienceSource" + i);
            go.transform.SetParent(transform, false);
            sources[i] = go.AddComponent<AudioSource>();
            filters[i] = go.AddComponent<AudioLowPassFilter>();
            sources[i].clip = clip;
            sources[i].loop = false;
            sources[i].playOnAwake = false;
            sources[i].spatialBlend = 0f;   // 위치와 상관없이 항상 같은 크기로 들린다
            sources[i].volume = 0f;
        }
    }

    void OnEnable()
    {
        if (clip == null) return;
        current = 0;
        crossing = false;
        sources[0].time = 0f;
        sources[0].Play();
        sources[1].Stop();
    }

    void Update()
    {
        if (clip == null) return;
        var sys = DepthZoneSystem.Instance;
        float depth = sys != null ? sys.CurrentDepth : 0f;
        float t = Mathf.Clamp01(depth / Mathf.Max(1f, fullDepth));

        // 주파수는 귀에 로그로 들리므로 지수 보간한다
        float cutoff = shallowCutoff * Mathf.Pow(deepestCutoff / shallowCutoff, t);
        float pitch = Mathf.Lerp(1f, deepPitch, t);

        var a = sources[current];
        var b = sources[1 - current];
        float overlap = Mathf.Clamp(loopOverlap, 0.1f, clip.length * 0.4f);
        float remaining = clip.length - a.time;

        // 끝이 가까워지면 다른 재생기를 처음부터 틀어 겹친다
        if (!crossing && a.isPlaying && remaining <= overlap)
        {
            b.time = 0f;
            b.Play();
            crossing = true;
        }

        float mix = crossing ? Mathf.Clamp01(1f - remaining / overlap) : 0f;
        if (crossing && (!a.isPlaying || mix >= 1f))
        {
            // 완전히 넘어갔다
            a.Stop();
            current = 1 - current;
            crossing = false;
            mix = 0f;
            a = sources[current];
            b = sources[1 - current];
        }
        else if (!crossing && !a.isPlaying)
        {
            a.time = 0f;   // 도감 등으로 멈췄다 끝난 경우 다시 시작
            a.Play();
        }

        // 같은 세기로 섞는다 (합쳐도 크기가 출렁이지 않게)
        a.volume = volume * Mathf.Cos(mix * Mathf.PI * 0.5f);
        b.volume = crossing ? volume * Mathf.Sin(mix * Mathf.PI * 0.5f) : 0f;

        for (int i = 0; i < 2; i++)
        {
            filters[i].cutoffFrequency = cutoff;
            sources[i].pitch = pitch;
        }
    }
}
