using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// UI를 코드로 만들 때 쓰는 공용 도구
public static class UIKit
{
    public static TMP_FontAsset Font;

    public static Image NewImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    public static RawImage NewRawImage(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        RawImage img = go.GetComponent<RawImage>();
        img.raycastTarget = false;
        return img;
    }

    public static TMP_Text NewText(string name, Transform parent, float size,
        TextAlignmentOptions align, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        if (Font != null) t.font = Font;
        return t;
    }

    public static void SetRect(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.offsetMin = offMin;
        rt.offsetMax = offMax;
    }

    public static void Stretch(RectTransform rt, float inset)
    {
        SetRect(rt, Vector2.zero, Vector2.one, new Vector2(inset, inset), new Vector2(-inset, -inset));
    }

    public static void CenterRect(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}

// EventSystem 없이 쓰는 간단한 버튼 (GameFlow가 마우스 클릭을 직접 판정)
public class UIButton
{
    public RectTransform rt;
    public Image bg;              // 호버 색을 바꿀 이미지 (없어도 됨)
    public TMP_Text label;
    public Color normal, hover;
    public Action onClick;
    public RectTransform clip;    // 이 영역 안에서만 클릭 가능 (스크롤 목록용)
    public int priority;          // 겹칠 때 높은 쪽이 우선
}

// 마우스 휠로 스크롤되는 영역
public class ScrollArea
{
    public RectTransform viewport;
    public RectTransform content;
    public float step = 110f;     // 휠 한 칸당 이동 px
    float y;

    public static ScrollArea Create(string name, Transform parent)
    {
        GameObject vp = new GameObject(name, typeof(RectTransform), typeof(RectMask2D));
        vp.transform.SetParent(parent, false);

        GameObject ct = new GameObject("Content", typeof(RectTransform));
        ct.transform.SetParent(vp.transform, false);

        ScrollArea a = new ScrollArea
        {
            viewport = (RectTransform)vp.transform,
            content = (RectTransform)ct.transform
        };
        a.content.anchorMin = new Vector2(0f, 1f);
        a.content.anchorMax = new Vector2(1f, 1f);
        a.content.pivot = new Vector2(0.5f, 1f);
        return a;
    }

    public void ClearChildren()
    {
        for (int i = content.childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(content.GetChild(i).gameObject);
    }

    public void SetContentHeight(float h)
    {
        content.sizeDelta = new Vector2(0f, h);
        y = 0f;
        content.anchoredPosition = Vector2.zero;
    }

    public void Handle(Mouse mouse)
    {
        if (mouse == null || !viewport.gameObject.activeInHierarchy) return;
        if (!RectTransformUtility.RectangleContainsScreenPoint(viewport, mouse.position.ReadValue(), null)) return;

        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) < 0.01f) return;

        float max = Mathf.Max(0f, content.sizeDelta.y - viewport.rect.height);
        y = Mathf.Clamp(y - Mathf.Sign(scroll) * step, 0f, max);
        content.anchoredPosition = new Vector2(0f, y);
    }
}