using UnityEngine;

// 잠수정 모터·프로펠러 소리
// 멈춰 있을 때는 낮게 깔리고, 빨라질수록 커지면서 음높이가 올라간다
// 프로펠러 스크립트(PropellerEffects)가 시작할 때 붙여 준다. 조작 파트 코드는 읽기만 한다
public class SubmarineMotorSound : MonoBehaviour
{
    [Tooltip("반복 재생할 모터 소리. 비워 두면 Resources/Light/SubmarineMotor를 쓴다")]
    public AudioClip clip;

    [Tooltip("멈춰 있을 때 소리 크기")]
    [Range(0f, 1f)] public float idleVolume = 0.06f;
    [Tooltip("최고 속도일 때 소리 크기")]
    [Range(0f, 1f)] public float maxVolume = 0.45f;

    [Tooltip("멈춰 있을 때 음높이 (1 = 원래 소리)")]
    public float idlePitch = 0.6f;
    [Tooltip("최고 속도일 때 음높이")]
    public float maxPitch = 1.4f;

    [Tooltip("이 속도(m/s)에서 소리가 최대")]
    public float fullSpeed = 6f;
    [Tooltip("위아래로 움직일 때 소리에 반영되는 정도 (0 = 앞뒤 속도만)")]
    [Range(0f, 1f)] public float verticalWeight = 0.5f;
    [Tooltip("소리가 속도 변화를 따라가는 빠르기. 클수록 즉시 반응")]
    public float response = 2.5f;

    [Tooltip("깊은 곳에서 통과시키는 최고 주파수 (Hz). 배경음처럼 내려갈수록 먹먹해진다")]
    public float deepCutoff = 1200f;
    [Tooltip("이 표시 수심(m)에서 가장 먹먹해진다")]
    public float fullDepth = 1000f;

    const float ShallowCutoff = 8000f;

    Transform submarine;
    Rigidbody body;
    AudioSource source;
    AudioLowPassFilter lowPass;
    float level;   // 0 = 멈춤, 1 = 최고 속도 (부드럽게 따라감)

    public void Setup(Transform submarineRoot, Rigidbody submarineBody)
    {
        submarine = submarineRoot;
        body = submarineBody;
        if (clip == null) clip = Resources.Load<AudioClip>("Light/SubmarineMotor");
        if (clip == null)
        {
            Debug.LogWarning("[모터 소리] 음원(Resources/Light/SubmarineMotor)을 찾지 못했습니다.", this);
            enabled = false;
            return;
        }

        // 소리 전용 자식 오브젝트 (다른 소리 설정과 섞이지 않게)
        var go = new GameObject("MotorSound");
        go.transform.SetParent(submarine, false);
        source = go.AddComponent<AudioSource>();
        lowPass = go.AddComponent<AudioLowPassFilter>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;   // 잠수정 안에서 듣는 소리라 카메라 위치와 상관없이 같은 크기
        source.volume = idleVolume;
        source.pitch = idlePitch;
        source.Play();
    }

    void Update()
    {
        if (source == null || body == null) return;
        Vector3 v = body.linearVelocity;
        float forward = Mathf.Abs(Vector3.Dot(v, submarine.forward));
        float vertical = Mathf.Abs(v.y) * verticalWeight;
        float target = Mathf.Clamp01(Mathf.Max(forward, vertical) / Mathf.Max(0.01f, fullSpeed));
        level = Mathf.Lerp(level, target, 1f - Mathf.Exp(-response * Time.deltaTime));

        source.volume = Mathf.Lerp(idleVolume, maxVolume, level);
        source.pitch = Mathf.Lerp(idlePitch, maxPitch, level);

        var sys = DepthZoneSystem.Instance;
        float depth = sys != null ? sys.CurrentDepth : 0f;
        float t = Mathf.Clamp01(depth / Mathf.Max(1f, fullDepth));
        lowPass.cutoffFrequency = ShallowCutoff * Mathf.Pow(deepCutoff / ShallowCutoff, t);
    }
}
