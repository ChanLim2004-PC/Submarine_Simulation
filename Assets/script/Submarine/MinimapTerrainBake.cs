using UnityEngine;

/// Terrain 높이를 읽어 수심 색 + 등고선 텍스처를 한 번 굽는다. 지형은 수정하지 않는다.
public class MinimapTerrainBake : MonoBehaviour
{
    [Header("대상")]
    public Terrain terrain;
    public Vector2 mapCenter = Vector2.zero;   // 월드 X,Z 기준 지도 중심
    public float mapHalfSize = 1000f;          // ±1000m

    [Header("수심 환산 (SubmarineController와 같은 값)")]
    public float surfaceY = 0f;
    public float metersPerUnitY = 5f;

    [Header("그리기")]
    [Range(64, 1024)] public int resolution = 512;
    public float maxDepthMeters = 1200f;        // 이 수심에서 가장 짙은 색
    public float contourInterval = 20f;        // 등고선 간격(m)
    public int indexEvery = 5;                 // 5번째 선은 굵고 진하게
    public Color shallowColor = new Color(0.35f, 0.75f, 0.80f);
    public Color deepColor = new Color(0.02f, 0.07f, 0.18f);
    public Color unknownColor = new Color(0.01f, 0.02f, 0.05f);
    public Color contourColor = new Color(1f, 1f, 1f, 0.22f);
    public Color indexColor = new Color(1f, 1f, 1f, 0.45f);

    public Texture2D Texture { get; private set; }

    void Awake()
    {
        if (terrain == null) terrain = Terrain.activeTerrain;
        Bake();
    }

    [ContextMenu("Bake Now")]
    public void Bake()
    {
        if (terrain == null) terrain = Terrain.activeTerrain;
        if (terrain == null) { Debug.LogWarning("[Minimap] Terrain이 없습니다."); return; }

        int n = resolution;
        var depth = new float[n * n];
        var known = new bool[n * n];

        Vector3 tp = terrain.transform.position;
        Vector3 ts = terrain.terrainData.size;

        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float wx = mapCenter.x + ((x + 0.5f) / n * 2f - 1f) * mapHalfSize;
            float wz = mapCenter.y + ((y + 0.5f) / n * 2f - 1f) * mapHalfSize;
            int i = y * n + x;

            bool inside = wx >= tp.x && wx <= tp.x + ts.x && wz >= tp.z && wz <= tp.z + ts.z;
            if (!inside) continue;

            float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + tp.y;
            depth[i] = Mathf.Max(0f, (surfaceY - wy) * metersPerUnitY);
            known[i] = true;
        }

        var pix = new Color[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            int i = y * n + x;
            if (!known[i]) { pix[i] = unknownColor; continue; }

            float t = Mathf.Clamp01(depth[i] / maxDepthMeters);
            Color c = Color.Lerp(shallowColor, deepColor, t);

            // 이웃 픽셀과 등고선 구간이 다르면 선으로 칠한다
            int band = Mathf.FloorToInt(depth[i] / contourInterval);
            bool line = false, index = false;
            if (x + 1 < n && known[i + 1])
            {
                int b = Mathf.FloorToInt(depth[i + 1] / contourInterval);
                if (b != band) { line = true; index |= (Mathf.Max(b, band) % indexEvery == 0); }
            }
            if (y + 1 < n && known[i + n])
            {
                int b = Mathf.FloorToInt(depth[i + n] / contourInterval);
                if (b != band) { line = true; index |= (Mathf.Max(b, band) % indexEvery == 0); }
            }
            if (line)
            {
                Color lc = index ? indexColor : contourColor;
                c = Color.Lerp(c, new Color(lc.r, lc.g, lc.b, 1f), lc.a);
            }
            pix[i] = c;
        }

        if (Texture == null || Texture.width != n)
        {
            Texture = new Texture2D(n, n, TextureFormat.RGBA32, false);
            Texture.wrapMode = TextureWrapMode.Clamp;
            Texture.filterMode = FilterMode.Bilinear;
        }
        Texture.SetPixels(pix);
        Texture.Apply();
    }

    /// 보고 있는 영역(중심, 반폭 m)에 맞는 RawImage.uvRect
    public Rect GetUVRect(Vector2 viewCenterXZ, float halfViewMeters)
    {
        float size = mapHalfSize * 2f;
        float w = (halfViewMeters * 2f) / size;
        float cx = (viewCenterXZ.x - mapCenter.x) / size + 0.5f;
        float cy = (viewCenterXZ.y - mapCenter.y) / size + 0.5f;
        return new Rect(cx - w * 0.5f, cy - w * 0.5f, w, w);
    }

    /// 지도 위 한 지점의 해저 수심(m). 지형 밖이면 -1
    public float SeabedDepthAt(Vector2 worldXZ)
    {
        if (terrain == null) return -1f;
        Vector3 tp = terrain.transform.position, ts = terrain.terrainData.size;
        if (worldXZ.x < tp.x || worldXZ.x > tp.x + ts.x || worldXZ.y < tp.z || worldXZ.y > tp.z + ts.z) return -1f;
        float wy = terrain.SampleHeight(new Vector3(worldXZ.x, 0f, worldXZ.y)) + tp.y;
        return Mathf.Max(0f, (surfaceY - wy) * metersPerUnitY);
    }
}