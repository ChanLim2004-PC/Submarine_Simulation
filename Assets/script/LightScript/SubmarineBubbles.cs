using UnityEngine;

// 잠수정에서 나오는 거품
//   프로펠러 거품: 움직일 때 프로펠러 뒤로 잔거품이 뿜어져 나와 소용돌이치다 위로 올라간다
//   선체 거품: 상승·하강할 때 선체 주변에서 올라온다 (멈춰 있어도 조금씩 샌다)
//   주변 거품: 잠수정 주위 물속에서 가끔 거품 무리가 한꺼번에 올라온다
// 프로펠러 스크립트(PropellerEffects)가 시작할 때 붙여 준다. 조작 파트 코드는 읽기만 한다
public class SubmarineBubbles : MonoBehaviour
{
    [Tooltip("거품 재질. 비워 두면 Resources/Light/SubmarineBubble을 쓴다")]
    public Material material;

    [Header("프로펠러 거품")]
    [Tooltip("최고 속도일 때 초당 잔거품 수")]
    public float propellerRate = 600f;
    [Tooltip("최고 속도일 때 초당 큰 거품 수")]
    public float propellerBigRate = 30f;
    [Tooltip("이 속도(m/s)에서 거품이 최대")]
    public float fullSpeed = 6f;

    [Header("선체 거품")]
    [Tooltip("빠르게 상승·하강할 때 초당 거품 수")]
    public float hullRate = 150f;
    [Tooltip("이 수직 속도(m/s)에서 거품이 최대")]
    public float fullVerticalSpeed = 3f;
    [Tooltip("선체 거품이 나오는 범위 (잠수정 기준, m)")]
    public Vector3 hullSize = new Vector3(2f, 0.5f, 5f);
    [Tooltip("멈춰 있을 때도 선체에서 새어 나오는 초당 거품 수")]
    public float idleRate = 15f;

    [Header("주변 거품")]
    [Tooltip("거품 무리가 올라오는 간격 (초, 최소~최대). 최대가 0이면 끔")]
    public Vector2 ambientInterval = new Vector2(0.4f, 1.2f);
    [Tooltip("무리 하나의 거품 수 (최소~최대)")]
    public Vector2Int ambientCount = new Vector2Int(15, 35);
    [Tooltip("거품 무리가 생기는 범위 (잠수정 기준, m)")]
    public Vector3 ambientSize = new Vector3(24f, 4f, 24f);

    Transform submarine;
    Rigidbody body;
    ParticleSystem propellerBubbles;
    ParticleSystem hullBubbles;
    ParticleSystem ambientBubbles;
    float bigCarry;
    float nextAmbientTime;

    // hubWorld: 프로펠러 중심의 월드 위치
    public void Setup(Transform submarineRoot, Rigidbody submarineBody, Vector3 hubWorld)
    {
        submarine = submarineRoot;
        body = submarineBody;
        if (material == null) material = Resources.Load<Material>("Light/SubmarineBubble");
        if (material == null)
        {
            Debug.LogWarning("[거품] 거품 재질(Resources/Light/SubmarineBubble)을 찾지 못했습니다.", this);
            enabled = false;
            return;
        }

        // 프로펠러: 뒤쪽으로 좁은 원뿔 모양으로 뿜는다
        propellerBubbles = CreateEmitter("PropellerBubbles", hubWorld, 0.018f, 0.045f, 1.5f, 3.2f, 0.6f);
        propellerBubbles.transform.rotation = Quaternion.LookRotation(-submarine.forward, submarine.up);
        var propShape = propellerBubbles.shape;
        propShape.shapeType = ParticleSystemShapeType.Cone;
        propShape.angle = 22f;
        propShape.radius = 0.3f;
        // 나온 직후에는 잠수정 속도를 일부 이어받아, 빠르게 갈 때도 프로펠러 뒤에 거품 기둥이 붙어 보인다
        var propMainInit = propellerBubbles.main;
        propMainInit.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
        var inherit = propellerBubbles.inheritVelocity;
        inherit.enabled = true;
        inherit.mode = ParticleSystemInheritVelocityMode.Initial;
        inherit.curve = 0.65f;
        // 막 나왔을 때 가장 진하고, 퍼지면서 옅어진다
        var propFade = propellerBubbles.colorOverLifetime;
        var propGradient = new Gradient();
        propGradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.4f, 0.5f), new GradientAlphaKey(0f, 1f) });
        propFade.color = propGradient;
        var propLimit = propellerBubbles.limitVelocityOverLifetime;
        propLimit.drag = 1.6f;

        hullBubbles = CreateEmitter("HullBubbles", submarine.position, 0.018f, 0.04f, 2f, 4f, 0.35f);
        var hullShape = hullBubbles.shape;
        hullShape.shapeType = ParticleSystemShapeType.Box;
        hullShape.scale = hullSize;
        var hullMain = hullBubbles.main;
        hullMain.startColor = new Color(1f, 1f, 1f, 0.5f);   // 프로펠러 거품보다 옅게

        // 주변 거품은 한 점 근처에서 무리로 내보낸다 (위치는 내보낼 때 정함)
        ambientBubbles = CreateEmitter("AmbientBubbles", submarine.position, 0.02f, 0.06f, 6f, 10f, 0.3f);
        var ambientShape = ambientBubbles.shape;
        ambientShape.shapeType = ParticleSystemShapeType.Sphere;
        ambientShape.radius = 0.35f;
        var ambientMain = ambientBubbles.main;
        ambientMain.startColor = new Color(1f, 1f, 1f, 0.5f);
    }

    ParticleSystem CreateEmitter(string emitterName, Vector3 worldPos, float minSize, float maxSize, float minLife, float maxLife, float turbulence)
    {
        var go = new GameObject(emitterName);
        go.transform.SetParent(submarine, false);
        go.transform.position = worldPos;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // 나온 거품은 잠수정을 따라오지 않는다
        main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = Color.white;
        main.gravityModifier = 0f;
        main.maxParticles = 3000;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.enabled = true;

        // 뿜어져 나온 속도는 물의 저항으로 금방 줄어든다
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.drag = 2.5f;
        limit.multiplyDragByParticleSize = false;
        limit.multiplyDragByParticleVelocity = false;

        // 위로 떠오른다. 거품마다 속도가 달라 무리가 위아래로 길게 늘어진다
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
        velocity.y = new ParticleSystem.MinMaxCurve(0.35f, 1.5f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);

        // 올라가며 지그재그로 흔들린다
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = turbulence;
        noise.frequency = 1.4f;
        noise.scrollSpeed = 0.6f;
        noise.octaveCount = 2;
        noise.damping = true;

        // 올라갈수록 조금 커진다
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.75f, 1f, 1.25f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = material;
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        rend.minParticleSize = 0.004f;   // 멀어져도 몇 픽셀 크기는 유지해서 깜빡이는 점으로 부서지지 않게
        rend.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
        });

        ps.Play();
        return ps;
    }

    void Update()
    {
        if (body == null || propellerBubbles == null) return;
        Vector3 v = body.linearVelocity;

        // 프로펠러: 빠를수록 많이, 세게 뿜는다
        float thrust = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(v, submarine.forward)) / Mathf.Max(0.01f, fullSpeed));
        var propEmission = propellerBubbles.emission;
        // 속도의 제곱에 비례: 잠수정이 빠를수록 거품이 뒤로 길게 퍼지므로, 그만큼 더 많이 뿜어야 빽빽해 보인다
        propEmission.rateOverTime = propellerRate * thrust * thrust;
        var propMain = propellerBubbles.main;
        propMain.startSpeed = new ParticleSystem.MinMaxCurve(0.4f + 1.2f * thrust, 1.0f + 3.0f * thrust);

        // 잔거품 사이에 큰 거품을 드문드문 섞는다
        bigCarry += propellerBigRate * thrust * Time.deltaTime;
        while (bigCarry >= 1f)
        {
            bigCarry -= 1f;
            var big = new ParticleSystem.EmitParams { startSize = Random.Range(0.05f, 0.1f) };
            propellerBubbles.Emit(big, 1);
        }

        // 선체: 천천히 움직일 때는 새는 거품만
        float vertical = Mathf.Clamp01((Mathf.Abs(v.y) - 0.3f) / Mathf.Max(0.01f, fullVerticalSpeed));
        var hullEmission = hullBubbles.emission;
        hullEmission.rateOverTime = idleRate + hullRate * vertical;

        // 주변: 잠수정보다 조금 아래의 한 지점에서 무리로 올라온다
        if (ambientInterval.y > 0f && Time.time >= nextAmbientTime)
        {
            nextAmbientTime = Time.time + Random.Range(ambientInterval.x, ambientInterval.y);
            Vector3 offset = new Vector3(
                Random.Range(-0.5f, 0.5f) * ambientSize.x,
                -3f + Random.Range(-0.5f, 0.5f) * ambientSize.y,
                Random.Range(-0.5f, 0.5f) * ambientSize.z);
            var cluster = new ParticleSystem.EmitParams
            {
                position = submarine.position + offset,
                applyShapeToPosition = true
            };
            int count = Random.Range(ambientCount.x, ambientCount.y + 1);
            for (int i = 0; i < count; i++)
            {
                // 잔거품이 대부분이고 큰 거품은 드물게
                float t = Random.value;
                cluster.startSize = Mathf.Lerp(0.02f, 0.08f, t * t * t);
                ambientBubbles.Emit(cluster, 1);
            }
        }
    }
}
