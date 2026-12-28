using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public sealed partial class SpaceMissionArPrototype : MonoBehaviour
{
    enum AimTone { Neutral, Good, Warning }

    struct AimInfo
    {
        public bool Valid;
        public Vector3 Position;
        public Vector2Int Cell;
        public string Hint;
        public AimTone Tone;

        public static AimInfo Blocked(string hint, AimTone tone)
        {
            return new AimInfo { Hint = hint, Tone = tone };
        }

        public static AimInfo Ready(Vector3 position, Vector2Int cell, string hint)
        {
            return new AimInfo
            {
                Valid = true, Position = position, Cell = cell, Hint = hint, Tone = AimTone.Good
            };
        }
    }

    [SerializeField] GameObject[] modules = System.Array.Empty<GameObject>();
    static readonly string[] ModuleNames = { "Платформа", "Коридор", "Угол", "Антенна" };
    static readonly Color Panel = new(0.055f, 0.085f, 0.14f, 0.96f);
    static readonly Color Accent = new(0.15f, 0.39f, 0.54f);
    static readonly Color GoodTint = new(0.35f, 0.95f, 0.55f, 1f);
    static readonly Color WarningTint = new(1f, 0.58f, 0.38f, 1f);

    readonly List<ARRaycastHit> hits = new();
    float CellSize => previewStation || previewBuilding ? .34f : field?.Step ?? .1f;
    bool previewBuilding;
    const float MessageHold = 1.8f;
    static readonly Vector2Int[] Neighbors =
        { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

    readonly List<(GameObject Object, Vector2Int Cell, int Module)> placed = new();
    readonly MissionGridData occupied = new();
    readonly List<Button> selectors = new();
    Vector3 previewOrigin;
    ARAnchorManager anchors;
    ARAnchor anchor;
    ARPlane surface, candidate;
    float trackingSince = -1;
    bool finished;
    static readonly int GridFrame = Shader.PropertyToID("_MissionWorldToGrid");

    // Follow ARCore plane merges without selecting another table at the same height.
    static ARPlane ParentPlane(ARPlane plane)
    {
        while (plane && plane.subsumedBy) plane = plane.subsumedBy;
        return plane;
    }

    ARSession session;
    ARCameraManager cameraFeed;
    long frameStamp = -1;
    float lastFrame = -1, lastPoseTime = -1, pollMemory, invalidSince = -1;
    Vector3 previousEye;
    int residentMb;
    bool pausedAR, lowMemory, restartSession;
    float quietUntil;

    void CameraFrame(ARCameraFrameEventArgs frame)
    {
        if (frame.timestampNs.HasValue)
        {
            long stamp = frame.timestampNs.Value;
            if (stamp == frameStamp) return;
            if (frameStamp >= 0 && (stamp < frameStamp || stamp-frameStamp > 500000000L))
                trackingSince = -1;
            frameStamp = stamp;
        }
        lastFrame = Time.realtimeSinceStartup;
    }

    void MemoryWarning() => lowMemory = true;

    void GuardSession()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!session || pausedAR || !view || !cameraFeed) return;
        float now = Time.realtimeSinceStartup;
        if (now >= pollMemory)
        {
            pollMemory = now + 1;
            try
            {
                foreach (string line in System.IO.File.ReadLines("/proc/self/status"))
                    if (line.StartsWith("VmRSS:"))
                    {
                        if (int.TryParse(line.Substring(6).Replace("kB","").Trim(),out int kb))
                            residentMb = kb/1024;
                        break;
                    }
            }
            catch (System.IO.IOException) { }
            catch (System.UnauthorizedAccessException) { }
        }
        bool running = ARSession.state == ARSessionState.SessionTracking;
        bool stale = lastFrame < 0 || now-lastFrame > .45f;
        bool jump = running && lastPoseTime >= 0 &&
            SurfaceHistory.PoseJump(now-lastPoseTime,Vector3.Distance(view.transform.position,previousEye));
        previousEye = view.transform.position;
        lastPoseTime = running ? now : -1;
        if (!running || stale)
        {
            if (invalidSince < 0) invalidSince = now;
        }
        else invalidSince = -1;
        bool stalled = invalidSince >= 0 && now-invalidSince > 9 &&
            (running || ARSession.state == ARSessionState.SessionInitializing);
        if (jump)
        {
            quietUntil = now + .75f;
            trackingSince = -1;
            candidate = null;
            history.Reset();
            nextScan = 0;
            dragging = false;
            Debug.LogWarning($"[SpaceMission] pose jump, retaining corners={corners}");
        }
        if (!lowMemory && residentMb < 1800 && !stalled) return;

        Debug.LogWarning($"[SpaceMission] pause rssMB={residentMb} low={lowMemory} jump={jump} stalled={stalled}");
        pausedAR = true;
        if (draft) draft.SetActive(false);
        restartSession = stalled || residentMb >= 1800;
        dragging = false;
        candidate = null;
        history.Reset();
        if (restartSession && bound) ClearScene();
        if (restartSession && HasOutline) BeginRecovery();
        RefreshPaperUI();
        session.enabled = false;
        cameraFeed.enabled = false;
        placeText.text = "Повторить";
        statusHoldUntil = 0;
#endif
    }

    void ResumeScan()
    {
        lowMemory = pausedAR = false;
        frameStamp = -1;
        lastFrame = lastPoseTime = trackingSince = invalidSince = -1;
        session.enabled = true;
        cameraFeed.enabled = true;
        if (restartSession) session.Reset();
        restartSession = false;
        nextScan = 0;
        RefreshPaperUI();
    }

    bool Tracking => !pausedAR && Time.realtimeSinceStartup >= quietUntil && (!cameraFeed || (lastFrame >= 0 &&
        Time.realtimeSinceStartup-lastFrame < .45f)) && ARSession.state == ARSessionState.SessionTracking &&
        (!board || (anchor && anchor.trackingState == TrackingState.Tracking));

    void UpdateTracking()
    {
        if (pausedAR) return;
        surface = ParentPlane(surface);
        if (!Tracking)
        {
            trackingSince = -1;
            candidate = null;
            history.Reset();
            if (!board && !HasOutline) surface = null;
            nextScan = 0;
        }
        else if (trackingSince < 0) trackingSince = Time.unscaledTime;
    }

    bool Ready => Tracking && trackingSince >= 0 && Time.unscaledTime - trackingSince >= 0.4f;

    void ShowSurface(ARPlane visible)
    {
        if (!planes) return;
        foreach (var plane in planes.trackables)
            if (plane.TryGetComponent<MeshRenderer>(out var mesh))
                mesh.forceRenderingOff = plane != visible || !Usable(plane);
    }

    readonly SurfaceHistory history = new();

    bool ConfirmSurface(ARPlane hit, Vector3 point)
    {
        bool stable = history.Observe(hit == ParentPlane(candidate),Time.unscaledTime,view.transform.position,point.y);
        candidate = hit;
        if (!stable) return false;
        surface = hit;
        return true;
    }

    Camera view;
    Vector3 stationOrigin => anchor ? anchor.transform.position : previewOrigin;
    Quaternion stationRotation => anchor ? anchor.transform.rotation : Quaternion.identity;
    static readonly int Target = Shader.PropertyToID("_MissionTarget");

    // Adapted from SunnyValleyStudio PreviewSystem.cs (MIT, ThirdParty/Placement).
    GameObject previewObject;
    Material previewMaterialInstance;
    int previewModule = -1;
    Vector3 surfacePoint;

    void OnDisable()
    {
        if (draft) draft.SetActive(false);
        foreach (var dot in dots) if (dot) dot.gameObject.SetActive(false);
        ShowSurface(null);
        trackingSince = -1;
        candidate = null;
        Shader.SetGlobalVector(Target, Vector4.zero);
        if (previewObject) previewObject.SetActive(false);
        dragging = false;
    }

    void OnDestroy()
    {
        Application.lowMemory -= MemoryWarning;
        if (cameraFeed) cameraFeed.frameReceived -= CameraFrame;

        if (previewObject) Destroy(previewObject);
        if (previewMaterialInstance) Destroy(previewMaterialInstance);
        ReleaseStation();
    }

    void UpdatePreview(AimInfo aim)
    {
        if (!board || !paperHit || selected >= modules.Length || !modules[selected])
        {
            if (previewObject) previewObject.SetActive(false);
            return;
        }

        if (!previewMaterialInstance)
        {
            var mesh = planes.planePrefab.GetComponent<MeshRenderer>();
            if (!mesh || !mesh.sharedMaterial) return;
            previewMaterialInstance = new Material(mesh.sharedMaterial);
            previewMaterialInstance.renderQueue = 3010;
        }

        if (!previewObject || previewModule != selected)
        {
            if (previewObject) Destroy(previewObject);
            if (!TryCreateModule(Vector3.zero, default, out previewObject)) return;
            previewModule = selected;
            foreach (var collider in previewObject.GetComponentsInChildren<Collider>())
                collider.enabled = false;
            foreach (var renderer in previewObject.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = previewMaterialInstance;
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        previewObject.SetActive(true);
        var position = aim.Valid ? aim.Position : surfacePoint;
        previewObject.transform.SetPositionAndRotation(position + Vector3.up * 0.006f,
            stationRotation * Quaternion.Euler(0, rotation, 0));
        previewMaterialInstance.SetColor("_GhostColor", aim.Valid
            ? new Color(0.1f, 1f, 0.55f, 0.42f) : new Color(1f, 0.12f, 0.08f, 0.48f));
    }
    ARRaycastManager raycasts;
    ARPlaneManager planes;
    Text status;
    Text count;
    Text objective;
    Text crosshair;
    RectTransform safe;
    CanvasScaler scaler;
    Rect lastSafeArea;
    Vector2Int lastScreenSize;
    bool previewStation;
    Font font;
    int selected;
    int rotation;
    float statusHoldUntil = -1f;
    ARSessionState lastLoggedState = (ARSessionState)(-1);
    int lastLoggedPlaneCount = -1;

    void Start()
    {
        raycasts = FindAnyObjectByType<ARRaycastManager>();
        planes = FindAnyObjectByType<ARPlaneManager>();
        session = FindAnyObjectByType<ARSession>();
        Application.lowMemory += MemoryWarning;
        view = Camera.main;
        if (view && view.TryGetComponent(out cameraFeed)) cameraFeed.frameReceived += CameraFrame;
        if (view)
        {
            view.nearClipPlane = 0.02f;
        }
        if (planes)
        {
            planes.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            anchors = planes.GetComponent<ARAnchorManager>();
            if (!anchors) anchors = planes.gameObject.AddComponent<ARAnchorManager>();
        }
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var ui = new GameObject("Space Mission HUD", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        ui.transform.SetParent(transform, false);
        var canvas = ui.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        scaler = ui.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480, 800);

        safe = Element("Safe Area", ui.transform);
        UpdateSafeArea(true);

        header = Dock(safe, "Mission", true, 158);
        var rescan = AddButton(header,"Сканировать заново",0,.44f,.67f,1,RestartScan);
        rescan.GetComponent<Image>().color = new Color(.07f,.34f,.33f);
        var mode = AddButton(header, "Стол", 0.44f, 0.72f, 0.67f, 1, TogglePaper);
        mode.GetComponent<Image>().color = Accent;
        modeText = mode.GetComponentInChildren<Text>();
        AddButton(header, "Новая игра", 0.72f, 1, 0.67f, 1, Restart);
        objective = Label(header, "", 16, TextAnchor.MiddleLeft, 0, 0.37f, 0.86f, 0.66f);
        count = Label(header, "", 16, TextAnchor.MiddleRight, 0.86f, 0.37f, 1, 0.66f);
        status = Label(header, "", 16, TextAnchor.MiddleLeft, 0, 0, 1, 0.38f);
        status.resizeTextForBestFit = true;
        status.resizeTextMinSize = 12;
        status.resizeTextMaxSize = 16;
        objective.fontStyle = FontStyle.Bold;
        objective.resizeTextForBestFit = true;
        objective.resizeTextMinSize = 12;
        objective.resizeTextMaxSize = 17;
        for (int i=0;i<steps.Length;i++)
        {
            var bar = Element("Step "+(i+1),header);
            Fit(bar,.02f+i*.192f,.35f,.206f+i*.192f,.38f,0);
            steps[i]=bar.gameObject.AddComponent<Image>();
            steps[i].raycastTarget=false;
        }
        UpdateMission();

        controls = Dock(safe, "Module Controls", false, 132);
        scanGuide = Label(controls,"",15,TextAnchor.MiddleCenter,0,.5f,1,1);
        scanGuide.color = new Color(.71f,.88f,1);
        scanGuide.resizeTextForBestFit=true;
        scanGuide.resizeTextMinSize=12;
        scanGuide.resizeTextMaxSize=16;
        for (int i = 0; i < ModuleNames.Length; i++)
        {
            int index = i;
            selectors.Add(AddButton(controls, ModuleNames[i], i * 0.25f, (i + 1) * 0.25f,
                0.5f, 1, () => Select(index)));
        }
        AddButton(controls, "Повернуть", 0, 0.27f, 0, 0.5f, Rotate);
        var place = AddButton(controls, "Разместить", 0.27f, 0.73f, 0, 0.5f, () => Place(false));
        place.GetComponent<Image>().color = Accent;
        placeText = place.GetComponentInChildren<Text>();
        AddButton(controls, "Убрать", 0.73f, 1, 0, 0.5f, Undo);

        Label((RectTransform)ui.transform, "+", 44, TextAnchor.MiddleCenter, 0.43f, 0.43f, 0.57f, 0.57f)
            .color = new Color(0, 0, 0, 0.55f);
        crosshair = Label((RectTransform)ui.transform, "+", 34, TextAnchor.MiddleCenter,
            0.43f, 0.43f, 0.57f, 0.57f);
#if UNITY_EDITOR
        AddButton(safe, "Проба без AR", 0.28f, 0.72f, 0.22f, 0.30f, () => Place(true));
#endif
        Select(0);
        SetupTableUI();
    }

    void LateUpdate()
    {
        ShowSurface(null);
        Shader.SetGlobalMatrix(GridFrame, anchor ? anchor.transform.worldToLocalMatrix : Matrix4x4.identity);
        if (!view || !anchor) return;
        bool show = Ready && anchor.trackingState == TrackingState.Tracking;
        if (board) board.SetActive(show && !finished);
        if (!show && previewObject) previewObject.SetActive(false);

        // Keep dimensions fixed relative to the anchored board.
        foreach (var entry in placed)
        {
            if (!entry.Object) continue;
            if (entry.Object.activeSelf != show) entry.Object.SetActive(show);
        }
    }

    RectTransform header, controls;
    bool dragging;
    Vector2 touchPosition;
    Vector2 AimPixel => dragging ? touchPosition : new Vector2(Screen.width, Screen.height) * 0.5f;

    // Tower Defense AR PlacementController, adapted to Input System and our HUD.
    // MIT, see ThirdParty/Placement/TowerDefenseAR.txt.
    void ReadPlacementTouch()
    {
        var screen = UnityEngine.InputSystem.Touchscreen.current;
        if (screen == null || previewStation || !Ready) { dragging = false; return; }
        var touch = screen.primaryTouch;
        var phase = touch.phase.ReadValue();
        touchPosition = touch.position.ReadValue();
        bool inside = Screen.safeArea.Contains(touchPosition) &&
            !RectTransformUtility.RectangleContainsScreenPoint(header, touchPosition) &&
            !RectTransformUtility.RectangleContainsScreenPoint(controls, touchPosition);
        if (phase == UnityEngine.InputSystem.TouchPhase.Began) dragging = inside;
        if (!inside || phase == UnityEngine.InputSystem.TouchPhase.Canceled ||
            phase == UnityEngine.InputSystem.TouchPhase.None) dragging = false;
        if (!dragging) return;
        foreach (var other in screen.touches)
            if (other.press.isPressed && other.touchId.ReadValue() != touch.touchId.ReadValue())
            { dragging = false; return; }
        if (phase == UnityEngine.InputSystem.TouchPhase.Ended)
        {
            Place(false);
            dragging = false;
        }
    }

    void Update()
    {
        UpdateSafeArea();
        LogArState();
        GuardSession();
        UpdateTracking();
        UpdateOutline();
        if (bound && !pausedAR && (!anchor || !board || !Ready))
        {
            if (lostSince < 0) lostSince = Time.unscaledTime;
            if (!anchor || !board || (ARSession.state == ARSessionState.SessionTracking && Time.unscaledTime-lostSince > 15))
            {
                ClearScene();
                RefreshPaperUI();
                ShowStatus("Якорь потерян. Привяжите станцию заново.");
            }
        }
        else lostSince = -1;
        ReadPlacementTouch();
        UpdateDots();


        paperHit = false;
        AimInfo aim = previewStation
            ? AimInfo.Blocked("Режим пробы: выберите модуль и нажмите «Разместить».", AimTone.Neutral)
            : EvaluateAim(false);

        UpdatePreview(aim);
        Shader.SetGlobalVector(Target, aim.Valid
            ? new Vector4(aim.Position.x, aim.Position.y, aim.Position.z, CellSize * 0.46f)
            : Vector4.zero);

        if (crosshair != null)
        {
            crosshair.color = aim.Tone == AimTone.Good ? GoodTint
                : aim.Tone == AimTone.Warning ? WarningTint : Color.white;
            float pulse = aim.Valid ? 1f + 0.08f * Mathf.Sin(Time.unscaledTime * 7f) : 1f;
            crosshair.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
        }

        UpdateGuide(aim);
    }

    readonly Image[] steps = new Image[5];
    Text scanGuide;
    int previousStep;
    void UpdateGuide(AimInfo aim)
    {
        bool building = board || previewStation;
        int step = building ? 5 : draft ? 4 : recovering || corners>0 || aim.Valid ? 3 :
            checkingHeight && Ready ? 2 : 1;
        string hint = aim.Hint;
        string title = "";
        string help = "";
        if (pausedAR)
        {
            title = "Пауза AR";
            hint = lowMemory || residentMb>=1800 ?
                "Освободите память и нажмите «Повторить»." :
                "Покажите стол при хорошем свете и нажмите «Повторить».";
        }
        else if (recovering)
        {
            title = "Восстановление · сохранено "+corners+"/4";
            help = recoveryFirst ? "Повторно укажите прежний угол №2." :
                "Найдите тот же стол и укажите прежний угол №1.";
            if (aim.Valid) hint = help;
        }
        else if (HasOutline && !CanMark)
        {
            title = paper ? "Сохранено точек · "+corners+"/4" : "Контур сохранён";
            hint = "Верните стол в кадр. Подождите, пока метки появятся снова.";
        }
        else if (!building)
        {
            switch (step)
            {
                case 1:
                    title = "Поиск стола";
                    help = "Покажите край стола. На однотонный стол положите лист с текстом.";
                    break;
                case 2:
                    title = "Проверка плоскости";
                    help = "Сместите телефон вбок на 7 см. Держите прицел на том же столе.";
                    break;
                case 3:
                    title = paper ? "Углы стола · "+corners+"/4" : "Плоскость найдена";
                    help = paper ? "Касайтесь углов в любом порядке. «Убрать» отменяет последнюю точку." :
                        "Нажмите «Контур». Для ручной разметки выберите «4 точки».";
                    break;
                case 4:
                    title = "Проверка контура · "+field.Cells.Count+" клеток";
                    help = paper ? "Коснитесь номера, чтобы заменить угол. «Закрепить» создаст якорь." :
                        "Проверьте, что контур лежит на столе. «Убрать» вернёт к поиску.";
                    break;
            }
        }
        else if (board && !Ready) hint = "Верните камеру к станции. Дождитесь восстановления якоря.";
        else if (board && !finished && aim.Valid)
            hint = placed.Count==0 ? "Коснитесь голубой или зелёной клетки для платформы." :
                "Установите выбранный модуль рядом с уже поставленным.";
        if (!building)
        {
            objective.text = (paper ? "4 точки · " : "Авто · ")+title;
            count.text = step+"/5";
            scanGuide.text = help.Length>0 ? help : "«Сканировать заново» сбросит разметку и сохранит станцию.";
        }
        else if (board)
        {
            objective.text = pausedAR ? "5/5 · Пауза AR" : !Ready ? "5/5 · Восстановление якоря" :
                finished ? "5/5 · Станция готова" : placed.Count==0 ?
                "5/5 · Установите платформу" : "5/5 · Соберите все четыре модуля";
        }
        scanGuide.gameObject.SetActive(!building);
        if (previousStep!=step)
        {
            previousStep=step;
            for (int i=0;i<steps.Length;i++)
                steps[i].color = i<step-1 ? GoodTint : i==step-1 ? new Color(.28f,.8f,1) : Accent;
            Debug.Log($"[SpaceMission] step={step} manual={paper} corners={corners}");
        }
        if (Time.unscaledTime >= statusHoldUntil)
        {
            status.text=hint;
            status.color=aim.Tone==AimTone.Warning ? WarningTint : Color.white;
        }
    }

    float nextProbe;
    void LogArState()
    {
        if (view && Time.unscaledTime >= nextProbe)
        {
            nextProbe = Time.unscaledTime + 1f;
            var cameraPose = view.transform;
            string field = anchor ? $"anchor={anchor.trackableId}/{anchor.trackingState} center={stationOrigin:F4} rot={stationRotation:F4} screen={view.WorldToScreenPoint(stationOrigin)} edge={view.WorldToScreenPoint(CellPosition(Vector2Int.right))} step={CellSize:F4}" : "scanning";
            Debug.Log($"[SpaceMission] t={Time.unscaledTime:F3} plane={surface?.trackableId} camera={cameraPose.position:F4} rot={cameraPose.rotation:F4} rssMB={residentMb} age={Time.realtimeSinceStartup-lastFrame:F3} corners={corners} recovering={recovering} ref={reference?.trackingState} samples={history.Samples} travel={history.Travel:F3} planeY={surface?.center.y:F4} {field}");
        }
        var state = ARSession.state;
        int planeCount = planes != null ? planes.trackables.count : -1;
        if (state == lastLoggedState && planeCount == lastLoggedPlaneCount)
            return;
        lastLoggedState = state;
        lastLoggedPlaneCount = planeCount;
        Debug.Log($"[SpaceMission] AR state={state}, planes={planeCount}, reason={ARSession.notTrackingReason}");
    }

    void UpdateSafeArea(bool force = false)
    {
        if (safe == null)
            return;
        var size = new Vector2Int(Screen.width, Screen.height);
        var area = Screen.safeArea;
        float match = size.x > size.y ? 1f : 0f;
        bool scaleChanged = scaler != null && !Mathf.Approximately(scaler.matchWidthOrHeight, match);
        if (!force && size == lastScreenSize && area == lastSafeArea && !scaleChanged)
            return;
        if (size.x <= 0 || size.y <= 0)
            return;
        lastScreenSize = size;
        lastSafeArea = area;
        if (scaler != null)
            scaler.matchWidthOrHeight = match;
        safe.anchorMin = area.min / new Vector2(size.x, size.y);
        safe.anchorMax = area.max / new Vector2(size.x, size.y);
        safe.offsetMin = safe.offsetMax = Vector2.zero;
    }

    void Select(int index)
    {
        selected = index;
        for (int i = 0; i < selectors.Count; i++)
            selectors[i].GetComponent<Image>().color = i == selected ? Accent : Panel;
    }

    void Rotate()
    {
        if (!board && !previewStation) return;
        rotation = (rotation + 90) % 360;
        ShowStatus($"Угол следующего модуля: {rotation}°");
    }

    void ShowStatus(string message, float hold = MessageHold)
    {
        status.color=Color.white;
        status.text = message;
        statusHoldUntil = Time.unscaledTime + hold;
    }

    void Place(bool preview)
    {
        if (pausedAR) { if (!dragging) ResumeScan(); return; }
        if (solving || (preview && (paper || board || HasOutline))) return;
        if (!preview && !board)
        {
            if (recovering) { RecoverPoint(); return; }
            if (!CanMark) return;
            if (draft)
            {
                if (dragging && paper)
                {
                    for (int i=0;i<corners;i++)
                        if (Vector2.Distance(dots[i].position,AimPixel) < 38*scaler.GetComponent<Canvas>().scaleFactor)
                        {
                            DiscardDraft();
                            marks[i] = marks[--corners];
                            RefreshPaperUI();
                            ShowStatus("Коснитесь нового положения угла.");
                            break;
                        }
                }
                else if (!dragging && Ready && surface && Usable(surface))
                {
                    var screen = view.WorldToScreenPoint(draft.transform.position);
                    if (screen.z <= 0 || !Screen.safeArea.Contains(screen) || !CenterOnSurface(screen,draft.transform.position))
                        ShowStatus("Центр вне плоскости. Измените контур.");
                    else LockBoard(draft.transform.position,draft.transform.right);
                }
                return;
            }
            MarkCorner();
            return;
        }
        if (finished) return;
        if (placed.Count > 0 && preview != previewStation)
        {
            ShowStatus("Начните заново, чтобы сменить режим размещения.");
            return;
        }

        if (placed.Count == 0 && selected != 0)
        {
            ShowStatus("Сначала разместите платформу.");
            return;
        }

        if (selected >= modules.Length || modules[selected] == null)
        {
            ShowStatus("Модель модуля не найдена.");
            return;
        }

        AimInfo aim = EvaluateAim(preview);
        if (!aim.Valid)
        {
            ShowStatus(aim.Hint, 1.2f);
            return;
        }

        previewBuilding = preview;
        bool created = TryCreateModule(aim.Position, aim.Cell, out var root);
        previewBuilding = false;
        if (!created)
        {
            ShowStatus("Не удалось создать модуль.");
            return;
        }

        if (placed.Count == 0)
        {
            if (preview) previewOrigin = aim.Position;
            previewStation = preview;
        }

        if (!preview)
        {
            root.transform.SetParent(anchor.transform, true);
            root.transform.rotation = stationRotation * Quaternion.Euler(0, rotation, 0);
        }
        occupied.AddObjectAt(aim.Cell, selected, placed.Count);
        placed.Add((root, aim.Cell, selected));
        SavePaper();
        RefreshPaperUI();
        ShowStatus(preview ? "Модуль размещён в режиме пробы." : "Модуль размещён.");
        Debug.Log($"[SpaceMission] placed={selected} cell={aim.Cell} rotation={rotation} count={placed.Count}");
        UpdateMission();
    }

    AimInfo EvaluateAim(bool preview)
    {
        if (preview)
        {
            if (placed.Count == 0)
            {
                var camera = Camera.main;
                if (camera == null)
                    return AimInfo.Blocked("Камера не найдена.", AimTone.Warning);
                return AimInfo.Ready(camera.ViewportToWorldPoint(new Vector3(0.5f, 0.42f, 1.2f)),
                    Vector2Int.zero, "Режим пробы: нажмите «Разместить».");
            }

            var next = NextFreeCell();
            return AimInfo.Ready(CellPosition(next), next, "Режим пробы: нажмите «Разместить».");
        }


        if (pausedAR) return AimInfo.Blocked(lowMemory || residentMb >= 1800 ?
            "Мало памяти. Закройте лишние приложения." :
            "Сбой слежения. Наведите на детали и повторите.", AimTone.Warning);
        if (recovering) return Scan();
        if (HasOutline && !CanMark)
            return AimInfo.Blocked("Точки сохранены. Верните стол в кадр.", AimTone.Warning);
        if (ARSession.state != ARSessionState.SessionTracking)
            return AimInfo.Blocked(SessionHint(ARSession.state), AimTone.Neutral);
        if (board) return PaperAim();
        if (solving || draft) return AimInfo.Blocked(solving ? "Создаём якорь…" :
            "Проверьте границы и нажмите «Закрепить».", AimTone.Good);
        return Scan();
    }

    static bool Usable(ARPlane plane) => plane.alignment == PlaneAlignment.HorizontalUp &&
        plane.trackingState == TrackingState.Tracking && !plane.subsumedBy;

    Vector3 CellPosition(Vector2Int cell)
    {
        return stationOrigin + stationRotation * new Vector3(cell.x, 0, cell.y) * CellSize;
    }

    bool TryCreateModule(Vector3 position, Vector2Int cell, out GameObject root)
    {
        root = new GameObject(ModuleNames[selected]);
        var model = Instantiate(modules[selected], root.transform);
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            Destroy(root);
            root = null;
            return false;
        }

        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
            bounds.Encapsulate(renderer.bounds);
        float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        if (size <= 0f)
        {
            Destroy(root);
            root = null;
            return false;
        }

        // Align the bottom of every module with the placement point.
        float scale = CellSize * 0.92f / size;
        model.transform.localScale *= scale;
        model.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        root.transform.SetPositionAndRotation(position, Quaternion.Euler(0, rotation, 0));
        return true;
    }

    static string SessionHint(ARSessionState state)
    {
        switch (state)
        {
            case ARSessionState.CheckingAvailability:
            case ARSessionState.Ready:
            case ARSessionState.SessionInitializing:
                return "Инициализация AR. Направьте камеру на пол или стол и медленно подвигайте телефоном.";
            case ARSessionState.NeedsInstall:
                return "Установите Google Play Services for AR (ARCore).";
            case ARSessionState.Installing:
                return "Устанавливается ARCore…";
            case ARSessionState.Unsupported:
#if UNITY_EDITOR
                return "AR недоступен в редакторе. Нажмите «Проба без AR».";
#else
                return "Устройство не поддерживает ARCore.";
#endif
            default:
                return "AR-сессия ещё не готова.";
        }
    }

    bool HasNeighbor(Vector2Int cell)
    {
        foreach (var direction in Neighbors)
            if (occupied.Contains(cell + direction))
                return true;
        return false;
    }

    Vector2Int NextFreeCell()
    {
        foreach (var entry in placed)
            foreach (var direction in Neighbors)
                if (!occupied.Contains(entry.Cell + direction))
                    return entry.Cell + direction;
        throw new System.InvalidOperationException("No free cell beside the station.");
    }

    void Undo()
    {
        if (pausedAR || solving || (board && !Ready)) return;
        if (recovering && recoveryFirst)
        {
            ForgetReference();
            recoveryFirst=false;
            RefreshPaperUI();
            return;
        }
        if (draft && !paper) { ClearFrame(); RefreshPaperUI(); return; }
        if (paper && !board && corners > 0)
        {
            DiscardDraft();
            if (--corners == 0) ClearFrame();
            RefreshPaperUI();
            statusHoldUntil = 0;
            return;
        }
        if (placed.Count == 0)
        {
            ShowStatus("Убирать нечего.");
            return;
        }
        int last = placed.Count - 1;
        if (placed[last].Object) Destroy(placed[last].Object);
        occupied.RemoveObjectAt(placed[last].Cell);
        placed.RemoveAt(last);
        SavePaper();
        if (previewStation && placed.Count == 0) { ReleaseStation(); RefreshPaperUI(); }
        ShowStatus("Последний модуль убран.");
        UpdateMission();
    }

    void ReleaseStation()
    {
        nextScan = 0;
        solving = false;
        ClearFrame();
        bound = false;
        if (boardMesh) Destroy(boardMesh);
        if (boardMaterial) Destroy(boardMaterial);
        if (board) board.SetActive(false);
        board = null;
        surface = candidate = null;
        history.Reset();
        if (anchor) Destroy(anchor.gameObject);
        anchor = null;
        previewStation = false;
    }

    float scanStarted = -10;
    void RestartScan()
    {
        if (solving || Time.unscaledTime-scanStarted < 1f) return;
        scanStarted = Time.unscaledTime;
        // Keep the existing layout in PlayerPrefs. Only the physical registration expires.
        ClearScene();
        dragging = false;
        quietUntil = Time.realtimeSinceStartup+.45f;
        invalidSince = lastPoseTime = lastFrame = trackingSince = lostSince = -1;
        frameStamp = -1;
        checkingHeight = false;
        previousStep = 0;
        cachedScan = default;
        if (pausedAR)
        {
            restartSession = true;
            ResumeScan();
        }
        else if (session && session.subsystem?.running == true) session.Reset();
        RefreshPaperUI();
        ShowStatus("Поиск начат заново. Покажите край стола.",1.2f);
        Debug.Log($"[SpaceMission] rescan manual={paper} saved={PlayerPrefs.HasKey(SourceKey)}");
    }

    void Restart()
    {
        if (pausedAR) { ShowStatus("Сначала нажмите «Повторить»."); return; }
        if (!previewStation)
        {
            if (PlayerPrefs.HasKey(SourceKey) && Time.unscaledTime > eraseUntil)
            {
                eraseUntil = Time.unscaledTime + 3;
                ShowStatus("Ещё раз «Новая игра» удалит станцию.", 3f);
                return;
            }
            PlayerPrefs.SetString(SaveKey, "{\"version\":2,\"modules\":[]}");
            PlayerPrefs.Save();
        }
        ClearScene();
        RefreshPaperUI();
    }

    void ClearScene()
    {
        if (previewObject) Destroy(previewObject);
        previewObject = null;
        previewModule = -1;
        foreach (var entry in placed)
            Destroy(entry.Object);
        placed.Clear();
        occupied.Clear();
        ReleaseStation();
        rotation = 0;
        Select(0);
        ShowStatus("Миссия начата заново.");
        UpdateMission();
    }

    void UpdateMission()
    {
        int installed = 0;
        foreach (var entry in placed)
            installed |= 1 << entry.Module;

        int complete = 0;
        for (int i = 0; i < ModuleNames.Length; i++)
            if ((installed & (1 << i)) != 0)
                complete++;

        count.text = $"{complete}/{ModuleNames.Length}";
        finished = complete == ModuleNames.Length;
        if (finished)
            objective.text = "Миссия выполнена. Станция готова.";
        else if (complete == 0)
            objective.text = "Разместите платформу.";
        else
            objective.text = "Установите оба коридора и антенну.";
    }

    static RectTransform Element(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    static RectTransform Dock(RectTransform parent, string name, bool top, float height)
    {
        var rect = Element(name, parent);
        float edge = top ? 1 : 0;
        rect.anchorMin = new Vector2(0, edge);
        rect.anchorMax = new Vector2(1, edge);
        rect.offsetMin = new Vector2(12, top ? -height - 12 : 12);
        rect.offsetMax = new Vector2(-12, top ? -12 : height + 12);
        rect.gameObject.AddComponent<Image>().color = Panel;
        return rect;
    }

    static void Fit(RectTransform rect, float left, float bottom, float right, float top, float margin)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = Vector2.one * margin;
        rect.offsetMax = -Vector2.one * margin;
    }

    Text Label(RectTransform parent, string value, int size, TextAnchor alignment,
        float left, float bottom, float right, float top)
    {
        var rect = Element("Label", parent);
        Fit(rect, left, bottom, right, top, 8);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.text = value;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    Button AddButton(RectTransform parent, string title, float left, float right, float bottom,
        float top, UnityEngine.Events.UnityAction action)
    {
        var rect = Element(title, parent);
        Fit(rect, left, bottom, right, top, 4);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = Panel;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);
        var caption = Label(rect, title, 15, TextAnchor.MiddleCenter, 0, 0, 1, 1);
        Fit(caption.rectTransform,0,0,1,1,3);
        caption.resizeTextForBestFit = true;
        caption.resizeTextMinSize = 11;
        caption.resizeTextMaxSize = 15;
        return button;
    }
}
