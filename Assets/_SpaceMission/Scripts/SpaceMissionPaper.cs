using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public sealed partial class SpaceMissionArPrototype
{
    const string SaveKey = "SpaceMission.Paper.v1";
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
        modeText.text = !paper ? "Стол A4" : board || solving ? "Привязать" : "Авто";
        placeText.text = paper && !board ? "Отметить угол" : "Разместить";
        statusHoldUntil = 0;
    }

    string PaperHint()
    {
        if (solving) return "Закрепляем поле…";
        if (corners == 0) return "A4 горизонтально. Коснитесь нижнего левого угла листа.";
        if (corners == 1) return "2/3 · Коснитесь нижнего правого угла листа.";
        return "3/3 · Коснитесь верхнего левого угла листа.";
    }

    async void MarkCorner()
    {
        if (solving || !view || !Ready || !anchors || anchors.subsystem?.running != true)
        {
            ShowStatus("Дождитесь отслеживания. Держите лист в кадре.");
            return;
        }
        Debug.Log($"[SpaceMission] A4 corner={corners+1} pixel={AimPixel}");
        samples[corners++] = view.ScreenPointToRay(AimPixel);
        statusHoldUntil = 0;
        if (corners < 3) return;
        corners = 0;
        if (!PaperCalibration.Solve(samples[0], samples[1], samples[2], out var center, out var right))
        {
            ShowStatus("Углы не совпали с A4. Снимайте сверху и повторите.");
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
            board.name = "A4 station grid";
            Destroy(board.GetComponent<Collider>());
            board.transform.SetParent(anchor.transform, false);
            board.transform.localScale = Vector3.one * (CellSize * 3 / 10f);
            boardMaterial = new Material(planes.planePrefab.GetComponent<MeshRenderer>().sharedMaterial);
            boardMaterial.SetFloat("_GridSize", CellSize);
            board.GetComponent<MeshRenderer>().sharedMaterial = boardMaterial;
            Debug.Log($"[SpaceMission] A4 anchor height={view.transform.position.y-center.y:F3}m");
            RestorePaper();
            RefreshPaperUI();
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            if (this && request == generation)
            {
                ClearScene();
                RefreshPaperUI();
                ShowStatus("Ошибка привязки A4. Повторите разметку.");
            }
        }
        finally { if (this && request == generation) solving = false; }
    }

    AimInfo PaperAim()
    {
        if (!board || !anchor)
            return AimInfo.Blocked(PaperHint(), AimTone.Neutral);
        if (!Ready || anchor.trackingState != TrackingState.Tracking)
            return AimInfo.Blocked("Верните лист в кадр или нажмите «Привязать».", AimTone.Warning);
        if (finished) return AimInfo.Blocked("Станция готова.", AimTone.Good);
        var ray = view.ScreenPointToRay(AimPixel);
        var plane = new Plane(anchor.transform.up, stationOrigin);
        if (!plane.Raycast(ray, out float distance))
            return AimInfo.Blocked("Наведите на лист.", AimTone.Neutral);
        var local = anchor.transform.InverseTransformPoint(ray.GetPoint(distance));
        var cell = new Vector2Int(Mathf.RoundToInt(local.x / CellSize), Mathf.RoundToInt(local.z / CellSize));
        if (Mathf.Abs(cell.x) > 1 || Mathf.Abs(cell.y) > 1)
            return AimInfo.Blocked("Коснитесь клетки внутри сетки A4.", AimTone.Neutral);
        paperHit = true;
        surfacePoint = CellPosition(cell);
        if (placed.Count == 0 && (cell != Vector2Int.zero || selected != 0))
            return AimInfo.Blocked("Платформа ставится в центр сетки.", AimTone.Warning);
        if (occupied.Contains(cell) || (placed.Count > 0 && !HasNeighbor(cell)))
            return AimInfo.Blocked("Нужна свободная соседняя клетка.", AimTone.Warning);
        return AimInfo.Ready(surfacePoint, cell, "A4 · 3 × 3 · Клетка 7 см. Коснитесь для установки.");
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
