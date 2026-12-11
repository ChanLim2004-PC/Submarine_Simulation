using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameFlow : MonoBehaviour
{
    // 홈/메뉴/보고서가 열려 있는지
    public static bool IsOpen { get; private set; }

    [Header("설정")]
    public TMP_FontAsset font;
    public string gameTitle = "심해 탐사 시뮬레이터";
    public Key pauseKey = Key.Escape;
    [Tooltip("이 개수 이상 완료하면 나가기가 복귀하기로 바뀜")]
    public int returnMissionCount = 10;

    public string gameSubtitle = "SUBMARINE EXPEDITION";

    [Header("시작 화면 연출")]
    public bool useTitleShot = true;
    public bool titleLightOn = true;
    public float titleDistance = 12f;       // 카메라와 잠수함 거리 (잠수함 크기에 맞춰 조절)
    public float titleHeight = 14f;         // 카메라가 위에서 내려다보는 각도(도)
    public float titleBaseYaw = 145f;       // 잠수함 기준 카메라 방향 (145 = 앞쪽 비스듬히, 0 = 뒤쪽)
    public float titleSwing = 12f;          // 좌우로 천천히 흔들리는 각도
    public float titleSwingSpeed = 0.1f;
    public Vector3 titleLookOffset = new Vector3(0f, 0f, 1f);   // 바라볼 지점 (잠수함 로컬 기준)
    public float titleFov = 42f;
    public Color moodTint = new Color(0f, 0.06f, 0.14f, 0.35f);
    public float fadeInSeconds = 0.9f;

    [Header("스폰 위치")]
    public bool randomSpawn = true;
    public float spawnRangeXZ = 300f;                  // x, z 각각 ±
    public Vector2 spawnCenterXZ = Vector2.zero;       // 범위의 중심
    public float spawnY = -10f;
    public float spawnClearance = 4f;                  // 이 반경 안에 다른 물체가 있으면 다시 뽑음
    public float seabedMargin = 5f;                    // 해저보다 이만큼은 위여야 함 (월드 유닛)
    public int spawnAttempts = 40;
    public bool randomYaw = true;                      // 방향도 무작위로

    [Header("색상")]
    public Color backColor = new Color(0.02f, 0.06f, 0.1f, 0.97f);
    public Color panelColor = new Color(0.04f, 0.1f, 0.15f, 0.98f);
    public Color buttonColor = new Color(0.12f, 0.3f, 0.4f, 0.95f);
    public Color buttonHoverColor = new Color(0.2f, 0.5f, 0.65f, 1f);
    public Color rowColor = new Color(0.08f, 0.16f, 0.22f, 0.95f);
    public Color rowHoverColor = new Color(0.13f, 0.26f, 0.36f, 1f);
    public Color doneColor = new Color(0.5f, 1f, 0.65f, 1f);

    enum State { Playing, Home, HomeMissions, HomeReports, HomeReportDetail, Paused, Report }
    State state = State.Home;

    const float RowH = 92f, Gap = 10f, Pad = 14f;

    // UI
    Canvas canvas;
    GameObject homeRoot, missionScreen, reportListScreen, pauseRoot;
    ScrollArea missionScroll, reportScroll;
    TMP_Text missionSub, reportSub, pauseInfo, pauseHint;
    UIButton pauseExit;
    ReportView reportView;

    readonly List<UIButton> buttons = new List<UIButton>();
    readonly List<UIButton> listButtons = new List<UIButton>();

    // 일시정지 처리
    readonly List<Behaviour> frozen = new List<Behaviour>();
    bool frozenActive;
    float prevTimeScale = 1f;
    bool prevCursorVisible;
    CursorLockMode prevLock;
    bool panelOpenLastFrame;

    ExpeditionTracker tracker;

    // 시작 화면 연출용
    Camera titleCam;
    Transform subT;
    Vector3 camPos;
    Quaternion camRot;
    float camFov;
    bool titleShotOn;

    SubmarineSystems systems;
    MethodInfo setLight;
    bool lightBefore, lightChanged;

    readonly List<Canvas> hiddenHud = new List<Canvas>();
    int hudRecheck;
    Image fadeImage;
    float fadeT = -1f;
    readonly List<Texture2D> madeTextures = new List<Texture2D>();

    #region 스폰

    void RandomizeSpawn()
    {
        if (!randomSpawn) return;

        SubmarineController sc = FindAnyObjectByType<SubmarineController>();
        if (sc == null) return;

        Terrain terrain = Terrain.activeTerrain;
        Collider[] hits = new Collider[16];

        for (int i = 0; i < spawnAttempts; i++)
        {
            float x = spawnCenterXZ.x + UnityEngine.Random.Range(-spawnRangeXZ, spawnRangeXZ);
            float z = spawnCenterXZ.y + UnityEngine.Random.Range(-spawnRangeXZ, spawnRangeXZ);
            Vector3 p = new Vector3(x, spawnY, z);

            // 해저(지형)에 묻히거나 너무 가까우면 다시 뽑기
            if (terrain != null)
            {
                Vector3 tp = terrain.transform.position;
                Vector3 ts = terrain.terrainData.size;
                bool inside = x >= tp.x && x <= tp.x + ts.x && z >= tp.z && z <= tp.z + ts.z;
                if (inside)
                {
                    float ground = terrain.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
                    if (ground + seabedMargin > spawnY) continue;
                }
            }

            // 다른 물체와 겹치면 다시 뽑기 (잠수함 자신은 제외)
            int n = Physics.OverlapSphereNonAlloc(p, spawnClearance, hits, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int k = 0; k < n; k++)
            {
                Transform t = hits[k].transform;
                if (t != sc.transform && !t.IsChildOf(sc.transform)) { blocked = true; break; }
            }
            if (blocked) continue;

            MoveSubmarine(sc, p);
            return;
        }

        Debug.LogWarning("[GameFlow] 스폰 가능한 위치를 찾지 못해 기존 위치를 유지합니다.");
    }

    void MoveSubmarine(SubmarineController sc, Vector3 p)
    {
        Vector3 oldPos = sc.transform.position;
        Quaternion oldRot = sc.transform.rotation;
        Quaternion rot = randomYaw
            ? Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f)
            : oldRot;

        sc.transform.SetPositionAndRotation(p, rot);

        Rigidbody rb = sc.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.position = p;
            rb.rotation = rot;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        Physics.SyncTransforms();

        // 카메라도 잠수함과 같은 상대 위치로 같이 옮김 (잠수함의 자식이면 이미 따라왔으므로 제외)
        Camera cam = Camera.main;
        if (cam != null && !cam.transform.IsChildOf(sc.transform))
        {
            Quaternion d = rot * Quaternion.Inverse(oldRot);
            cam.transform.SetPositionAndRotation(
                p + d * (cam.transform.position - oldPos),
                d * cam.transform.rotation);
        }
    }

    #endregion

    #region 유니티 메시지

    void Awake()
    {
        IsOpen = false;
        UIKit.Font = font;

        if (FindAnyObjectByType<MissionManager>() == null) gameObject.AddComponent<MissionManager>();
        tracker = FindAnyObjectByType<ExpeditionTracker>();
        if (tracker == null) tracker = gameObject.AddComponent<ExpeditionTracker>();

        BuildUI();
    }

    void Start()
    {
        RandomizeSpawn();
        ShowHome();
    }

    void OnDestroy()
    {
        IsOpen = false;
        foreach (Texture2D t in madeTextures)
            if (t != null) Destroy(t);
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        bool panelOpen = CodexManager.IsAnyOpen || MissionPanel.IsOpen
                         || ControlsHelp.IsOpen || SubmarineMinimap.IsMapOpen;

        if (kb != null && kb[pauseKey].wasPressedThisFrame)
            OnEscape(panelOpen || panelOpenLastFrame);
        panelOpenLastFrame = panelOpen;

        UpdateButtons(mouse);
        missionScroll.Handle(mouse);
        reportScroll.Handle(mouse);
        reportView.HandleScroll(mouse);

        // HUD 다시 숨기기 (홈 화면 동안)
        if (hudRecheck > 0) { hudRecheck--; HideHudCanvases(); }

        // 시작할 때 페이드 인
        if (fadeT >= 0f)
        {
            fadeT += Time.unscaledDeltaTime;
            float a = 1f - Mathf.Clamp01(fadeT / Mathf.Max(0.01f, fadeInSeconds));
            fadeImage.color = new Color(0f, 0f, 0f, a);
            if (fadeT >= fadeInSeconds) fadeT = -1f;
        }
    }

    void LateUpdate()
    {
        UpdateTitleShot();
    }

    void OnEscape(bool blocked)
    {
        switch (state)
        {
            case State.Playing:
                if (!blocked) OpenPause();
                break;
            case State.Paused:
                ResumeGame();
                break;
            case State.HomeMissions:
            case State.HomeReports:
                ShowHome();
                break;
            case State.HomeReportDetail:
            case State.Report:
                reportView.HandleEscape();
                break;
        }
    }

    #endregion

    #region 흐름

    void ShowHome()
    {
        state = State.Home;
        IsOpen = true;

        BeginTitleShot();
        HideHudCanvases();
        hudRecheck = 10;       // 늦게 만들어지는 HUD도 몇 프레임 동안 다시 숨김

        Freeze(true);
        ShowOnly(homeRoot);
    }

    void StartExpedition()
    {
        HideAll();
        state = State.Playing;
        IsOpen = false;

        EndTitleShot();        // 카메라/탐조등 원래대로 (카메라 스크립트가 켜지기 전에)
        RestoreHud();
        Freeze(false);

        // 검은 화면에서 서서히 밝아짐
        fadeImage.color = new Color(0f, 0f, 0f, 1f);
        fadeT = 0f;

        tracker.Begin();
        MissionManager.ReportGameStart();
    }

    void OpenPause()
    {
        MissionManager mm = MissionManager.Instance;
        int done = mm != null ? mm.CompletedCount : 0;
        bool canReturn = done >= returnMissionCount;

        pauseExit.label.text = canReturn ? "복귀하기" : "나가기";
        pauseInfo.text = $"완료한 임무  {done}개";
        pauseHint.text = canReturn
            ? "복귀하면 탐사 보고서가 작성됩니다."
            : $"임무 {returnMissionCount}개를 완료하면 복귀할 수 있습니다.\n지금 나가면 보고서 없이 종료됩니다.";

        state = State.Paused;
        IsOpen = true;
        Freeze(true);
        ShowOnly(pauseRoot);
    }

    void ResumeGame()
    {
        HideAll();
        state = State.Playing;
        IsOpen = false;
        Freeze(false);
    }

    void OnPauseExit()
    {
        MissionManager mm = MissionManager.Instance;
        if (mm != null && mm.CompletedCount >= returnMissionCount) FinishExpedition();
        else GoToTitle();
    }

    // 복귀하기: 보고서 작성 + 저장 + 표시
    void FinishExpedition()
    {
        MissionManager mm = MissionManager.Instance;
        MissionManager.ReportReturn();      // '임무 완료' 임무 판정
        tracker.End();

        SaveData data = SaveSystem.Data;
        DateTime now = DateTime.Now;

        ExpeditionReport report = new ExpeditionReport
        {
            number = data.expeditionCount + 1,
            dateDisplay = $"{now.Year}년 {now.Month}월 {now.Day}일 {now.Hour:00}:{now.Minute:00}",
            stats = tracker.Stats
        };

        // 달성한 임무
        if (mm != null)
        {
            report.stats.missionsTotal = mm.Missions.Count;
            foreach (Mission m in mm.Missions)
            {
                if (!m.completed) continue;
                report.stats.missionsCompleted++;
                report.missions.Add(new ReportMission { id = m.id, title = m.title, description = m.description });
                data.AddCount(m.id);
            }
        }

        // 스캔 사진 저장
        try
        {
            Directory.CreateDirectory(SaveSystem.PhotoDir);
            for (int i = 0; i < ExpeditionTracker.Photos.Count; i++)
            {
                ExpeditionTracker.PhotoData p = ExpeditionTracker.Photos[i];
                string file = $"{report.number}_{i + 1}.png";
                File.WriteAllBytes(SaveSystem.PhotoPath(file), p.png);
                report.photos.Add(new ReportPhoto { file = file, label = p.label });
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GameFlow] 사진 저장 실패: " + e.Message);
        }

        data.expeditionCount = report.number;
        data.reports.Add(report);
        SaveSystem.Save();

        HideHudCanvases();     // ← 추가 (보고서 화면에서 HUD 숨김)
        state = State.Report;
        ShowOnly(null);
        reportView.Show(report, "확인 (홈으로)", GoToTitle, false);
    }

    // 홈(타이틀)으로: 씬을 다시 불러와 새 탐사가 처음 상태로 시작되게 함
    void GoToTitle()
    {
        ResetStaticState();
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // 씬을 다시 불러도 남아있는 static 값(스캔한 종 목록 등)을 비움
    static void ResetStaticState()
    {
        const BindingFlags f = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        foreach (FieldInfo fi in typeof(Scannable).GetFields(f))
        {
            if (!fi.Name.ToLower().Contains("scan")) continue;
            object v = fi.GetValue(null);
            MethodInfo clear = v?.GetType().GetMethod("Clear", Type.EmptyTypes);
            if (clear != null) clear.Invoke(v, null);
        }
        foreach (PropertyInfo pi in typeof(Scannable).GetProperties(f))
        {
            if (!pi.Name.ToLower().Contains("scan") || !pi.CanRead) continue;
            object v = pi.GetValue(null);
            MethodInfo clear = v?.GetType().GetMethod("Clear", Type.EmptyTypes);
            if (clear != null) clear.Invoke(v, null);
        }
    }

    void QuitApp()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    #endregion

    #region 시간 정지 / 입력 막기

    void Freeze(bool on)
    {
        if (on)
        {
            if (frozenActive) return;
            frozenActive = true;

            prevTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;

            prevCursorVisible = Cursor.visible;
            prevLock = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            // 키/마우스 입력을 읽는 스크립트를 잠시 꺼서 메뉴 중 조작이 안 되게 함
            frozen.Clear();
            DisableAll<OrbitCamera>();
            DisableAll<SubmarineViewMode>();
            DisableAll<SubmarineController>();
            DisableAll<SubmarineBuoyancy>();
            DisableAll<SubmarineSystems>();
            DisableAll<SubmarineScanner>();
            DisableAll<SubmarineMinimap>();
            DisableAll<ControlsHelp>();
            DisableAll<CodexManager>();
            DisableAll<MissionPanel>();
        }
        else
        {
            if (!frozenActive) return;
            frozenActive = false;

            Time.timeScale = prevTimeScale;
            Cursor.visible = prevCursorVisible;
            Cursor.lockState = prevLock;

            foreach (Behaviour b in frozen)
                if (b != null) b.enabled = true;
            frozen.Clear();
        }
    }

    void DisableAll<T>() where T : Behaviour
    {
        foreach (T b in FindObjectsByType<T>(FindObjectsSortMode.None))
        {
            if (!b.enabled) continue;
            b.enabled = false;
            frozen.Add(b);
        }
    }

    #endregion

    #region 버튼

    public UIButton AddButton(Transform parent, string label, Vector2 anchor, Vector2 pivot,
        Vector2 pos, Vector2 size, Action onClick, int priority = 0)
    {
        Image bg = UIKit.NewImage("Button_" + label, parent, buttonColor);
        RectTransform rt = bg.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        TMP_Text t = UIKit.NewText("Label", bg.transform, 32f, TextAlignmentOptions.Center, Color.white);
        t.text = label;
        UIKit.Stretch(t.rectTransform, 0f);

        UIButton b = new UIButton
        {
            rt = rt,
            bg = bg,
            label = t,
            normal = buttonColor,
            hover = buttonHoverColor,
            onClick = onClick,
            priority = priority
        };
        buttons.Add(b);
        return b;
    }

    public UIButton RegisterButton(RectTransform rt, Image bg, Color normal, Color hover,
        Action onClick, RectTransform clip, int priority)
    {
        UIButton b = new UIButton
        {
            rt = rt,
            bg = bg,
            normal = normal,
            hover = hover,
            onClick = onClick,
            clip = clip,
            priority = priority
        };
        buttons.Add(b);
        return b;
    }

    public void RemoveButton(UIButton b)
    {
        buttons.Remove(b);
    }

    void UpdateButtons(Mouse mouse)
    {
        if (mouse == null) return;
        Vector2 pos = mouse.position.ReadValue();

        UIButton top = null;
        foreach (UIButton b in buttons)
        {
            if (b.rt == null || !b.rt.gameObject.activeInHierarchy) continue;
            if (!RectTransformUtility.RectangleContainsScreenPoint(b.rt, pos, null)) continue;
            if (b.clip != null && !RectTransformUtility.RectangleContainsScreenPoint(b.clip, pos, null)) continue;
            if (top == null || b.priority >= top.priority) top = b;
        }

        foreach (UIButton b in buttons)
            if (b.bg != null && b.rt != null)
                b.bg.color = (b == top) ? b.hover : b.normal;

        if (top != null && mouse.leftButton.wasPressedThisFrame)
            top.onClick?.Invoke();
    }

    #endregion

    #region 시작 화면 연출

    void BeginTitleShot()
    {
        if (!useTitleShot || titleShotOn) return;

        SubmarineController sc = FindAnyObjectByType<SubmarineController>();
        titleCam = Camera.main;
        if (titleCam == null) titleCam = FindAnyObjectByType<Camera>();
        if (sc == null || titleCam == null) return;

        subT = sc.transform;
        camPos = titleCam.transform.position;
        camRot = titleCam.transform.rotation;
        camFov = titleCam.fieldOfView;
        titleCam.fieldOfView = titleFov;

        // 탐조등 켜기 (원래 상태를 기억해서 시작할 때 되돌림)
        if (titleLightOn)
        {
            systems = FindAnyObjectByType<SubmarineSystems>();
            if (systems != null)
            {
                MemberAccessor acc = new MemberAccessor(systems, "isLightOn", "IsLightOn", "lightOn", "LightOn");
                setLight = systems.GetType().GetMethod("SetLight", new[] { typeof(bool) });
                if (acc.Valid && setLight != null)
                {
                    lightBefore = Convert.ToBoolean(acc.Get());
                    setLight.Invoke(systems, new object[] { true });
                    lightChanged = true;
                }
            }
        }

        titleShotOn = true;
    }

    void EndTitleShot()
    {
        if (!titleShotOn) return;
        titleShotOn = false;

        if (titleCam != null)
        {
            titleCam.transform.SetPositionAndRotation(camPos, camRot);
            titleCam.fieldOfView = camFov;
        }

        if (lightChanged && systems != null && setLight != null)
            setLight.Invoke(systems, new object[] { lightBefore });
        lightChanged = false;
    }

    void UpdateTitleShot()
    {
        if (!titleShotOn || titleCam == null || subT == null) return;

        float t = Time.unscaledTime;
        float yaw = titleBaseYaw + Mathf.Sin(t * titleSwingSpeed * Mathf.PI * 2f) * titleSwing;

        Quaternion rot = subT.rotation * Quaternion.Euler(titleHeight, yaw, 0f);
        Vector3 target = subT.TransformPoint(titleLookOffset);
        Vector3 pos = target - rot * Vector3.forward * titleDistance;

        titleCam.transform.SetPositionAndRotation(
            pos, Quaternion.LookRotation(target - pos, Vector3.up));
    }

    // 홈/보고서 화면에서 HUD 캔버스를 끈다
    void HideHudCanvases()
    {
        HideCanvasesOf(FindAnyObjectByType<SubmarineHUD>());
        HideCanvasesOf(FindAnyObjectByType<FirstPersonHUD>());
        HideCanvasesOf(FindAnyObjectByType<SubmarineMinimap>());
        HideCanvasesOf(FindAnyObjectByType<ControlsHelp>());
    }

    void RestoreHud()
    {
        hudRecheck = 0;        // 남아 있는 다시 숨기기를 취소 (시작 화면이 뜨자마자 눌러도 HUD가 다시 꺼지지 않게)
        foreach (Canvas c in hiddenHud)
            if (c != null) c.enabled = true;
        hiddenHud.Clear();
    }

    void HideCanvasesOf(Component component)
    {
        if (component == null) return;

        Canvas parent = component.GetComponentInParent<Canvas>();
        if (parent != null) HideHudCanvas(parent.rootCanvas);

        foreach (Canvas child in component.GetComponentsInChildren<Canvas>())
            HideHudCanvas(child.rootCanvas);
    }

    void HideHudCanvas(Canvas c)
    {
        // 이 메뉴 자신의 캔버스는 숨기지 않음
        if (c == null || !c.enabled || hiddenHud.Contains(c)) return;
        if (c == canvas || c.transform.IsChildOf(transform)) return;

        c.enabled = false;
        hiddenHud.Add(c);
    }

    #endregion

    #region 화면 전환

    void ShowOnly(GameObject root)
    {
        homeRoot.SetActive(root == homeRoot);
        missionScreen.SetActive(root == missionScreen);
        reportListScreen.SetActive(root == reportListScreen);
        pauseRoot.SetActive(root == pauseRoot);
        if (root != null || state != State.Report) reportView.Hide();
    }

    void HideAll()
    {
        ShowOnly(null);
    }

    void ShowMissionScreen()
    {
        state = State.HomeMissions;
        ShowOnly(missionScreen);

        MissionManager mm = MissionManager.Instance;
        SaveData data = SaveSystem.Data;
        missionSub.text = $"지금까지 {data.expeditionCount}회 탐사  ·  복귀한 탐사에서 달성한 임무가 누적됩니다";

        missionScroll.ClearChildren();
        if (mm == null) return;

        for (int i = 0; i < mm.Missions.Count; i++)
        {
            Mission m = mm.Missions[i];
            int count = data.GetCount(m.id);

            Image row = NewRow(missionScroll.content, i, count > 0 ? new Color(0.07f, 0.22f, 0.16f, 0.95f) : rowColor);

            TMP_Text name = UIKit.NewText("Name", row.transform, 28f, TextAlignmentOptions.BottomLeft,
                count > 0 ? doneColor : Color.white);
            name.fontStyle = FontStyles.Bold;
            name.text = m.title;
            UIKit.SetRect(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.7f, 1f), new Vector2(28f, 0f), new Vector2(0f, -10f));

            TMP_Text desc = UIKit.NewText("Desc", row.transform, 22f, TextAlignmentOptions.TopLeft, new Color(1f, 1f, 1f, 0.7f));
            desc.text = m.description;
            UIKit.SetRect(desc.rectTransform, new Vector2(0f, 0f), new Vector2(0.7f, 0.5f), new Vector2(28f, 10f), Vector2.zero);

            TMP_Text cnt = UIKit.NewText("Count", row.transform, 32f, TextAlignmentOptions.MidlineRight,
                count > 0 ? doneColor : new Color(1f, 1f, 1f, 0.4f));
            cnt.fontStyle = FontStyles.Bold;
            cnt.text = count > 0 ? $"달성 {count}회" : "미달성";
            UIKit.SetRect(cnt.rectTransform, new Vector2(0.7f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-30f, 0f));
        }

        missionScroll.SetContentHeight(Pad * 2f + mm.Missions.Count * (RowH + Gap) - Gap);
    }

    void ShowReportList()
    {
        state = State.HomeReports;
        ShowOnly(reportListScreen);

        foreach (UIButton b in listButtons) RemoveButton(b);
        listButtons.Clear();
        reportScroll.ClearChildren();

        SaveData data = SaveSystem.Data;
        reportSub.text = data.reports.Count == 0
            ? "아직 완료한 탐사가 없습니다."
            : "보고서를 클릭하면 탐사 종료 때의 보고서를 다시 볼 수 있습니다.";

        // 최신 보고서가 위로
        int n = 0;
        for (int i = data.reports.Count - 1; i >= 0; i--, n++)
        {
            ExpeditionReport r = data.reports[i];
            Image row = NewRow(reportScroll.content, n, rowColor);

            TMP_Text name = UIKit.NewText("Name", row.transform, 30f, TextAlignmentOptions.BottomLeft, Color.white);
            name.fontStyle = FontStyles.Bold;
            name.text = $"제 {r.number}회 탐사 보고서";
            UIKit.SetRect(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.6f, 1f), new Vector2(28f, 0f), new Vector2(0f, -10f));

            TMP_Text date = UIKit.NewText("Date", row.transform, 22f, TextAlignmentOptions.TopLeft, new Color(1f, 1f, 1f, 0.7f));
            date.text = r.dateDisplay;
            UIKit.SetRect(date.rectTransform, new Vector2(0f, 0f), new Vector2(0.6f, 0.5f), new Vector2(28f, 10f), Vector2.zero);

            TMP_Text info = UIKit.NewText("Info", row.transform, 24f, TextAlignmentOptions.MidlineRight, doneColor);
            info.text = $"임무 {r.stats.missionsCompleted}개  ·  사진 {r.photos.Count}장";
            UIKit.SetRect(info.rectTransform, new Vector2(0.55f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-30f, 0f));

            ExpeditionReport captured = r;
            listButtons.Add(RegisterButton(row.rectTransform, row, rowColor, rowHoverColor,
                () => ShowReportDetail(captured), reportScroll.viewport, 0));
        }

        reportScroll.SetContentHeight(Pad * 2f + data.reports.Count * (RowH + Gap) - Gap);
    }

    void ShowReportDetail(ExpeditionReport r)
    {
        state = State.HomeReportDetail;
        ShowOnly(null);
        reportView.Show(r, "목록으로", ShowReportList, true);
    }

    Image NewRow(RectTransform content, int index, Color color)
    {
        Image row = UIKit.NewImage("Row", content, color);
        RectTransform rt = row.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        float top = Pad + index * (RowH + Gap);
        rt.offsetMin = new Vector2(Pad, -(top + RowH));
        rt.offsetMax = new Vector2(-Pad, -top);
        return row;
    }

    #endregion

    #region UI 생성

    void BuildUI()
    {
        GameObject canvasObj = new GameObject("GameFlow_Canvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObj.transform.SetParent(transform, false);

        canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildHome();
        missionScreen = BuildListScreen("완료한 임무", out missionScroll, out missionSub);
        reportListScreen = BuildListScreen("탐사 보고서", out reportScroll, out reportSub);
        BuildPause();
        reportView = new ReportView(this, canvas.transform);

        fadeImage = UIKit.NewImage("Fade", canvas.transform, new Color(0f, 0f, 0f, 0f));
        UIKit.Stretch(fadeImage.rectTransform, 0f);
        fadeImage.transform.SetAsLastSibling();
    }

    void BuildHome()
    {
        // 루트는 투명 (뒤의 3D 화면이 보임)
        GameObject root = new GameObject("Home", typeof(RectTransform));
        root.transform.SetParent(canvas.transform, false);
        UIKit.Stretch((RectTransform)root.transform, 0f);
        homeRoot = root;

        // 깊은 바다 색감
        Image tint = UIKit.NewImage("Tint", root.transform, moodTint);
        UIKit.Stretch(tint.rectTransform, 0f);

        // 가장자리 어둡게
        RawImage vig = UIKit.NewRawImage("Vignette", root.transform);
        vig.texture = MakeVignette();
        UIKit.Stretch(vig.rectTransform, 0f);

        // 왼쪽 그라데이션 (메뉴 글씨가 잘 보이게)
        RawImage grad = UIKit.NewRawImage("LeftGradient", root.transform);
        grad.texture = MakeLeftGradient();
        UIKit.Stretch(grad.rectTransform, 0f);

        // 제목
        TMP_Text sub = UIKit.NewText("Subtitle", root.transform, 28f, TextAlignmentOptions.MidlineLeft,
            new Color(0.45f, 0.85f, 1f, 1f));
        sub.text = gameSubtitle;
        sub.characterSpacing = 14f;
        PlaceLeft(sub.rectTransform, new Vector2(140f, 290f), new Vector2(1200f, 44f));

        TMP_Text title = UIKit.NewText("Title", root.transform, 112f, TextAlignmentOptions.MidlineLeft, Color.white);
        title.fontStyle = FontStyles.Bold;
        title.text = gameTitle;
        PlaceLeft(title.rectTransform, new Vector2(136f, 210f), new Vector2(1400f, 150f));

        Image line = UIKit.NewImage("Line", root.transform, new Color(0.45f, 0.85f, 1f, 0.9f));
        PlaceLeft(line.rectTransform, new Vector2(144f, 120f), new Vector2(180f, 4f));

        // 메뉴
        AddMenuButton(root.transform, "탐사 시작", new Vector2(140f, 20f), StartExpedition);
        AddMenuButton(root.transform, "완료한 임무", new Vector2(140f, -70f), ShowMissionScreen);
        AddMenuButton(root.transform, "탐사보고서", new Vector2(140f, -160f), ShowReportList);
        AddMenuButton(root.transform, "나가기", new Vector2(140f, -250f), QuitApp);
    }

    void PlaceLeft(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    void AddMenuButton(Transform parent, string label, Vector2 pos, Action onClick)
    {
        Color normal = new Color(0.3f, 0.75f, 0.95f, 0f);
        Color hover = new Color(0.3f, 0.75f, 0.95f, 0.2f);

        Image bg = UIKit.NewImage("Menu_" + label, parent, normal);
        PlaceLeft(bg.rectTransform, pos, new Vector2(520f, 76f));

        TMP_Text t = UIKit.NewText("Label", bg.transform, 44f, TextAlignmentOptions.MidlineLeft, Color.white);
        t.text = label;
        UIKit.SetRect(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(34f, 0f), Vector2.zero);

        Image bar = UIKit.NewImage("Bar", bg.transform, new Color(0.45f, 0.85f, 1f, 0.9f));
        UIKit.SetRect(bar.rectTransform, new Vector2(0f, 0.2f), new Vector2(0f, 0.8f), Vector2.zero, new Vector2(5f, 0f));

        RegisterButton(bg.rectTransform, bg, normal, hover, onClick, null, 0);
    }

    Texture2D MakeVignette()
    {
        const int N = 128;
        Texture2D tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;

        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = x / (N - 1f) * 2f - 1f;
                float dy = y / (N - 1f) * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float s = Mathf.Clamp01((d - 0.45f) / 0.9f);
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, s * s * (3f - 2f * s) * 0.9f));
            }
        tex.Apply();
        madeTextures.Add(tex);
        return tex;
    }

    Texture2D MakeLeftGradient()
    {
        const int W = 256;
        Texture2D tex = new Texture2D(W, 1, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;

        for (int x = 0; x < W; x++)
        {
            float u = x / (W - 1f);
            float a = Mathf.Pow(Mathf.Clamp01(1f - u / 0.7f), 1.5f) * 0.82f;
            tex.SetPixel(x, 0, new Color(0f, 0.02f, 0.05f, a));
        }
        tex.Apply();
        madeTextures.Add(tex);
        return tex;
    }

    GameObject BuildListScreen(string titleText, out ScrollArea scroll, out TMP_Text sub)
    {
        Image bg = UIKit.NewImage(titleText + "_Screen", canvas.transform, backColor);
        UIKit.Stretch(bg.rectTransform, 0f);

        TMP_Text title = UIKit.NewText("Title", bg.transform, 54f, TextAlignmentOptions.Center, Color.white);
        title.fontStyle = FontStyles.Bold;
        title.text = titleText;
        UIKit.SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -130f), new Vector2(0f, -40f));

        sub = UIKit.NewText("Sub", bg.transform, 24f, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.65f));
        UIKit.SetRect(sub.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -175f), new Vector2(0f, -135f));

        AddButton(bg.transform, "돌아가기", new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(40f, -40f), new Vector2(240f, 70f), ShowHome);

        Image listBack = UIKit.NewImage("ListBack", bg.transform, panelColor);
        UIKit.SetRect(listBack.rectTransform, Vector2.zero, Vector2.one, new Vector2(250f, 50f), new Vector2(-250f, -200f));

        scroll = ScrollArea.Create("Viewport", listBack.transform);
        UIKit.Stretch(scroll.viewport, 4f);

        return bg.gameObject;
    }

    void BuildPause()
    {
        Image dim = UIKit.NewImage("Pause", canvas.transform, new Color(0f, 0f, 0f, 0.65f));
        pauseRoot = dim.gameObject;
        UIKit.Stretch(dim.rectTransform, 0f);

        Image card = UIKit.NewImage("Card", dim.transform, new Color(0.04f, 0.1f, 0.15f, 0.98f));
        UIKit.CenterRect(card.rectTransform, Vector2.zero, new Vector2(640f, 520f));

        TMP_Text title = UIKit.NewText("Title", card.transform, 52f, TextAlignmentOptions.Center, Color.white);
        title.fontStyle = FontStyles.Bold;
        title.text = "일시정지";
        UIKit.CenterRect(title.rectTransform, new Vector2(0f, 190f), new Vector2(600f, 80f));

        pauseInfo = UIKit.NewText("Info", card.transform, 30f, TextAlignmentOptions.Center, doneColor);
        UIKit.CenterRect(pauseInfo.rectTransform, new Vector2(0f, 120f), new Vector2(600f, 50f));

        Vector2 size = new Vector2(420f, 80f);
        Vector2 c = new Vector2(0.5f, 0.5f);
        AddButton(card.transform, "계속하기", c, c, new Vector2(0f, 30f), size, ResumeGame);
        pauseExit = AddButton(card.transform, "나가기", c, c, new Vector2(0f, -70f), size, OnPauseExit);

        pauseHint = UIKit.NewText("Hint", card.transform, 22f, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.6f));
        UIKit.CenterRect(pauseHint.rectTransform, new Vector2(0f, -190f), new Vector2(600f, 80f));
    }

    #endregion
}