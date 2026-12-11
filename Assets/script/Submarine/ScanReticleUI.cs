using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 1인칭 스캔 UI: 모서리 괄호 박스, 원형 진행 게이지, 스캔 라인, 대상 정보 카드, 완료 연출
// FirstPersonHUD가 같은 오브젝트에 자동으로 추가함
public class ScanReticleUI : MonoBehaviour
{
    #region 인스펙터 설정

    [Header("참조 (비워두면 자동 탐색)")]
    public SubmarineScanner scanner;

    [Header("폰트 (비워두면 TMP 기본/Fallback 폰트)")]
    public TMP_FontAsset font;

    [Header("모양")]
    // 모서리 괄호 한쪽 길이 / 두께 (px)
    public float bracketArm = 40f;
    public float bracketThickness = 4f;

    // 조준점 주변 원형 게이지 지름 (px)
    public float ringSize = 120f;

    // 대상을 포착했을 때 박스가 줄어드는 비율
    [Range(0.5f, 1f)]
    public float lockOnScale = 0.9f;

    // 스캔 라인이 1초에 왕복하는 횟수
    public float scanLineSpeed = 0.9f;

    [Header("문구")]
    public string headerLabel = "대상 분석";
    public string unknownLabel = "미확인 대상";
    public string distanceFormat = "거리  {0} m";
    public string readyText = "F 길게 눌러 식별";
    public string scanningFormat = "대상 식별 중...  {0}%";
    public string alreadyText = "식별 완료";
    // 대상이 어두워서 식별할 수 없을 때 (탐조등이나 햇빛이 필요)
    public string tooDarkText = "너무 어두움: 탐조등 필요";
    public string completeBannerFormat = "식별 완료: {0}";

    [Header("색상")]
    public Color idleColor = new Color(1f, 1f, 1f, 0.55f);
    public Color readyColor = new Color(1f, 0.85f, 0.2f, 1f);
    public Color scanningColor = new Color(0.2f, 0.9f, 1f, 1f);
    public Color completeColor = new Color(0.4f, 0.9f, 0.6f, 1f);
    public Color doneColor = new Color(0.4f, 0.9f, 0.6f, 0.7f);
    public Color tooDarkColor = new Color(1f, 0.55f, 0.3f, 1f);
    public Color cardColor = new Color(0.02f, 0.05f, 0.08f, 0.82f);
    public Color frameColor = new Color(0.4f, 0.7f, 0.85f, 1f);
    public Color outlineColor = new Color(0f, 0f, 0f, 0.85f);
    public Color textColor = new Color(0.9f, 0.97f, 1f, 1f);
    public Color labelColor = new Color(0.6f, 0.75f, 0.85f, 1f);

    [Header("소리 (선택, 비워두면 소리 없음)")]
    // 대상을 포착했을 때
    public AudioClip lockClip;

    // 스캔 중 반복 재생 (진행도에 따라 음이 올라감)
    public AudioClip scanLoopClip;

    // 식별 완료
    public AudioClip completeClip;

    [Range(0f, 1f)]
    public float volume = 0.7f;

    #endregion

    #region 내부 변수

    private RectTransform canvasRect;
    private RectTransform root;
    private RectTransform brackets;
    private RectTransform card;
    private RectTransform bannerRt;
    private RectTransform scanLineRt;
    private RectTransform scanGlowRt;

    private Image scanLineImage;
    private Image scanGlowImage;
    private Image ringBack;
    private Image ringFill;
    private Image accentBar;
    private CanvasGroup cardGroup;

    private TMP_Text nameText;
    private TMP_Text distText;
    private TMP_Text statusText;
    private TMP_Text bannerText;

    private readonly List<Image> bracketImages = new List<Image>();

    private Sprite ringSprite;
    private AudioSource oneShot;
    private AudioSource loop;

    private Color currentColor;
    private float lockScale = 1f;
    private float pulseT = 10f;
    private float cardAlpha;
    private float prevCompleted;
    private ScanState prevState = ScanState.Idle;

    // 문자열을 값이 바뀔 때만 다시 만들기 위한 기록
    private Scannable textTarget;
    private ScanState textState = ScanState.Idle;
    private int distKey = -1;
    private int pctKey = -1;
    private bool textScanned;
    private Scannable bannerTarget;

    #endregion

    #region 유니티 메시지

    void Awake()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null)
            canvasRect = canvas.rootCanvas.GetComponent<RectTransform>();

        ringSprite = CreateRingSprite(256, 0.045f);
        BuildUI();

        oneShot = gameObject.AddComponent<AudioSource>();
        oneShot.playOnAwake = false;
        oneShot.spatialBlend = 0f;

        loop = gameObject.AddComponent<AudioSource>();
        loop.playOnAwake = false;
        loop.spatialBlend = 0f;
        loop.loop = true;

        currentColor = idleColor;
    }

    void OnDisable()
    {
        StopLoop();
    }

    void OnDestroy()
    {
        if (ringSprite != null)
        {
            Destroy(ringSprite.texture);
            Destroy(ringSprite);
        }
    }

    void Update()
    {
        if (scanner == null)
        {
            scanner = SubmarineScanner.Current;
            if (scanner == null)
                scanner = FindAnyObjectByType<SubmarineScanner>();
            if (scanner == null)
                return;
        }

        // 지도, 도감, 임무, 조작 안내가 열려 있으면 숨김
        bool blocked = CodexManager.IsAnyOpen || MissionPanel.IsOpen ||
                       ControlsHelp.IsOpen || SubmarineMinimap.IsMapOpen;

        if (root.gameObject.activeSelf == blocked)
            root.gameObject.SetActive(!blocked);

        if (blocked)
        {
            StopLoop();
            return;
        }

        float dt = Time.unscaledDeltaTime;

        // 박스 크기를 스캐너의 판정 영역과 맞춤
        if (canvasRect != null)
        {
            float size = canvasRect.rect.height * scanner.scanBoxScreenRatio;
            root.sizeDelta = new Vector2(size, size);
        }

        ScanState state = scanner.State;
        Scannable target = scanner.Target;

        bool hasTarget = target != null &&
            (state == ScanState.Ready || state == ScanState.Scanning ||
             state == ScanState.AlreadyScanned || state == ScanState.TooDark);

        bool recentlyCompleted =
            scanner.CompletedTimeLeft > 0f && scanner.LastCompleted != null;

        // 식별이 막 끝났는지 감지해서 펄스와 소리를 시작
        if (scanner.CompletedTimeLeft > prevCompleted + 0.01f)
        {
            pulseT = 0f;
            PlayOnce(completeClip);
        }
        prevCompleted = scanner.CompletedTimeLeft;
        pulseT += dt;

        UpdateAudio(state);

        // 상태별 색 (부드럽게 전환)
        Color targetColor = idleColor;
        if (recentlyCompleted)
        {
            targetColor = completeColor;
        }
        else
        {
            switch (state)
            {
                case ScanState.Ready: targetColor = readyColor; break;
                case ScanState.Scanning: targetColor = scanningColor; break;
                case ScanState.AlreadyScanned: targetColor = doneColor; break;
                case ScanState.TooDark: targetColor = tooDarkColor; break;
            }
        }

        currentColor = Color.Lerp(currentColor, targetColor, 1f - Mathf.Exp(-12f * dt));

        foreach (Image bar in bracketImages)
            bar.color = currentColor;

        // 포착하면 박스가 줄어들고, 완료하면 한 번 커졌다 돌아옴
        float lockTarget = hasTarget ? lockOnScale : 1f;
        lockScale = Mathf.Lerp(lockScale, lockTarget, 1f - Mathf.Exp(-10f * dt));
        float pulse = 1f + 0.2f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(pulseT / 0.45f));
        brackets.localScale = Vector3.one * (lockScale * pulse);

        UpdateRing(state, recentlyCompleted);
        UpdateScanLine(state);
        UpdateCard(target, state, hasTarget, dt);
        UpdateBanner(recentlyCompleted);
    }

    #endregion

    #region 갱신

    // 조준점 주변 원형 게이지
    private void UpdateRing(ScanState state, bool recentlyCompleted)
    {
        bool show = state == ScanState.Ready || state == ScanState.Scanning || recentlyCompleted;

        ringBack.enabled = show;
        ringFill.enabled = show;

        if (!show)
            return;

        Color back = currentColor;
        back.a = 0.25f;
        ringBack.color = back;
        ringFill.color = currentColor;

        if (state == ScanState.Scanning)
            ringFill.fillAmount = Mathf.Clamp01(scanner.Progress);
        else
            ringFill.fillAmount = recentlyCompleted ? 1f : 0f;
    }

    // 스캔 중 박스 안을 훑는 선
    private void UpdateScanLine(ScanState state)
    {
        bool scanning = state == ScanState.Scanning;

        if (scanLineRt.gameObject.activeSelf != scanning)
        {
            scanLineRt.gameObject.SetActive(scanning);
            scanGlowRt.gameObject.SetActive(scanning);
        }

        if (!scanning)
            return;

        float half = root.sizeDelta.y * 0.5f - 8f;
        float p = Mathf.PingPong(Time.unscaledTime * scanLineSpeed * 2f, 1f);
        float y = Mathf.Lerp(-half, half, p);

        scanLineRt.anchoredPosition = new Vector2(0f, y);
        scanGlowRt.anchoredPosition = new Vector2(0f, y);

        Color line = currentColor;
        line.a = 0.9f;
        scanLineImage.color = line;

        Color glow = currentColor;
        glow.a = 0.14f;
        scanGlowImage.color = glow;
    }

    // 대상 정보 카드
    private void UpdateCard(Scannable target, ScanState state, bool hasTarget, float dt)
    {
        cardAlpha = Mathf.Lerp(cardAlpha, hasTarget ? 1f : 0f, 1f - Mathf.Exp(-12f * dt));
        cardGroup.alpha = cardAlpha;

        if (!hasTarget)
            return;

        accentBar.color = currentColor;
        statusText.color = new Color(currentColor.r, currentColor.g, currentColor.b, 1f);

        // 값이 바뀔 때만 문자열을 다시 만듦
        int dKey = Mathf.RoundToInt(scanner.TargetDistance);
        int pKey = Mathf.RoundToInt(Mathf.Clamp01(scanner.Progress) * 100f);

        bool changed = target != textTarget || state != textState ||
                       target.IsScanned != textScanned || dKey != distKey ||
                       (state == ScanState.Scanning && pKey != pctKey);

        if (!changed)
            return;

        textTarget = target;
        textState = state;
        textScanned = target.IsScanned;
        distKey = dKey;
        pctKey = pKey;

        nameText.text = target.IsScanned ? target.displayName : unknownLabel;
        distText.text = string.Format(distanceFormat, dKey);

        switch (state)
        {
            case ScanState.Scanning:
                statusText.text = string.Format(scanningFormat, pKey);
                break;
            case ScanState.AlreadyScanned:
                statusText.text = alreadyText;
                break;
            case ScanState.TooDark:
                statusText.text = tooDarkText;
                break;
            default:
                statusText.text = readyText;
                break;
        }
    }

    // 식별 완료 배너 (박스 위)
    private void UpdateBanner(bool recentlyCompleted)
    {
        if (!recentlyCompleted)
        {
            if (!string.IsNullOrEmpty(bannerText.text))   // 빌드에서는 빈 글자가 null일 수 있음
                bannerText.text = "";
            bannerTarget = null;
            return;
        }

        Scannable done = scanner.LastCompleted;
        if (done != bannerTarget)
        {
            bannerTarget = done;
            bannerText.text = string.Format(completeBannerFormat, done.displayName);
        }

        // 사라질 때 서서히 투명해지면서 살짝 위로 올라감
        float a = Mathf.Clamp01(scanner.CompletedTimeLeft / 0.6f);
        Color c = completeColor;
        c.a = a;
        bannerText.color = c;
        bannerRt.anchoredPosition = new Vector2(0f, 24f + 14f * (1f - a));
    }

    #endregion

    #region 소리

    private void UpdateAudio(ScanState state)
    {
        if (state != prevState)
        {
            // 대상을 처음 포착했을 때
            if (state == ScanState.Ready &&
                (prevState == ScanState.NoTarget || prevState == ScanState.Idle))
                PlayOnce(lockClip);

            if (state == ScanState.Scanning)
                StartLoop();
            else if (prevState == ScanState.Scanning)
                StopLoop();

            prevState = state;
        }

        // 진행도가 올라갈수록 음이 높아짐
        if (state == ScanState.Scanning && loop.isPlaying)
            loop.pitch = 0.9f + 0.6f * Mathf.Clamp01(scanner.Progress);
    }

    private void PlayOnce(AudioClip clip)
    {
        if (clip != null)
            oneShot.PlayOneShot(clip, volume);
    }

    private void StartLoop()
    {
        if (scanLoopClip == null || loop == null)
            return;

        loop.clip = scanLoopClip;
        loop.volume = volume;
        loop.pitch = 0.9f;
        loop.Play();
    }

    private void StopLoop()
    {
        if (loop != null && loop.isPlaying)
            loop.Stop();
    }

    #endregion

    #region UI 생성

    private void BuildUI()
    {
        // 박스 영역 (크기는 실행 중 스캐너 설정에 맞춰 조절)
        root = NewRect("ScanReticle", transform);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = Vector2.zero;
        root.sizeDelta = new Vector2(270f, 270f);

        BuildBrackets();
        BuildRing();
        BuildScanLine();
        BuildCard();

        // 중앙 점
        Image dot = CreateImage("Dot", root, new Color(1f, 1f, 1f, 0.95f));
        Center(dot.rectTransform);
        dot.rectTransform.sizeDelta = new Vector2(6f, 6f);
        AddOutline(dot);

        // 완료 배너
        bannerText = CreateText("Banner", root, 34f, TextAlignmentOptions.Center);
        bannerText.fontStyle = FontStyles.Bold;
        bannerText.outlineWidth = 0.25f;
        bannerText.outlineColor = outlineColor;
        bannerRt = bannerText.rectTransform;
        bannerRt.anchorMin = bannerRt.anchorMax = new Vector2(0.5f, 1f);
        bannerRt.pivot = new Vector2(0.5f, 0f);
        bannerRt.anchoredPosition = new Vector2(0f, 24f);
        bannerRt.sizeDelta = new Vector2(800f, 50f);
    }

    // 네 모서리 괄호 (가로/세로 막대 한 쌍씩)
    private void BuildBrackets()
    {
        brackets = NewRect("Brackets", root);
        brackets.anchorMin = Vector2.zero;
        brackets.anchorMax = Vector2.one;
        brackets.offsetMin = Vector2.zero;
        brackets.offsetMax = Vector2.zero;
        brackets.pivot = new Vector2(0.5f, 0.5f);

        for (int sx = 0; sx <= 1; sx++)
        {
            for (int sy = 0; sy <= 1; sy++)
            {
                Vector2 corner = new Vector2(sx, sy);
                AddBar(corner, new Vector2(bracketArm, bracketThickness));
                AddBar(corner, new Vector2(bracketThickness, bracketArm));
            }
        }
    }

    // 모서리에서 안쪽으로 뻗는 막대
    private void AddBar(Vector2 corner, Vector2 size)
    {
        Image bar = CreateImage("Bar", brackets, idleColor);
        RectTransform rt = bar.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = corner;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        AddOutline(bar);
        bracketImages.Add(bar);
    }

    private void BuildRing()
    {
        ringBack = CreateImage("RingBack", root, Color.white);
        ringBack.sprite = ringSprite;
        Center(ringBack.rectTransform);
        ringBack.rectTransform.sizeDelta = new Vector2(ringSize, ringSize);

        ringFill = CreateImage("RingFill", root, Color.white);
        ringFill.sprite = ringSprite;
        ringFill.type = Image.Type.Filled;
        ringFill.fillMethod = Image.FillMethod.Radial360;
        ringFill.fillOrigin = (int)Image.Origin360.Top;
        ringFill.fillClockwise = true;
        ringFill.fillAmount = 0f;
        Center(ringFill.rectTransform);
        ringFill.rectTransform.sizeDelta = new Vector2(ringSize, ringSize);

        ringBack.enabled = false;
        ringFill.enabled = false;
    }

    private void BuildScanLine()
    {
        scanGlowImage = CreateImage("ScanGlow", root, Color.white);
        scanGlowRt = scanGlowImage.rectTransform;
        scanGlowRt.anchorMin = new Vector2(0f, 0.5f);
        scanGlowRt.anchorMax = new Vector2(1f, 0.5f);
        scanGlowRt.pivot = new Vector2(0.5f, 0.5f);
        scanGlowRt.sizeDelta = new Vector2(-12f, 36f);

        scanLineImage = CreateImage("ScanLine", root, Color.white);
        scanLineRt = scanLineImage.rectTransform;
        scanLineRt.anchorMin = new Vector2(0f, 0.5f);
        scanLineRt.anchorMax = new Vector2(1f, 0.5f);
        scanLineRt.pivot = new Vector2(0.5f, 0.5f);
        scanLineRt.sizeDelta = new Vector2(-12f, 3f);

        scanLineRt.gameObject.SetActive(false);
        scanGlowRt.gameObject.SetActive(false);
    }

    // 박스 오른쪽의 정보 카드
    private void BuildCard()
    {
        Image bg = CreateImage("InfoCard", root, cardColor);
        card = bg.rectTransform;
        card.anchorMin = card.anchorMax = new Vector2(1f, 0.5f);
        card.pivot = new Vector2(0f, 0.5f);
        card.anchoredPosition = new Vector2(44f, 0f);
        card.sizeDelta = new Vector2(380f, 160f);

        cardGroup = bg.gameObject.AddComponent<CanvasGroup>();
        cardGroup.alpha = 0f;

        Outline frame = bg.gameObject.AddComponent<Outline>();
        frame.effectColor = frameColor;
        frame.effectDistance = new Vector2(2f, -2f);

        // 박스와 카드를 잇는 연결선
        Image connector = CreateImage("Connector", card, frameColor);
        RectTransform cRt = connector.rectTransform;
        cRt.anchorMin = cRt.anchorMax = new Vector2(0f, 0.5f);
        cRt.pivot = new Vector2(1f, 0.5f);
        cRt.anchoredPosition = Vector2.zero;
        cRt.sizeDelta = new Vector2(44f, 2f);

        // 왼쪽 상태 색 막대
        accentBar = CreateImage("Accent", card, Color.white);
        RectTransform aRt = accentBar.rectTransform;
        aRt.anchorMin = new Vector2(0f, 0f);
        aRt.anchorMax = new Vector2(0f, 1f);
        aRt.pivot = new Vector2(0f, 0.5f);
        aRt.anchoredPosition = Vector2.zero;
        aRt.sizeDelta = new Vector2(5f, 0f);

        TMP_Text header = CreateText("Header", card, 20f, TextAlignmentOptions.Left);
        header.text = headerLabel;
        header.color = labelColor;
        PlaceInCard(header.rectTransform, -12f, 26f);

        nameText = CreateText("Name", card, 32f, TextAlignmentOptions.Left);
        nameText.fontStyle = FontStyles.Bold;
        nameText.color = textColor;
        PlaceInCard(nameText.rectTransform, -40f, 40f);

        distText = CreateText("Distance", card, 24f, TextAlignmentOptions.Left);
        distText.color = textColor;
        PlaceInCard(distText.rectTransform, -88f, 30f);

        statusText = CreateText("Status", card, 26f, TextAlignmentOptions.Left);
        statusText.fontStyle = FontStyles.Bold;
        PlaceInCard(statusText.rectTransform, -120f, 32f);
    }

    private void PlaceInCard(RectTransform rt, float y, float height)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(22f, y);
        rt.sizeDelta = new Vector2(340f, height);
    }

    // 원형 게이지용 링 모양 스프라이트를 코드로 생성 (별도 이미지 파일 불필요)
    private static Sprite CreateRingSprite(int size, float thickness)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        float c = (size - 1) * 0.5f;
        float outer = size * 0.5f - 1.5f;
        float inner = outer - size * thickness;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - c;
                float dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);

                float alpha = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();

        return Sprite.Create(tex, new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    private RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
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

    private void AddOutline(Graphic target)
    {
        Outline o = target.gameObject.AddComponent<Outline>();
        o.effectColor = outlineColor;
        o.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private void Center(RectTransform rt)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
    }

    #endregion
}