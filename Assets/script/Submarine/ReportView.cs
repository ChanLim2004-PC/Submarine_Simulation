using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 탐사 보고서를 문서처럼 보여주는 화면
public class ReportView
{
    const float PageW = 1100f, PageH = 960f, Margin = 50f;
    const float ContentW = PageW - 28f;

    static readonly Color Paper = new Color(0.96f, 0.94f, 0.88f, 1f);
    static readonly Color Ink = new Color(0.12f, 0.12f, 0.15f, 1f);
    static readonly Color Muted = new Color(0.12f, 0.12f, 0.15f, 0.6f);
    static readonly Color Accent = new Color(0.1f, 0.3f, 0.45f, 1f);

    public GameObject Root { get; private set; }

    readonly GameFlow flow;
    readonly ScrollArea scroll;
    readonly UIButton closeButton;
    readonly List<UIButton> dynamicButtons = new List<UIButton>();
    readonly List<Texture2D> textures = new List<Texture2D>();

    GameObject viewerRoot;
    RawImage viewerImage;
    TMP_Text viewerCaption;

    Action onClose;
    bool escCloses;
    float y;

    public ReportView(GameFlow flow, Transform canvas)
    {
        this.flow = flow;

        Image dim = UIKit.NewImage("ReportView", canvas, new Color(0f, 0f, 0f, 0.9f));
        Root = dim.gameObject;
        UIKit.Stretch(dim.rectTransform, 0f);

        Image page = UIKit.NewImage("Page", Root.transform, Paper);
        UIKit.CenterRect(page.rectTransform, Vector2.zero, new Vector2(PageW, PageH));

        scroll = ScrollArea.Create("Viewport", page.transform);
        UIKit.SetRect(scroll.viewport, Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));

        closeButton = flow.AddButton(Root.transform, "확인", new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-40f, -40f), new Vector2(280f, 70f), () => this.onClose?.Invoke());

        // 사진 확대 보기
        Image v = UIKit.NewImage("PhotoViewer", Root.transform, new Color(0f, 0f, 0f, 0.95f));
        viewerRoot = v.gameObject;
        UIKit.Stretch(v.rectTransform, 0f);

        viewerImage = UIKit.NewRawImage("Photo", viewerRoot.transform);
        UIKit.CenterRect(viewerImage.rectTransform, new Vector2(0f, 30f), new Vector2(1500f, 800f));

        viewerCaption = UIKit.NewText("Caption", viewerRoot.transform, 30f, TextAlignmentOptions.Center, Color.white);
        UIKit.SetRect(viewerCaption.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 20f), new Vector2(0f, 80f));

        flow.RegisterButton(v.rectTransform, null, default, default, CloseViewer, null, 100);

        viewerRoot.SetActive(false);
        Root.SetActive(false);
    }

    public void Show(ExpeditionReport r, string closeText, Action onClose, bool escCloses)
    {
        this.onClose = onClose;
        this.escCloses = escCloses;
        closeButton.label.text = closeText;

        Clear();
        Root.SetActive(true);
        Build(r);
    }

    public void Hide()
    {
        Clear();
        Root.SetActive(false);
    }

    // Esc: 사진 확대가 열려 있으면 닫고, 아니면 보고서 닫기(허용된 경우)
    public void HandleEscape()
    {
        if (viewerRoot.activeSelf) { CloseViewer(); return; }
        if (escCloses) onClose?.Invoke();
    }

    public void HandleScroll(UnityEngine.InputSystem.Mouse mouse)
    {
        if (Root.activeSelf && !viewerRoot.activeSelf) scroll.Handle(mouse);
    }

    void Clear()
    {
        CloseViewer();
        scroll.ClearChildren();
        foreach (UIButton b in dynamicButtons) flow.RemoveButton(b);
        dynamicButtons.Clear();
        foreach (Texture2D t in textures) if (t != null) UnityEngine.Object.Destroy(t);
        textures.Clear();
    }

    void OpenViewer(Texture2D tex, string label)
    {
        float scale = Mathf.Min(1500f / tex.width, 800f / tex.height);
        viewerImage.texture = tex;
        viewerImage.rectTransform.sizeDelta = new Vector2(tex.width * scale, tex.height * scale);
        viewerCaption.text = label;
        viewerRoot.SetActive(true);
    }

    void CloseViewer()
    {
        if (viewerRoot != null) viewerRoot.SetActive(false);
    }

    #region 문서 만들기

    void Build(ExpeditionReport r)
    {
        ExpeditionStats s = r.stats;
        y = 30f;

        Line($"제 {r.number}회 탐사 보고서", 48f, Ink, 74f, TextAlignmentOptions.Center, FontStyles.Bold);
        Line($"작성일  {r.dateDisplay}", 24f, Muted, 40f, TextAlignmentOptions.Center);
        Rule();

        Section("탐사 개요");
        Stat("탐사 시간", Duration(s.durationSec));
        Stat("수평 이동 거리", Distance(s.horizontalMeters));
        Stat("수직 이동 거리", Distance(s.verticalMeters));
        Stat("최대 수심", $"{s.maxDepthMeters:0} m");
        Stat("평균 속력", $"{s.averageSpeed:0.0} m/s");
        Stat("최고 속력", $"{s.maxSpeed:0.0} m/s");
        Gap(14f);

        Section("에너지");
        Stat("배터리 소모량", $"{s.batteryUsedPercent:0.#} %");
        Stat("탐조등 사용 시간", Duration(s.lightSeconds));
        Stat("종료 시 배터리 잔량", s.finalBatteryPercent >= 0f ? $"{s.finalBatteryPercent:0.#} %" : "-");
        Gap(14f);

        float total = Mathf.Max(0.01f, s.secPhotic + s.secTwilight + s.secMidnight);
        Section("수층별 체류 시간");
        Stat("유광층", $"{Duration(s.secPhotic)}  ({s.secPhotic / total * 100f:0}%)");
        Stat("약광층", $"{Duration(s.secTwilight)}  ({s.secTwilight / total * 100f:0}%)");
        Stat("무광층", $"{Duration(s.secMidnight)}  ({s.secMidnight / total * 100f:0}%)");
        Gap(14f);

        Section("탐사 활동");
        Stat("스캔 횟수", $"{s.scanCount} 회");
        Stat("발견한 종", $"{s.speciesCount} 종");
        Stat("찍은 핑", $"{s.pingCount} 개");
        Stat("달성한 임무", $"{s.missionsCompleted} / {s.missionsTotal}");
        Gap(14f);

        Section($"달성한 임무 ({r.missions.Count}개)");
        if (r.missions.Count == 0)
            Line("달성한 임무가 없습니다.", 22f, Muted, 34f, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, Margin + 10f);
        foreach (ReportMission m in r.missions)
            MissionRow(m);
        Gap(14f);

        Section($"스캔한 사진 ({r.photos.Count}장)");
        Photos(r);
        Gap(10f);

        Line("- 이상 -", 22f, Muted, 40f, TextAlignmentOptions.Center);
        scroll.SetContentHeight(y + 30f);
    }

    void Photos(ExpeditionReport r)
    {
        if (r.photos.Count == 0)
        {
            Line("촬영한 사진이 없습니다.", 22f, Muted, 34f, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, Margin + 10f);
            return;
        }

        const int cols = 3;
        const float gap = 20f, captionH = 34f;
        float w = Mathf.Floor((ContentW - 2f * Margin - gap * (cols - 1)) / cols);
        float h = Mathf.Floor(w * 9f / 16f);
        float rowH = h + captionH + gap;

        int index = 0;
        foreach (ReportPhoto p in r.photos)
        {
            Texture2D tex = LoadPhoto(p.file);
            if (tex == null) continue;

            int col = index % cols, row = index / cols;
            float x = Margin + col * (w + gap);
            float top = y + row * rowH;

            RawImage img = UIKit.NewRawImage("Photo", scroll.content);
            img.texture = tex;
            RectTransform irt = img.rectTransform;
            irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0f, 1f);
            irt.anchoredPosition = new Vector2(x, -top);
            irt.sizeDelta = new Vector2(w, h);

            TMP_Text cap = UIKit.NewText("Caption", scroll.content, 20f, TextAlignmentOptions.Center, Ink);
            cap.text = p.label;
            RectTransform crt = cap.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0f, 1f);
            crt.anchoredPosition = new Vector2(x, -(top + h + 2f));
            crt.sizeDelta = new Vector2(w, captionH - 4f);

            string label = p.label;
            Texture2D t = tex;
            dynamicButtons.Add(flow.RegisterButton(irt, null, default, default,
                () => OpenViewer(t, label), scroll.viewport, 0));

            index++;
        }

        int rows = Mathf.CeilToInt(index / (float)cols);
        y += rows * rowH;
    }

    Texture2D LoadPhoto(string file)
    {
        try
        {
            string path = SaveSystem.PhotoPath(file);
            if (!File.Exists(path)) return null;

            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(path));
            textures.Add(tex);
            return tex;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Report] 사진을 불러오지 못했습니다: " + e.Message);
            return null;
        }
    }

    // ───── 한 줄 만들기 도우미 ─────

    void Place(RectTransform rt, float left, float right, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.offsetMin = new Vector2(left, -(y + height));
        rt.offsetMax = new Vector2(-right, -y);
    }

    TMP_Text Line(string text, float size, Color color, float height, TextAlignmentOptions align,
        FontStyles style = FontStyles.Normal, float left = Margin, float right = Margin)
    {
        TMP_Text t = UIKit.NewText("Line", scroll.content, size, align, color);
        t.text = text;
        t.fontStyle = style;
        Place(t.rectTransform, left, right, height);
        y += height;
        return t;
    }

    void Section(string title)
    {
        Line(title, 30f, Accent, 46f, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        Rule(false);
    }

    void Rule(bool extraGap = true)
    {
        Image img = UIKit.NewImage("Rule", scroll.content, new Color(Ink.r, Ink.g, Ink.b, 0.3f));
        RectTransform rt = img.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.offsetMin = new Vector2(Margin, -(y + 2f));
        rt.offsetMax = new Vector2(-Margin, -y);
        y += extraGap ? 22f : 10f;
    }

    void Gap(float h) { y += h; }

    void Stat(string label, string value)
    {
        float inner = ContentW - 2f * Margin;

        TMP_Text l = UIKit.NewText("Label", scroll.content, 24f, TextAlignmentOptions.MidlineLeft, Ink);
        l.text = label;
        Place(l.rectTransform, Margin + 10f, Margin + inner * 0.5f, 36f);

        TMP_Text v = UIKit.NewText("Value", scroll.content, 24f, TextAlignmentOptions.MidlineRight, Ink);
        v.text = value;
        v.fontStyle = FontStyles.Bold;
        Place(v.rectTransform, Margin + inner * 0.45f, Margin + 10f, 36f);

        y += 36f;
    }

    void MissionRow(ReportMission m)
    {
        float inner = ContentW - 2f * Margin;

        TMP_Text l = UIKit.NewText("Mission", scroll.content, 24f, TextAlignmentOptions.MidlineLeft, Ink);
        l.text = "- " + m.title;
        l.fontStyle = FontStyles.Bold;
        Place(l.rectTransform, Margin + 10f, Margin + inner * 0.55f, 36f);

        TMP_Text d = UIKit.NewText("Desc", scroll.content, 20f, TextAlignmentOptions.MidlineRight, Muted);
        d.text = m.description;
        Place(d.rectTransform, Margin + inner * 0.35f, Margin + 10f, 36f);

        y += 36f;
    }

    static string Duration(float seconds)
    {
        int t = Mathf.RoundToInt(seconds);
        int h = t / 3600, m = (t % 3600) / 60, s = t % 60;
        if (h > 0) return $"{h}시간 {m}분 {s}초";
        if (m > 0) return $"{m}분 {s}초";
        return $"{s}초";
    }

    static string Distance(float meters)
    {
        return meters >= 1000f ? $"{meters / 1000f:0.00} km" : $"{meters:0} m";
    }

    #endregion
}