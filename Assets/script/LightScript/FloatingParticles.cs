using UnityEngine;

// 물속에 떠다니는 작은 입자(부유물). 카메라 주변 상자 안에만 뿌린다
// 입자는 월드에 고정되어 있어서 잠수정이 움직이면 뒤로 스쳐 지나간다
// 전용 셰이더가 주변광과 탐조등 빛을 계산해서, 탐조등 빛 안에 든 입자가 밝게 보인다
// 입자 수는 수심대 시스템의 값(CurrentParticleDensity)을 따른다
public class FloatingParticles : MonoBehaviour
{
    [Tooltip("입자 재질 (Light/FloatingParticle 셰이더)")]
    public Material material;

    [Tooltip("카메라 주변에 입자를 뿌리는 상자 크기 (m)")]
    public Vector3 boxSize = new Vector3(30f, 20f, 30f);

    [Tooltip("수심대 시스템의 입자 수에 곱하는 배율")]
    public float countScale = 10f;

    [Tooltip("수심대 시스템이 없을 때 쓰는 입자 수")]
    public float fallbackCount = 1000f;

    [Tooltip("입자 하나가 살아 있는 시간 (초)")]
    public float lifetime = 12f;

    public float minSize = 0.02f;
    public float maxSize = 0.05f;

    [Tooltip("입자가 흘러가는 속도 (m/s)")]
    public float drift = 0.05f;

    public Color color = new Color(0.8f, 0.9f, 1f, 1f);

    const int MaxParticles = 25000;

    ParticleSystem ps;

    void Awake()
    {
        ps = GetComponent<ParticleSystem>();
        if (ps == null) ps = gameObject.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.prewarm = true;                                        // 시작하자마자 가득 차 있게
        main.simulationSpace = ParticleSystemSimulationSpace.World; // 입자는 제자리에, 잠수정만 움직인다
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime * 1.3f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = color;
        main.gravityModifier = 0f;
        main.maxParticles = MaxParticles;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = boxSize;

        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-drift, drift);
        velocity.y = new ParticleSystem.MinMaxCurve(-drift, drift * 0.3f);   // 살짝 가라앉는 쪽이 많게
        velocity.z = new ParticleSystem.MinMaxCurve(-drift, drift);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = drift;
        noise.frequency = 0.2f;

        // 생길 때와 사라질 때 서서히 나타났다 사라지게
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var rend = GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = material;
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        // 셰이더가 받는 꼭짓점 정보 (위치, 색, UV)
        rend.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
        });

        FollowCamera();
        ApplyCount();
        ps.Play();
    }

    void LateUpdate()
    {
        FollowCamera();
        ApplyCount();
    }

    void FollowCamera()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 pos = cam.transform.position;

        // 상자가 수면 위로 올라가지 않게 한다
        var sys = DepthZoneSystem.Instance;
        if (sys != null && sys.depthSettings != null)
            pos.y = Mathf.Min(pos.y, sys.depthSettings.surfaceY - boxSize.y * 0.5f);

        transform.SetPositionAndRotation(pos, Quaternion.identity);
    }

    void ApplyCount()
    {
        var sys = DepthZoneSystem.Instance;
        float count = (sys != null ? sys.CurrentParticleDensity : fallbackCount) * countScale;
        var emission = ps.emission;
        emission.rateOverTime = Mathf.Min(count, MaxParticles) / Mathf.Max(0.1f, lifetime);
    }
}
