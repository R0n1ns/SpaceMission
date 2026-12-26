using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public sealed partial class SpaceMissionArPrototype
{
    string SaveKey => table ? "SpaceMission.Table.v1" : "SpaceMission.Paper.v1";
    bool table = true;
    int widthCm;
    float tableCell;
    RectTransform settings;
    Text widthText, preset;
    readonly RectTransform[] dots = new RectTransform[2];

    void SetupTableUI()
    {
        widthCm = Mathf.Clamp(PlayerPrefs.GetInt("TableWidth", 60), 15, 200);
        settings = Element("Table measurements", controls);
        Fit(settings, 0, 0.73f, 0.5f, 1, 0);
        AddButton(settings, "−", 0, 0.19f, 0, 1, () => ChangeWidth(-5));
        widthText = Label(settings, "", 14, TextAnchor.MiddleCenter, 0.19f, 0, 0.57f, 1);
        AddButton(settings, "+", 0.57f, 0.76f, 0, 1, () => ChangeWidth(5));
        preset = AddButton(settings, "A4", 0.76f, 1, 0, 1, () =>
        {
            if (solving) return;
            corners = 0;
            table = !table;
            RefreshPaperUI();
        }).GetComponentInChildren<Text>();
        for (int i = 0; i < dots.Length; i++)
        {
            var dot = Element("Point " + (i+1), safe.parent);
            dot.sizeDelta = new Vector2(26,26);
            var image = dot.gameObject.AddComponent<Image>();
            image.color = Accent;
            image.raycastTarget = false;
            var text = Label(dot, (i+1).ToString(), 16, TextAnchor.MiddleCenter,0,0,1,1);
            Fit(text.rectTransform,0,1,0,1,0);
            dots[i] = dot;
            dot.gameObject.SetActive(false);
        }
        RefreshPaperUI();
    }

    void ChangeWidth(int amount)
    {
        if (solving) return;
        table = true;
        widthCm = Mathf.Clamp(widthCm + amount, 15, 200);
        RefreshPaperUI();
    }

    void UpdateDots()
    {
        for (int i = 0; i < dots.Length; i++)
            dots[i].gameObject.SetActive(paper && !board && i < corners);
    }
    bool paper, solving;
    float eraseUntil = -1;
    int corners, generation;
    readonly Ray[] samples = new Ray[3];
    Text modeText, placeText;
    GameObject board;
    Material boardMaterial;
    bool paperHit;

    [System.Serializable]
    class Layout
    {
        public int[] modules, turns, x, z;
    }

    void TogglePaper()
    {
        if (previewStation || (!paper && placed.Count > 0))
        {
            ShowStatus("Для смены режима нажмите «Заново».");
            return;
        }
        bool enter = !paper || board || solving;
        ClearScene();
        paper = enter;
        RefreshPaperUI();
    }

    void RefreshPaperUI()
    {
        eraseUntil = -1;
        bool marking = paper && !board;
        settings.gameObject.SetActive(marking);
        foreach (var button in selectors) button.gameObject.SetActive(!marking);
        widthText.text = table ? $"{widthCm} см" : "29,7 см";
        preset.text = table ? "A4" : "Стол";
        modeText.text = !paper ? "Стол" : board || solving ? "Привязать" : "Авто";
        placeText.text = marking ? "Отметить" : board || previewStation ? "Разместить" : "Закрепить";
        UpdateMission();
        if (!paper && !board && !previewStation) objective.text = "Наведите на центр поля 30 × 30 см";
        if (marking) objective.text = table ? "Задайте длину 1–2 кнопками − и +" : "Лист A4 горизонтально";
        statusHoldUntil = 0;
    }

    string PaperHint()
    {
        if (solving) return "Закрепляем поле…";
        if (table)
        {
            if (corners == 0) return "1/3 · Коснитесь стола слева у ближнего края.";
            if (corners == 1) return $"2/3 · Отметьте точку справа через {widthCm} см.";
            return "3/3 · Отметьте дальнюю точку напротив первой.";
        }
        if (corners == 0) return "A4 горизонтально. Коснитесь нижнего левого угла листа.";
        if (corners == 1) return "2/3 · Коснитесь нижнего правого угла листа.";
        return "3/3 · Коснитесь верхнего левого угла листа.";
    }

    void MarkCorner()
    {
        if (solving || !view || !Ready || !anchors || anchors.subsystem?.running != true)
        {
            ShowStatus("Дождитесь отслеживания. Снимайте стол сверху.");
            return;
        }
        if (corners < 2)
        {
            var dot = dots[corners];
            dot.anchorMin = dot.anchorMax = new Vector2(AimPixel.x/Screen.width, AimPixel.y/Screen.height);
            dot.anchoredPosition = Vector2.zero;
        }
        Debug.Log($"[SpaceMission] table={table} corner={corners+1} pixel={AimPixel}");
        samples[corners++] = view.ScreenPointToRay(AimPixel);
        statusHoldUntil = 0;
        if (corners < 3) return;
        corners = 0;
        Vector3 center, right;
        float depth = 0;
        bool valid = table
            ? PaperCalibration.Table(samples[0], samples[1], samples[2], widthCm / 100f, out center, out right, out depth)
            : PaperCalibration.Solve(samples[0], samples[1], samples[2], out center, out right);
        if (!valid)
        {
            ShowStatus("Проверьте точки. Снимайте стол сверху и повторите.");
            return;
        }
        if (table)
        {
            tableCell = Mathf.Min(widthCm / 100f, depth) * 0.30f;
            PlayerPrefs.SetInt("TableWidth", widthCm);
            PlayerPrefs.Save();
        }
        LockBoard(center, right);
    }

    async void LockBoard(Vector3 center, Vector3 right)
    {
        if (!anchors || anchors.subsystem?.running != true || !Ready)
        {
            ShowStatus("Дождитесь отслеживания.");
            return;
        }
        int request = generation;
        solving = true;
        try
        {
            var pose = new Pose(center, Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up));
            var result = await anchors.TryAddAnchorAsync(pose);
            if (!this || request != generation || !Ready)
            {
                if (result.status.IsSuccess() && result.value) Destroy(result.value.gameObject);
                return;
            }
            if (!result.status.IsSuccess() || !result.value)
            {
                ShowStatus("Не удалось создать якорь. Повторите разметку.");
                return;
            }
            anchor = result.value;
            board = GameObject.CreatePrimitive(PrimitiveType.Plane);
            board.name = "Station grid";
            Destroy(board.GetComponent<Collider>());
            board.transform.SetParent(anchor.transform, false);
            board.transform.localScale = Vector3.one * (CellSize * 3 / 10f);
            boardMaterial = new Material(planes.planePrefab.GetComponent<MeshRenderer>().sharedMaterial);
            boardMaterial.SetFloat("_GridSize", CellSize);
            board.GetComponent<MeshRenderer>().sharedMaterial = boardMaterial;
            Debug.Log($"[SpaceMission] anchor cell={CellSize:F3} height={view.transform.position.y-center.y:F3}m");
            if (paper) RestorePaper();
            RefreshPaperUI();
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            if (this && request == generation)
            {
                ClearScene();
                RefreshPaperUI();
                ShowStatus("Ошибка привязки. Повторите разметку.");
            }
        }
        finally { if (this && request == generation) solving = false; }
    }

    AimInfo PaperAim()
    {
        if (!board || !anchor)
            return AimInfo.Blocked(PaperHint(), AimTone.Neutral);
        if (!Ready || anchor.trackingState != TrackingState.Tracking)
            return AimInfo.Blocked("Верните поле в кадр и удерживайте телефон ровно.", AimTone.Warning);
        if (finished) return AimInfo.Blocked("Станция готова.", AimTone.Good);
        var ray = view.ScreenPointToRay(AimPixel);
        var plane = new Plane(anchor.transform.up, stationOrigin);
        if (!plane.Raycast(ray, out float distance))
            return AimInfo.Blocked("Наведите на поле.", AimTone.Neutral);
        var local = anchor.transform.InverseTransformPoint(ray.GetPoint(distance));
        var cell = new Vector2Int(Mathf.RoundToInt(local.x / CellSize), Mathf.RoundToInt(local.z / CellSize));
        if (Mathf.Abs(cell.x) > 1 || Mathf.Abs(cell.y) > 1)
            return AimInfo.Blocked("Коснитесь клетки внутри сетки.", AimTone.Neutral);
        paperHit = true;
        surfacePoint = CellPosition(cell);
        if (placed.Count == 0 && (cell != Vector2Int.zero || selected != 0))
            return AimInfo.Blocked("Платформа ставится в центр сетки.", AimTone.Warning);
        if (occupied.Contains(cell) || (placed.Count > 0 && !HasNeighbor(cell)))
            return AimInfo.Blocked("Нужна свободная соседняя клетка.", AimTone.Warning);
        return AimInfo.Ready(surfacePoint, cell, $"3 × 3 · Клетка {CellSize*100:F1} см. Коснитесь для установки.");
    }

    void SavePaper()
    {
        if (!paper || !board) return;
        int n = placed.Count;
        var data = new Layout { modules = new int[n], turns = new int[n], x = new int[n], z = new int[n] };
        for (int i = 0; i < n; i++)
        {
            var entry = placed[i];
            data.modules[i] = entry.Module;
            data.turns[i] = Mathf.RoundToInt(entry.Object.transform.localEulerAngles.y / 90f) % 4;
            data.x[i] = entry.Cell.x;
            data.z[i] = entry.Cell.y;
        }
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    void RestorePaper()
    {
        if (!PlayerPrefs.HasKey(SaveKey)) return;
        var data = JsonUtility.FromJson<Layout>(PlayerPrefs.GetString(SaveKey));
        for (int i = 0; i < data.modules.Length && i < 9; i++)
        {
            var cell = new Vector2Int(data.x[i], data.z[i]);
            selected = data.modules[i];
            rotation = data.turns[i] * 90;
            if (!TryCreateModule(CellPosition(cell), cell, out var root)) break;
            root.transform.SetParent(anchor.transform, true);
            root.transform.localRotation = Quaternion.Euler(0, rotation, 0);
            occupied.AddObjectAt(cell, selected, placed.Count);
            placed.Add((root, cell, selected));
        }
        Debug.Log($"[SpaceMission] restored={placed.Count}");
        rotation = 0;
        Select(0);
        UpdateMission();
    }
}
