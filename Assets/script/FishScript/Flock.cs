using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Jobs;
using UnityEngine.Jobs;
using Unity.Collections;
using Unity.Burst;

public class Flock : MonoBehaviour
{
    [Header("Spawn Setup")]
    [SerializeField] private FlockUnit[] flockUnits;
    [SerializeField] private int flockSize;
    [SerializeField] private Vector3 spawnBounds;

    [Header("Speed Setup")]
    [Range(0, 10)]
    [SerializeField] private float _minSpeed;
    public float minSpeed { get { return _minSpeed; } }
    [Range(0, 10)]
    [SerializeField] private float _maxSpeed;
    public float maxSpeed { get { return _maxSpeed; } }

    [Header("Steering & Turn Inertia")]
    [Range(0.05f, 1.5f)]
    [SerializeField] private float turnSmoothTime = 0.35f; // 클수록 묵직하고 부드럽게 선회

    [Header("Detection Distances")]
    [Range(0, 10)]
    [SerializeField] private float _cohesionDistance;
    public float cohesionDistance { get { return _cohesionDistance; } }

    [Range(0, 10)]
    [SerializeField] private float _avoidanceDistance;
    public float avoidanceDistance { get { return _avoidanceDistance; } }

    [Range(0, 10)]
    [SerializeField] private float _aligementDistance;
    public float aligementDistance { get { return _aligementDistance; } }

    [Range(0, 50)]
    [SerializeField] private float _obstacleDistance = 18f;
    public float obstacleDistance { get { return _obstacleDistance; } }

    [Range(0, 100)]
    [SerializeField] private float _boundsDistance;
    public float boundsDistance { get { return _boundsDistance; } }

    [Header("Behaviour Weights")]
    [Range(0, 10)]
    [SerializeField] private float _cohesionWeight;
    public float cohesionWeight { get { return _cohesionWeight; } }

    [Range(0, 10)]
    [SerializeField] private float _avoidanceWeight;
    public float avoidanceWeight { get { return _avoidanceWeight; } }

    [Range(0, 10)]
    [SerializeField] private float _aligementWeight;
    public float aligementWeight { get { return _aligementWeight; } }

    [Range(0, 10)]
    [SerializeField] private float _boundsWeight;
    public float boundsWeight { get { return _boundsWeight; } }

    [Range(0, 100)]
    [SerializeField] private float _obstacleWeight = 25f;
    public float obstacleWeight { get { return _obstacleWeight; } }

    [Header("Camera & Move Setup")]
    [SerializeField] private float moveInterval = 3f;
    [SerializeField] private float wanderRadius = 30f;
    [SerializeField] private float moveSpeed = 5f;

    [Header("Camera Culling & Recycling Setup")]
    [SerializeField] private float maxFollowDistance = 100f;
    [SerializeField] private float spawnDistanceMin = 55f;
    [SerializeField] private float spawnDistanceMax = 95f;
    [SerializeField] private float spawnSpreadRadius = 35f;

    [Header("Ocean Layer Active Range (이 매니저가 켜질 수심 구간)")]
    [SerializeField] private float minActiveDepth = 0f;
    [SerializeField] private float maxActiveDepth = 0f;

    [Header("Obstacle & Terrain Avoidance (잠수함 + 지형 레이어 모두 체크)")]
    [SerializeField] private LayerMask terrainLayer;

    private Vector3 targetWanderPosition;
    private float timer;
    private Collider[] overlapBuffer = new Collider[8];
    private Vector3[] unitAvoidMemory;

    public FlockUnit[] allUnits { get; set; }

    private void Start()
    {
        GenerateUnits();
    }

    private void DepthSpawn(Camera cam)
    {
        if (cam == null || allUnits == null) return;

        float currentDepth = Mathf.Max(0f, 0f - cam.transform.position.y);
        float densityRatio;
        float fadeMargin = 20f;

        if (currentDepth >= minActiveDepth && currentDepth < maxActiveDepth)
        {
            if (currentDepth >= maxActiveDepth - fadeMargin)
            {
                densityRatio = Mathf.InverseLerp(maxActiveDepth, maxActiveDepth - fadeMargin, currentDepth);
            }
            else
            {
                densityRatio = 1.0f;
            }
        }
        else
        {
            densityRatio = 0f;
        }

        int activeCount = Mathf.RoundToInt(allUnits.Length * densityRatio);

        for (int i = 0; i < allUnits.Length; i++)
        {
            if (allUnits[i] != null)
            {
                bool shouldBeActive = i < activeCount;
                if (allUnits[i].gameObject.activeSelf != shouldBeActive)
                {
                    allUnits[i].gameObject.SetActive(shouldBeActive);
                }
            }
        }
    }

    private void moveFlock(Camera cam)
    {
        if (cam == null) return;

        timer += Time.deltaTime;
        if (timer >= moveInterval || targetWanderPosition == Vector3.zero)
        {
            timer = 0f;
            Vector3 randomOffset = UnityEngine.Random.insideUnitSphere * wanderRadius;
            targetWanderPosition = cam.transform.position + (cam.transform.forward * 45f) + randomOffset;
        }

        transform.position = Vector3.MoveTowards(transform.position, targetWanderPosition, moveSpeed * Time.deltaTime);
    }

    private void recycleFlock(Camera cam)
    {
        if (cam == null || allUnits == null) return;

        Transform camTransform = cam.transform;

        for (int i = 0; i < allUnits.Length; i++)
        {
            if (allUnits[i] == null) continue;

            Vector3 toUnit = allUnits[i].myTransform.position - camTransform.position;
            float distanceToCam = toUnit.magnitude;

            if (distanceToCam > 0.001f)
            {
                float dot = Vector3.Dot(camTransform.forward, toUnit.normalized);
                bool isInFrontView = dot > 0.2f && distanceToCam < maxFollowDistance * 1.4f;
                if (isInFrontView) continue;
            }

            if (distanceToCam > maxFollowDistance)
            {
                float randomDistance = UnityEngine.Random.Range(spawnDistanceMin, spawnDistanceMax);

                Vector3 rawSide = camTransform.right * UnityEngine.Random.Range(-1f, 1f)
                                + camTransform.up * UnityEngine.Random.Range(-0.6f, 0.6f);
                if (rawSide.sqrMagnitude < 0.001f) rawSide = camTransform.right;

                Vector3 sideOffset = rawSide.normalized * spawnSpreadRadius;
                Vector3 newSpawnPos = camTransform.position + (camTransform.forward * randomDistance) + sideOffset;

                Vector3 newMoveDir = camTransform.forward;
                allUnits[i].myTransform.position = newSpawnPos;
                allUnits[i].currentVelocity = Vector3.zero;
                allUnits[i].moveDirection = newMoveDir;

                // 기존 기준(-newMoveDir)에 프리팹별 회전 오프셋을 함께 적용
                Quaternion baseRot = Quaternion.LookRotation(-newMoveDir);
                allUnits[i].myTransform.rotation = baseRot * Quaternion.Euler(allUnits[i].rotationOffset);

                if (unitAvoidMemory != null && i < unitAvoidMemory.Length)
                {
                    unitAvoidMemory[i] = Vector3.zero;
                }
            }
        }
    }

    private Vector3 ComputeNaturalAvoidance(int index, Vector3 pos, Vector3 forwardDir)
    {
        // 1. 잠수함이 이동하며 초근접(1.5m 이내)한 경우 부드럽게 바깥으로 유도
        int hitCount = Physics.OverlapSphereNonAlloc(pos, 1.5f, overlapBuffer, terrainLayer);
        if (hitCount > 0)
        {
            Vector3 pushAccum = Vector3.zero;
            for (int c = 0; c < hitCount; c++)
            {
                Vector3 closest = overlapBuffer[c].ClosestPoint(pos);
                Vector3 pushOut = pos - closest;
                if (pushOut.sqrMagnitude < 0.001f)
                {
                    pushOut = (pos - overlapBuffer[c].bounds.center).normalized;
                }
                pushAccum += pushOut.normalized;
            }

            Vector3 tangent = Vector3.ProjectOnPlane(forwardDir, pushAccum.normalized);
            return (pushAccum.normalized + tangent.normalized * 0.8f).normalized * 1.5f;
        }

        // 2. 정면 + 좌/우 28도 3방향 부채꼴 감지로 선체 곡면을 미리 읽음
        Vector3 rightDir = Vector3.Cross(Vector3.up, forwardDir);
        if (rightDir.sqrMagnitude < 0.001f) rightDir = Vector3.right;
        rightDir.Normalize();

        Vector3 leftFeeler = (forwardDir * 0.88f - rightDir * 0.47f).normalized;
        Vector3 rightFeeler = (forwardDir * 0.88f + rightDir * 0.47f).normalized;

        bool hitCenter = Physics.SphereCast(pos, 0.6f, forwardDir, out RaycastHit centerHit, obstacleDistance, terrainLayer);
        bool hitLeft = Physics.Raycast(pos, leftFeeler, out RaycastHit leftHit, obstacleDistance * 0.85f, terrainLayer);
        bool hitRight = Physics.Raycast(pos, rightFeeler, out RaycastHit rightHit, obstacleDistance * 0.85f, terrainLayer);

        if (!hitCenter && !hitLeft && !hitRight)
        {
            return Vector3.zero;
        }

        Vector3 steer = Vector3.zero;

        if (hitCenter)
        {
            float proximity = 1f - Mathf.Clamp01(centerHit.distance / obstacleDistance);
            float curve = proximity * proximity;

            Vector3 slideDir = Vector3.ProjectOnPlane(forwardDir, centerHit.normal);

            if (slideDir.sqrMagnitude < 0.04f)
            {
                float sideSign = (index % 2 == 0) ? 1f : -1f;
                slideDir = Vector3.Cross(centerHit.normal, Vector3.up) * sideSign + Vector3.up * 0.2f;
            }

            Vector3 blended = Vector3.Lerp(slideDir.normalized, centerHit.normal, curve * 0.65f);
            steer += blended.normalized * (0.4f + curve * 1.4f);
        }

        if (hitLeft && !hitRight)
        {
            float p = 1f - Mathf.Clamp01(leftHit.distance / (obstacleDistance * 0.85f));
            steer += rightDir * (0.5f + p);
        }
        else if (hitRight && !hitLeft)
        {
            float p = 1f - Mathf.Clamp01(rightHit.distance / (obstacleDistance * 0.85f));
            steer -= rightDir * (0.5f + p);
        }

        return steer;
    }

    private void Update()
    {
        if (allUnits == null || allUnits.Length == 0) return;

        if (unitAvoidMemory == null || unitAvoidMemory.Length != allUnits.Length)
        {
            unitAvoidMemory = new Vector3[allUnits.Length];
        }

        Camera cam = Camera.main;
        DepthSpawn(cam);
        recycleFlock(cam);
        moveFlock(cam);

        NativeArray<Vector3> unitForwardDirections = new NativeArray<Vector3>(allUnits.Length, Allocator.TempJob);
        NativeArray<Vector3> unitCurrentVelocities = new NativeArray<Vector3>(allUnits.Length, Allocator.TempJob);
        NativeArray<Vector3> unitPositions = new NativeArray<Vector3>(allUnits.Length, Allocator.TempJob);
        NativeArray<float> allUnitsSpeeds = new NativeArray<float>(allUnits.Length, Allocator.TempJob);
        NativeArray<Vector3> obstacleAvoidanceDirs = new NativeArray<Vector3>(allUnits.Length, Allocator.TempJob);

        for (int i = 0; i < allUnits.Length; i++)
        {
            Vector3 pos = allUnits[i].myTransform.position;

            // 회전 오프셋(90도 등)에 오염되지 않은 실제 진행 방향을 기준으로 계산
            Vector3 forwardDir = allUnits[i].moveDirection.sqrMagnitude > 0.001f
                ? allUnits[i].moveDirection.normalized
                : -allUnits[i].myTransform.forward;

            Vector3 targetAvoid = ComputeNaturalAvoidance(i, pos, forwardDir);

            float blendSpeed = targetAvoid.sqrMagnitude > 0.001f ? 6f : 2.5f;
            unitAvoidMemory[i] = Vector3.Lerp(unitAvoidMemory[i], targetAvoid, Time.deltaTime * blendSpeed);

            obstacleAvoidanceDirs[i] = unitAvoidMemory[i];
            unitForwardDirections[i] = -forwardDir; // 기존 MoveJob의 -forward 기준과 호환
            unitCurrentVelocities[i] = allUnits[i].currentVelocity;
            unitPositions[i] = pos;
            allUnitsSpeeds[i] = allUnits[i].speed;
        }

        MoveJob moveJob = new MoveJob
        {
            unitForwardDirections = unitForwardDirections,
            unitCurrentVelocities = unitCurrentVelocities,
            unitPositions = unitPositions,
            allUnitsSpeeds = allUnitsSpeeds,
            obstacleAvoidanceDirs = obstacleAvoidanceDirs,
            cohesionDistance = cohesionDistance,
            avoidanceDistance = avoidanceDistance,
            aligementDistance = aligementDistance,
            boundsDistance = boundsDistance,
            cohesionWeight = cohesionWeight,
            avoidanceWeight = avoidanceWeight,
            aligementWeight = aligementWeight,
            boundsWeight = boundsWeight,
            obstacleWeight = obstacleWeight,
            fovAngle = 270f,
            minSpeed = minSpeed,
            maxSpeed = maxSpeed,
            smoothDamp = turnSmoothTime,
            flockPosition = transform.position,
            deltaTime = Time.deltaTime
        };

        JobHandle handle = moveJob.Schedule(allUnits.Length, 5);
        handle.Complete();

        for (int i = 0; i < allUnits.Length; i++)
        {
            Vector3 actualMoveDir = -unitForwardDirections[i];
            if (actualMoveDir.sqrMagnitude > 0.0001f)
            {
                actualMoveDir.Normalize();
                allUnits[i].moveDirection = actualMoveDir;

                // 기존 기준(-actualMoveDir)에 프리팹별 회전 오프셋을 추가로 적용
                Quaternion baseRot = Quaternion.LookRotation(-actualMoveDir);
                allUnits[i].myTransform.rotation = baseRot * Quaternion.Euler(allUnits[i].rotationOffset);
            }

            allUnits[i].myTransform.position = unitPositions[i];
            allUnits[i].currentVelocity = unitCurrentVelocities[i];
            allUnits[i].speed = allUnitsSpeeds[i];
        }

        unitForwardDirections.Dispose();
        unitCurrentVelocities.Dispose();
        unitPositions.Dispose();
        allUnitsSpeeds.Dispose();
        obstacleAvoidanceDirs.Dispose();
    }

    private void GenerateUnits()
    {
        if (flockUnits == null || flockUnits.Length == 0) return;

        Vector3 spawnCenter = transform.position;
        float spawnRadius = spawnBounds.sqrMagnitude > 0.01f ? spawnBounds.magnitude : 15f;

        allUnits = new FlockUnit[flockSize];
        unitAvoidMemory = new Vector3[flockSize];

        for (int i = 0; i < flockSize; i++)
        {
            FlockUnit selectedPrefab = flockUnits[UnityEngine.Random.Range(0, flockUnits.Length)];
            Vector3 pos = spawnCenter + UnityEngine.Random.insideUnitSphere * spawnRadius;

            var unit = Instantiate(selectedPrefab, pos, transform.rotation);
            unit.AssignFlock(this);
            unit.InitializeSpeed(UnityEngine.Random.Range(minSpeed, maxSpeed));

            Vector3 initialMoveDir = -transform.forward;
            if (initialMoveDir.sqrMagnitude < 0.001f) initialMoveDir = Vector3.forward;
            unit.moveDirection = initialMoveDir.normalized;
            unit.myTransform.rotation = Quaternion.LookRotation(-unit.moveDirection) * Quaternion.Euler(unit.rotationOffset);

            allUnits[i] = unit;
        }
    }
}

[BurstCompile]
public struct MoveJob : IJobParallelFor
{
    public NativeArray<Vector3> unitCurrentVelocities;

    [NativeDisableParallelForRestriction]
    public NativeArray<Vector3> unitForwardDirections;
    [NativeDisableParallelForRestriction]
    public NativeArray<Vector3> unitPositions;
    [NativeDisableParallelForRestriction]
    public NativeArray<float> allUnitsSpeeds;

    [ReadOnly]
    public NativeArray<Vector3> obstacleAvoidanceDirs;

    public Vector3 flockPosition;
    public float cohesionDistance;
    public float avoidanceDistance;
    public float aligementDistance;
    public float boundsDistance;
    public float cohesionWeight;
    public float avoidanceWeight;
    public float aligementWeight;
    public float boundsWeight;
    public float obstacleWeight;
    public float fovAngle;
    public float minSpeed;
    public float maxSpeed;
    public float smoothDamp;
    public float deltaTime;

    public void Execute(int index)
    {
        Vector3 currentUnitPosition = unitPositions[index];
        Vector3 actualForward = -unitForwardDirections[index]; // 실제 진행 방향

        Vector3 cohesionSum = Vector3.zero;
        int cohesionCount = 0;

        Vector3 avoidanceSum = Vector3.zero;
        int avoidanceCount = 0;

        Vector3 aligementSum = Vector3.zero;
        int aligementCount = 0;

        float speedSum = 0f;

        float cohesionDistSqr = cohesionDistance * cohesionDistance;
        float avoidanceDistSqr = avoidanceDistance * avoidanceDistance;
        float aligementDistSqr = aligementDistance * aligementDistance;

        for (int i = 0; i < unitPositions.Length; i++)
        {
            if (i == index) continue;

            Vector3 neighbourPos = unitPositions[i];
            float distSqr = Vector3.SqrMagnitude(currentUnitPosition - neighbourPos);

            if (distSqr < cohesionDistSqr && IsInFov(actualForward, currentUnitPosition, neighbourPos, fovAngle))
            {
                cohesionSum += neighbourPos;
                speedSum += allUnitsSpeeds[i];
                cohesionCount++;
            }
            if (distSqr < avoidanceDistSqr && IsInFov(actualForward, currentUnitPosition, neighbourPos, fovAngle))
            {
                avoidanceSum += (currentUnitPosition - neighbourPos);
                avoidanceCount++;
            }
            if (distSqr < aligementDistSqr && IsInFov(actualForward, currentUnitPosition, neighbourPos, fovAngle))
            {
                aligementSum += (-unitForwardDirections[i]).normalized;
                aligementCount++;
            }
        }

        // 속도 계산
        float speed = cohesionCount > 0 ? (speedSum / cohesionCount) : allUnitsSpeeds[index];
        speed = Mathf.Clamp(speed, minSpeed, maxSpeed);

        // Cohesion
        Vector3 cohesionVector = Vector3.zero;
        if (cohesionCount > 0)
        {
            cohesionVector = (cohesionSum / cohesionCount) - currentUnitPosition;
            cohesionVector = cohesionVector.normalized * cohesionWeight;
        }

        // Avoidance
        Vector3 avoidanceVector = Vector3.zero;
        if (avoidanceCount > 0)
        {
            avoidanceVector = (avoidanceSum / avoidanceCount).normalized * avoidanceWeight;
        }

        // Alignment
        Vector3 aligementVector = Vector3.zero;
        if (aligementCount > 0)
        {
            aligementVector = (aligementSum / aligementCount).normalized * aligementWeight;
        }

        // Bounds
        Vector3 offsetToCenter = flockPosition - currentUnitPosition;
        bool isNearBound = offsetToCenter.magnitude >= boundsDistance * 0.9f;
        Vector3 boundsVector = isNearBound ? offsetToCenter.normalized * boundsWeight : Vector3.zero;

        // Obstacle Avoidance
        Vector3 obstacleVector = obstacleAvoidanceDirs[index] * obstacleWeight;

        // 목표 방향 정규화 후 SmoothDamp 적용
        Vector3 rawMoveVector = cohesionVector + avoidanceVector + aligementVector + boundsVector + obstacleVector;
        Vector3 desiredDir = rawMoveVector.sqrMagnitude > 0.0001f ? rawMoveVector.normalized : actualForward;

        Vector3 currentVelocity = unitCurrentVelocities[index];
        Vector3 smoothedDir = Vector3.SmoothDamp(actualForward, desiredDir, ref currentVelocity, smoothDamp, 10000f, deltaTime);

        if (smoothedDir.sqrMagnitude < 0.0001f)
        {
            smoothedDir = actualForward;
        }
        smoothedDir.Normalize();

        unitPositions[index] = currentUnitPosition + (smoothedDir * speed) * deltaTime;
        unitForwardDirections[index] = -smoothedDir;
        allUnitsSpeeds[index] = speed;
        unitCurrentVelocities[index] = currentVelocity;
    }

    private bool IsInFov(Vector3 forward, Vector3 unitPosition, Vector3 targetPosition, float angle)
    {
        return Vector3.Angle(forward, targetPosition - unitPosition) <= angle;
    }
}
