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
    float CellSize => paper ? (table ? tableCell : 0.07f) : 0.34f;
    const float SameSurfaceTolerance = 0.08f;
    float SnapTolerance => CellSize * 0.75f;
    const float MessageHold = 1.8f;
    static readonly Vector2Int[] Neighbors =
        { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

    readonly List<(GameObject Object, Vector2Int Cell, int Module)> placed = new();
    readonly MissionGridData occupied = new();
    readonly List<Button> selectors = new();
    Vector3 previewOrigin;
    ARAnchorManager anchors;
    ARAnchor anchor;
    ARPlane targetPlane, surface, candidate;
    float candidateSince, candidateHeight, trackingSince = -1;
    bool finished;
    static readonly int GridFrame = Shader.PropertyToID("_MissionWorldToGrid");

    // Follow ARCore plane merges without selecting another table at the same height.
    static ARPlane ParentPlane(ARPlane plane)
    {
        while (plane && plane.subsumedBy) plane = plane.subsumedBy;
        return plane;
    }

    bool Tracking => ARSession.state == ARSessionState.SessionTracking &&
        (placed.Count == 0 || (anchor && anchor.trackingState == TrackingState.Tracking));

    void UpdateTracking()
    {
        surface = ParentPlane(surface);
        if (!Tracking)
        {
            trackingSince = -1;
            candidate = null;
            if (placed.Count == 0) surface = null;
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

    bool ConfirmSurface(ARPlane hit)
    {
        if (placed.Count > 0) return surface == hit;
        if (surface == hit) { candidate = null; return true; }
        if (candidate != hit || Mathf.Abs(candidateHeight - hit.center.y) > 0.025f)
        {
            candidate = hit;
            candidateHeight = hit.center.y;
            candidateSince = Time.unscaledTime;
        }
        if (Time.unscaledTime - candidateSince < 0.45f) return false;
        surface = hit;
        candidate = null;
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
        ShowSurface(null);
        trackingSince = -1;
        candidate = null;
        Shader.SetGlobalVector(Target, Vector4.zero);
        if (previewObject) previewObject.SetActive(false);
        dragging = false;
    }

    void OnDestroy()
    {
        if (previewObject) Destroy(previewObject);
        if (previewMaterialInstance) Destroy(previewMaterialInstance);
        ReleaseStation();
    }

    void UpdatePreview(AimInfo aim)
    {
        if ((!targetPlane && !paperHit) || selected >= modules.Length || !modules[selected])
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
        view = Camera.main;
        if (view) view.nearClipPlane = 0.02f;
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

        header = Dock(safe, "Mission", true, 148);
        Label(header, "SPACE MISSION", 18, TextAnchor.MiddleLeft, 0, 0.67f, 0.44f, 1);
        var mode = AddButton(header, "Стол", 0.44f, 0.72f, 0.67f, 1, TogglePaper);
        mode.GetComponent<Image>().color = Accent;
        modeText = mode.GetComponentInChildren<Text>();
        AddButton(header, "Заново", 0.72f, 1, 0.67f, 1, Restart);
        objective = Label(header, "", 16, TextAnchor.MiddleLeft, 0, 0.34f, 0.85f, 0.67f);
        count = Label(header, "", 16, TextAnchor.MiddleRight, 0.85f, 0.34f, 1, 0.67f);
        status = Label(header, "", 16, TextAnchor.MiddleLeft, 0, 0, 1, 0.34f);
        status.text = "Наведите прицел на пол или стол.";
        UpdateMission();

        controls = Dock(safe, "Module Controls", false, 132);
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
        ShowSurface(!paper && Ready && !finished && !previewStation ? surface : null);
        Shader.SetGlobalMatrix(GridFrame, anchor ? anchor.transform.worldToLocalMatrix : Matrix4x4.identity);
        if (!view || !anchor) return;
        bool show = Ready && anchor.trackingState == TrackingState.Tracking;
        if (board) board.SetActive(show && !finished);

        // Scale around the base of each module. 0.92 * 1.08 still fits one cell.
        foreach (var entry in placed)
        {
            if (!entry.Object) continue;
            if (entry.Object.activeSelf != show) entry.Object.SetActive(show);
            if (!show) continue;
            var root = entry.Object.transform;
            float distance = Vector3.Distance(view.transform.position, root.position);
            float proximity = Mathf.InverseLerp(1.5f, 0.35f, distance);
            root.localScale = paper ? Vector3.one : Vector3.one * Mathf.SmoothStep(1f, 1.08f, proximity);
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
        if (screen == null || previewStation) { dragging = false; return; }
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

    // ARManager.TryGetBiggestARPlane, filtered to tracked upward planes.
    ARPlane LargestSurface()
    {
        ARPlane best = null;
        if (planes)
            foreach (var plane in planes.trackables)
                if (Usable(plane) && (!best || plane.size.x * plane.size.y > best.size.x * best.size.y))
                    best = plane;
        return best;
    }

    void Update()
    {
        UpdateSafeArea();
        LogArState();
        UpdateTracking();
        if (paper && !Tracking) corners = 0;
        if (paper && !board && placed.Count > 0 && !solving)
        {
            ClearScene();
            RefreshPaperUI();
            ShowStatus("Якорь потерян. Повторите разметку.");
        }
        ReadPlacementTouch();
        UpdateDots();

        targetPlane = null;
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

        if (Time.unscaledTime >= statusHoldUntil && status.text != aim.Hint)
            status.text = aim.Hint;
    }

    void LogArState()
    {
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
        rotation = (rotation + 90) % 360;
        ShowStatus($"Угол следующего модуля: {rotation}°");
    }

    void ShowStatus(string message, float hold = MessageHold)
    {
        status.text = message;
        statusHoldUntil = Time.unscaledTime + hold;
    }

    void Place(bool preview)
    {
        if (paper && preview) return;
        if (paper && !board) { MarkCorner(); return; }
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

        if (!TryCreateModule(aim.Position, aim.Cell, out var root))
        {
            ShowStatus("Не удалось создать модуль.");
            return;
        }

        if (placed.Count == 0)
        {
            if (preview) previewOrigin = aim.Position;
            else if (!paper)
            {
                if (anchors && anchors.isActiveAndEnabled && anchors.subsystem?.running == true &&
                    anchors.descriptor.supportsTrackableAttachments)
                    anchor = anchors.AttachAnchor(targetPlane, new Pose(aim.Position, Quaternion.identity));
                if (!anchor)
                {
                    Destroy(root);
                    ShowStatus("Не удалось закрепить станцию. Наведите на центр поверхности и повторите.");
                    return;
                }
            }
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
        ShowStatus(preview ? "Модуль размещён в режиме пробы." : "Модуль размещён.");
        Debug.Log($"[SpaceMission] placed={selected} cell={aim.Cell} rotation={rotation} count={placed.Count}");
        UpdateMission();
    }

    bool FitsSurface(Vector3 position)
    {
        var polygon = targetPlane.boundary;
        if (!polygon.IsCreated || polygon.Length < 3) return false;
        var frame = targetPlane.transform.worldToLocalMatrix;
        Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
        var center = XZ(frame.MultiplyPoint3x4(position));
        var right = XZ(frame.MultiplyVector(stationRotation * Vector3.right)) * (CellSize / 2);
        var forward = XZ(frame.MultiplyVector(stationRotation * Vector3.forward)) * (CellSize / 2);
        int winding = 0;
        for (int i = 0; i < polygon.Length; i++)
            if (!SurfaceFootprint.InsideEdge(polygon[i], polygon[(i + 1) % polygon.Length],
                    center, right, forward, ref winding)) return false;
        return winding != 0;
    }

    AimInfo EvaluateAim(bool preview)
    {
        if (paper)
        {
            if (ARSession.state != ARSessionState.SessionTracking)
                return AimInfo.Blocked(SessionHint(ARSession.state), AimTone.Neutral);
            return PaperAim();
        }
        var aim = FindCell(preview);
        if (!preview && aim.Valid && !FitsSurface(aim.Position))
        {
            surfacePoint = aim.Position;
            return AimInfo.Blocked("Клетка выходит за край. Просканируйте поверхность вокруг неё.", AimTone.Warning);
        }
        return aim;
    }

    AimInfo FindCell(bool preview)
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


        var state = ARSession.state;
        if (state != ARSessionState.SessionTracking)
            return AimInfo.Blocked(SessionHint(state), AimTone.Neutral);

        if (raycasts == null)
            return AimInfo.Blocked("В сцене не найден AR Raycast Manager.", AimTone.Warning);

        if (placed.Count > 0 && (!anchor || anchor.trackingState != TrackingState.Tracking))
            return AimInfo.Blocked("Вернитесь к станции и медленно проведите камерой над ней.", AimTone.Warning);

        if (!Ready) return AimInfo.Blocked("Удерживайте телефон ровно.", AimTone.Neutral);
        if (finished) return AimInfo.Blocked("Станция готова. Можно осмотреть её со всех сторон.", AimTone.Good);
        if (placed.Count > 0 && (!surface || !Usable(surface)))
            return AimInfo.Blocked("Наведите камеру на основание станции. Если плоскость потеряна, нажмите «Заново».", AimTone.Warning);

        targetPlane = null;
        Vector3 point = default;
        if (raycasts.Raycast(AimPixel, hits,
                TrackableType.PlaneWithinPolygon))
        {
            foreach (var hit in hits)
            {
                if (hit.trackable is not ARPlane plane || !Usable(plane)) continue;
                if (!ConfirmSurface(plane))
                    return AimInfo.Blocked(placed.Count > 0 ? "Наведите на сетку станции." :
                        "Удерживайте прицел на одной поверхности.", AimTone.Neutral);
                targetPlane = plane;
                surfacePoint = point = hit.pose.position;
                break;
            }
        }

        if (!targetPlane)
        {
            candidate = null;
            if (placed.Count > 0) return AimInfo.Blocked("Наведите на сетку станции.", AimTone.Neutral);
            var best = LargestSurface();
            if (best)
            {

                return AimInfo.Blocked("Для тёмного стола выберите «Стол».", AimTone.Neutral);
            }
            return AimInfo.Blocked("Двигайте камеру вбок. Для стола нажмите «Стол».", AimTone.Neutral);
        }

        if (placed.Count == 0)
            return selected == 0
                ? AimInfo.Ready(point, Vector2Int.zero, "Коснитесь сетки или нажмите «Разместить».")
                : AimInfo.Blocked("Сначала выберите платформу.", AimTone.Warning);

        if (Mathf.Abs(point.y - stationOrigin.y) > SameSurfaceTolerance)
            return AimInfo.Blocked("Нужна та же поверхность, на которой стоит станция.", AimTone.Warning);

        var offset = Quaternion.Inverse(stationRotation) * (point - stationOrigin);
        var ideal = new Vector2Int(
            Mathf.RoundToInt(offset.x / CellSize),
            Mathf.RoundToInt(offset.z / CellSize));
        if (!occupied.Contains(ideal) && HasNeighbor(ideal))
            return AimInfo.Ready(CellPosition(ideal), ideal, "Свободная клетка рядом со станцией. Нажмите «Разместить».");

        if (occupied.Contains(ideal) && Vector3.Distance(point, CellPosition(ideal)) < CellSize * 0.45f)
            return AimInfo.Blocked("Эта ячейка занята.", AimTone.Warning);
        if (TrySnapToFreeCell(offset, out var snapped))
            return AimInfo.Ready(CellPosition(snapped), snapped, "Свободная клетка рядом со станцией. Нажмите «Разместить».");

        if (occupied.Contains(ideal))
            return AimInfo.Blocked("Эта ячейка занята. Наведите прицел на свободное место рядом со станцией.",
                AimTone.Warning);
        return AimInfo.Blocked("Наведите прицел на свободную клетку рядом со станцией.", AimTone.Warning);
    }

    static bool Usable(ARPlane plane) => plane.alignment == PlaneAlignment.HorizontalUp &&
        plane.trackingState == TrackingState.Tracking && !plane.subsumedBy;

    bool TrySnapToFreeCell(Vector3 point, out Vector2Int cell)
    {
        cell = default;
        float best = SnapTolerance;
        bool found = false;
        float x = point.x;
        float z = point.z;
        foreach (var entry in placed)
        {
            foreach (var direction in Neighbors)
            {
                var candidate = entry.Cell + direction;
                if (occupied.Contains(candidate))
                    continue;
                float dx = x - candidate.x * CellSize;
                float dz = z - candidate.y * CellSize;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance < best)
                {
                    best = distance;
                    cell = candidate;
                    found = true;
                }
            }
        }
        return found;
    }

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
        if (paper && !board && corners > 0)
        {
            corners--;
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
        if (!paper && placed.Count == 0)
            ReleaseStation();
        ShowStatus("Последний модуль убран.");
        UpdateMission();
    }

    void ReleaseStation()
    {
        generation++;
        solving = false;
        corners = 0;
        if (boardMaterial) Destroy(boardMaterial);
        board = null;
        surface = candidate = null;
        if (anchor) Destroy(anchor.gameObject);
        anchor = null;
        previewStation = false;
    }

    void Restart()
    {
        if (paper)
        {
            if (PlayerPrefs.HasKey(SaveKey) && Time.unscaledTime > eraseUntil)
            {
                eraseUntil = Time.unscaledTime + 3;
                ShowStatus("Нажмите «Заново» ещё раз, чтобы стереть раскладку.", 3f);
                return;
            }
            PlayerPrefs.DeleteKey(SaveKey);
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
        Label(rect, title, 15, TextAnchor.MiddleCenter, 0, 0, 1, 1);
        return button;
    }
}
