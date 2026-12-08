#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// GOD HAND 2.0 — Stage 7A: Creation Level 3 Realistic Civilization Upgrader & Incremental Validator.
/// Upgrades ONLY Level 3 prefabs (Level3_VillageHouses, Level3_TownBuildings, Level3_WorkshopIndustry,
/// Level3_RoadNetwork, Level3_RiverBridge) using CC0 Poly Haven PBR textures & Quest-2-optimized
/// multi-material combined meshes, leaving CL1, CL2, CL4, Destroyer 1-4, and all saves untouched.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage7ACivilizationUpgrader
{
    private const string CmdPath = "Library/GOD_HAND_STAGE7A_CMD.txt";
    private const string ReportPath = "Library/GOD_HAND_STAGE7A_REPORT.txt";
    private const string ScreenshotDir = @"C:\Users\AD Lab\.gemini\antigravity\brain\fad146e4-023d-4f4b-bc86-6feb4375c529\scratch";
    private const string Level3ScenePath = "Assets/Scenes/CreationLevel3.unity";
    private const string Level3PrefabsDir = "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/Level3";
    private const string GeneratedRootDir = "Assets/GOD_HAND/Level3";
    private const string TexDir = GeneratedRootDir + "/Textures";
    private const string MatDir = GeneratedRootDir + "/Materials";
    private const string MeshDir = GeneratedRootDir + "/Meshes";
    private const string SessionKey = "GODHAND_STAGE7A_PLAY_STATE";

    private enum MatSlot
    {
        Brick = 0,
        Plaster = 1,
        Concrete = 2,
        RoofSlate = 3,
        RoofClay = 4,
        Metal = 5,
        Wood = 6,
        Glass = 7,
        Asphalt = 8,
        Markings = 9
    }

    private sealed class MultiMatMeshBuilder
    {
        private readonly List<Vector3> _verts = new List<Vector3>();
        private readonly List<Vector3> _norms = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly Dictionary<MatSlot, List<int>> _trisByMat = new Dictionary<MatSlot, List<int>>();
        private readonly List<MatSlot> _slotOrder = new List<MatSlot>();

        private List<int> GetBucket(MatSlot slot)
        {
            if (!_trisByMat.TryGetValue(slot, out var list))
            {
                list = new List<int>();
                _trisByMat[slot] = list;
                _slotOrder.Add(slot);
            }
            return list;
        }

        public void AddTri(MatSlot slot, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardHint, float uvScale = 0.35f)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude < 1e-10f) return;
            if (Vector3.Dot(cross, outwardHint) < 0f)
            {
                Vector3 tmp = b;
                b = c;
                c = tmp;
                cross = -cross;
            }

            Vector3 n = cross.normalized;
            int idx = _verts.Count;
            _verts.Add(a);
            _verts.Add(b);
            _verts.Add(c);
            _norms.Add(n);
            _norms.Add(n);
            _norms.Add(n);

            _uvs.Add(PlanarUV(a, n, uvScale));
            _uvs.Add(PlanarUV(b, n, uvScale));
            _uvs.Add(PlanarUV(c, n, uvScale));

            var t = GetBucket(slot);
            t.Add(idx);
            t.Add(idx + 1);
            t.Add(idx + 2);
        }

        public void AddQuad(MatSlot slot, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outwardHint, float uvScale = 0.35f, bool unitUV = false)
        {
            Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
            if (cross.sqrMagnitude < 1e-10f) return;
            if (Vector3.Dot(cross, outwardHint) < 0f)
            {
                Vector3 t = p1; p1 = p3; p3 = t;
                cross = -cross;
            }

            Vector3 n = cross.normalized;
            int idx = _verts.Count;
            _verts.Add(p0); _verts.Add(p1); _verts.Add(p2); _verts.Add(p3);
            _norms.Add(n); _norms.Add(n); _norms.Add(n); _norms.Add(n);

            if (unitUV)
            {
                _uvs.Add(new Vector2(0f, 0f));
                _uvs.Add(new Vector2(1f, 0f));
                _uvs.Add(new Vector2(1f, 1f));
                _uvs.Add(new Vector2(0f, 1f));
            }
            else
            {
                _uvs.Add(PlanarUV(p0, n, uvScale));
                _uvs.Add(PlanarUV(p1, n, uvScale));
                _uvs.Add(PlanarUV(p2, n, uvScale));
                _uvs.Add(PlanarUV(p3, n, uvScale));
            }

            var list = GetBucket(slot);
            list.Add(idx); list.Add(idx + 1); list.Add(idx + 2);
            list.Add(idx); list.Add(idx + 2); list.Add(idx + 3);
        }

        public void AddBox(MatSlot slot, Vector3 center, Vector3 size, float uvScale = 0.35f, float rotYDeg = 0f, bool bottom = false)
        {
            Vector3 h = size * 0.5f;
            Quaternion q = Mathf.Abs(rotYDeg) > 0.01f ? Quaternion.Euler(0f, rotYDeg, 0f) : Quaternion.identity;
            Vector3 P(float x, float y, float z) => center + q * new Vector3(x * h.x, y * h.y, z * h.z);
            Vector3 D(Vector3 d) => q * d;

            // +Z front, -Z back, +X right, -X left, +Y top
            AddQuad(slot, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), D(Vector3.forward), uvScale);
            AddQuad(slot, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), D(Vector3.back), uvScale);
            AddQuad(slot, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), D(Vector3.right), uvScale);
            AddQuad(slot, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), D(Vector3.left), uvScale);
            AddQuad(slot, P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), Vector3.up, uvScale);
            if (bottom)
                AddQuad(slot, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), Vector3.down, uvScale);
        }

        public void AddGableRoof(MatSlot roofSlot, MatSlot gableWallSlot, Vector3 center, float widthX, float depthZ, float eaveY, float peakH, float overhang = 0.25f, float uvScale = 0.4f)
        {
            float hx = widthX * 0.5f;
            float hz = depthZ * 0.5f;
            float ox = hx + overhang;
            float oz = hz + overhang;
            float ridgeY = eaveY + peakH;

            // Left & right roof slopes
            Vector3 l1 = center + new Vector3(-ox, eaveY, -oz);
            Vector3 l2 = center + new Vector3(-ox, eaveY, oz);
            Vector3 r1 = center + new Vector3(ox, eaveY, -oz);
            Vector3 r2 = center + new Vector3(ox, eaveY, oz);
            Vector3 c1 = center + new Vector3(0f, ridgeY, -oz);
            Vector3 c2 = center + new Vector3(0f, ridgeY, oz);

            AddQuad(roofSlot, l1, l2, c2, c1, new Vector3(-peakH, ox, 0f), uvScale);
            AddQuad(roofSlot, r2, r1, c1, c2, new Vector3(peakH, ox, 0f), uvScale);

            // Roof thickness underside fascia edge
            float drop = 0.08f;
            AddQuad(gableWallSlot, l1 + Vector3.down * drop, l2 + Vector3.down * drop, l2, l1, Vector3.left, uvScale);
            AddQuad(gableWallSlot, r2 + Vector3.down * drop, r1 + Vector3.down * drop, r1, r2, Vector3.right, uvScale);

            // Front & back triangular gable walls flush with walls
            Vector3 fl = center + new Vector3(-hx, eaveY, hz);
            Vector3 fr = center + new Vector3(hx, eaveY, hz);
            Vector3 fc = center + new Vector3(0f, ridgeY, hz);
            AddTri(gableWallSlot, fl, fr, fc, Vector3.forward, uvScale);

            Vector3 bl = center + new Vector3(-hx, eaveY, -hz);
            Vector3 br = center + new Vector3(hx, eaveY, -hz);
            Vector3 bc = center + new Vector3(0f, ridgeY, -hz);
            AddTri(gableWallSlot, br, bl, bc, Vector3.back, uvScale);
        }

        public void AddHipRoof(MatSlot roofSlot, Vector3 center, float widthX, float depthZ, float eaveY, float peakH, float overhang = 0.25f, float uvScale = 0.4f)
        {
            float ox = widthX * 0.5f + overhang;
            float oz = depthZ * 0.5f + overhang;
            float ridgeHalfZ = Mathf.Max(0.15f, oz * 0.45f);
            float ridgeY = eaveY + peakH;

            Vector3 p00 = center + new Vector3(-ox, eaveY, -oz);
            Vector3 p10 = center + new Vector3(ox, eaveY, -oz);
            Vector3 p11 = center + new Vector3(ox, eaveY, oz);
            Vector3 p01 = center + new Vector3(-ox, eaveY, oz);
            Vector3 r0 = center + new Vector3(0f, ridgeY, -ridgeHalfZ);
            Vector3 r1 = center + new Vector3(0f, ridgeY, ridgeHalfZ);

            AddQuad(roofSlot, p00, p01, r1, r0, new Vector3(-peakH, ox, 0f), uvScale);
            AddQuad(roofSlot, p11, p10, r0, r1, new Vector3(peakH, ox, 0f), uvScale);
            AddTri(roofSlot, p01, p11, r1, new Vector3(0f, oz, peakH), uvScale);
            AddTri(roofSlot, p10, p00, r0, new Vector3(0f, oz, -peakH), uvScale);
        }

        public void AddCylinder(MatSlot slot, Vector3 baseCenter, float radius, float height, int sides = 10, float uvScale = 0.35f, float topRadiusScale = 1f)
        {
            float topR = radius * topRadiusScale;
            Vector3 topC = baseCenter + Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 b0 = baseCenter + d0 * radius;
                Vector3 b1 = baseCenter + d1 * radius;
                Vector3 t0 = topC + d0 * topR;
                Vector3 t1 = topC + d1 * topR;
                Vector3 outN = (d0 + d1) * 0.5f;
                AddQuad(slot, b0, b1, t1, t0, outN, uvScale);
                AddTri(slot, topC, t0, t1, Vector3.up, uvScale);
            }
        }

        public void AddFramedWindow(MatSlot frameSlot, MatSlot glassSlot, Vector3 center, Vector3 normalDir, float w, float h, float depth = 0.08f)
        {
            Vector3 right = Vector3.Cross(Vector3.up, normalDir).normalized;
            float frame = 0.06f;
            Vector3 nOff = normalDir * (depth * 0.5f);
            // Outer casing frame (vertical + horizontal mullions look realistic without Z-fighting)
            AddBoxOriented(frameSlot, center + normalDir * (depth * 0.25f), right, Vector3.up, normalDir, w + frame * 2f, h + frame * 2f, depth * 0.5f, 0.5f);
            // Glass pane slightly forward
            AddBoxOriented(glassSlot, center + nOff + normalDir * 0.015f, right, Vector3.up, normalDir, w, h, 0.02f, 0.5f);
            // Sill
            AddBoxOriented(frameSlot, center - Vector3.up * (h * 0.5f + frame * 0.6f) + normalDir * (depth * 0.6f), right, Vector3.up, normalDir, w + frame * 3f, 0.07f, 0.14f, 0.5f);
        }

        public void AddPaneledDoor(MatSlot frameSlot, MatSlot doorSlot, Vector3 bottomCenter, Vector3 normalDir, float w, float h)
        {
            Vector3 right = Vector3.Cross(Vector3.up, normalDir).normalized;
            Vector3 mid = bottomCenter + Vector3.up * (h * 0.5f);
            AddBoxOriented(frameSlot, mid + normalDir * 0.03f, right, Vector3.up, normalDir, w + 0.14f, h + 0.08f, 0.08f, 0.5f);
            AddBoxOriented(doorSlot, mid + normalDir * 0.055f, right, Vector3.up, normalDir, w, h, 0.06f, 0.45f);
        }

        public void AddBoxOriented(MatSlot slot, Vector3 center, Vector3 right, Vector3 up, Vector3 forward, float w, float h, float d, float uvScale)
        {
            Vector3 hw = right * (w * 0.5f);
            Vector3 hh = up * (h * 0.5f);
            Vector3 hd = forward * (d * 0.5f);
            Vector3 P(float x, float y, float z) => center + hw * x + hh * y + hd * z;
            AddQuad(slot, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), forward, uvScale);
            AddQuad(slot, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), -forward, uvScale);
            AddQuad(slot, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), right, uvScale);
            AddQuad(slot, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), -right, uvScale);
            AddQuad(slot, P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), up, uvScale);
        }

        private static Vector2 PlanarUV(Vector3 p, Vector3 n, float scale)
        {
            Vector3 an = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            if (an.y >= an.x && an.y >= an.z) return new Vector2(p.x * scale, p.z * scale);
            if (an.x >= an.z) return new Vector2(p.z * scale, p.y * scale);
            return new Vector2(p.x * scale, p.y * scale);
        }

        public (Mesh mesh, Material[] materials) Build(string meshName, Material[] palette)
        {
            Mesh m = new Mesh { name = meshName };
            m.SetVertices(_verts);
            m.SetNormals(_norms);
            m.SetUVs(0, _uvs);
            m.subMeshCount = _slotOrder.Count;
            Material[] used = new Material[_slotOrder.Count];
            for (int i = 0; i < _slotOrder.Count; i++)
            {
                MatSlot slot = _slotOrder[i];
                m.SetTriangles(_trisByMat[slot], i);
                used[i] = palette[(int)slot];
            }
            m.RecalculateTangents();
            m.RecalculateBounds();
            return (m, used);
        }
    }

    private static string _playModeTag;
    private static int _playPhase;
    private static double _phaseStart;
    private static int _frames;
    private static double _fpsSum;
    private static float _minMs, _maxMs;
    private static long _drawsSum, _batchesSum, _setPassSum, _trisSum, _vertsSum;
    private static int _errCount;
    private static readonly StringBuilder _errLog = new StringBuilder();
    private static bool _triggered;

    static GodHandStage7ACivilizationUpgrader()
    {
        EditorApplication.update -= OnUpdate;
        EditorApplication.update += OnUpdate;
        EditorApplication.playModeStateChanged -= OnPlayStateChanged;
        EditorApplication.playModeStateChanged += OnPlayStateChanged;
        RestoreIfReloaded();
    }

    private static void RestoreIfReloaded()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode) return;
        string tag = EditorPrefs.GetString(SessionKey, "");
        if (string.IsNullOrEmpty(tag)) return;
        _playModeTag = tag;
        _playPhase = 0;
        _phaseStart = EditorApplication.timeSinceStartup;
        _triggered = false;
        _errCount = 0;
        _errLog.Clear();
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
    }

    private static void OnLog(string cond, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            _errCount++;
            _errLog.AppendLine($"[{type}] {cond}");
        }
    }

    private static void OnPlayStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
            _phaseStart = EditorApplication.timeSinceStartup;
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            Application.logMessageReceived -= OnLog;
            if (!string.IsNullOrEmpty(_playModeTag))
            {
                _playModeTag = null;
                EditorPrefs.DeleteKey(SessionKey);
                RestorePlayerPrefs();
                GodHandPlayModeRestartController.EnsurePlayModeStartScene();
                if (SceneManager.GetActiveScene().path != Level3ScenePath)
                    EditorSceneManager.OpenScene(Level3ScenePath, OpenSceneMode.Single);
            }
        }
    }

    private static void OnUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdPath))
        {
            string cmd = File.ReadAllText(CmdPath).Trim();
            File.Delete(CmdPath);
            Debug.Log("[Stage7A] Executing command: " + cmd);
            switch (cmd)
            {
                case "CAPTURE_CL3_BEFORE": StartPlayVerify("BEFORE"); break;
                case "UPGRADE_HOUSES_BUILDINGS": UpgradeHousesAndBuildings(); break;
                case "UPGRADE_INDUSTRY": UpgradeIndustries(); break;
                case "UPGRADE_ROADS_BRIDGE": UpgradeRoadsAndBridge(); break;
                case "CAPTURE_CL3_AFTER": StartPlayVerify("AFTER"); break;
            }
        }

        if (!EditorApplication.isPlaying || string.IsNullOrEmpty(_playModeTag))
            return;

        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        switch (_playPhase)
        {
            case 0:
                if (now - _phaseStart < 0.5d) return;
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel3");
                _playPhase = 1;
                _phaseStart = now;
                break;

            case 1:
                if (active.name != "CreationLevel3" || now - _phaseStart < 0.9d) return;
                if (!_triggered)
                {
                    _triggered = true;
                    PlaceAllCreationLevel3Districts(out int acc, out int placed, out int total);
                    Debug.Log($"[Stage7A] CL3 Triggered: Accepted={acc}, Placed={placed}/{total}");
                    Time.timeScale = 1f;
                }
                _frames = 0;
                _fpsSum = 0d;
                _minMs = float.MaxValue;
                _maxMs = 0f;
                _drawsSum = _batchesSum = _setPassSum = _trisSum = _vertsSum = 0;
                _playPhase = 2;
                _phaseStart = now;
                break;

            case 2:
                if (now - _phaseStart < 0.4d) return;
                SamplePerf();
                if (_frames >= 90)
                {
                    CaptureCameraAngles(_playModeTag);
                    var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
                    var popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
                    FieldInfo rootField = typeof(LevelCompletionPopup).GetField("popupRoot", BindingFlags.Instance | BindingFlags.NonPublic);
                    GameObject popRoot = popup != null ? rootField?.GetValue(popup) as GameObject : null;
                    bool popupOpen = popRoot != null && popRoot.activeInHierarchy;
                    _cl3VerifyLine = ctrl != null
                        ? $"PlacedCount={ctrl.PlacedCount}/{ctrl.TotalCount} | PopupOpen={popupOpen} | UnlockedL4={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4)}"
                        : "ControllerMissing";
                    _playPhase = 3;
                    _phaseStart = now;
                }
                break;

            case 3:
                if (_playModeTag == "AFTER")
                {
                    SceneManager.LoadScene("DestroyerLevel1");
                    _playPhase = 4;
                    _phaseStart = now;
                }
                else
                {
                    FinishPlayVerify("NA");
                }
                break;

            case 4:
                if (active.name != "DestroyerLevel1" || now - _phaseStart < 0.8d) return;
                var d1 = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
                string d1Status = d1 != null ? $"Targets={d1.Targets.Count}, Quota={d1.TargetQuota}, Completed={d1.IsCompleted}" : "Missing";
                FinishPlayVerify(d1Status);
                break;
        }
    }

    private static void StartPlayVerify(string tag)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Already in Play Mode.");

        EditorPrefs.DeleteKey(GodHandPlayModeRestartController.Level2TestModePrefKey);
        GodHandPlayModeRestartController.EnsurePlayModeStartScene();
        SnapshotPlayerPrefs();

        _playModeTag = tag;
        _playPhase = 0;
        _triggered = false;
        _errCount = 0;
        _errLog.Clear();
        EditorPrefs.SetString(SessionKey, tag);
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
        EditorApplication.isPlaying = true;
    }

    private static string _cl3VerifyLine = "not-checked";

    private static void FinishPlayVerify(string destroyerCheck)
    {
        double avgFps = _frames > 0 ? _fpsSum / _frames : 0d;
        double avgMs = avgFps > 0d ? 1000.0 / avgFps : 0d;

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"=== STAGE 7A PLAY MODE REPORT ({_playModeTag}) ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine($"CL3 Status: {_cl3VerifyLine}");
        sb.AppendLine($"90-Frame Perf: AvgFPS={avgFps:F1} | AvgFrameTimeMs={avgMs:F2} | MinMs={_minMs:F2} | MaxMs={_maxMs:F2}");
        sb.AppendLine($"Rendering: AvgDrawCalls={_drawsSum / (double)_frames:F1} | AvgBatches={_batchesSum / (double)_frames:F1} | AvgSetPass={_setPassSum / (double)_frames:F1} | AvgTris={_trisSum / (double)_frames:F0} | AvgVerts={_vertsSum / (double)_frames:F0}");
        sb.AppendLine($"DestroyerLevel1 Check: {destroyerCheck}");
        sb.AppendLine($"RuntimeErrors: {_errCount}");
        if (_errLog.Length > 0) sb.AppendLine(_errLog.ToString());

        string outPath = _playModeTag == "BEFORE"
            ? "Library/GOD_HAND_STAGE7A_BEFORE_REPORT.txt"
            : ReportPath;
        File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage7A] {_playModeTag} Play verification written -> {outPath}");
        EditorApplication.isPlaying = false;
    }

    private static void SamplePerf()
    {
        float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        float ms = dt * 1000f;
        _fpsSum += 1.0d / dt;
        if (ms < _minMs) _minMs = ms;
        if (ms > _maxMs) _maxMs = ms;
        _drawsSum += UnityStats.drawCalls;
        _batchesSum += UnityStats.batches;
        _setPassSum += UnityStats.setPassCalls;
        _trisSum += UnityStats.triangles;
        _vertsSum += UnityStats.vertices;
        _frames++;
    }

    private static void PlaceAllCreationLevel3Districts(out int accepted, out int placed, out int total)
    {
        accepted = placed = total = 0;
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
        if (ctrl == null) return;
        var sockets = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tokens = UnityEngine.Object.FindObjectsByType<CreationObjectSeedToken>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        FieldInfo grabbed = typeof(CreationObjectSeedToken).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo tryAccept = typeof(CreationLevel3Controller).GetMethod("TryAcceptToken", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // Unlock L1-L3 inside isolated Play session (PlayerPrefs snapshot is restored cleanly on exit)
        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 1);
        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 2);

        foreach (var s in sockets)
        {
            var tok = tokens.FirstOrDefault(t => t != null && t.CategoryIndex == s.RequiredCategoryIndex);
            if (tok != null && tryAccept != null)
            {
                grabbed?.SetValue(tok, true);
                if ((bool)tryAccept.Invoke(ctrl, new object[] { tok, s })) accepted++;
            }
        }
        placed = ctrl.PlacedCount;
        total = ctrl.TotalCount;
    }

    private static void CaptureCameraAngles(string tag)
    {
        Directory.CreateDirectory(ScreenshotDir);
        GameObject camObj = new GameObject("Stage7A_CaptureCam");
        Camera cam = camObj.AddComponent<Camera>();
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.2f;
        cam.farClipPlane = 400f;
        cam.clearFlags = CameraClearFlags.Skybox;

        RenderTexture rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt;
        Texture2D tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);

        void Shot(string name, Vector3 pos, Vector3 lookAt)
        {
            camObj.transform.position = pos;
            camObj.transform.LookAt(lookAt);
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(ScreenshotDir, $"stage7a_{tag.ToLowerInvariant()}_{name}.png"), tex.EncodeToPNG());
        }

        Shot("houses", new Vector3(4f, 6.5f, -11f), new Vector3(4f, 2.0f, -23f));
        Shot("buildings", new Vector3(0f, 10f, 40f), new Vector3(1f, 4.5f, 58f));
        Shot("industry", new Vector3(40f, 8.5f, 12f), new Vector3(56f, 2.8f, 14f));
        Shot("roads", new Vector3(36f, 18f, -4f), new Vector3(46f, 0f, 10f));
        Shot("overview", new Vector3(-12f, 28f, -38f), new Vector3(18f, 1f, 16f));

        // Temporarily preview upgraded Level3_RiverBridge prefab off to the side over clear water/ground for screenshot verification
        GameObject bridgePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Level3PrefabsDir}/Level3_RiverBridge.prefab");
        GameObject bridgePreview = null;
        if (bridgePrefab != null)
        {
            bridgePreview = UnityEngine.Object.Instantiate(bridgePrefab, new Vector3(12f, 0.35f, 4f), Quaternion.Euler(0f, 35f, 0f));
            Shot("bridge", new Vector3(20f, 4.2f, -3f), new Vector3(12f, 0.8f, 4f));
            UnityEngine.Object.Destroy(bridgePreview);
        }

        RenderTexture.active = null;
        cam.targetTexture = null;
        UnityEngine.Object.Destroy(rt);
        UnityEngine.Object.Destroy(tex);
        UnityEngine.Object.Destroy(camObj);
    }

    // ==================== TEXTURES, MATERIALS & PREFAB UPGRADES ====================

    private static Material[] EnsurePbrMaterials()
    {
        Directory.CreateDirectory(GeneratedRootDir);
        Directory.CreateDirectory(TexDir);
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(MeshDir);

        // Configure Android ASTC compression on all CC0 Poly Haven Level3 textures
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            TextureImporter ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            bool isNorm = p.Contains("_nor_gl_");
            bool changed = false;
            if (isNorm && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                changed = true;
            }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
            var androidPs = ti.GetPlatformTextureSettings("Android");
            if (!androidPs.overridden || androidPs.maxTextureSize != 1024 || androidPs.format != TextureImporterFormat.ASTC_6x6)
            {
                androidPs.overridden = true;
                androidPs.name = "Android";
                androidPs.maxTextureSize = 1024;
                androidPs.format = TextureImporterFormat.ASTC_6x6;
                ti.SetPlatformTextureSettings(androidPs);
                changed = true;
            }
            if (changed) ti.SaveAndReimport();
        }

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Material MakeMat(string fileName, string prefix, Color baseCol, float metallic, float smoothness, float bumpScale)
        {
            string mp = $"{MatDir}/{fileName}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null)
            {
                m = new Material(lit) { name = fileName };
                AssetDatabase.CreateAsset(m, mp);
            }
            else m.shader = lit;

            m.enableInstancing = true;
            if (!string.IsNullOrEmpty(prefix))
            {
                Texture2D diff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{prefix}_Diffuse_1k.jpg");
                Texture2D norm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{prefix}_nor_gl_1k.jpg");
                m.SetTexture("_BaseMap", diff);
                if (norm != null)
                {
                    m.SetTexture("_BumpMap", norm);
                    m.SetFloat("_BumpScale", bumpScale);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            m.SetColor("_BaseColor", baseCol);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }

        Material[] palette = new Material[10];
        palette[(int)MatSlot.Brick] = MakeMat("L3_BrickFacade", "brick_wall", new Color(0.95f, 0.90f, 0.87f), 0.0f, 0.14f, 0.95f);
        palette[(int)MatSlot.Plaster] = MakeMat("L3_PlasterFacade", "plaster_wall", new Color(0.96f, 0.93f, 0.86f), 0.0f, 0.12f, 0.65f);
        palette[(int)MatSlot.Concrete] = MakeMat("L3_ConcreteFacade", "concrete_wall", new Color(0.84f, 0.85f, 0.86f), 0.0f, 0.18f, 0.75f);
        palette[(int)MatSlot.RoofSlate] = MakeMat("L3_RoofSlate", "roof_slate", new Color(0.82f, 0.86f, 0.92f), 0.0f, 0.25f, 0.90f);
        palette[(int)MatSlot.RoofClay] = MakeMat("L3_RoofClay", "roof_tiles", new Color(0.98f, 0.84f, 0.78f), 0.0f, 0.22f, 0.90f);
        palette[(int)MatSlot.Metal] = MakeMat("L3_IndustrialMetal", "metal_corrugated", new Color(0.76f, 0.79f, 0.82f), 0.55f, 0.42f, 1.0f);
        palette[(int)MatSlot.Wood] = MakeMat("L3_WoodTrim", "wood_planks", new Color(0.92f, 0.86f, 0.78f), 0.0f, 0.20f, 0.80f);

        // Commercial glass: high-smoothness architectural dark blue-slate glass (opaque for zero Quest 2 overdraw)
        Material glass = MakeMat("L3_CommercialGlass", null, new Color(0.14f, 0.26f, 0.38f), 0.35f, 0.88f, 0f);
        glass.SetColor("_EmissionColor", new Color(0.24f, 0.20f, 0.12f)); // gentle warm lived-in glow
        glass.EnableKeyword("_EMISSION");
        palette[(int)MatSlot.Glass] = glass;

        palette[(int)MatSlot.Asphalt] = MakeMat("L3_AsphaltRoad", "road_asphalt", new Color(0.76f, 0.77f, 0.79f), 0.0f, 0.20f, 0.95f);

        Material markings = MakeMat("L3_RoadMarkings", null, new Color(0.93f, 0.78f, 0.24f), 0.0f, 0.25f, 0f);
        palette[(int)MatSlot.Markings] = markings;

        AssetDatabase.SaveAssets();
        return palette;
    }

    private static Mesh SaveOrUpdateMeshAsset(Mesh mesh, string assetName)
    {
        string path = $"{MeshDir}/{assetName}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static void ReplaceChildWithCombinedMesh(Transform itemRoot, Mesh mesh, Material[] mats, BoxColliderBounds boxBounds)
    {
        for (int i = itemRoot.childCount - 1; i >= 0; i--)
            UnityEngine.Object.DestroyImmediate(itemRoot.GetChild(i).gameObject);

        foreach (Collider c in itemRoot.GetComponents<Collider>())
            UnityEngine.Object.DestroyImmediate(c);

        MeshFilter mf = itemRoot.GetComponent<MeshFilter>();
        if (mf == null) mf = itemRoot.gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = itemRoot.GetComponent<MeshRenderer>();
        if (mr == null) mr = itemRoot.gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;

        BoxCollider bc = itemRoot.gameObject.AddComponent<BoxCollider>();
        bc.center = boxBounds.center;
        bc.size = boxBounds.size;
    }

    private struct BoxColliderBounds
    {
        public Vector3 center;
        public Vector3 size;
        public BoxColliderBounds(Vector3 c, Vector3 s) { center = c; size = s; }
    }

    // ---------- STEP 1: HOUSES & COMMERCIAL BUILDINGS ----------
    public static void UpgradeHousesAndBuildings()
    {
        Material[] palette = EnsurePbrMaterials();
        UpgradeVillageHouses(palette);
        UpgradeTownBuildings(palette);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Stage7A] Houses & Commercial Buildings upgraded cleanly.");
    }

    private static void UpgradeVillageHouses(Material[] palette)
    {
        // Build 4 distinct house architectural mesh variants
        var variants = new (Mesh mesh, Material[] mats, BoxColliderBounds col)[4];
        for (int v = 0; v < 4; v++)
        {
            var b = new MultiMatMeshBuilder();
            float w = v == 2 ? 4.2f : (v == 3 ? 4.0f : 3.7f);
            float d = v == 1 ? 3.5f : 3.3f;
            float wallH = v == 3 ? 3.1f : 2.75f;
            float roofH = v == 3 ? 1.45f : 1.25f;
            MatSlot wallSlot = (v == 0 || v == 2) ? MatSlot.Brick : MatSlot.Plaster;
            MatSlot roofSlot = (v == 0 || v == 2) ? MatSlot.RoofClay : MatSlot.RoofSlate;

            // Stone plinth foundation
            b.AddBox(MatSlot.Concrete, new Vector3(0f, 0.14f, 0f), new Vector3(w + 0.16f, 0.28f, d + 0.16f), 0.4f);
            // Main body
            b.AddBox(wallSlot, new Vector3(0f, 0.28f + wallH * 0.5f, 0f), new Vector3(w, wallH, d), 0.42f);
            // Corner timber/stone trim accents
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.AddBox(MatSlot.Wood, new Vector3(sx * (w * 0.49f), 0.28f + wallH * 0.5f, sz * (d * 0.49f)), new Vector3(0.14f, wallH, 0.14f), 0.5f);

            // Roof
            if (v == 3)
                b.AddHipRoof(roofSlot, Vector3.zero, w, d, 0.28f + wallH, roofH, 0.30f, 0.45f);
            else
                b.AddGableRoof(roofSlot, wallSlot, Vector3.zero, w, d, 0.28f + wallH, roofH, 0.30f, 0.45f);

            // Chimney
            float chX = v % 2 == 0 ? w * 0.28f : -w * 0.28f;
            b.AddBox(MatSlot.Brick, new Vector3(chX, 0.28f + wallH + roofH * 0.55f, -d * 0.18f), new Vector3(0.52f, 1.35f, 0.52f), 0.5f);
            b.AddBox(MatSlot.Concrete, new Vector3(chX, 0.28f + wallH + roofH * 0.55f + 0.70f, -d * 0.18f), new Vector3(0.62f, 0.10f, 0.62f), 0.5f);

            // Front porch overhang & steps + paneled wooden front door
            float fz = d * 0.5f;
            b.AddPaneledDoor(MatSlot.Wood, MatSlot.Wood, new Vector3(0f, 0.28f, fz), Vector3.forward, 0.90f, 1.85f);
            b.AddBox(MatSlot.Concrete, new Vector3(0f, 0.12f, fz + 0.34f), new Vector3(1.55f, 0.24f, 0.68f), 0.5f);
            b.AddGableRoof(roofSlot, MatSlot.Wood, new Vector3(0f, 0f, fz + 0.35f), 1.50f, 0.72f, 2.25f, 0.48f, 0.12f, 0.5f);
            b.AddBox(MatSlot.Wood, new Vector3(-0.66f, 1.24f, fz + 0.62f), new Vector3(0.11f, 2.02f, 0.11f), 0.5f);
            b.AddBox(MatSlot.Wood, new Vector3(0.66f, 1.24f, fz + 0.62f), new Vector3(0.11f, 2.02f, 0.11f), 0.5f);

            // Front & side framed windows
            b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(-w * 0.30f, 1.48f, fz), Vector3.forward, 0.68f, 0.88f);
            b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(w * 0.30f, 1.48f, fz), Vector3.forward, 0.68f, 0.88f);
            b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(-w * 0.30f, 1.48f, -fz), Vector3.back, 0.68f, 0.88f);
            b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(w * 0.30f, 1.48f, -fz), Vector3.back, 0.68f, 0.88f);
            b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(w * 0.5f, 1.48f, 0f), Vector3.right, 0.75f, 0.85f);
            b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(-w * 0.5f, 1.48f, 0f), Vector3.left, 0.75f, 0.85f);

            // Variation extras (side wing for L-Shape or front roof dormer)
            if (v == 1) // Dormer window
            {
                b.AddBox(wallSlot, new Vector3(0f, 0.28f + wallH + 0.45f, fz * 0.45f), new Vector3(1.1f, 0.85f, 0.9f), 0.5f);
                b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(0f, 0.28f + wallH + 0.45f, fz * 0.45f + 0.45f), Vector3.forward, 0.60f, 0.55f);
                b.AddGableRoof(roofSlot, MatSlot.Wood, new Vector3(0f, 0f, fz * 0.45f), 1.15f, 0.95f, 0.28f + wallH + 0.85f, 0.35f, 0.12f, 0.5f);
            }
            else if (v == 2) // Side garage wing
            {
                b.AddBox(wallSlot, new Vector3(w * 0.5f + 1.05f, 1.25f, -0.1f), new Vector3(2.1f, 2.2f, 2.5f), 0.45f);
                b.AddGableRoof(roofSlot, wallSlot, new Vector3(w * 0.5f + 1.05f, 0f, -0.1f), 2.1f, 2.5f, 2.35f, 0.75f, 0.18f, 0.45f);
                b.AddBox(MatSlot.Wood, new Vector3(w * 0.5f + 1.05f, 1.05f, 1.16f), new Vector3(1.5f, 1.75f, 0.08f), 0.5f);
            }

            var built = b.Build($"L3_House_Var{v}", palette);
            Mesh asset = SaveOrUpdateMeshAsset(built.mesh, $"L3_House_Var{v}");
            variants[v] = (asset, built.materials, new BoxColliderBounds(new Vector3(0f, 2.0f, 0f), new Vector3(w + 0.4f, 4.1f, d + 0.6f)));
        }

        string prefabPath = $"{Level3PrefabsDir}/Level3_VillageHouses.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform house = root.transform.GetChild(i);
                int varIdx = i % variants.Length;
                ReplaceChildWithCombinedMesh(house, variants[varIdx].mesh, variants[varIdx].mats, variants[varIdx].col);
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void UpgradeTownBuildings(Material[] palette)
    {
        // Build 3 distinct realistic Commercial Building variants matching 4.6x4.2m footprints, heights 7.5m - 10.5m
        var variants = new (Mesh mesh, Material[] mats, BoxColliderBounds col)[3];
        for (int v = 0; v < 3; v++)
        {
            var b = new MultiMatMeshBuilder();
            float w = v == 1 ? 4.8f : 4.6f;
            float d = 4.2f;
            float totalH = v == 0 ? 7.6f : (v == 1 ? 10.2f : 8.6f);
            int floors = v == 1 ? 4 : 3;
            MatSlot facadeSlot = v == 0 ? MatSlot.Brick : (v == 1 ? MatSlot.Concrete : MatSlot.Plaster);

            // Ground podium & cornice
            b.AddBox(MatSlot.Concrete, new Vector3(0f, 0.16f, 0f), new Vector3(w + 0.25f, 0.32f, d + 0.25f), 0.35f);
            b.AddBox(facadeSlot, new Vector3(0f, totalH * 0.5f + 0.16f, 0f), new Vector3(w, totalH - 0.32f, d), 0.32f);

            // Storefront awning + glass entrance lobby
            float fz = d * 0.5f;
            b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(0f, 1.35f, fz), Vector3.forward, 1.65f, 2.25f, 0.12f);
            b.AddBox(MatSlot.Metal, new Vector3(0f, 2.75f, fz + 0.45f), new Vector3(w * 0.72f, 0.16f, 0.90f), 0.5f);
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(-w * 0.34f, 1.35f, fz), Vector3.forward, 1.0f, 1.9f, 0.10f);
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(w * 0.34f, 1.35f, fz), Vector3.forward, 1.0f, 1.9f, 0.10f);
            // Rear & side ground-floor windows so all 4 facades remain detailed from any VR angle
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(-w * 0.28f, 1.42f, -fz), Vector3.back, 0.90f, 1.65f, 0.09f);
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(w * 0.28f, 1.42f, -fz), Vector3.back, 0.90f, 1.65f, 0.09f);
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(w * 0.5f, 1.42f, 0f), Vector3.right, 1.05f, 1.65f, 0.09f);
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(-w * 0.5f, 1.42f, 0f), Vector3.left, 1.05f, 1.65f, 0.09f);

            // Upper floor architectural bands & glass bays
            float floorH = (totalH - 2.9f) / Mathf.Max(1, floors - 1);
            for (int f = 1; f < floors; f++)
            {
                float fy = 2.95f + (f - 1) * floorH + floorH * 0.48f;
                // Belt course trim
                b.AddBox(MatSlot.Concrete, new Vector3(0f, 2.9f + (f - 1) * floorH, 0f), new Vector3(w + 0.16f, 0.16f, d + 0.16f), 0.4f);

                if (v == 1) // Glass curtain-wall office tower bays
                {
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(-w * 0.24f, fy, fz), Vector3.forward, 1.45f, floorH * 0.68f, 0.08f);
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(w * 0.24f, fy, fz), Vector3.forward, 1.45f, floorH * 0.68f, 0.08f);
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(-w * 0.24f, fy, -fz), Vector3.back, 1.45f, floorH * 0.68f, 0.08f);
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(w * 0.24f, fy, -fz), Vector3.back, 1.45f, floorH * 0.68f, 0.08f);
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(w * 0.5f, fy, -d * 0.22f), Vector3.right, 1.25f, floorH * 0.68f, 0.08f);
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(w * 0.5f, fy, d * 0.22f), Vector3.right, 1.25f, floorH * 0.68f, 0.08f);
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(-w * 0.5f, fy, -d * 0.22f), Vector3.left, 1.25f, floorH * 0.68f, 0.08f);
                    b.AddFramedWindow(MatSlot.Metal, MatSlot.Glass, new Vector3(-w * 0.5f, fy, d * 0.22f), Vector3.left, 1.25f, floorH * 0.68f, 0.08f);
                }
                else // Framed multi-bay retail/civic windows on all 4 sides
                {
                    for (int bx = -1; bx <= 1; bx++)
                    {
                        b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(bx * 1.25f, fy, fz), Vector3.forward, 0.72f, floorH * 0.58f);
                        b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(bx * 1.25f, fy, -fz), Vector3.back, 0.72f, floorH * 0.58f);
                    }
                    for (int bz = -1; bz <= 1; bz += 2)
                    {
                        b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(w * 0.5f, fy, bz * 1.05f), Vector3.right, 0.85f, floorH * 0.58f);
                        b.AddFramedWindow(MatSlot.Wood, MatSlot.Glass, new Vector3(-w * 0.5f, fy, bz * 1.05f), Vector3.left, 0.85f, floorH * 0.58f);
                    }
                }
            }

            // Roof cornice & penthouse/mansard cap
            b.AddBox(MatSlot.Concrete, new Vector3(0f, totalH + 0.14f, 0f), new Vector3(w + 0.36f, 0.32f, d + 0.36f), 0.35f);
            if (v == 2)
                b.AddHipRoof(MatSlot.RoofSlate, Vector3.zero, w, d, totalH + 0.28f, 1.35f, 0.18f, 0.42f);
            else
            {
                b.AddBox(MatSlot.RoofSlate, new Vector3(0f, totalH + 0.32f, 0f), new Vector3(w - 0.15f, 0.14f, d - 0.15f), 0.4f);
                b.AddBox(MatSlot.Metal, new Vector3(w * 0.18f, totalH + 0.75f, -d * 0.15f), new Vector3(1.35f, 0.75f, 1.15f), 0.45f);
            }

            var built = b.Build($"L3_Commercial_Var{v}", palette);
            Mesh asset = SaveOrUpdateMeshAsset(built.mesh, $"L3_Commercial_Var{v}");
            variants[v] = (asset, built.materials, new BoxColliderBounds(new Vector3(0f, totalH * 0.5f, 0f), new Vector3(w + 0.3f, totalH + 0.6f, d + 0.3f)));
        }

        string prefabPath = $"{Level3PrefabsDir}/Level3_TownBuildings.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform bldg = root.transform.GetChild(i);
                int varIdx = i % variants.Length;
                ReplaceChildWithCombinedMesh(bldg, variants[varIdx].mesh, variants[varIdx].mats, variants[varIdx].col);
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ---------- STEP 2: FACTORIES & INDUSTRIES ----------
    public static void UpgradeIndustries()
    {
        Material[] palette = EnsurePbrMaterials();
        var variants = new (Mesh mesh, Material[] mats, BoxColliderBounds col)[2];

        for (int v = 0; v < 2; v++)
        {
            var b = new MultiMatMeshBuilder();
            float w = 6.2f, d = 4.6f, hallH = 3.8f;

            // Concrete plinth & brick lower masonry apron
            b.AddBox(MatSlot.Concrete, new Vector3(0f, 0.16f, 0f), new Vector3(w + 0.24f, 0.32f, d + 0.24f), 0.35f);
            b.AddBox(MatSlot.Brick, new Vector3(0f, 0.92f, 0f), new Vector3(w, 1.20f, d), 0.4f);
            // Corrugated steel upper walls
            b.AddBox(MatSlot.Metal, new Vector3(0f, 2.72f, 0f), new Vector3(w, 2.40f, d), 0.42f);

            // Structural steel pilasters along sides
            for (int sx = -2; sx <= 2; sx++)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.AddBox(MatSlot.Concrete, new Vector3(sx * 1.4f, 2.0f, sz * (d * 0.5f + 0.04f)), new Vector3(0.22f, 3.65f, 0.16f), 0.5f);

            if (v == 0) // 3-bay North-light Sawtooth Manufacturing Roof + Twin Smokestacks
            {
                float bayW = w / 3f;
                float y0 = 3.90f;
                float yPeak = y0 + 0.92f;
                for (int bay = 0; bay < 3; bay++)
                {
                    float x0 = -w * 0.5f + bay * bayW;
                    float x1 = x0 + bayW;
                    Vector3 s1 = new Vector3(x0, y0, -d * 0.5f - 0.12f);
                    Vector3 s2 = new Vector3(x0, y0, d * 0.5f + 0.12f);
                    Vector3 t1 = new Vector3(x1 - 0.04f, yPeak, -d * 0.5f - 0.12f);
                    Vector3 t2 = new Vector3(x1 - 0.04f, yPeak, d * 0.5f + 0.12f);
                    Vector3 g1 = new Vector3(x1 - 0.04f, y0, -d * 0.5f - 0.02f);
                    Vector3 g2 = new Vector3(x1 - 0.04f, y0, d * 0.5f + 0.02f);
                    b.AddQuad(MatSlot.Metal, s1, s2, t2, t1, new Vector3(-(yPeak - y0), bayW, 0f), 0.42f);
                    b.AddQuad(MatSlot.Glass, t1, t2, g2, g1, Vector3.right, 0.42f);
                    b.AddBox(MatSlot.Concrete, new Vector3(x1 - 0.04f, yPeak + 0.03f, 0f), new Vector3(0.10f, 0.08f, d + 0.24f), 0.5f);
                    b.AddTri(MatSlot.Metal, new Vector3(x0, y0, d * 0.5f), new Vector3(x1, y0, d * 0.5f), new Vector3(x1 - 0.04f, yPeak, d * 0.5f), Vector3.forward, 0.42f);
                    b.AddTri(MatSlot.Metal, new Vector3(x1, y0, -d * 0.5f), new Vector3(x0, y0, -d * 0.5f), new Vector3(x1 - 0.04f, yPeak, -d * 0.5f), Vector3.back, 0.42f);
                }

                // Tall brick + steel tapered chimneys
                b.AddCylinder(MatSlot.Brick, new Vector3(2.1f, 0.32f, -1.4f), 0.52f, 5.8f, 12, 0.35f, 0.72f);
                b.AddCylinder(MatSlot.Metal, new Vector3(2.1f, 6.12f, -1.4f), 0.40f, 0.35f, 12, 0.4f, 1.08f);
                b.AddCylinder(MatSlot.Brick, new Vector3(-2.1f, 0.32f, -1.4f), 0.44f, 4.9f, 12, 0.35f, 0.74f);
                b.AddCylinder(MatSlot.Metal, new Vector3(-2.1f, 5.22f, -1.4f), 0.35f, 0.30f, 12, 0.4f, 1.08f);
            }
            else // Pitched industrial steel warehouse + twin external storage silos
            {
                b.AddGableRoof(MatSlot.Metal, MatSlot.Metal, Vector3.zero, w, d, 3.85f, 1.15f, 0.25f, 0.42f);
                b.AddCylinder(MatSlot.Metal, new Vector3(-w * 0.5f - 0.85f, 0.32f, -0.8f), 0.75f, 3.6f, 12, 0.35f, 0.96f);
                b.AddCylinder(MatSlot.Metal, new Vector3(-w * 0.5f - 0.85f, 0.32f, 0.9f), 0.75f, 3.6f, 12, 0.35f, 0.96f);
                b.AddBox(MatSlot.Concrete, new Vector3(-w * 0.5f - 0.85f, 0.16f, 0.05f), new Vector3(1.8f, 0.32f, 3.5f), 0.4f);
                b.AddCylinder(MatSlot.Brick, new Vector3(2.2f, 0.32f, -1.3f), 0.46f, 5.3f, 12, 0.35f, 0.75f);
            }

            // Front loading dock bay + roll-up metal shutters + windows
            float fz = d * 0.5f;
            b.AddBox(MatSlot.Concrete, new Vector3(0f, 0.45f, fz + 0.55f), new Vector3(3.2f, 0.90f, 1.1f), 0.45f);
            b.AddBox(MatSlot.Metal, new Vector3(-0.75f, 1.65f, fz + 0.05f), new Vector3(1.15f, 1.65f, 0.10f), 0.5f);
            b.AddBox(MatSlot.Metal, new Vector3(0.75f, 1.65f, fz + 0.05f), new Vector3(1.15f, 1.65f, 0.10f), 0.5f);
            b.AddBox(MatSlot.Metal, new Vector3(0f, 2.75f, fz + 0.55f), new Vector3(3.4f, 0.15f, 1.15f), 0.5f);
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(-2.25f, 2.55f, fz), Vector3.forward, 0.95f, 0.95f);
            b.AddFramedWindow(MatSlot.Concrete, MatSlot.Glass, new Vector3(2.25f, 2.55f, fz), Vector3.forward, 0.95f, 0.95f);

            var built = b.Build($"L3_Factory_Var{v}", palette);
            Mesh asset = SaveOrUpdateMeshAsset(built.mesh, $"L3_Factory_Var{v}");
            variants[v] = (asset, built.materials, new BoxColliderBounds(new Vector3(0f, 2.6f, 0f), new Vector3(w + 1.8f, 5.2f, d + 1.2f)));
        }

        string prefabPath = $"{Level3PrefabsDir}/Level3_WorkshopIndustry.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform fac = root.transform.GetChild(i);
                int varIdx = i % variants.Length;
                ReplaceChildWithCombinedMesh(fac, variants[varIdx].mesh, variants[varIdx].mats, variants[varIdx].col);
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Stage7A] Industries & Factories upgraded cleanly.");
    }

    // ---------- STEP 3: ROADS & BRIDGES ----------
    public static void UpgradeRoadsAndBridge()
    {
        Material[] palette = EnsurePbrMaterials();
        UpgradeRoadNetwork(palette);
        UpgradeRiverBridge(palette);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Stage7A] Roads & River Bridge upgraded cleanly.");
    }

    private static void UpgradeRoadNetwork(Material[] palette)
    {
        string prefabPath = $"{Level3PrefabsDir}/Level3_RoadNetwork.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var meshCache = new Dictionary<string, (Mesh mesh, Material[] mats, Vector3 size)>();

            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform tile = root.transform.GetChild(i);
                // Read exact existing road slab width/length and centerLine size from existing primitive children
                float rw = 2.6f, rl = 8.86f, stripeW = 0.16f, stripeL = 5.0f;
                Transform asph = tile.Find("Asphalt");
                Transform line = tile.Find("CenterLine");
                if (asph != null)
                {
                    rw = asph.localScale.x;
                    rl = asph.localScale.z;
                }
                if (line != null)
                {
                    stripeW = Mathf.Max(0.10f, line.localScale.x);
                    stripeL = Mathf.Max(0.5f, line.localScale.z);
                }

                string key = $"{rw:F2}x{rl:F2}_{stripeW:F2}x{stripeL:F2}";
                if (!meshCache.TryGetValue(key, out var cached))
                {
                    var b = new MultiMatMeshBuilder();
                    // Beveled asphalt road surface with slight seam overlap (+0.10m) so adjacent tiles merge cleanly
                    float overlapL = rl + 0.10f;
                    b.AddBox(MatSlot.Asphalt, new Vector3(0f, 0.055f, 0f), new Vector3(rw, 0.13f, overlapL), 0.35f);
                    // Concrete curbs on left/right shoulders
                    float curbW = 0.18f;
                    b.AddBox(MatSlot.Concrete, new Vector3(-rw * 0.5f - curbW * 0.4f, 0.075f, 0f), new Vector3(curbW, 0.17f, overlapL), 0.45f);
                    b.AddBox(MatSlot.Concrete, new Vector3(rw * 0.5f + curbW * 0.4f, 0.075f, 0f), new Vector3(curbW, 0.17f, overlapL), 0.45f);

                    // Continuous painted shoulder edge lines + dashed yellow center markings (no mid-block seam crosswalk clutter)
                    float lineY = 0.126f;
                    b.AddBox(MatSlot.Markings, new Vector3(-rw * 0.5f + 0.14f, lineY, 0f), new Vector3(0.07f, 0.01f, Mathf.Max(0.5f, rl - 0.10f)), 0.5f);
                    b.AddBox(MatSlot.Markings, new Vector3(rw * 0.5f - 0.14f, lineY, 0f), new Vector3(0.07f, 0.01f, Mathf.Max(0.5f, rl - 0.10f)), 0.5f);

                    float usableL = Mathf.Max(1.0f, rl - 0.4f);
                    int dashes = Mathf.Max(1, Mathf.FloorToInt(usableL / 2.4f));
                    float stepZ = usableL / dashes;
                    for (int dIdx = 0; dIdx < dashes; dIdx++)
                    {
                        float dz = -usableL * 0.5f + (dIdx + 0.5f) * stepZ;
                        b.AddBox(MatSlot.Markings, new Vector3(0f, lineY, dz), new Vector3(stripeW, 0.012f, Mathf.Min(1.25f, stepZ * 0.56f)), 0.5f);
                    }

                    string meshName = $"L3_RoadTile_{key.Replace('.', '_')}";
                    var built = b.Build(meshName, palette);
                    Mesh asset = SaveOrUpdateMeshAsset(built.mesh, meshName);
                    cached = (asset, built.materials, new Vector3(rw + curbW * 2f, 0.18f, rl));
                    meshCache[key] = cached;
                }

                ReplaceChildWithCombinedMesh(tile, cached.mesh, cached.mats, new BoxColliderBounds(new Vector3(0f, 0.08f, 0f), cached.size));
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void UpgradeRiverBridge(Material[] palette)
    {
        var b = new MultiMatMeshBuilder();
        float deckW = 2.9f, spanL = 10.6f, deckY = 0.52f;

        // Arched concrete roadway deck + asphalt surface + yellow center stripe
        b.AddBox(MatSlot.Concrete, new Vector3(0f, deckY - 0.14f, 0f), new Vector3(deckW, 0.28f, spanL), 0.38f);
        b.AddBox(MatSlot.Asphalt, new Vector3(0f, deckY + 0.02f, 0f), new Vector3(deckW - 0.52f, 0.08f, spanL + 0.04f), 0.38f);
        b.AddBox(MatSlot.Markings, new Vector3(0f, deckY + 0.065f, 0f), new Vector3(0.14f, 0.012f, spanL - 0.4f), 0.5f);

        // Timber/stone raised side walkways
        b.AddBox(MatSlot.Wood, new Vector3(-(deckW - 0.34f) * 0.5f, deckY + 0.06f, 0f), new Vector3(0.32f, 0.14f, spanL), 0.45f);
        b.AddBox(MatSlot.Wood, new Vector3((deckW - 0.34f) * 0.5f, deckY + 0.06f, 0f), new Vector3(0.32f, 0.14f, spanL), 0.45f);

        // North & South sloped entry ramps
        for (int endSign = -1; endSign <= 1; endSign += 2)
        {
            float zA = endSign * (spanL * 0.5f);
            float zB = endSign * (spanL * 0.5f + 2.1f);
            float hw = (deckW - 0.2f) * 0.5f;
            Vector3 topL = new Vector3(-hw, deckY + 0.05f, zA);
            Vector3 topR = new Vector3(hw, deckY + 0.05f, zA);
            Vector3 botL = new Vector3(-hw, 0.05f, zB);
            Vector3 botR = new Vector3(hw, 0.05f, zB);
            b.AddQuad(MatSlot.Asphalt, topL, topR, botR, botL, Vector3.up, 0.38f);
            b.AddQuad(MatSlot.Concrete, botL, botR, botR - Vector3.up * 0.2f, botL - Vector3.up * 0.2f, Vector3.up, 0.38f);
        }

        // Twin brick/stone masonry support piers anchored into riverbed
        for (int pz = -1; pz <= 1; pz += 2)
        {
            float pierZ = pz * 3.6f;
            b.AddBox(MatSlot.Brick, new Vector3(0f, -0.35f, pierZ), new Vector3(deckW + 0.25f, 1.55f, 0.95f), 0.4f);
            b.AddBox(MatSlot.Concrete, new Vector3(0f, 0.32f, pierZ), new Vector3(deckW + 0.42f, 0.22f, 1.15f), 0.4f);
            // Cutwater buttresses
            b.AddBox(MatSlot.Concrete, new Vector3(-(deckW * 0.5f + 0.18f), -0.30f, pierZ), new Vector3(0.38f, 1.35f, 0.72f), 0.45f);
            b.AddBox(MatSlot.Concrete, new Vector3(deckW * 0.5f + 0.18f, -0.30f, pierZ), new Vector3(0.38f, 1.35f, 0.72f), 0.45f);
        }

        // Vertical steel stanchions + top/mid horizontal guardrails on both sides
        float railX = deckW * 0.5f - 0.12f;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            float rx = sx * railX;
            b.AddBox(MatSlot.Metal, new Vector3(rx, deckY + 0.66f, 0f), new Vector3(0.10f, 0.08f, spanL + 0.1f), 0.5f);
            b.AddBox(MatSlot.Metal, new Vector3(rx, deckY + 0.38f, 0f), new Vector3(0.07f, 0.06f, spanL + 0.1f), 0.5f);
            for (int p = 0; p <= 6; p++)
            {
                float rz = -spanL * 0.48f + (p / 6f) * (spanL * 0.96f);
                b.AddBox(MatSlot.Metal, new Vector3(rx, deckY + 0.36f, rz), new Vector3(0.10f, 0.66f, 0.10f), 0.5f);
            }
        }

        var built = b.Build("L3_RiverBridge", palette);
        Mesh asset = SaveOrUpdateMeshAsset(built.mesh, "L3_RiverBridge");

        string prefabPath = $"{Level3PrefabsDir}/Level3_RiverBridge.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            for (int i = root.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            GameObject bridgeVis = new GameObject("BridgeStructure");
            bridgeVis.transform.SetParent(root.transform, false);
            ReplaceChildWithCombinedMesh(bridgeVis.transform, asset, built.materials, new BoxColliderBounds(new Vector3(0f, 0.35f, 0f), new Vector3(deckW, 1.3f, spanL + 3.6f)));
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ---------- PLAYERRPREFS PROTECTION ----------
    private static void SnapshotPlayerPrefs()
    {
        EditorPrefs.SetInt(SessionKey + "_PP_CU", PlayerPrefs.GetInt("CreationUnlockedLevel", -999));
        EditorPrefs.SetInt(SessionKey + "_PP_DU", PlayerPrefs.GetInt("DestroyerUnlockedLevel", -999));
        EditorPrefs.SetInt(SessionKey + "_PP_CM", PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999));
        EditorPrefs.SetInt(SessionKey + "_PP_DM", PlayerPrefs.GetInt("DestroyerCompletedLevelsMask", -999));
    }

    private static void RestorePlayerPrefs()
    {
        RestoreKey("CreationUnlockedLevel", SessionKey + "_PP_CU");
        RestoreKey("DestroyerUnlockedLevel", SessionKey + "_PP_DU");
        RestoreKey("CreationCompletedLevelsMask", SessionKey + "_PP_CM");
        RestoreKey("DestroyerCompletedLevelsMask", SessionKey + "_PP_DM");
        PlayerPrefs.Save();
    }

    private static void RestoreKey(string ppKey, string epKey)
    {
        if (!EditorPrefs.HasKey(epKey)) return;
        int val = EditorPrefs.GetInt(epKey, -999);
        EditorPrefs.DeleteKey(epKey);
        if (val == -999) PlayerPrefs.DeleteKey(ppKey);
        else PlayerPrefs.SetInt(ppKey, val);
    }
}
#endif
