using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;

// 해저에 녹슨 드럼통/나무상자 잔해/그물 더미/해초/컨테이너/닻/고래뼈 등 디테일을 드문드문 배치 (교수님 피드백: 해저 쓰레기 에셋)
public class DebrisScatterGenerator
{
    const int LayoutSeed = 41;
    const int DebrisCount = 72;
    const float MinSpacing = 40f; // 너무 가까이 겹쳐 배치되지 않도록 최소 간격

    const string AnchorPrefabPath = "Assets/Maritime_Heritage/Prefabs/SM_Mado_Anchor.prefab";
    static GameObject anchorPrefabCache;

    [MenuItem("Tools/해저 쓰레기 디테일 배치")]
    public static void ScatterDebris()
    {
        GameObject terrainObj = GameObject.Find("SeabedTerrain");
        if (terrainObj == null)
        {
            EditorUtility.DisplayDialog("쓰레기 배치 실패", "먼저 Tools > 해저 지형 생성 (Block-out) 으로 지형을 만들어주세요.", "확인");
            return;
        }
        Terrain terrain = terrainObj.GetComponent<Terrain>();
        TerrainData terrainData = terrain.terrainData;
        Vector3 terrainOrigin = terrainObj.transform.position;
        float width = terrainData.size.x;
        float length = terrainData.size.z;

        GameObject oldContainer = GameObject.Find("SeabedDebris");
        if (oldContainer != null) Object.DestroyImmediate(oldContainer);
        GameObject container = new GameObject("SeabedDebris");

        System.Random rng = new System.Random(LayoutSeed);
        Material drumMat = CreateMaterial(new Color(0.35f, 0.18f, 0.08f), 0.25f, 0.6f);
        Material crateMat = CreateMaterial(new Color(0.28f, 0.2f, 0.12f), 0.1f, 0f);
        Material netMat = CreateMaterial(new Color(0.22f, 0.26f, 0.24f), 0.15f, 0f);

        List<Vector2> placed = new List<Vector2>();
        int created = 0;

        for (int i = 0; i < DebrisCount; i++)
        {
            Vector2 xz = FindSpot(rng, width, length, placed);
            placed.Add(xz);

            float u = xz.x / width;
            float v = xz.y / length;
            float worldY = terrainOrigin.y + terrainData.GetInterpolatedHeight(u, v);
            Vector3 pos = new Vector3(terrainOrigin.x + xz.x, worldY, terrainOrigin.z + xz.y);

            double roll = rng.NextDouble();
            GameObject debris;
            if (roll < 0.14) debris = CreateDrum(drumMat, rng);
            else if (roll < 0.28) debris = CreateCrateCluster(crateMat, rng);
            else if (roll < 0.42) debris = CreateNetPile(netMat, rng);
            else if (roll < 0.62) debris = CreateKelpCluster(rng);
            else if (roll < 0.78) debris = CreateContainer(rng);
            else if (roll < 0.90) debris = CreateAnchorDebris(rng);
            else debris = CreateWhaleBone(rng);

            debris.transform.SetParent(container.transform, true);
            debris.transform.position = pos;
            debris.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) * debris.transform.rotation;
            created++;
        }

        Debug.Log($"[쓰레기 배치] {created}개 배치 완료.");
        Selection.activeGameObject = container;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    // 기존에 배치된 잔해와 너무 가깝지 않은 위치를 찾음 (실패해도 횟수 제한 후 포기하고 그대로 사용)
    static Vector2 FindSpot(System.Random rng, float width, float length, List<Vector2> placed)
    {
        Vector2 candidate = Vector2.zero;
        for (int attempt = 0; attempt < 25; attempt++)
        {
            candidate = new Vector2(Lerp01(rng, 0.05f, 0.95f) * width, Lerp01(rng, 0.05f, 0.95f) * length);
            bool farEnough = true;
            foreach (var p in placed)
            {
                if (Vector2.Distance(candidate, p) < MinSpacing) { farEnough = false; break; }
            }
            if (farEnough) break;
        }
        return candidate;
    }

    static GameObject CreateDrum(Material mat, System.Random rng)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "RustyDrum";
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        float h = Lerp01(rng, 0.7f, 1.1f);
        float r = Lerp01(rng, 0.35f, 0.5f);
        go.transform.localScale = new Vector3(r, h, r);
        // 쓰러져 있는 드럼통도 섞어서 변화를 줌
        if (rng.NextDouble() < 0.4) go.transform.Rotate(90f, 0f, 0f);
        SetDebrisInfo(go, "녹슨 드럼통");
        return go;
    }

    static GameObject CreateCrateCluster(Material mat, System.Random rng)
    {
        GameObject root = new GameObject("CrateDebris");
        int count = rng.Next(2, 4);
        for (int i = 0; i < count; i++)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "CrateFragment";
            cube.transform.SetParent(root.transform, false);
            cube.GetComponent<MeshRenderer>().sharedMaterial = mat;
            float s = Lerp01(rng, 0.4f, 0.7f);
            cube.transform.localScale = new Vector3(s, s * Lerp01(rng, 0.5f, 1f), s);
            cube.transform.localPosition = new Vector3(Lerp01(rng, -0.3f, 0.3f), 0f, Lerp01(rng, -0.3f, 0.3f));
            cube.transform.localRotation = Quaternion.Euler(Lerp01(rng, -20f, 20f), (float)rng.NextDouble() * 360f, Lerp01(rng, -20f, 20f));
        }
        SetDebrisInfo(root, "파손된 나무상자");
        return root;
    }

    static GameObject CreateNetPile(Material mat, System.Random rng)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "NetPile";
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        float wide = Lerp01(rng, 0.9f, 1.6f);
        float flat = Lerp01(rng, 0.12f, 0.22f);
        go.transform.localScale = new Vector3(wide, flat, wide * Lerp01(rng, 0.8f, 1.2f));
        SetDebrisInfo(go, "폐그물 더미");
        return go;
    }

    // 해초 군락: 가늘고 긴 캡슐 여러 개가 한 지점에서 위로 솟아오르는 형태, 조류에 흔들린 듯 살짝씩 기울임
    static GameObject CreateKelpCluster(System.Random rng)
    {
        GameObject root = new GameObject("KelpCluster");
        int fronds = rng.Next(4, 8);
        for (int i = 0; i < fronds; i++)
        {
            GameObject frond = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            frond.name = "KelpFrond";
            frond.transform.SetParent(root.transform, false);
            float height = Lerp01(rng, 1.8f, 3.2f);
            float thickness = Lerp01(rng, 0.08f, 0.14f);
            frond.transform.localScale = new Vector3(thickness, height, thickness);
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float radius = Lerp01(rng, 0f, 0.4f);
            frond.transform.localPosition = new Vector3(Mathf.Cos(angle) * radius, height * 0.5f, Mathf.Sin(angle) * radius);
            frond.transform.localRotation = Quaternion.Euler(Lerp01(rng, -10f, 10f), (float)rng.NextDouble() * 360f, Lerp01(rng, -10f, 10f));
            Color tint = Color.Lerp(new Color(0.08f, 0.28f, 0.14f), new Color(0.22f, 0.42f, 0.2f), (float)rng.NextDouble());
            frond.GetComponent<MeshRenderer>().sharedMaterial = CreateMaterial(tint, 0.2f, 0f);
        }
        SetDebrisInfo(root, "해초 군락");
        return root;
    }

    // 현대식 컨테이너 잔해: 큰 직육면체, 녹슬어 바랜 색상 랜덤 + 절반쯤 쓰러진 경우도 섞음
    static GameObject CreateContainer(System.Random rng)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "ShippingContainer";
        float length = Lerp01(rng, 5.5f, 6.5f);
        float width = Lerp01(rng, 2.2f, 2.5f);
        float heightDim = Lerp01(rng, 2.2f, 2.6f);
        go.transform.localScale = new Vector3(length, heightDim, width);

        float tiltX = rng.NextDouble() < 0.3 ? Lerp01(rng, 70f, 100f) : Lerp01(rng, -6f, 6f);
        go.transform.localRotation = Quaternion.Euler(tiltX, 0f, Lerp01(rng, -5f, 5f));

        Color[] palette = new Color[]
        {
            new Color(0.55f, 0.16f, 0.14f), // 녹슨 빨강
            new Color(0.10f, 0.28f, 0.36f), // 바랜 청록
            new Color(0.16f, 0.32f, 0.18f), // 바랜 초록
            new Color(0.45f, 0.38f, 0.10f), // 바랜 노랑
        };
        Color baseColor = palette[rng.Next(palette.Length)];
        go.GetComponent<MeshRenderer>().sharedMaterial = CreateMaterial(baseColor, 0.3f, 0.35f);
        SetDebrisInfo(go, "컨테이너 잔해");
        return go;
    }

    // 닻: Maritime_Heritage 팩의 기존 닻 프리팹을 난파선과 별개로 단독 배치
    static GameObject CreateAnchorDebris(System.Random rng)
    {
        if (anchorPrefabCache == null)
            anchorPrefabCache = AssetDatabase.LoadAssetAtPath<GameObject>(AnchorPrefabPath);

        if (anchorPrefabCache == null)
            return CreateDrum(CreateMaterial(new Color(0.35f, 0.18f, 0.08f), 0.25f, 0.6f), rng);

        GameObject anchor = Object.Instantiate(anchorPrefabCache);
        anchor.name = "SeabedAnchor";
        anchor.transform.localRotation = Quaternion.Euler(Lerp01(rng, 0f, 70f), 0f, 0f);
        anchor.transform.localScale = Vector3.one * Lerp01(rng, 0.9f, 1.2f);
        SetDebrisInfo(anchor, "닻");
        return anchor;
    }

    // 고래뼈 잔해: 척추(캡슐 1개) + 양옆으로 번갈아 솟은 갈비뼈(캡슐 여러 개), 중앙이 가장 크게 휘는 아치 형태
    static GameObject CreateWhaleBone(System.Random rng)
    {
        GameObject root = new GameObject("WhaleBoneRemains");
        Material boneMat = CreateMaterial(new Color(0.75f, 0.71f, 0.60f), 0.15f, 0f);

        float spineLength = Lerp01(rng, 6f, 9f);
        GameObject spine = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        spine.name = "Spine";
        spine.transform.SetParent(root.transform, false);
        spine.transform.localScale = new Vector3(0.45f, spineLength * 0.5f, 0.45f);
        spine.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        spine.GetComponent<MeshRenderer>().sharedMaterial = boneMat;

        int ribCount = rng.Next(6, 10);
        for (int i = 0; i < ribCount; i++)
        {
            float t = ribCount <= 1 ? 0.5f : (float)i / (ribCount - 1);
            float xPos = Mathf.Lerp(-spineLength * 0.5f + 0.6f, spineLength * 0.5f - 0.6f, t);
            float archScale = Mathf.Max(0.35f, Mathf.Sin(t * Mathf.PI));
            bool leftSide = i % 2 == 0;

            float ribLen = Lerp01(rng, 1.6f, 2.6f) * archScale;
            float tiltAngle = (leftSide ? 1f : -1f) * Lerp01(rng, 50f, 65f);
            Quaternion rot = Quaternion.Euler(tiltAngle, 0f, Lerp01(rng, -8f, 8f));
            Vector3 dir = rot * Vector3.up;
            Vector3 basePos = new Vector3(xPos, 0.25f, 0f);

            GameObject rib = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            rib.name = "Rib";
            rib.transform.SetParent(root.transform, false);
            rib.transform.localRotation = rot;
            rib.transform.localPosition = basePos + dir * (ribLen * 0.5f);
            rib.transform.localScale = new Vector3(0.14f, ribLen * 0.5f, 0.14f);
            rib.GetComponent<MeshRenderer>().sharedMaterial = boneMat;
        }

        SetDebrisInfo(root, "고래뼈 잔해");
        return root;
    }

    static void SetDebrisInfo(GameObject go, string displayName)
    {
        var info = go.AddComponent<OceanPropInfo>();
        info.category = "Debris";
        info.displayName = displayName;
    }

    static Material CreateMaterial(Color color, float smoothness, float metallic)
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        return mat;
    }

    static float Lerp01(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);
}
