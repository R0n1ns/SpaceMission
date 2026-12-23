using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public sealed class SpaceMissionArPrototype : MonoBehaviour
{
    [SerializeField] GameObject[] modules = System.Array.Empty<GameObject>();
    static readonly string[] ModuleNames = { "Платформа", "Коридор", "Угол", "Антенна" };
    static readonly Color Panel = new(0.055f, 0.085f, 0.14f, 0.96f);
    static readonly Color Accent = new(0.15f, 0.39f, 0.54f);

    readonly List<ARRaycastHit> hits = new();
    const float CellSize = 0.34f;
    static readonly Vector2Int[] Neighbors =
        { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

    readonly List<(GameObject Object, Vector2Int Cell, int Module)> placed = new();
    readonly HashSet<Vector2Int> occupied = new();
    readonly List<Button> selectors = new();
    Vector3 stationOrigin;
    ARRaycastManager raycasts;
    Text status;
    Text count;
    Text objective;
    bool previewStation;
    Font font;
    int selected;
    int rotation;

    void Start()
    {
        raycasts = FindAnyObjectByType<ARRaycastManager>();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var ui = new GameObject("Space Mission HUD", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        ui.transform.SetParent(transform, false);
        var canvas = ui.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = ui.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(480, 800);
        scaler.matchWidthOrHeight = Screen.width > Screen.height ? 1f : 0f;

        var safe = Element("Safe Area", ui.transform);
        var area = Screen.safeArea;
        safe.anchorMin = area.min / new Vector2(Screen.width, Screen.height);
        safe.anchorMax = area.max / new Vector2(Screen.width, Screen.height);
        safe.offsetMin = safe.offsetMax = Vector2.zero;

        var header = Dock(safe, "Mission", true, 148);
        Label(header, "SPACE MISSION", 22, TextAnchor.MiddleLeft, 0, 0.67f, 0.72f, 1);
        AddButton(header, "Заново", 0.72f, 1, 0.67f, 1, Restart);
        objective = Label(header, "", 16, TextAnchor.MiddleLeft, 0, 0.34f, 0.85f, 0.67f);
        count = Label(header, "", 16, TextAnchor.MiddleRight, 0.85f, 0.34f, 1, 0.67f);
        status = Label(header, "", 16, TextAnchor.MiddleLeft, 0, 0, 1, 0.34f);
        status.text = "Наведите прицел на пол или стол.";
        UpdateMission();

        var controls = Dock(safe, "Module Controls", false, 132);
        for (int i = 0; i < ModuleNames.Length; i++)
        {
            int index = i;
            selectors.Add(AddButton(controls, ModuleNames[i], i * 0.25f, (i + 1) * 0.25f,
                0.5f, 1, () => Select(index)));
        }
        AddButton(controls, "Повернуть", 0, 0.27f, 0, 0.5f, Rotate);
        AddButton(controls, "Разместить", 0.27f, 0.73f, 0, 0.5f, () => Place(false))
            .GetComponent<Image>().color = Accent;
        AddButton(controls, "Убрать", 0.73f, 1, 0, 0.5f, Undo);

        Label((RectTransform)ui.transform, "+", 34, TextAnchor.MiddleCenter, 0.43f, 0.43f, 0.57f, 0.57f);
#if UNITY_EDITOR
        AddButton(safe, "Проба без AR", 0.28f, 0.72f, 0.22f, 0.30f, () => Place(true));
#endif
        Select(0);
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
        status.text = $"Угол следующего модуля: {rotation}°";
    }

    void Place(bool preview)
    {
        if (placed.Count > 0 && preview != previewStation)
        {
            status.text = "Начните заново, чтобы сменить режим размещения.";
            return;
        }

        if (placed.Count == 0 && selected != 0)
        {
            status.text = "Сначала разместите платформу.";
            return;
        }

        if (selected >= modules.Length || modules[selected] == null)
        {
            status.text = "Модель модуля не найдена.";
            return;
        }

        Vector3 position;
        if (preview)
        {
            var camera = Camera.main;
            if (camera == null)
                return;
            position = camera.ViewportToWorldPoint(new Vector3(0.5f, 0.42f, 1.2f));
        }
        else
        {
            if (ARSession.state != ARSessionState.SessionTracking || raycasts == null ||
                !raycasts.Raycast(new Vector2(Screen.width, Screen.height) * 0.5f, hits,
                    TrackableType.PlaneWithinPolygon))
            {
                status.text = "Поверхность не найдена. Медленно двигайте камерой.";
                return;
            }

            var plane = hits[0].trackable as ARPlane;
            if (plane != null && plane.alignment != PlaneAlignment.HorizontalUp)
            {
                status.text = "Наведите прицел на пол или стол.";
                return;
            }

            position = hits[0].pose.position;
        }

        var cell = Vector2Int.zero;
        if (placed.Count == 0)
        {
            stationOrigin = position;
            previewStation = preview;
        }
        else
        {
            cell = preview ? NextFreeCell() : new Vector2Int(
                Mathf.RoundToInt((position.x - stationOrigin.x) / CellSize),
                Mathf.RoundToInt((position.z - stationOrigin.z) / CellSize));
            if (occupied.Contains(cell) || !HasNeighbor(cell) ||
                (!preview && Mathf.Abs(position.y - stationOrigin.y) > 0.08f))
            {
                status.text = "Выберите свободное место рядом со станцией на той же поверхности.";
                return;
            }
        }

        var root = new GameObject(ModuleNames[selected]);
        var model = Instantiate(modules[selected], root.transform);
        var renderers = model.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
            bounds.Encapsulate(renderer.bounds);

        // Align the bottom of every module with the placement point.
        float scale = CellSize * 0.92f / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        model.transform.localScale *= scale;
        model.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        position = stationOrigin + new Vector3(cell.x, 0, cell.y) * CellSize;
        root.transform.SetPositionAndRotation(position, Quaternion.Euler(0, rotation, 0));
        occupied.Add(cell);
        placed.Add((root, cell, selected));
        status.text = preview ? "Модуль размещён в режиме пробы." : "Модуль размещён.";
        UpdateMission();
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
        if (placed.Count == 0)
            return;
        int last = placed.Count - 1;
        Destroy(placed[last].Object);
        occupied.Remove(placed[last].Cell);
        placed.RemoveAt(last);
        status.text = "Последний модуль убран.";
        UpdateMission();
    }

    void Restart()
    {
        foreach (var entry in placed)
            Destroy(entry.Object);
        placed.Clear();
        occupied.Clear();
        rotation = 0;
        Select(0);
        status.text = "Миссия начата заново.";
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
        if (complete == ModuleNames.Length)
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
