using UnityEngine;

public class FlockSpawner : MonoBehaviour
{
    [Header("Spawn Prefabs")]
    [SerializeField] private GameObject[] flockPrefabs;

    public int spawnCount = 5;

    [Header("Spawn Around Camera")]
    [SerializeField] private float spawnDistanceMin = 35f;
    [SerializeField] private float spawnDistanceMax = 90f;
    [SerializeField] private float spawnSpreadRadius = 40f;

    void Start()
    {
        SpawnFlockAroundCamera();
    }

    void SpawnFlockAroundCamera()
    {
        Camera cam = Camera.main;
        if (cam == null || flockPrefabs == null || flockPrefabs.Length == 0) return;

        Transform camTransform = cam.transform;

        for (int i = 0; i < spawnCount; i++)
        {
            GameObject selectedPrefab;

            if (i == spawnCount - 1 && flockPrefabs.Length >= 3)
            {
                selectedPrefab = flockPrefabs[flockPrefabs.Length - 1];
            }
            else
            {
                int randomRangeMax = Mathf.Max(1, flockPrefabs.Length - 1);
                selectedPrefab = flockPrefabs[Random.Range(0, randomRangeMax)];
            }

            float randomDistance = Random.Range(spawnDistanceMin, spawnDistanceMax);
            Vector3 baseSpawnPos = camTransform.position + (camTransform.forward * randomDistance);
            Vector3 randomOffset = Random.insideUnitSphere * spawnSpreadRadius;
            Vector3 finalSpawnPos = baseSpawnPos + randomOffset;

            Vector3 randomDir = Random.onUnitSphere;
            randomDir.y *= 0.3f;
            Quaternion spawnRot = randomDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(-randomDir.normalized)
                : Quaternion.LookRotation(-camTransform.forward);

            Instantiate(selectedPrefab, finalSpawnPos, spawnRot);
        }
    }
}
