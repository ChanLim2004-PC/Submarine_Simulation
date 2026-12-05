using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

// 3인칭/1인칭 공통 하단 키 안내와, I 키로 여는 전체 조작 안내(메뉴얼)
public class ControlsHelp : MonoBehaviour
{
    // 조작 안내가 열려 있는지 (카메라, 스캔 등이 입력을 막을 때 사용)
    public static bool IsOpen { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsOpen = false;
    }

    #region 인스펙터 설정

    [Header("키")]
    public Key helpKey = Key.I;

    [Header("하단 안내")]
    [TextArea]
    public string hintText =
        "[V] 시점   [L] 탐조등   [M] 지도   [F] 스캔(1인칭)   [J] 임무   [K] 도감   [I] 조작 안내";

    public float hintFontSize = 22f;

    [Header("폰트 (비워두면 TMP 기본/Fallback 폰트)")]
    public TMP_FontAsset font;

    [Header("색상")]
    public Color textColor = new Color(0.85f, 0.95f, 1f, 1f);
    public Color keyColor = new Color(1f, 0.85f, 0.2f, 1f);
    public Color panelColor = new Color(0.02f, 0.05f, 0.08f, 0.94f);
    public Color frameColor = new Color(0.4f, 0.7f, 0.85f, 1f);
    public Color outlineColor = new Color(0f, 0f, 0f, 0.95f);

    #endregion

    #region 내부 변수

    private GameObject hintRoot;
    private RectTransform hintBg;
    private TMP_Text hintLabel;
    private GameObject panelRoot;

    #endregion

    void Awake()
    {
        BuildUI();
        panelRoot.SetActive(false);
    }

    void Start()
    {
        // 안내 글자 길이에 맞춰 배경 크기를 정함
        hintLabel.ForceMeshUpdate();
        hintBg.sizeDelta = new Vector2(hintLabel.preferredWidth + 56f, 46f);
    }

    void OnDestroy()
    {
        IsOpen = false;
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (IsOpen && keyboard.escapeKey.wasPressedThisFrame)
        {
            SetOpen(false);
            return;
        }

        if (keyboard[helpKey].wasPressedThisFrame)
        {
            // 도감, 사진 뷰어, 전체 지도가 열려 있으면 열지 않음
            if (!IsOpen && (CodexManager.IsAnyOpen || SubmarineMinimap.IsMapOpen))
                return;

            SetOpen(!IsOpen);
        }
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        panelRoot.SetActive(open);
        hintRoot.SetActive(!open);
    }

    #region 조작 목록

    // 왼쪽 열: 이동, 부력, 장비
    private string BuildLeftColumn()
    {
        StringBuilder sb = new StringBuilder();

        AddSection(sb, "이동");
        AddRow(sb, "W / S", "전진 / 후진");
        AddRow(sb, "A / D", "좌 / 우 선회");
        AddRow(sb, "P", "제동");
        AddRow(sb, "`", "크루즈(자동 직진) 켜기/끄기");

        AddSection(sb, "부력 (수직 이동)");
        AddRow(sb, "Space", "부력 증가 (상승)");
        AddRow(sb, "Ctrl", "부력 감소 (하강)");
        AddRow(sb, "Z", "중성부력 (수평 이동)");

        AddSection(sb, "장비");
        AddRow(sb, "L", "탐조등 켜기/끄기");

        return sb.ToString();
    }

    // 오른쪽 열: 시점, 지도, 1인칭 작업, 기타
    private string BuildRightColumn()
    {
        StringBuilder sb = new StringBuilder();

        AddSection(sb, "시점 / 카메라");
        AddRow(sb, "V", "3인칭 / 1인칭 전환");
        AddRow(sb, "O", "카메라 모드 전환 (3인칭)");
        AddRow(sb, "우클릭 드래그", "카메라 회전");
        AddRow(sb, "마우스 휠", "줌 (3인칭)");

        AddSection(sb, "지도");
        AddRow(sb, "M", "전체 지도 열기/닫기");
        AddRow(sb, "휠 / 좌클릭 드래그", "확대·축소 / 이동");
        AddRow(sb, "우클릭", "핑 찍기 / 같은 곳 다시 클릭하면 삭제");

        AddSection(sb, "1인칭 작업");
        AddRow(sb, "F (길게)", "대상 스캔");
        AddRow(sb, "J", "임무");
        AddRow(sb, "K", "도감");

        AddSection(sb, "기타");
        AddRow(sb, "I", "조작 안내 열기/닫기");
        AddRow(sb, "ESC", "창 닫기");

        return sb.ToString();
    }

    private void AddSection(StringBuilder sb, string title)
    {
        if (sb.Length > 0)
            sb.Append('\n');

        sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(frameColor)).Append("><b>")
          .Append(title).Append("</b></color>\n");
    }

    private void AddRow(StringBuilder sb, string key, string description)
    {
        sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(keyColor)).Append("><b>")
          .Append(key).Append("</b></color><pos=38%>").Append(description).Append('\n');
    }

    #endregion

    #region UI 생성

    private void BuildUI()
    {
        // 다른 UI보다 아래에 그려지는 캔버스 (도감 150/200, 지도 10보다 높게 설정해 안내가 위에 뜸)
        GameObject canvasObj = new GameObject("ControlsHelp_Canvas",
            typeof(Canvas), typeof(CanvasScaler));
        canvasObj.transform.SetParent(transform, false);

        Canvas canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildHint(canvasObj.transform);
        BuildPanel(canvasObj.transform);
    }

    // 하단 중앙의 한 줄 안내
    private void BuildHint(Transform parent)
    {
        hintRoot = new GameObject("Hint", typeof(RectTransform));
        hintRoot.transform.SetParent(parent, false);
        Stretch(hintRoot.GetComponent<RectTransform>());

        Image bg = CreateImage("Bg", hintRoot.transform, new Color(0f, 0f, 0f, 0.55f));
        hintBg = bg.rectTransform;
        hintBg.anchorMin = hintBg.anchorMax = new Vector2(0.5f, 0f);
        hintBg.pivot = new Vector2(0.5f, 0f);
        hintBg.anchoredPosition = new Vector2(0f, 24f);
        hintBg.sizeDelta = new Vector2(1000f, 46f);

        hintLabel = CreateText("Label", hintBg, hintFontSize, TextAlignmentOptions.Center);
        hintLabel.text = hintText;
        hintLabel.color = textColor;
        Stretch(hintLabel.rectTransform);
        ApplyOutline(hintLabel);
    }

    // 가운데에 뜨는 전체 조작 안내 패널
    private void BuildPanel(Transform parent)
    {
        panelRoot = new GameObject("Panel", typeof(RectTransform));
        panelRoot.transform.SetParent(parent, false);
        Stretch(panelRoot.GetComponent<RectTransform>());

        Image dim = CreateImage("Dim", panelRoot.transform, new Color(0f, 0f, 0f, 0.65f));
        Stretch(dim.rectTransform);

        Image panel = CreateImage("Window", panelRoot.transform, panelColor);
        RectTransform panelRt = panel.rectTransform;
        panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(1500f, 860f);

        Outline outline = panel.gameObject.AddComponent<Outline>();
        outline.effectColor = frameColor;
        outline.effectDistance = new Vector2(2f, -2f);

        TMP_Text title = CreateText("Title", panelRt, 44f, TextAlignmentOptions.Left);
        title.text = "조작 안내";
        title.color = keyColor;
        title.fontStyle = FontStyles.Bold;
        SetTop(title.rectTransform, -28f, 60f);

        TMP_Text close = CreateText("Close", panelRt, 24f, TextAlignmentOptions.Right);
        close.text = "I / ESC 닫기";
        close.color = new Color(1f, 1f, 1f, 0.6f);
        SetTop(close.rectTransform, -40f, 40f);

        CreateColumn(panelRt, "LeftColumn", 0f, 0.5f, BuildLeftColumn());
        CreateColumn(panelRt, "RightColumn", 0.5f, 1f, BuildRightColumn());
    }

    private void CreateColumn(Transform parent, string name, float xMin, float xMax, string content)
    {
        TMP_Text t = CreateText(name, parent, 26f, TextAlignmentOptions.TopLeft);
        t.text = content;
        t.color = textColor;
        t.lineSpacing = 6f;

        RectTransform rt = t.rectTransform;
        rt.anchorMin = new Vector2(xMin, 0f);
        rt.anchorMax = new Vector2(xMax, 1f);
        rt.offsetMin = new Vector2(50f, 30f);
        rt.offsetMax = new Vector2(-30f, -110f);
    }

    private void ApplyOutline(TMP_Text t)
    {
        t.outlineWidth = 0.2f;
        t.outlineColor = outlineColor;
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
        t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        if (font != null)
            t.font = font;
        return t;
    }

    private void SetTop(RectTransform rt, float y, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = new Vector2(-80f, height);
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