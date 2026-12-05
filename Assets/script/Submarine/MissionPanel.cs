using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class MissionPanel : MonoBehaviour
{
    // 임무 창이 열려 있는지 (카메라 등 다른 스크립트가 입력을 막을 때 사용)
    public static bool IsOpen { get; private set; }

    [Header("설정")]
    public TMP_FontAsset font;
    public Key toggleKey = Key.J;
    public Vector2 panelSize = new Vector2(1000f, 880f);
    public float rowHeight = 96f;
    public float scrollStepPixels = 110f;     // 휠 한 칸당 이동 px
    public float toastSeconds = 3f;

    [Header("색상")]
    public Color frameColor = new Color(0.4f, 0.7f, 0.85f, 1f);
    public Color panelColor = new Color(0.02f, 0.05f, 0.08f, 0.95f);
    public Color rowColor = new Color(0.08f, 0.16f, 0.22f, 0.9f);
    public Color doneRowColor = new Color(0.07f, 0.26f, 0.17f, 0.95f);
    public Color accentColor = new Color(0.35f, 0.55f, 0.65f, 1f);
    public Color doneColor = new Color(0.5f, 1f, 0.65f, 1f);
    public Color barBackColor = new Color(0f, 0f, 0f, 0.45f);
    public Color barFillColor = new Color(0.4f, 0.8f, 1f, 1f);

    class Row
    {
        public Mission m;
        public Image bg, stripe, fillImg;
        public TMP_Text name, desc, badge, progress;
        public RectTransform fill;
    }

    const float Pad = 14f;
    const float Gap = 10f;

    GameObject window;
    RectTransform viewport, content;
    TMP_Text countText;
    readonly List<Row> rows = new List<Row>();
    float refreshTimer;
    float scrollY;

    CanvasGroup toastGroup;
    TMP_Text toastText;
    readonly Queue<string> toastQueue = new Queue<string>();
    float toastTimer;

    void Awake()
    {
        IsOpen = false;

        // 임무 관리자가 없으면 같은 오브젝트에 자동 추가
        if (MissionManager.Instance == null && FindAnyObjectByType<MissionManager>() == null)
            gameObject.AddComponent<MissionManager>();

        BuildUI();
        SetOpen(false);
    }

    void Start()
    {
        BuildRows();
        if (MissionManager.Instance != null)
            MissionManager.Instance.MissionCompleted += OnMissionCompleted;
        RefreshAll();
    }

    void OnDestroy()
    {
        IsOpen = false;
        if (MissionManager.Instance != null)
            MissionManager.Instance.MissionCompleted -= OnMissionCompleted;
    }

    // 예전 코드 호환용 (사용하지 않음)
    public void SetMissionText(string text) { }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb[toggleKey].wasPressedThisFrame)
        {
            if (IsOpen) SetOpen(false);
            else if (!CodexManager.IsAnyOpen && !ControlsHelp.IsOpen && !SubmarineMinimap.IsMapOpen)
                SetOpen(true);
        }

        if (IsOpen)
        {
            HandleScroll();
            refreshTimer -= Time.unscaledDeltaTime;
            if (refreshTimer <= 0f) { refreshTimer = 0.25f; RefreshAll(); }
        }

        UpdateToast();
    }

    void SetOpen(bool on)
    {
        IsOpen = on;
        window.SetActive(on);
        if (on) { RefreshAll(); refreshTimer = 0.25f; }
    }

    void HandleScroll()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) < 0.01f) return;

        // 값의 크기는 환경마다 달라서 방향만 사용
        float maxScroll = Mathf.Max(0f, content.sizeDelta.y - viewport.rect.height);
        scrollY = Mathf.Clamp(scrollY - Mathf.Sign(scroll) * scrollStepPixels, 0f, maxScroll);
        content.anchoredPosition = new Vector2(0f, scrollY);
    }

    #region 갱신

    void RefreshAll()
    {
        MissionManager mm = MissionManager.Instance;
        if (mm == null) return;

        foreach (Row r in rows)
        {
            Mission m = r.m;
            bool done = m.completed;

            r.bg.color = done ? doneRowColor : rowColor;
            r.stripe.color = done ? doneColor : accentColor;
            r.name.color = done ? doneColor : Color.white;
            r.badge.text = done ? "달성!" : "";
            r.progress.text = m.ProgressText;
            r.fill.anchorMax = new Vector2(m.Ratio, 1f);
            r.fillImg.color = done ? doneColor : barFillColor;
        }

        countText.text = $"달성 {mm.CompletedCount} / {mm.Missions.Count}";
    }

    void OnMissionCompleted(Mission m)
    {
        toastQueue.Enqueue(m.title);
        if (IsOpen) RefreshAll();
    }

    void UpdateToast()
    {
        if (toastTimer <= 0f && toastQueue.Count > 0)
        {
            toastText.text = $"임무 달성!  {toastQueue.Dequeue()}";
            toastTimer = toastSeconds;
        }

        if (toastTimer > 0f)
        {
            toastTimer -= Time.unscaledDeltaTime;
            float fadeIn = (toastSeconds - toastTimer) / 0.2f;
            float fadeOut = toastTimer / 0.4f;
            toastGroup.alpha = Mathf.Clamp01(Mathf.Min(fadeIn, fadeOut));
        }
        else toastGroup.alpha = 0f;
    }

    #endregion

    #region UI 생성

    void BuildUI()
    {
        GameObject canvasObj = new GameObject("Mission_Canvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObj.transform.SetParent(transform, false);

        Canvas canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildToast(canvasObj.transform);

        // 창 (뒤를 어둡게 + 테두리 + 안쪽)
        Image dim = CreateImage("MissionWindow", canvasObj.transform, new Color(0f, 0f, 0f, 0.6f));
        window = dim.gameObject;
        Stretch(dim.rectTransform, 0f);

        Image frame = CreateImage("Frame", window.transform, frameColor);
        Center(frame.rectTransform);
        frame.rectTransform.sizeDelta = panelSize;

        Image inner = CreateImage("Inner", frame.transform, panelColor);
        Stretch(inner.rectTransform, 2f);

        // 머리글
        TMP_Text title = CreateText("Title", inner.transform, 44f, TextAlignmentOptions.TopLeft);
        title.text = "임무";
        title.fontStyle = FontStyles.Bold;
        SetRect(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(34, -76), new Vector2(-34, -16));

        countText = CreateText("Count", inner.transform, 30f, TextAlignmentOptions.TopRight);
        countText.color = doneColor;
        SetRect(countText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(34, -70), new Vector2(-34, -22));

        TMP_Text hint = CreateText("Hint", inner.transform, 20f, TextAlignmentOptions.TopLeft);
        hint.text = "J: 닫기    마우스 휠: 스크롤";
        hint.color = new Color(1f, 1f, 1f, 0.55f);
        SetRect(hint.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(34, -104), new Vector2(-34, -78));

        // 목록 영역 (넘치는 부분은 잘라냄)
        GameObject vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        vp.transform.SetParent(inner.transform, false);
        viewport = vp.GetComponent<RectTransform>();
        SetRect(viewport, Vector2.zero, Vector2.one, new Vector2(16, 16), new Vector2(-16, -112));

        GameObject ct = new GameObject("Content", typeof(RectTransform));
        ct.transform.SetParent(viewport, false);
        content = ct.GetComponent<RectTransform>();
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
    }

    void BuildToast(Transform canvas)
    {
        Image bg = CreateImage("Toast", canvas, new Color(0.04f, 0.14f, 0.1f, 0.92f));
        RectTransform rt = bg.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -110f);
        rt.sizeDelta = new Vector2(640f, 72f);

        Outline ol = bg.gameObject.AddComponent<Outline>();
        ol.effectColor = doneColor;
        ol.effectDistance = new Vector2(2f, -2f);

        toastGroup = bg.gameObject.AddComponent<CanvasGroup>();
        toastGroup.alpha = 0f;
        toastGroup.blocksRaycasts = false;
        toastGroup.interactable = false;

        toastText = CreateText("ToastText", bg.transform, 30f, TextAlignmentOptions.Center);
        toastText.color = doneColor;
        Stretch(toastText.rectTransform, 10f);
    }

    void BuildRows()
    {
        MissionManager mm = MissionManager.Instance;
        if (mm == null) return;

        for (int i = 0; i < mm.Missions.Count; i++)
        {
            Row r = new Row { m = mm.Missions[i] };

            r.bg = CreateImage("Row_" + r.m.id, content, rowColor);
            RectTransform rt = r.bg.rectTransform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(-2f * Pad, rowHeight);
            rt.anchoredPosition = new Vector2(0f, -(Pad + i * (rowHeight + Gap)));

            r.stripe = CreateImage("Stripe", rt, accentColor);
            SetRect(r.stripe.rectTransform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(8, 0));

            r.name = CreateText("Name", rt, 28f, TextAlignmentOptions.BottomLeft);
            r.name.fontStyle = FontStyles.Bold;
            r.name.text = r.m.title;
            SetRect(r.name.rectTransform, new Vector2(0, 0.5f), new Vector2(0.68f, 1), new Vector2(28, 0), new Vector2(0, -10));

            r.desc = CreateText("Desc", rt, 22f, TextAlignmentOptions.TopLeft);
            r.desc.color = new Color(1f, 1f, 1f, 0.7f);
            r.desc.text = r.m.description;
            SetRect(r.desc.rectTransform, new Vector2(0, 0), new Vector2(0.68f, 0.5f), new Vector2(28, 10), Vector2.zero);

            r.badge = CreateText("Badge", rt, 26f, TextAlignmentOptions.BottomRight);
            r.badge.fontStyle = FontStyles.Bold;
            r.badge.color = doneColor;
            SetRect(r.badge.rectTransform, new Vector2(0.68f, 0.5f), new Vector2(1, 1), Vector2.zero, new Vector2(-28, -10));

            r.progress = CreateText("Progress", rt, 24f, TextAlignmentOptions.TopRight);
            SetRect(r.progress.rectTransform, new Vector2(0.68f, 0), new Vector2(1, 0.5f), new Vector2(0, 26), new Vector2(-28, 0));

            Image barBack = CreateImage("BarBack", rt, barBackColor);
            SetRect(barBack.rectTransform, new Vector2(0.68f, 0), new Vector2(1, 0), new Vector2(0, 10), new Vector2(-28, 20));

            r.fillImg = CreateImage("BarFill", barBack.transform, barFillColor);
            r.fill = r.fillImg.rectTransform;
            r.fill.anchorMin = Vector2.zero;
            r.fill.anchorMax = new Vector2(0f, 1f);
            r.fill.offsetMin = r.fill.offsetMax = Vector2.zero;

            rows.Add(r);
        }

        content.sizeDelta = new Vector2(0f, Pad * 2f + mm.Missions.Count * (rowHeight + Gap) - Gap);
    }

    Image CreateImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    TMP_Text CreateText(string name, Transform parent, float size, TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        if (font != null) t.font = font;
        return t;
    }

    void Center(RectTransform rt)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
    }

    void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
    }

    void SetRect(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.offsetMin = offMin;
        rt.offsetMax = offMax;
    }

    #endregion
}