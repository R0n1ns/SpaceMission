using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public sealed partial class SpaceMissionArPrototype
{
    const string SaveKey = "SpaceMission.Field.v2";
    readonly RectTransform[] dots = new RectTransform[4];
    readonly Vector2[] marks = new Vector2[4];
    StationField field;
    GameObject draft;
    Mesh boardMesh;
    float lostSince = -1;
    ARAnchor reference;
    float markHeight => reference ? reference.transform.position.y : 0;
    bool HasOutline => !bound && (corners > 0 || draft);
    bool ReferenceReady => reference && reference.trackingState == TrackingState.Tracking &&
        surface && Usable(surface) && Mathf.Abs(surface.center.y-markHeight) <= .015f;
    bool CanMark => Ready && !recovering && (!HasOutline || ReferenceReady);
    Vector3 WorldMark(Vector2 mark) =>
        reference.transform.TransformPoint(new Vector3(mark.x,0,mark.y));
    Vector2 LocalMark(Vector3 point)
    {
        var local = reference.transform.InverseTransformPoint(point);
        return new Vector2(local.x,local.z);
    }

    void ForgetReference()
    {
        if (reference) Destroy(reference.gameObject);
        reference = null;
    }

    bool StartReference(Vector3 point)
    {
        if (!anchors || anchors.subsystem?.running != true || !surface || !Usable(surface)) return false;
        reference = anchors.AttachAnchor(surface,new Pose(point,Quaternion.identity));
        if (!reference) return false;
        Debug.Log($"[SpaceMission] outline={reference.trackableId} corners={corners}");
        return true;
    }

    bool recovering, recoveryFirst;
    float outlineLost = -1;

    void BeginRecovery()
    {
        ForgetReference();
        if (draft) draft.SetActive(false);
        if (!paper) ClearFrame();
        recovering = corners>0;
        recoveryFirst = false;
        outlineLost = -1;
        surface = candidate = null;
        history.Reset();
        nextScan = 0;
        RefreshPaperUI();
        Debug.Log($"[SpaceMission] rebind corners={corners}");
    }

    void RecoverPoint()
    {
        var aim = Scan(true);
        if (!aim.Valid) { ShowStatus(aim.Hint); return; }
        if (!recoveryFirst)
        {
            if (!StartReference(aim.Position)) return;
            recoveryFirst = true;
            if (corners>1) { RefreshPaperUI(); nextScan=0; return; }
        }
        if (corners>1)
        {
            var direction = LocalMark(aim.Position);
            if (!SurfaceHistory.TryAlignment(marks[1]-marks[0],direction,out float angle))
            {
                ShowStatus("Проверьте положение второго угла.");
                return;
            }
            var pivot = marks[0];
            float c = Mathf.Cos(angle), sn = Mathf.Sin(angle);
            for (int i=0;i<corners;i++)
            {
                var v = marks[i]-pivot;
                marks[i] = new Vector2(c*v.x-sn*v.y,sn*v.x+c*v.y);
            }
        }
        else marks[0]=Vector2.zero;
        recoveryFirst = recovering = false;
        nextScan = 0;
        if (draft)
        {
            DiscardDraft();
            field = StationField.Fit(marks,0,true,ReadLayout());
            if (field == null) { BeginRecovery(); return; }
            BuildDraft();
        }
        RefreshPaperUI();
        Debug.Log($"[SpaceMission] restored corners={corners}");
    }

    void UpdateOutline()
    {
        if (!HasOutline || pausedAR || (recovering && !recoveryFirst)) return;
        if (Ready && !ReferenceReady)
        {
            if (outlineLost < 0) outlineLost = Time.unscaledTime;
            if (Time.unscaledTime-outlineLost > 5)
            {
                BeginRecovery();
                return;
            }
        }
        else outlineLost = -1;
        if (draft)
        {
            draft.SetActive(CanMark);
            if (CanMark)
                draft.transform.SetPositionAndRotation(reference.transform.TransformPoint(field.Center),
                    reference.transform.rotation * Quaternion.LookRotation(Vector3.Cross(field.Right,Vector3.up)));
        }
        if (!Ready || !ReferenceReady) { dragging=false; nextScan=0; }
    }
    bool bound;

    void DiscardDraft()
    {
        if (!draft) return;
        draft.SetActive(false);
        Destroy(draft);
        draft = null;
        Destroy(boardMesh);
        Destroy(boardMaterial);
        field = null;
    }

    void ClearFrame()
    {
        DiscardDraft();
        ForgetReference();
        corners = 0;
        recovering = recoveryFirst = false;
        outlineLost = -1;
        nextScan = 0;
    }

    void SetupTableUI()
    {
        for (int i = 0; i < dots.Length; i++)
        {
            var dot = Element("Point " + (i+1), safe.parent);
            dot.sizeDelta = new Vector2(26,26);
            var image = dot.gameObject.AddComponent<Image>();
            image.color = Accent;
            image.raycastTarget = false;
            var text = Label(dot, (i+1).ToString(), 16, TextAnchor.MiddleCenter,0,0,1,1);
            Fit(text.rectTransform,0,0,1,1,0);
            dots[i] = dot;
            dot.gameObject.SetActive(false);
        }
        RefreshPaperUI();
    }

    void UpdateDots()
    {
        for (int i=0; i<dots.Length; i++)
        {
            if (i>=corners || !CanMark || !reference)
            {
                dots[i].gameObject.SetActive(false);
                continue;
            }
            var point = view.WorldToScreenPoint(WorldMark(marks[i]));
            dots[i].gameObject.SetActive(!board && i<corners && point.z>0);
            dots[i].position = point;
        }
    }

    bool paper, solving;
    float eraseUntil = -1;
    int corners;

    Text modeText, placeText;
    GameObject board;
    Material boardMaterial;
    bool paperHit;

    [System.Serializable]
    class Layout
    {
        public int version, progress;
        public int[] modules, turns, x, z, parent;
    }

    Layout pending;
    const string OldTable = "SpaceMission.Table.v1", OldPaper = "SpaceMission.Paper.v1";
    string SourceKey => PlayerPrefs.HasKey(SaveKey) ? SaveKey :
        PlayerPrefs.HasKey(OldTable) ? OldTable : OldPaper;

    Vector2Int[] ReadLayout()
    {
        pending = null;
        if (!PlayerPrefs.HasKey(SourceKey)) return null;
        var data = JsonUtility.FromJson<Layout>(PlayerPrefs.GetString(SourceKey));
        int n = data.modules.Length;
        if (n == 0) return null;
        if ((data.version != 2 && data.version != 0) || n > 12000 || data.modules[0] != 0 ||
            data.x.Length != n || data.z.Length != n || data.turns.Length != n)
            throw new System.FormatException();
        var offsets = new Vector2Int[n];
        var seen = new System.Collections.Generic.HashSet<Vector2Int>();
        int progress = 0;
        for (int i=0; i<n; i++)
        {
            int id = data.modules[i];
            if (id < 0 || id >= modules.Length || !modules[id] || data.turns[i] < 0 || data.turns[i] > 3)
                throw new System.FormatException();
            progress |= 1 << id;
            var cell = new Vector2Int(checked(data.x[i]-data.x[0]), checked(data.z[i]-data.z[0]));
            bool connected = i == 0;
            foreach (var direction in Neighbors) connected |= seen.Contains(cell+direction);
            if (!connected || !seen.Add(cell)) throw new System.FormatException();
            offsets[i] = cell;
            if (data.version == 2 && i > 0)
            {
                int parent = data.parent[i];
                if (parent < 0 || parent >= i || (cell-offsets[parent]).sqrMagnitude != 1)
                    throw new System.FormatException();
            }
        }
        if (data.version == 2 && data.progress != progress) throw new System.FormatException();
        pending = data;
        return offsets;
    }

    void TogglePaper()
    {
        if (previewStation || solving || pausedAR) return;
        if (!board) paper = !paper;
        ClearScene();
        RefreshPaperUI();
    }

    void RefreshPaperUI()
    {
        eraseUntil = -1;
        previousStep = 0;
        nextScan = 0;
        bool marking = !board && !previewStation;
        foreach (var button in selectors) button.gameObject.SetActive(!marking);
        scanGuide.gameObject.SetActive(marking);
        controls.Find("Повернуть").gameObject.SetActive(!marking);
        modeText.text = board ? "Привязать" : paper ? "Авто" : "4 точки";
        placeText.text = !marking ? "Разместить" : draft ? "Закрепить" : paper ? "Отметить" : "Контур";
        UpdateMission();
        if (marking)
        {
            if (recovering) placeText.text = "Привязать";
            count.text = "";
        }
        statusHoldUntil = 0;
    }

    bool checkingHeight;
    float nextScan;
    AimInfo cachedScan;
    AimInfo Scan(bool force=false)
    {
        if (!force && Time.unscaledTime < nextScan) return cachedScan;
        nextScan = Time.unscaledTime + .10f;
        return cachedScan = ScanNow();
    }

    AimInfo ScanNow()
    {
        checkingHeight=false;
        if (!Ready || (!recovering && !CanMark) || !view || !raycasts || (recoveryFirst && !ReferenceReady))
            return AimInfo.Blocked("Подождите, идёт поиск поверхности.", AimTone.Neutral);
        // The first point selects a verified plane. Its estimated boundary can
        // stop short of an actual table edge, especially on dark furniture.
        if (paper && corners > 0 && (!recovering || recoveryFirst) && surface && Usable(surface))
        {
            var ray = view.ScreenPointToRay(AimPixel);
            var horizontal = new Plane(reference.transform.up,reference.transform.position);
            if (horizontal.Raycast(ray,out float distance) && distance < 1.8f)
            {
                var point = ray.GetPoint(distance);
                if (NearBoundary(surface,point))
                    return AimInfo.Ready(point,default,"Коснитесь следующего угла стола.");
            }
            return AimInfo.Blocked("Покажите угол ближе к найденной области.",AimTone.Warning);
        }
        if (raycasts.Raycast(AimPixel,hits,TrackableType.PlaneWithinPolygon))
        {
            foreach (var hit in hits)
            {
                if (hit.trackable is not ARPlane plane || !Usable(plane)) continue;
                if (!recovering && corners > 0 && plane != surface)
                    return AimInfo.Blocked("Выберите точку на том же столе.", AimTone.Warning);
                var point = hit.pose.position;
                checkingHeight=true;
                float height = view.transform.position.y-point.y;
                if (height < .18f || height > 1.1f)
                    return AimInfo.Blocked(height < .18f ?
                        "Поднимите телефон выше и наведите на стол сверху." :
                        "Возможно, виден пол. Поднесите телефон ближе к столу.", AimTone.Warning);
                if (!ConfirmSurface(plane,point))
                    return AimInfo.Blocked(history.Travel < SurfaceHistory.RequiredTravel ?
                        $"Ведите вбок над столом · {history.Travel*100:F0}/{SurfaceHistory.RequiredTravel*100:F0} см" :
                        "Удерживайте прицел на столе.", AimTone.Neutral);
                return AimInfo.Ready(point,default,paper ? "Коснитесь угла на столе." :
                    $"До поверхности {height*100:F0} см. Нажмите «Контур».");
            }
        }
        return AimInfo.Blocked("Медленно ведите камеру вдоль края стола до появления шкалы движения.", AimTone.Neutral);
    }

    static bool NearBoundary(ARPlane plane, Vector3 world)
    {
        var local = plane.transform.InverseTransformPoint(world);
        var point = new Vector2(local.x,local.z);
        var polygon = plane.boundary;
        if (!polygon.IsCreated || polygon.Length < 3) return false;
        int winding = 0;
        bool inside = true;
        for (int i=0;i<polygon.Length;i++)
        {
            var start = polygon[i];
            var end = polygon[(i+1)%polygon.Length];
            var edge = end-start;
            float t = Mathf.Clamp01(Vector2.Dot(point-start,edge)/Mathf.Max(edge.sqrMagnitude,1e-8f));
            if ((point-start-t*edge).sqrMagnitude <= .15f*.15f) return true;
            inside &= SurfaceFootprint.InsideEdge(start,end,point,Vector2.zero,Vector2.zero,ref winding);
        }
        return inside && winding!=0;
    }

    bool CenterOnSurface(Vector2 pixel,Vector3 center)
    {
        if (!raycasts.Raycast(pixel,hits,TrackableType.PlaneWithinPolygon)) return false;
        foreach (var hit in hits)
            if (hit.trackable is ARPlane plane && Usable(plane))
                return surface==plane && Vector3.Distance(hit.pose.position,center)<.015f;
        return false;
    }

    void MarkCorner()
    {
        var aim = Scan(true);
        if (!aim.Valid) { ShowStatus(aim.Hint); return; }
        if (corners == 0 && !StartReference(aim.Position))
        {
            ShowStatus("Не удалось привязать контур. Повторите.");
            return;
        }
        Debug.Log($"[SpaceMission] mode={(paper ? "manual" : "auto")} point={corners+1} height={markHeight:F4}");
        Vector2[] polygon;
        if (paper)
        {
            var point = LocalMark(aim.Position);
            for (int i=0; i<corners; i++)
                if (Vector2.Distance(point,marks[i]) < .025f)
                { ShowStatus("Точки слишком близко."); return; }
            marks[corners++] = point;
            RefreshPaperUI();
            if (corners < 4) return;
            polygon = marks;
        }
        else
        {
            var boundary = surface.boundary;
            polygon = new Vector2[boundary.Length];
            for (int i=0; i<polygon.Length; i++)
            {
                var world = surface.transform.TransformPoint(new Vector3(boundary[i].x,0,boundary[i].y));
                polygon[i] = LocalMark(world);
            }
        }
        try { field = StationField.Fit(polygon,0,paper,ReadLayout()); }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[SpaceMission] invalid layout: {ex.Message}");
            ClearFrame();
            RefreshPaperUI();
            ShowStatus("Ошибка сохранения. «Новая игра» для сброса.");
            return;
        }
        if (field == null)
        {
            if (paper) corners--; else ForgetReference();
            RefreshPaperUI();
            ShowStatus("Расширьте контур. Прогресс сохранён.");
            return;
        }
        BuildDraft();
        RefreshPaperUI();
    }

    void BuildDraft()
    {
        draft = new GameObject("Station grid",typeof(MeshFilter),typeof(MeshRenderer));
        UpdateOutline();
        var vertices = new System.Collections.Generic.List<Vector3>();
        var indices = new System.Collections.Generic.List<int>();
        var colors = new System.Collections.Generic.List<Color>();
        foreach (var c in field.Cells)
        {
            int k = vertices.Count;
            var center = new Vector3(c.x,0,c.y)*CellSize;
            float h = CellSize*.5f;
            vertices.Add(center+new Vector3(-h,0,-h));
            vertices.Add(center+new Vector3(-h,0,h));
            vertices.Add(center+new Vector3(h,0,h));
            vertices.Add(center+new Vector3(h,0,-h));
            indices.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
            var color = c == field.Preferred ? new Color(.2f,1,.6f,.44f) :
                field.Starts.Contains(c) ? new Color(.2f,.8f,1,.14f) : new Color(1,.3f,.2f,.12f);
            for (int j=0;j<4;j++) colors.Add(color);
        }
        for (int i=0; i<field.Outline.Length; i++)
        {
            var from = field.Outline[i];
            var to = field.Outline[(i+1)%field.Outline.Length];
            var edge = (to-from).normalized;
            var side = new Vector2(-edge.y,edge.x)*.0015f;
            int k = vertices.Count;
            foreach (var v in new[]{from-side,from+side,to+side,to-side})
            {
                vertices.Add(new Vector3(v.x,.0005f,v.y));
                colors.Add(new Color(1,.85f,.2f,.95f));
            }
            indices.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
        }
        boardMesh = new Mesh();
        if (vertices.Count>65535) boardMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        boardMesh.SetVertices(vertices);
        boardMesh.SetTriangles(indices,0);
        boardMesh.SetColors(colors);
        var normals = new Vector3[vertices.Count];
        System.Array.Fill(normals,Vector3.up);
        boardMesh.normals = normals;
        draft.GetComponent<MeshFilter>().sharedMesh = boardMesh;
        boardMaterial = new Material(planes.planePrefab.GetComponent<MeshRenderer>().sharedMaterial);
        boardMaterial.SetFloat("_GridSize",CellSize);
        draft.GetComponent<MeshRenderer>().sharedMaterial = boardMaterial;
        if (previewObject) Destroy(previewObject);
    }

    void LockBoard(Vector3 center, Vector3 right)
    {
        if (!anchors || anchors.subsystem?.running != true || !Ready)
        {
            ShowStatus("Дождитесь отслеживания.");
            return;
        }

        solving = true;
        try
        {
            var pose = new Pose(center, Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up));
            anchor = anchors.AttachAnchor(surface,pose);
            if (!anchor)
            {
                ShowStatus("Привязка не удалась. Повторите.");
                return;
            }
            ForgetReference();
            board = draft;
            draft = null;
            board.transform.SetParent(anchor.transform,false);
            board.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            corners = 0;
            bound = true;
            board.SetActive(false);
            Debug.Log($"[SpaceMission] anchor cell={CellSize:F3} height={view.transform.position.y-center.y:F3}m");
            RestorePaper();
            RefreshPaperUI();
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            if (this)
            {
                ClearScene();
                RefreshPaperUI();
                ShowStatus("Ошибка привязки. Повторите разметку.");
            }
        }
        finally { if (this) solving = false; }
    }

    AimInfo PaperAim()
    {
        if (!board || !anchor)
            return AimInfo.Blocked("Дождитесь якоря.", AimTone.Neutral);
        if (!Ready || anchor.trackingState != TrackingState.Tracking)
            return AimInfo.Blocked("Верните поле в кадр и удерживайте телефон ровно.", AimTone.Warning);
        if (finished) return AimInfo.Blocked("Станция готова.", AimTone.Good);
        var ray = view.ScreenPointToRay(AimPixel);
        var plane = new Plane(anchor.transform.up, stationOrigin);
        if (!plane.Raycast(ray, out float distance))
            return AimInfo.Blocked("Наведите на поле.", AimTone.Neutral);
        var local = anchor.transform.InverseTransformPoint(ray.GetPoint(distance));
        var cell = new Vector2Int(Mathf.RoundToInt(local.x / CellSize), Mathf.RoundToInt(local.z / CellSize));
        if (!field.Cells.Contains(cell))
            return AimInfo.Blocked("Коснитесь клетки внутри сетки.", AimTone.Neutral);
        paperHit = true;
        surfacePoint = CellPosition(cell);
        if (placed.Count == 0 && (!field.Starts.Contains(cell) || selected != 0))
            return AimInfo.Blocked("Выберите платформу и голубую или зелёную клетку.", AimTone.Warning);
        if (occupied.Contains(cell) || (placed.Count > 0 && !HasNeighbor(cell)))
            return AimInfo.Blocked("Нужна свободная соседняя клетка.", AimTone.Warning);
        return AimInfo.Ready(surfacePoint, cell, $"Клетка {CellSize*100:F1} см. Коснитесь для установки.");
    }

    void SavePaper()
    {
        if (!board) return;
        int n = placed.Count;
        var data = new Layout { version = 2, parent = new int[n], modules = new int[n], turns = new int[n], x = new int[n], z = new int[n] };
        for (int i = 0; i < n; i++)
        {
            var entry = placed[i];
            data.modules[i] = entry.Module;
            data.turns[i] = Mathf.RoundToInt(entry.Object.transform.localEulerAngles.y / 90f) % 4;
            data.progress |= 1 << entry.Module;
            var offset = entry.Cell - placed[0].Cell;
            data.x[i] = offset.x;
            data.z[i] = offset.y;
            data.parent[i] = -1;
            for (int j=0; j<i; j++)
                if ((entry.Cell-placed[j].Cell).sqrMagnitude == 1) { data.parent[i] = j; break; }
        }
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    void RestorePaper()
    {
        var data = pending;
        if (data == null) return;
        for (int i=0; i<data.modules.Length; i++)
        {
            var cell = field.Preferred + new Vector2Int(data.x[i]-data.x[0],data.z[i]-data.z[0]);
            selected = data.modules[i];
            rotation = data.turns[i]*90;
            if (!field.Cells.Contains(cell) || !TryCreateModule(CellPosition(cell),cell,out var root))
                throw new System.InvalidOperationException("Layout restore failed");
            root.SetActive(false);
            root.transform.SetParent(anchor.transform,true);
            root.transform.localRotation = Quaternion.Euler(0,rotation,0);
            occupied.AddObjectAt(cell,selected,placed.Count);
            placed.Add((root,cell,selected));
        }
        Debug.Log($"[SpaceMission] restored={placed.Count}");
        rotation = 0;
        Select(0);
        UpdateMission();
        SavePaper();
    }
}
