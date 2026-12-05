using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// SubmarineMinimap이 Initialize로 연결한다. 마커 그리기 + 마우스 툴팁.
public class MinimapMarkerLayer : MonoBehaviour
{
    [Header("모양")]
    public float markerSize = 16f;
    public Color creatureColor = new Color(0.35f, 0.9f, 0.45f);
    public Color structureColor = new Color(1f, 0.6f, 0.2f);
    public Color missionColor = new Color(1f, 0.9f, 0.2f);
    public float hoverRadius = 14f;

    [NonSerialized] public bool tooltipEnabled;   // 전체 지도일 때만 true

    RectTransform area, holder;
    Transform submarine;
    MinimapTerrainBake bake;
    TMP_Text tooltip;
    Func<Vector3, Vector2> worldToLocal;     // 월드 -> 지도 중심 기준 px
    Func<Vector2, Vector2> localToWorldXZ;   // 지도 중심 기준 px -> 월드 (x, z)

    readonly List<Image> pool = new List<Image>();
    Sprite circle, diamond, star;

    public void Initialize(RectTransform area, Transform submarine, MinimapTerrainBake bake,
        TMP_Text tooltip, Func<Vector3, Vector2> worldToLocal, Func<Vector2, Vector2> localToWorldXZ)
    {
        this.area = area;
        this.submarine = submarine;
        this.bake = bake;
        this.tooltip = tooltip;
        this.worldToLocal = worldToLocal;
        this.localToWorldXZ = localToWorldXZ;

        circle = MakeSprite(0);
        diamond = MakeSprite(1);
        star = MakeSprite(2);

        var go = new GameObject("Markers", typeof(RectTransform));
        holder = go.GetComponent<RectTransform>();
        holder.SetParent(area, false);
        holder.anchorMin = Vector2.zero;
        holder.anchorMax = Vector2.one;
        holder.offsetMin = holder.offsetMax = Vector2.zero;
    }

    void LateUpdate()
    {
        if (area == null || submarine == null) return;

        Vector2 mouseOffset = Vector2.zero;
        bool mouseIn = false;
        if (tooltipEnabled && Mouse.current != null)
        {
            mouseIn = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                area, Mouse.current.position.ReadValue(), null, out Vector2 local)
                && area.rect.Contains(local);
            mouseOffset = local - area.rect.center;
        }

        Rect r = area.rect;
        int used = 0;
        MapMarker hovered = null;
        float hoveredDist = hoverRadius;

        foreach (MapMarker m in MapMarker.All)
        {
            if (m == null || !m.IsRevealed(submarine.position)) continue;

            Vector2 p = worldToLocal(m.transform.position);
            if (Mathf.Abs(p.x) > r.width * 0.5f + markerSize ||
                Mathf.Abs(p.y) > r.height * 0.5f + markerSize) continue;   // 범위 밖

            Image img = GetImage(used++);
            img.gameObject.SetActive(true);
            img.rectTransform.anchoredPosition = p;
            img.sprite = m.iconOverride != null ? m.iconOverride : DefaultSprite(m.type);
            img.color = m.iconOverride != null ? Color.white : TypeColor(m.type);

            if (mouseIn)
            {
                float d = Vector2.Distance(p, mouseOffset);
                if (d < hoveredDist) { hoveredDist = d; hovered = m; }
            }
        }
        for (int i = used; i < pool.Count; i++) pool[i].gameObject.SetActive(false);

        UpdateTooltip(mouseIn, mouseOffset, hovered);
    }

    void UpdateTooltip(bool mouseIn, Vector2 mouseOffset, MapMarker hovered)
    {
        if (tooltip == null) return;
        if (!tooltipEnabled || !mouseIn) { tooltip.gameObject.SetActive(false); return; }

        string text;
        if (hovered != null)
        {
            float dist = Vector3.Distance(submarine.position, hovered.transform.position);
            text = $"{hovered.displayName}\n{dist:0} m";
        }
        else if (bake != null)
        {
            float d = bake.SeabedDepthAt(localToWorldXZ(mouseOffset));
            if (d < 0f) { tooltip.gameObject.SetActive(false); return; }
            text = $"해저 수심 {d:0} m";
        }
        else { tooltip.gameObject.SetActive(false); return; }

        // 오른쪽 절반에서는 커서 왼쪽에 띄워 잘리지 않게
        bool right = mouseOffset.x > 0f;
        tooltip.rectTransform.pivot = new Vector2(right ? 1f : 0f, 1f);
        tooltip.alignment = right ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
        tooltip.rectTransform.anchoredPosition = mouseOffset + new Vector2(right ? -16f : 16f, -16f);
        tooltip.text = text;
        tooltip.gameObject.SetActive(true);
    }

    Image GetImage(int i)
    {
        while (pool.Count <= i)
        {
            var go = new GameObject("Marker", typeof(RectTransform), typeof(Image), typeof(Outline));
            var rt = (RectTransform)go.transform;
            rt.SetParent(holder, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);   // 중심 기준
            rt.sizeDelta = new Vector2(markerSize, markerSize);

            var img = go.GetComponent<Image>();
            img.raycastTarget = false;

            var ol = go.GetComponent<Outline>();
            ol.effectColor = new Color(0f, 0f, 0f, 0.85f);
            ol.effectDistance = new Vector2(1.5f, -1.5f);
            pool.Add(img);
        }
        return pool[i];
    }

    Sprite DefaultSprite(MapMarkerType t) =>
        t == MapMarkerType.Creature ? circle : t == MapMarkerType.Structure ? diamond : star;

    Color TypeColor(MapMarkerType t) =>
        t == MapMarkerType.Creature ? creatureColor :
        t == MapMarkerType.Structure ? structureColor : missionColor;

    // 0=원, 1=마름모, 2=별 (흰색으로 만들고 Image.color로 물들인다)
    static Sprite MakeSprite(int shape)
    {
        const int N = 48;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        float c = (N - 1) * 0.5f, R = c - 1f;

        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float dx = (x - c) / R, dy = (y - c) / R;
            float edge;
            if (shape == 0)
                edge = 1f - Mathf.Sqrt(dx * dx + dy * dy);
            else if (shape == 1)
                edge = 1f - (Mathf.Abs(dx) + Mathf.Abs(dy));
            else
            {
                float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                float a = Mathf.Abs(Mathf.Repeat(ang + 36f, 72f) - 36f);
                float rr = Mathf.Lerp(1f, 0.45f, a / 36f);
                edge = rr - Mathf.Sqrt(dx * dx + dy * dy);
            }
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(edge * R * 0.5f)));
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
    }
}