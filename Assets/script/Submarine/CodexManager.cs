using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

// 스캔 완료 시 HUD 없는 화면을 캡처해 사진으로 보여주고, 도감에 모음
public class CodexManager : MonoBehaviour
{
    public static CodexManager Instance { get; private set; }

    // 사진 뷰어가 열려 있는지 (이 동안 시간이 멈춤)
    public static bool ViewerOpen { get; private set; }

    // 도감 창이 열려 있는지
    public static bool CodexOpen { get; private set; }

    // 둘 중 하나라도 열려 있는지 (다른 스크립트가 입력을 막을 때 사용)
    public static bool IsAnyOpen
    {
        get { return ViewerOpen || CodexOpen; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        ViewerOpen = false;
        CodexOpen = false;
    }

    #region 인스펙터 설정

    [Header("참조 (비워두면 자동 탐색)")]
    public SubmarineScanner scanner;

    // 한글 폰트를 따로 지정하고 싶을 때 (비워두면 TMP 기본/Fallback 폰트)
    public TMP_FontAsset font;

    [Header("사진")]
    // 저장하는 사진의 최대 가로 해상도 (px). 메모리 절약용
    public int maxPhotoWidth = 1280;

    [Header("캡처")]
    // 켜면 내 HUD와 미니맵 캔버스만 숨김 (물 색 필터 같은 다른 캔버스는 유지)
    public bool hideOnlyHud = true;

    // 캡처할 때 반드시 보이게 둘 캔버스 (hideOnlyHud를 끈 경우에 사용)
    public Canvas[] keepVisibleCanvases;

    [Header("키")]
    public Key codexKey = Key.K;

    [Header("문구")]
    public string discoveredFormat = "{0} 발견!";
    public string closeHint = "ESC를 눌러 돌아가기";
    public string codexTitleFormat = "도감   {0}종 발견";
    public string emptyMessage = "아직 발견한 대상이 없습니다.\n대상을 F로 스캔해 보세요.";
    public string codexReturnHint = "ESC를 눌러 도감으로 돌아가기";

    [Header("색상")]
    public Color accentColor = new Color(1f, 0.85f, 0.2f, 1f);
    public Color panelColor = new Color(0.02f, 0.05f, 0.08f, 0.96f);
    public Color frameColor = new Color(0.4f, 0.7f, 0.85f, 1f);
    public Color captionColor = new Color(0.1f, 0.12f, 0.15f, 1f);

    #endregion

    #region 내부 변수

    private class Entry
    {
        public string id;
        public string displayName;
        public Texture2D photo;
        public RectTransform cell;
        public Image cellBg;
    }

    private readonly List<Entry> entries = new List<Entry>();
    private readonly List<Canvas> hiddenCanvases = new List<Canvas>();

    private bool capturing;
    private float savedTimeScale = 1f;

    // 사진 뷰어 UI
    private GameObject viewerRoot;
    private CanvasGroup viewerGroup;
    private RectTransform photoFrame;
    private RawImage viewerPhoto;
    private TMP_Text viewerCaption;
    private RectTransform closeButton;
    private Image closeButtonBg;
    private float popTimer;

    // 도감 UI
    private GameObject codexRoot;
    private TMP_Text codexTitle;
    private TMP_Text emptyText;
    private RectTransform viewport;
    private RectTransform content;

    private const float PopDuration = 0.18f;
    private const float CellWidth = 330f;
    private const float CellHeight = 270f;

    private static readonly Color NormalCell = new Color(0.96f, 0.96f, 0.96f, 1f);
    private static readonly Color HoverCell = new Color(1f, 0.95f, 0.7f, 1f);

    private bool viewerFromCodex;
    private TMP_Text viewerHint;

    #endregion

    #region 유니티 메시지

    void Awake()
    {
        Instance = this;
        BuildViewerUI();
        BuildCodexUI();
        viewerRoot.SetActive(false);
        codexRoot.SetActive(false);
    }

    void Start()
    {
        if (scanner == null)
            scanner = SubmarineScanner.Current;
        if (scanner == null)
            scanner = FindAnyObjectByType<SubmarineScanner>();

        if (scanner != null)
            scanner.ScanCompleted += OnScanCompleted;
        else
            Debug.LogWarning("CodexManager: SubmarineScanner를 찾지 못했습니다.", this);
    }

    void OnDestroy()
    {
        if (scanner != null)
            scanner.ScanCompleted -= OnScanCompleted;

        // 사진을 열어 둔 채 사라질 때 시간이 멈춘 채로 남지 않게 복구
        if (ViewerOpen)
            CloseViewer();

        CodexOpen = false;

        foreach (Entry e in entries)
        {
            if (e.photo != null)
                Destroy(e.photo);
        }

        if (Instance == this)
            Instance = null;
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (ViewerOpen)
        {
            UpdateViewer(keyboard, mouse);
            return;
        }

        // K: 도감 열기/닫기 (3인칭/1인칭 공통)
        if (keyboard != null && keyboard[codexKey].wasPressedThisFrame)
        {
            ToggleCodex();
            return;
        }

        if (CodexOpen)
        {
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                SetCodex(false);
                return;
            }

            ScrollCodex(mouse);
            UpdateCodexInput(mouse);
        }
    }

    #endregion

    #region 스캔 완료 -> 캡처

    private void OnScanCompleted(Scannable target)
    {
        if (capturing)
            return;

        // 같은 종의 사진이 이미 있으면 새로 찍지 않음
        foreach (Entry e in entries)
        {
            if (e.id == target.Id)
                return;
        }

        StartCoroutine(CaptureRoutine(target));
    }

    private IEnumerator CaptureRoutine(Scannable target)
    {
        capturing = true;

        // 1. HUD를 숨기고 한 프레임 그려서 화면에서 지움
        HideOverlays();
        yield return null;
        yield return new WaitForEndOfFrame();

        // 2. 화면 캡처
        Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
        RestoreOverlays();

        Texture2D photo = ResizeIfNeeded(shot);
        if (photo != shot)
            Destroy(shot);

        // 3. 도감에 추가하고 사진 뷰어 열기
        Entry entry = new Entry
        {
            id = target.Id,
            displayName = target.displayName,
            photo = photo
        };

        entries.Add(entry);
        AddCell(entry);
        UpdateCodexHeader();

        ExpeditionTracker.AddPhoto(photo, target.displayName);

        capturing = false;
        ShowViewer(entry, false);
    }

    // 화면 위에 그려지는(Overlay/Camera) 캔버스를 모두 끔. 이 오브젝트 아래 UI는 제외
    private void HideOverlays()
    {
        hiddenCanvases.Clear();

        if (hideOnlyHud)
        {
            // 내가 만든 HUD와 미니맵의 캔버스만 숨김
            HideCanvasesOf(FindAnyObjectByType<SubmarineHUD>());
            HideCanvasesOf(FindAnyObjectByType<FirstPersonHUD>());
            HideCanvasesOf(FindAnyObjectByType<SubmarineMinimap>());
            HideCanvasesOf(FindAnyObjectByType<ControlsHelp>());
            HideCanvasesOf(FindAnyObjectByType<MissionPanel>());
            return;
        }

        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!c.isRootCanvas || c.renderMode == RenderMode.WorldSpace)
                continue;

            if (c.transform.IsChildOf(transform))
                continue;

            if (System.Array.IndexOf(keepVisibleCanvases, c) >= 0)
                continue;

            HideCanvas(c);
        }
    }

    // 컴포넌트가 속한 캔버스와, 그 아래에 만든 캔버스를 숨김
    private void HideCanvasesOf(Component component)
    {
        if (component == null)
            return;

        Canvas parent = component.GetComponentInParent<Canvas>();
        if (parent != null)
            HideCanvas(parent.rootCanvas);

        foreach (Canvas child in component.GetComponentsInChildren<Canvas>())
            HideCanvas(child.rootCanvas);
    }

    private void HideCanvas(Canvas c)
    {
        if (c == null || !c.enabled || hiddenCanvases.Contains(c))
            return;

        c.enabled = false;
        hiddenCanvases.Add(c);
    }

    private void RestoreOverlays()
    {
        foreach (Canvas c in hiddenCanvases)
        {
            if (c != null)
                c.enabled = true;
        }

        hiddenCanvases.Clear();
    }

    // 사진이 너무 크면 줄여서 메모리를 아낌
    private Texture2D ResizeIfNeeded(Texture2D src)
    {
        if (src.width <= maxPhotoWidth)
            return src;

        int w = maxPhotoWidth;
        int h = Mathf.RoundToInt(src.height * (w / (float)src.width));

        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0);
        Graphics.Blit(src, rt);

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;

        Texture2D dst = new Texture2D(w, h, TextureFormat.RGB24, false);
        dst.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        dst.Apply();

        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);

        return dst;
    }

    #endregion

    #region 사진 뷰어

    private void ShowViewer(Entry entry, bool fromCodex)
    {
        viewerFromCodex = fromCodex;
        viewerHint.text = fromCodex ? codexReturnHint : closeHint;

        // 시간 정지 (물리, 배터리, 스캔 진행 등 Time.deltaTime을 쓰는 것이 멈춤)
        savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        ViewerOpen = true;

        // 사진 크기에 맞춰 액자 배치
        float aspect = entry.photo.width / (float)entry.photo.height;
        float photoW = 1240f;
        float photoH = photoW / aspect;

        if (photoH > 700f)
        {
            photoH = 700f;
            photoW = photoH * aspect;
        }

        photoFrame.sizeDelta = new Vector2(photoW + 60f, photoH + 140f);
        photoFrame.anchoredPosition = new Vector2(0f, 30f);

        RectTransform photoRt = viewerPhoto.rectTransform;
        photoRt.anchorMin = photoRt.anchorMax = new Vector2(0.5f, 1f);
        photoRt.pivot = new Vector2(0.5f, 1f);
        photoRt.anchoredPosition = new Vector2(0f, -30f);
        photoRt.sizeDelta = new Vector2(photoW, photoH);

        viewerPhoto.texture = entry.photo;
        viewerCaption.text = string.Format(discoveredFormat, entry.displayName);

        popTimer = 0f;
        viewerGroup.alpha = 0f;
        viewerRoot.SetActive(true);
    }

    private void CloseViewer()
    {
        viewerRoot.SetActive(false);
        ViewerOpen = false;

        Time.timeScale = savedTimeScale;
        AudioListener.pause = false;
    }

    private void UpdateViewer(Keyboard keyboard, Mouse mouse)
    {
        // 등장 연출 (시간이 멈춰 있으므로 unscaled 시간 사용)
        popTimer += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(popTimer / PopDuration);
        viewerGroup.alpha = t;
        photoFrame.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, t);

        bool hovering = false;
        bool clickedClose = false;

        if (mouse != null)
        {
            hovering = RectTransformUtility.RectangleContainsScreenPoint(
                closeButton, mouse.position.ReadValue(), null);
            clickedClose = hovering && mouse.leftButton.wasPressedThisFrame;
        }

        closeButtonBg.color = hovering
            ? new Color(0.85f, 0.25f, 0.25f, 0.95f)
            : new Color(0f, 0f, 0f, 0.65f);

        bool escape = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        if (escape || clickedClose)
            CloseViewer();
    }

    #endregion

    #region 도감

    // K 키에서 호출 (FirstPersonHUD가 호출)
    public void ToggleCodex()
    {
        if (capturing || ViewerOpen || SubmarineMinimap.IsMapOpen ||
            ControlsHelp.IsOpen || MissionPanel.IsOpen)
            return;

        SetCodex(!CodexOpen);
    }

    private void SetCodex(bool open)
    {
        CodexOpen = open;
        codexRoot.SetActive(open);

        if (open)
        {
            UpdateCodexHeader();
            content.anchoredPosition = Vector2.zero;
        }
    }

    private void UpdateCodexHeader()
    {
        codexTitle.text = string.Format(codexTitleFormat, entries.Count);
        emptyText.gameObject.SetActive(entries.Count == 0);
    }

    // 마우스 휠로 도감 스크롤
    private void ScrollCodex(Mouse mouse)
    {
        if (mouse == null)
            return;

        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) < 0.01f)
            return;

        float max = Mathf.Max(0f, content.rect.height - viewport.rect.height);
        float y = Mathf.Clamp(content.anchoredPosition.y - scroll * 0.5f, 0f, max);
        content.anchoredPosition = new Vector2(0f, y);
    }

    // 도감에서 마우스를 올린 사진을 강조하고, 클릭하면 크게 보여줌
    private void UpdateCodexInput(Mouse mouse)
    {
        if (mouse == null)
            return;

        Vector2 pos = mouse.position.ReadValue();
        Entry hovered = null;

        // 스크롤 영역 밖(잘려서 안 보이는 부분)은 무시
        if (RectTransformUtility.RectangleContainsScreenPoint(viewport, pos, null))
        {
            foreach (Entry e in entries)
            {
                if (e.cell != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(e.cell, pos, null))
                {
                    hovered = e;
                    break;
                }
            }
        }

        foreach (Entry e in entries)
        {
            if (e.cellBg != null)
                e.cellBg.color = e == hovered ? HoverCell : NormalCell;
        }

        if (hovered != null && mouse.leftButton.wasPressedThisFrame)
            ShowViewer(hovered, true);
    }

    // 도감 격자에 사진 한 칸 추가
    private void AddCell(Entry entry)
    {
        Image cell = CreateImage("Cell_" + entry.id, content, new Color(0.96f, 0.96f, 0.96f, 1f));
        entry.cell = cell.rectTransform;
        entry.cellBg = cell;

        float photoW = CellWidth - 24f;
        float photoH = photoW * entry.photo.height / entry.photo.width;

        GameObject photoObj = new GameObject("Photo", typeof(RectTransform), typeof(RawImage));
        photoObj.transform.SetParent(cell.transform, false);

        RawImage raw = photoObj.GetComponent<RawImage>();
        raw.texture = entry.photo;
        raw.raycastTarget = false;

        RectTransform photoRt = raw.rectTransform;
        photoRt.anchorMin = photoRt.anchorMax = new Vector2(0.5f, 1f);
        photoRt.pivot = new Vector2(0.5f, 1f);
        photoRt.anchoredPosition = new Vector2(0f, -12f);
        photoRt.sizeDelta = new Vector2(photoW, photoH);

        TMP_Text label = CreateText("Caption", cell.transform, 24f, TextAlignmentOptions.Center);
        label.text = string.Format(discoveredFormat, entry.displayName);
        label.color = captionColor;
        label.fontStyle = FontStyles.Bold;
        label.enableAutoSizing = true;
        label.fontSizeMin = 16f;
        label.fontSizeMax = 24f;

        RectTransform labelRt = label.rectTransform;
        labelRt.anchorMin = new Vector2(0f, 0f);
        labelRt.anchorMax = new Vector2(1f, 0f);
        labelRt.pivot = new Vector2(0.5f, 0f);
        labelRt.anchoredPosition = new Vector2(0f, 6f);
        labelRt.sizeDelta = new Vector2(-16f, 60f);
    }

    #endregion

    #region UI 생성

    private void BuildViewerUI()
    {
        viewerRoot = CreateCanvas("CodexViewer_Canvas", 200);
        viewerGroup = viewerRoot.AddComponent<CanvasGroup>();

        Image dim = CreateImage("Dim", viewerRoot.transform, new Color(0f, 0f, 0f, 0.88f));
        Stretch(dim.rectTransform);

        // 흰 테두리 액자
        Image frame = CreateImage("PhotoFrame", viewerRoot.transform, Color.white);
        photoFrame = frame.rectTransform;
        photoFrame.anchorMin = photoFrame.anchorMax = photoFrame.pivot = new Vector2(0.5f, 0.5f);

        GameObject photoObj = new GameObject("Photo", typeof(RectTransform), typeof(RawImage));
        photoObj.transform.SetParent(photoFrame, false);
        viewerPhoto = photoObj.GetComponent<RawImage>();
        viewerPhoto.raycastTarget = false;

        viewerCaption = CreateText("Caption", photoFrame, 44f, TextAlignmentOptions.Center);
        viewerCaption.color = captionColor;
        viewerCaption.fontStyle = FontStyles.Bold;

        RectTransform captionRt = viewerCaption.rectTransform;
        captionRt.anchorMin = new Vector2(0f, 0f);
        captionRt.anchorMax = new Vector2(1f, 0f);
        captionRt.pivot = new Vector2(0.5f, 0f);
        captionRt.anchoredPosition = new Vector2(0f, 18f);
        captionRt.sizeDelta = new Vector2(-40f, 80f);

        // 화면 아래 ESC 안내
        TMP_Text hint = CreateText("Hint", viewerRoot.transform, 30f, TextAlignmentOptions.Center);
        hint.text = closeHint;
        viewerHint = hint;
        hint.color = new Color(1f, 1f, 1f, 0.85f);

        RectTransform hintRt = hint.rectTransform;
        hintRt.anchorMin = hintRt.anchorMax = new Vector2(0.5f, 0f);
        hintRt.pivot = new Vector2(0.5f, 0f);
        hintRt.anchoredPosition = new Vector2(0f, 36f);
        hintRt.sizeDelta = new Vector2(900f, 44f);

        // 오른쪽 위 X 버튼 (클릭은 코드에서 직접 판정)
        closeButtonBg = CreateImage("CloseButton", viewerRoot.transform, new Color(0f, 0f, 0f, 0.65f));
        closeButton = closeButtonBg.rectTransform;
        closeButton.anchorMin = closeButton.anchorMax = new Vector2(1f, 1f);
        closeButton.pivot = new Vector2(1f, 1f);
        closeButton.anchoredPosition = new Vector2(-40f, -40f);
        closeButton.sizeDelta = new Vector2(72f, 72f);

        TMP_Text x = CreateText("X", closeButton, 44f, TextAlignmentOptions.Center);
        x.text = "X";
        x.color = Color.white;
        x.fontStyle = FontStyles.Bold;
        Stretch(x.rectTransform);
    }

    private void BuildCodexUI()
    {
        codexRoot = CreateCanvas("Codex_Canvas", 150);

        Image dim = CreateImage("Dim", codexRoot.transform, new Color(0f, 0f, 0f, 0.75f));
        Stretch(dim.rectTransform);

        Image panel = CreateImage("Panel", codexRoot.transform, panelColor);
        RectTransform panelRt = panel.rectTransform;
        panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(1500f, 860f);

        Outline outline = panel.gameObject.AddComponent<Outline>();
        outline.effectColor = frameColor;
        outline.effectDistance = new Vector2(2f, -2f);

        codexTitle = CreateText("Title", panelRt, 44f, TextAlignmentOptions.Left);
        codexTitle.color = accentColor;
        codexTitle.fontStyle = FontStyles.Bold;

        RectTransform titleRt = codexTitle.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -28f);
        titleRt.sizeDelta = new Vector2(-80f, 60f);

        TMP_Text hint = CreateText("Hint", panelRt, 24f, TextAlignmentOptions.Right);
        hint.text = "K / ESC 닫기   휠: 스크롤";
        hint.color = new Color(1f, 1f, 1f, 0.6f);

        RectTransform hintRt = hint.rectTransform;
        hintRt.anchorMin = new Vector2(0f, 1f);
        hintRt.anchorMax = new Vector2(1f, 1f);
        hintRt.pivot = new Vector2(0.5f, 1f);
        hintRt.anchoredPosition = new Vector2(0f, -40f);
        hintRt.sizeDelta = new Vector2(-80f, 40f);

        // 스크롤 영역 (넘치는 부분은 RectMask2D로 잘라냄)
        GameObject viewportObj = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewportObj.transform.SetParent(panelRt, false);
        viewport = viewportObj.GetComponent<RectTransform>();
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(40f, 30f);
        viewport.offsetMax = new Vector2(-40f, -110f);

        GameObject contentObj = new GameObject("Content",
            typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
        contentObj.transform.SetParent(viewport, false);
        content = contentObj.GetComponent<RectTransform>();
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;

        GridLayoutGroup grid = contentObj.GetComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(CellWidth, CellHeight);
        grid.spacing = new Vector2(24f, 24f);
        grid.childAlignment = TextAnchor.UpperCenter;

        contentObj.GetComponent<ContentSizeFitter>().verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;

        // 비어 있을 때 안내 문구
        emptyText = CreateText("Empty", panelRt, 32f, TextAlignmentOptions.Center);
        emptyText.text = emptyMessage;
        emptyText.color = new Color(1f, 1f, 1f, 0.6f);
        emptyText.textWrappingMode = TextWrappingModes.Normal;
        Stretch(emptyText.rectTransform);
    }

    private GameObject CreateCanvas(string name, int sortingOrder)
    {
        GameObject go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        return go;
    }

    private Image CreateImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private TMP_Text CreateText(string name, Transform parent, float size,
        TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = align;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        if (font != null)
            t.font = font;
        return t;
    }

    private void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    #endregion
}