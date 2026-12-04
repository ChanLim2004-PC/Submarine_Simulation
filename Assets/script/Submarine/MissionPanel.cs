using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

// J 키로 여는 임무 창 (3인칭/1인칭 공통)
public class MissionPanel : MonoBehaviour
{
    // 임무 창이 열려 있는지 (카메라, 스캔 등이 입력을 막을 때 사용)
    public static bool IsOpen { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsOpen = false;
    }

    [Header("키")]
    public Key missionKey = Key.J;

    [Header("문구")]
    public string title = "임무";

    [TextArea]
    public string placeholder = "임무 내용이 아직 없습니다.";

    [Header("폰트 (비워두면 TMP 기본/Fallback 폰트)")]
    public TMP_FontAsset font;

    [Header("색상")]
    public Color accentColor = new Color(1f, 0.85f, 0.2f, 1f);
    public Color textColor = new Color(0.85f, 0.95f, 1f, 1f);
    public Color panelColor = new Color(0.02f, 0.05f, 0.08f, 0.94f);
    public Color frameColor = new Color(0.4f, 0.7f, 0.85f, 1f);

    private GameObject root;
    private TMP_Text body;
    private string missionText;

    void Awake()
    {
        BuildUI();
        root.SetActive(false);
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

        if (keyboard[missionKey].wasPressedThisFrame)
        {
            // 다른 창이 열려 있으면 열지 않음
            if (!IsOpen && (CodexManager.IsAnyOpen || SubmarineMinimap.IsMapOpen || ControlsHelp.IsOpen))
                return;

            SetOpen(!IsOpen);
        }
    }

    // 임무 내용을 바꿀 때 호출 (임무 시스템이 생기면 여기에 연결)
    public void SetMissionText(string text)
    {
        missionText = text;
        if (IsOpen)
            Refresh();
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        root.SetActive(open);

        if (open)
            Refresh();
    }

    private void Refresh()
    {
        body.text = string.IsNullOrEmpty(missionText) ? placeholder : missionText;
    }

    private void BuildUI()
    {
        GameObject canvasObj = new GameObject("Mission_Canvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObj.transform.SetParent(transform, false);

        Canvas canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150;

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        root = canvasObj;

        Image dim = CreateImage("Dim", canvasObj.transform, new Color(0f, 0f, 0f, 0.65f));
        Stretch(dim.rectTransform);

        Image panel = CreateImage("Panel", canvasObj.transform, panelColor);
        RectTransform panelRt = panel.rectTransform;
        panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(900f, 640f);

        Outline outline = panel.gameObject.AddComponent<Outline>();
        outline.effectColor = frameColor;
        outline.effectDistance = new Vector2(2f, -2f);

        TMP_Text titleText = CreateText("Title", panelRt, 40f, TextAlignmentOptions.Left);
        titleText.text = title;
        titleText.color = accentColor;
        titleText.fontStyle = FontStyles.Bold;

        RectTransform titleRt = titleText.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -24f);
        titleRt.sizeDelta = new Vector2(-80f, 56f);

        TMP_Text close = CreateText("Close", panelRt, 24f, TextAlignmentOptions.Right);
        close.text = "J / ESC 닫기";
        close.color = new Color(1f, 1f, 1f, 0.6f);

        RectTransform closeRt = close.rectTransform;
        closeRt.anchorMin = new Vector2(0f, 1f);
        closeRt.anchorMax = new Vector2(1f, 1f);
        closeRt.pivot = new Vector2(0.5f, 1f);
        closeRt.anchoredPosition = new Vector2(0f, -34f);
        closeRt.sizeDelta = new Vector2(-80f, 36f);

        body = CreateText("Body", panelRt, 26f, TextAlignmentOptions.TopLeft);
        body.color = textColor;
        body.textWrappingMode = TextWrappingModes.Normal;

        RectTransform bodyRt = body.rectTransform;
        bodyRt.anchorMin = Vector2.zero;
        bodyRt.anchorMax = Vector2.one;
        bodyRt.offsetMin = new Vector2(40f, 40f);
        bodyRt.offsetMax = new Vector2(-40f, -100f);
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

    private TMP_Text CreateText(string name, Transform parent, float size, TextAlignmentOptions align)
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
}