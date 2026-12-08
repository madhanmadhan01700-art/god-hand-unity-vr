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
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// GOD HAND 2.0 — Stage 7B: Creation Level 2 Realistic Humans & Fauna Upgrader + Validator.
/// Upgrades Human, Dog, Cat, Cow, Goat, Bird, and Fish prefabs (preserving prefab GUIDs),
/// configures Android ASTC_6x6 512x512 textures & GPU instancing, and verifies all 7 categories
/// in Play Mode without touching Level 1, Level 3, Level 4, Destroyer Mode, or save data.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage7BFaunaUpgrader
{
    private const string CmdPath = "Library/GOD_HAND_STAGE7B_CMD.txt";
    private const string BeforeReportPath = "Library/GOD_HAND_STAGE7B_BEFORE_REPORT.txt";
    private const string AfterReportPath = "Library/GOD_HAND_STAGE7B_REPORT.txt";
    private const string ScreenshotDir = @"C:\Users\AD Lab\.gemini\antigravity\brain\fad146e4-023d-4f4b-bc86-6feb4375c529\scratch";
    private const string L2ScenePath = "Assets/Scenes/CreationLevel2.unity";
    private const string CreatureDir = "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels";
    private const string GenMatDir = "Assets/GODHAND_Assets/CreationLevel2/Generated/Materials";
    private const string RootGenDir = "Assets/GOD_HAND/Level2";
    private const string TexDir = RootGenDir + "/Textures";
    private const string MatDir = RootGenDir + "/Materials";
    private const string MeshDir = RootGenDir + "/Meshes";
    private const string SessionKey = "GODHAND_STAGE7B_PLAY_STATE";

    private sealed class SkinnedSubMeshBuilder
    {
        private readonly List<Vector3> _verts = new List<Vector3>();
        private readonly List<Vector3> _norms = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<BoneWeight> _weights = new List<BoneWeight>();
        private readonly Dictionary<int, List<int>> _trisBySub = new Dictionary<int, List<int>>();
        private readonly List<int> _subOrder = new List<int>();
        private readonly List<Transform> _bones = new List<Transform>();

        public int AddBone(Transform t)
        {
            int idx = _bones.Count;
            _bones.Add(t);
            return idx;
        }

        private List<int> GetBucket(int sub)
        {
            if (!_trisBySub.TryGetValue(sub, out var list))
            {
                list = new List<int>();
                _trisBySub[sub] = list;
                _subOrder.Add(sub);
            }
            return list;
        }

        public void AddBoxBone(int sub, int boneIdx, Vector3 centerWorld, Vector3 size, float uvScale = 1.2f, Vector3 taperTopXZ = default, Vector3 rotDeg = default)
        {
            if (taperTopXZ == default) taperTopXZ = Vector3.one;
            Quaternion q = rotDeg != Vector3.zero ? Quaternion.Euler(rotDeg) : Quaternion.identity;
            Vector3 h = size * 0.5f;

            Vector3 P(float x, float y, float z)
            {
                float tx = y > 0 ? taperTopXZ.x : 1f;
                float tz = y > 0 ? taperTopXZ.z : 1f;
                return centerWorld + q * new Vector3(x * h.x * tx, y * h.y, z * h.z * tz);
            }
            Vector3 D(Vector3 d) => q * d;

            AddQuad(sub, boneIdx, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), D(Vector3.forward), uvScale);
            AddQuad(sub, boneIdx, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), D(Vector3.back), uvScale);
            AddQuad(sub, boneIdx, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), D(Vector3.right), uvScale);
            AddQuad(sub, boneIdx, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), D(Vector3.left), uvScale);
            AddQuad(sub, boneIdx, P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), D(Vector3.up), uvScale);
            AddQuad(sub, boneIdx, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), D(Vector3.down), uvScale);
        }

        public void AddTaperedLimb(int sub, int topBone, int botBone, Vector3 topCenter, Vector3 botCenter, float topR, float botR, int sides = 8, float uvScale = 1.4f, float zStretch = 1f)
        {
            Vector3 axis = (botCenter - topCenter);
            if (axis.sqrMagnitude < 1e-6f) return;
            Vector3 dir = axis.normalized;
            Vector3 side = Mathf.Abs(Vector3.Dot(dir, Vector3.right)) < 0.9f
                ? Vector3.Cross(dir, Vector3.right).normalized
                : Vector3.Cross(dir, Vector3.forward).normalized;
            Vector3 fwd = Vector3.Cross(side, dir).normalized;

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = side * Mathf.Cos(a0) + fwd * (Mathf.Sin(a0) * zStretch);
                Vector3 d1 = side * Mathf.Cos(a1) + fwd * (Mathf.Sin(a1) * zStretch);

                Vector3 t0 = topCenter + d0 * topR;
                Vector3 t1 = topCenter + d1 * topR;
                Vector3 b0 = botCenter + d0 * botR;
                Vector3 b1 = botCenter + d1 * botR;
                Vector3 outN = (d0 + d1) * 0.5f;

                AddQuadSplitBone(sub, topBone, botBone, b0, b1, t1, t0, outN, uvScale);
                AddTriBone(sub, topBone, topCenter, t1, t0, -dir, uvScale);
                AddTriBone(sub, botBone, botCenter, b0, b1, dir, uvScale);
            }
        }

        public void AddLoftedProfile(int sub, int[] ringBones, Vector3[] centers, Vector2[] radiiXZ, int sides = 10, float uvScale = 1.4f, bool capEnds = true)
        {
            if (centers.Length < 2 || centers.Length != radiiXZ.Length || centers.Length != ringBones.Length) return;
            Vector3[][] rings = new Vector3[centers.Length][];
            // Single consistent lateral reference prevents ring-to-ring twist/flip artifacts
            Vector3 globalDir = (centers[centers.Length - 1] - centers[0]).normalized;
            Vector3 refRight = Mathf.Abs(Vector3.Dot(globalDir, Vector3.right)) < 0.85f ? Vector3.right : Vector3.forward;

            for (int r = 0; r < centers.Length; r++)
            {
                rings[r] = new Vector3[sides];
                Vector3 tang = r == 0 ? (centers[1] - centers[0]).normalized :
                    (r == centers.Length - 1 ? (centers[r] - centers[r - 1]).normalized : (centers[r + 1] - centers[r - 1]).normalized);
                if (tang.sqrMagnitude < 1e-6f) tang = globalDir.sqrMagnitude > 1e-6f ? globalDir : Vector3.up;

                Vector3 upOrtho = Vector3.Cross(tang, refRight).normalized;
                Vector3 side = Vector3.Cross(upOrtho, tang).normalized;

                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    rings[r][s] = centers[r] + side * (Mathf.Cos(a) * radiiXZ[r].x) + upOrtho * (Mathf.Sin(a) * radiiXZ[r].y);
                }
            }

            for (int r = 0; r < centers.Length - 1; r++)
            {
                int bA = ringBones[r];
                int bB = ringBones[r + 1];
                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    Vector3 midOut = ((rings[r][s] - centers[r]) + (rings[r + 1][sn] - centers[r + 1])) * 0.5f;
                    AddQuadSplitBone(sub, bB, bA, rings[r][s], rings[r][sn], rings[r + 1][sn], rings[r + 1][s], midOut, uvScale);
                }
            }

            if (capEnds)
            {
                Vector3 nStart = (centers[0] - centers[1]).normalized;
                Vector3 nEnd = (centers[centers.Length - 1] - centers[centers.Length - 2]).normalized;
                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    AddTriBone(sub, ringBones[0], centers[0], rings[0][sn], rings[0][s], nStart, uvScale);
                    AddTriBone(sub, ringBones[centers.Length - 1], centers[centers.Length - 1], rings[centers.Length - 1][s], rings[centers.Length - 1][sn], nEnd, uvScale);
                }
            }
        }

        private void AddTriBone(int sub, int bone, Vector3 a, Vector3 b, Vector3 c, Vector3 outHint, float uvScale)
        {
            Vector3 cr = Vector3.Cross(b - a, c - a);
            if (cr.sqrMagnitude < 1e-9f) return;
            if (Vector3.Dot(cr, outHint) < 0f) { Vector3 t = b; b = c; c = t; cr = -cr; }
            Vector3 n = cr.normalized;
            int i0 = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c);
            _norms.Add(n); _norms.Add(n); _norms.Add(n);
            _uvs.Add(PlanarUV(a, n, uvScale)); _uvs.Add(PlanarUV(b, n, uvScale)); _uvs.Add(PlanarUV(c, n, uvScale));
            BoneWeight bw = new BoneWeight { boneIndex0 = bone, weight0 = 1f };
            _weights.Add(bw); _weights.Add(bw); _weights.Add(bw);
            var list = GetBucket(sub);
            list.Add(i0); list.Add(i0 + 1); list.Add(i0 + 2);
        }

        public void AddQuad(int sub, int bone, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outHint, float uvScale)
        {
            AddQuadSplitBone(sub, bone, bone, p0, p1, p2, p3, outHint, uvScale);
        }

        private void AddQuadSplitBone(int sub, int topBone, int botBone, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outHint, float uvScale)
        {
            Vector3 cr = Vector3.Cross(p1 - p0, p2 - p0);
            if (cr.sqrMagnitude < 1e-9f) return;
            if (Vector3.Dot(cr, outHint) < 0f) { Vector3 t = p1; p1 = p3; p3 = t; cr = -cr; }
            Vector3 n = cr.normalized;
            int idx = _verts.Count;
            _verts.Add(p0); _verts.Add(p1); _verts.Add(p2); _verts.Add(p3);
            _norms.Add(n); _norms.Add(n); _norms.Add(n); _norms.Add(n);
            _uvs.Add(PlanarUV(p0, n, uvScale)); _uvs.Add(PlanarUV(p1, n, uvScale));
            _uvs.Add(PlanarUV(p2, n, uvScale)); _uvs.Add(PlanarUV(p3, n, uvScale));

            BoneWeight bwBot = topBone == botBone
                ? new BoneWeight { boneIndex0 = botBone, weight0 = 1f }
                : new BoneWeight { boneIndex0 = botBone, weight0 = 0.72f, boneIndex1 = topBone, weight1 = 0.28f };
            BoneWeight bwTop = topBone == botBone
                ? new BoneWeight { boneIndex0 = topBone, weight0 = 1f }
                : new BoneWeight { boneIndex0 = topBone, weight0 = 0.78f, boneIndex1 = botBone, weight1 = 0.22f };

            _weights.Add(bwBot); _weights.Add(bwBot); _weights.Add(bwTop); _weights.Add(bwTop);
            var list = GetBucket(sub);
            list.Add(idx); list.Add(idx + 1); list.Add(idx + 2);
            list.Add(idx); list.Add(idx + 2); list.Add(idx + 3);
        }

        private static Vector2 PlanarUV(Vector3 p, Vector3 n, float scale)
        {
            Vector3 an = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            if (an.y >= an.x && an.y >= an.z) return new Vector2(p.x * scale, p.z * scale);
            if (an.x >= an.z) return new Vector2(p.z * scale, p.y * scale);
            return new Vector2(p.x * scale, p.y * scale);
        }

        public (Mesh mesh, int[] subSlots, Transform[] bones) Build(string meshName, Transform rootTransform)
        {
            Mesh m = new Mesh { name = meshName };
            m.SetVertices(_verts);
            m.SetNormals(_norms);
            m.SetUVs(0, _uvs);
            m.boneWeights = _weights.ToArray();

            Matrix4x4[] bindPoses = new Matrix4x4[_bones.Count];
            for (int i = 0; i < _bones.Count; i++)
                bindPoses[i] = _bones[i].worldToLocalMatrix * rootTransform.localToWorldMatrix;
            m.bindposes = bindPoses;

            m.subMeshCount = _subOrder.Count;
            for (int i = 0; i < _subOrder.Count; i++)
                m.SetTriangles(_trisBySub[_subOrder[i]], i);

            m.RecalculateTangents();
            m.RecalculateBounds();
            return (m, _subOrder.ToArray(), _bones.ToArray());
        }
    }

    private static string _playTag;
    private static int _phase;
    private static double _phaseStart;
    private static bool _triggered, _capturedInit;
    private static int _freshCount = -1;
    private static int _frames;
    private static double _fpsSum;
    private static float _minMs, _maxMs;
    private static long _drawsSum, _batchesSum, _setPassSum, _trisSum, _vertsSum;
    private static int _errCount;
    private static readonly StringBuilder _errLog = new StringBuilder();
    private static readonly Dictionary<int, Vector3> _initPos = new Dictionary<int, Vector3>();
    private static float _maxBirdHeightAboveTerrain;

    static GodHandStage7BFaunaUpgrader()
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
        _playTag = tag;
        _phase = 0;
        _phaseStart = EditorApplication.timeSinceStartup;
        _triggered = false;
        _capturedInit = false;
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
            if (!string.IsNullOrEmpty(_playTag))
            {
                _playTag = null;
                EditorPrefs.DeleteKey(SessionKey);
                RestorePlayerPrefs();
                GodHandPlayModeRestartController.EnsurePlayModeStartScene();
                if (SceneManager.GetActiveScene().path != L2ScenePath)
                    EditorSceneManager.OpenScene(L2ScenePath, OpenSceneMode.Single);
            }
        }
    }

    private static void OnUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdPath))
        {
            string cmd = File.ReadAllText(CmdPath).Trim();
            File.Delete(CmdPath);
            Debug.Log("[Stage7B] Executing command: " + cmd);
            switch (cmd)
            {
                case "CAPTURE_CL2_BEFORE": StartPlayVerify("BEFORE"); break;
                case "UPGRADE_STAGE7B": UpgradeAllLevel2Creatures(); break;
                case "CAPTURE_CL2_AFTER": StartPlayVerify("AFTER"); break;
            }
        }

        if (!EditorApplication.isPlaying || string.IsNullOrEmpty(_playTag))
            return;

        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        switch (_phase)
        {
            case 0:
                if (now - _phaseStart < 0.5d) return;
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel2");
                _phase = 1;
                _phaseStart = now;
                break;

            case 1:
                if (active.name != "CreationLevel2" || now - _phaseStart < 1.0d) return;
                if (!_triggered)
                {
                    _triggered = true;
                    _freshCount = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                    TriggerAllLevel2Seeds();
                }
                _phase = 2;
                _phaseStart = now;
                _capturedInit = false;
                break;

            case 2:
                if (now - _phaseStart < 0.5d) return;
                if (!_capturedInit)
                {
                    var curLives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    if (curLives.Length < 80 && (now - _phaseStart) < 5.0d) return;

                    _capturedInit = true;
                    Time.timeScale = 1f;
                    _initPos.Clear();
                    foreach (var l in curLives)
                        _initPos[l.GetInstanceID()] = l.transform.position;
                    _maxBirdHeightAboveTerrain = 0f;
                    _frames = 0; _fpsSum = 0d; _minMs = float.MaxValue; _maxMs = 0f;
                    _drawsSum = _batchesSum = _setPassSum = _trisSum = _vertsSum = 0;
                    _phase = 3;
                    _phaseStart = now;
                }
                break;

            case 3:
                SamplePerf();
                TrackBirdHeights();
                if (now - _phaseStart >= 3.2d && _frames >= 90)
                {
                    CaptureScreenshots(_playTag);
                    FinishPlayVerify();
                }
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

        _playTag = tag;
        _phase = 0;
        _triggered = false;
        _capturedInit = false;
        _freshCount = -1;
        _errCount = 0;
        _errLog.Clear();
        EditorPrefs.SetString(SessionKey, tag);
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
        EditorApplication.isPlaying = true;
    }

    private static void TriggerAllLevel2Seeds()
    {
        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 1);
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
        var sockets = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tokens = UnityEngine.Object.FindObjectsByType<CreationLevel2Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        FieldInfo grabbedField = typeof(CreationLevel2Token).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        foreach (var s in sockets)
        {
            var tok = tokens.FirstOrDefault(t => t != null && t.Kind == s.RequiredKind);
            if (tok != null && ctrl != null)
            {
                grabbedField?.SetValue(tok, true);
                ctrl.TryAcceptToken(tok, s);
            }
        }
    }

    private static void TrackBirdHeights()
    {
        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider tc = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        if (tc == null) return;
        foreach (var l in UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!l.name.Contains("Bird")) continue;
            if (tc.Raycast(new Ray(new Vector3(l.transform.position.x, 80f, l.transform.position.z), Vector3.down), out RaycastHit hit, 140f))
            {
                float h = l.transform.position.y - hit.point.y;
                if (h > _maxBirdHeightAboveTerrain) _maxBirdHeightAboveTerrain = h;
            }
        }
    }

    private static void FinishPlayVerify()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
        var lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int cats = 0;
        foreach (CreationCreatureKind k in Enum.GetValues(typeof(CreationCreatureKind)))
            if (ctrl != null && ctrl.GetPlacedCount(k) > 0) cats++;

        int moved = 0, birdsMoved = 0, birdsTotal = 0, fishMoved = 0, fishTotal = 0, landMoved = 0, landTotal = 0;
        foreach (var l in lives)
        {
            bool m = _initPos.TryGetValue(l.GetInstanceID(), out Vector3 p0) && Vector3.Distance(p0, l.transform.position) > 0.04f;
            if (m) moved++;
            if (l.name.Contains("Bird")) { birdsTotal++; if (m) birdsMoved++; }
            else if (l.name.Contains("Fish")) { fishTotal++; if (m) fishMoved++; }
            else { landTotal++; if (m) landMoved++; }
        }

        double avgFps = _frames > 0 ? _fpsSum / _frames : 0d;
        double avgMs = avgFps > 0d ? 1000.0 / avgFps : 0d;
        var popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
        FieldInfo rootField = typeof(LevelCompletionPopup).GetField("popupRoot", BindingFlags.Instance | BindingFlags.NonPublic);
        GameObject popRoot = popup != null ? rootField?.GetValue(popup) as GameObject : null;

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"=== STAGE 7B PLAY MODE REPORT ({_playTag}) ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine($"FreshCreaturesBeforeSeeds={_freshCount} | Categories={cats}/7 | LiveCreatures={lives.Length}");
        sb.AppendLine($"Movement: TotalMoved={moved}/{lives.Length} | LandMoved={landMoved}/{landTotal} | BirdsMoved={birdsMoved}/{birdsTotal} (MaxFlightAGL={_maxBirdHeightAboveTerrain:F2}m) | FishMoved={fishMoved}/{fishTotal}");
        sb.AppendLine($"CompletionPopupOpen={(popRoot != null && popRoot.activeInHierarchy)} | UnlockedL3={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 3)}");
        sb.AppendLine($"90+ Frame Perf ({_frames}f): AvgFPS={avgFps:F1} | AvgFrameTimeMs={avgMs:F2} | MinMs={_minMs:F2} | MaxMs={_maxMs:F2}");
        sb.AppendLine($"Rendering: AvgDrawCalls={_drawsSum / (double)_frames:F1} | AvgBatches={_batchesSum / (double)_frames:F1} | AvgSetPass={_setPassSum / (double)_frames:F1} | AvgTris={_trisSum / (double)_frames:F0} | AvgVerts={_vertsSum / (double)_frames:F0}");
        sb.AppendLine($"RuntimeErrors: {_errCount}");
        if (_errLog.Length > 0) sb.AppendLine(_errLog.ToString());

        string path = _playTag == "BEFORE" ? BeforeReportPath : AfterReportPath;
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage7B] {_playTag} report written -> {path}");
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

    private static void CaptureScreenshots(string tag)
    {
        Directory.CreateDirectory(ScreenshotDir);
        GameObject camObj = new GameObject("Stage7B_CaptureCam");
        Camera cam = camObj.AddComponent<Camera>();
        cam.fieldOfView = 50f;
        cam.nearClipPlane = 0.15f;
        cam.farClipPlane = 400f;
        cam.clearFlags = CameraClearFlags.Skybox;

        RenderTexture rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt;
        Texture2D tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);

        void ShotFirstOf(string name, string contains, Vector3 camOffset, Vector3 lookOffset)
        {
            var matches = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(c => c.name.Contains(contains)).ToArray();
            Vector3 anchor = matches.Length > 0 ? matches[0].transform.position : new Vector3(0f, 1f, 8f);
            camObj.transform.position = anchor + camOffset;
            camObj.transform.LookAt(anchor + lookOffset);
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(ScreenshotDir, $"stage7b_{tag.ToLowerInvariant()}_{name}.png"), tex.EncodeToPNG());
        }

        ShotFirstOf("humans", "Human", new Vector3(0f, 1.35f, -4.4f), new Vector3(0f, 0.7f, 0f));
        ShotFirstOf("dogs_cats", "Dog", new Vector3(1.8f, 1.15f, -3.6f), new Vector3(0.4f, 0.25f, 0f));
        ShotFirstOf("cows_goats", "Cow", new Vector3(2.8f, 1.55f, -4.8f), new Vector3(0.2f, 0.45f, 0f));
        ShotFirstOf("birds", "Bird", new Vector3(2.2f, 0.9f, -4.2f), new Vector3(0f, 0.15f, 0f));
        ShotFirstOf("fish", "Fish", new Vector3(0f, 3.2f, -3.6f), new Vector3(0f, -0.15f, 0f));

        // Overview shot covering meadow, pond, sky & creatures
        camObj.transform.position = new Vector3(-4f, 14f, -12f);
        camObj.transform.LookAt(new Vector3(4f, 1.0f, 14f));
        cam.Render();
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(ScreenshotDir, $"stage7b_{tag.ToLowerInvariant()}_overview.png"), tex.EncodeToPNG());

        RenderTexture.active = null;
        cam.targetTexture = null;
        UnityEngine.Object.Destroy(rt);
        UnityEngine.Object.Destroy(tex);
        UnityEngine.Object.Destroy(camObj);
    }

    // ==================== UPGRADE ALL 7 CREATURE CATEGORIES ====================
    public static void UpgradeAllLevel2Creatures()
    {
        Directory.CreateDirectory(RootGenDir);
        Directory.CreateDirectory(TexDir);
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(MeshDir);

        GenerateProceduralFurAndSkinTextures();
        ConfigureAllLevel2TextureAndroidOverrides();

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Material[] humanMats = BuildHumanMaterials(lit);
        Material dogMat = BuildCreatureMaterial(lit, "L2_DogCoat", "dog_fur_512.png", new Color(0.96f, 0.88f, 0.76f), 0.16f);
        Material cowMat = BuildCreatureMaterial(lit, "L2_CowHide", "cow_hide_512.png", Color.white, 0.18f);
        Material goatMat = BuildCreatureMaterial(lit, "L2_GoatCoat", "goat_fur_512.png", Color.white, 0.15f);
        Material darkHornMat = MakeSolidMat(lit, "L2_HornHoof", new Color(0.18f, 0.16f, 0.14f), 0.25f);
        Material noseDarkMat = MakeSolidMat(lit, "L2_NoseEyeDark", new Color(0.08f, 0.08f, 0.09f), 0.65f);

        UpgradeHumanPrefab(humanMats);
        UpgradeDogPrefab(dogMat, noseDarkMat);
        UpgradeCatExistingAssets(lit);
        UpgradeCowPrefab(cowMat, darkHornMat, noseDarkMat);
        UpgradeGoatPrefab(goatMat, darkHornMat, noseDarkMat);
        UpgradeBirdExistingAssets(lit);
        UpgradeFishExistingAssets(lit);

        WriteSourcesAndLicensesDoc();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Stage7B] All 7 Creation Level 2 creature categories upgraded cleanly.");
    }

    private static void GenerateProceduralFurAndSkinTextures()
    {
        // Skin texture with subtle warmth & pore micro-grain (256x256)
        WriteTex2D("human_skin_256.png", 256, 256, (u, v, n) =>
        {
            float baseR = 0.84f + (n - 0.5f) * 0.04f;
            float baseG = 0.67f + (n - 0.5f) * 0.035f;
            float baseB = 0.56f + (n - 0.5f) * 0.03f;
            return new Color(baseR, baseG, baseB, 1f);
        });

        // Human hair grain (256x256)
        WriteTex2D("human_hair_256.png", 256, 256, (u, v, n) =>
        {
            float strand = Mathf.Sin(u * 90f + n * 4f) * 0.04f;
            float g = 0.24f + strand + (n - 0.5f) * 0.05f;
            return new Color(g * 1.15f, g * 0.88f, g * 0.65f, 1f);
        });

        // Golden-brown hound coat (512x512) with back/chest/paw fur tonal shading + directional fur streaks
        WriteTex2D("dog_fur_512.png", 512, 512, (u, v, n) =>
        {
            float streak = Mathf.Sin((u * 40f + v * 12f) + n * 5f) * 0.05f;
            Color warmTan = new Color(0.72f, 0.48f, 0.26f);
            Color darkSaddle = new Color(0.32f, 0.21f, 0.13f);
            float patch = Mathf.SmoothStep(0.35f, 0.68f, Mathf.PerlinNoise(u * 4.5f + 2.1f, v * 4.5f + 1.7f));
            Color c = Color.Lerp(warmTan, darkSaddle, patch * 0.55f);
            c.r += streak + (n - 0.5f) * 0.06f;
            c.g += streak * 0.8f + (n - 0.5f) * 0.05f;
            c.b += streak * 0.6f + (n - 0.5f) * 0.04f;
            return c;
        });

        // Realistic Holstein piebald cowhide (512x512) with smooth organic large blotches
        WriteTex2D("cow_hide_512.png", 512, 512, (u, v, n) =>
        {
            float wx = u * 1.95f + Mathf.PerlinNoise(u * 2.2f + 1.1f, v * 2.2f) * 0.65f;
            float wy = v * 1.95f + Mathf.PerlinNoise(u * 2.2f, v * 2.2f + 3.4f) * 0.65f;
            float patch = Mathf.PerlinNoise(wx + 4.1f, wy + 2.7f);
            bool darkPatch = patch > 0.52f;
            Color creamWhite = new Color(0.92f, 0.90f, 0.85f);
            Color charcoalBlack = new Color(0.14f, 0.13f, 0.13f);
            Color c = darkPatch ? charcoalBlack : creamWhite;
            float hair = (n - 0.5f) * 0.045f;
            return new Color(Mathf.Clamp01(c.r + hair), Mathf.Clamp01(c.g + hair), Mathf.Clamp01(c.b + hair), 1f);
        });

        // Alpine goat coat (512x512) cream-taupe + dark dorsal variation
        WriteTex2D("goat_fur_512.png", 512, 512, (u, v, n) =>
        {
            float coarse = Mathf.Sin(v * 70f + n * 4f) * 0.045f;
            float patch = Mathf.PerlinNoise(u * 3.5f + 9.1f, v * 3.5f + 4.3f);
            Color lightCream = new Color(0.84f, 0.79f, 0.71f);
            Color alpineBrown = new Color(0.50f, 0.41f, 0.33f);
            Color c = Color.Lerp(lightCream, alpineBrown, Mathf.SmoothStep(0.42f, 0.65f, patch));
            return new Color(c.r + coarse + (n - 0.5f) * 0.05f, c.g + coarse + (n - 0.5f) * 0.05f, c.b + coarse + (n - 0.5f) * 0.05f, 1f);
        });
    }

    private static void WriteTex2D(string fileName, int w, int h, Func<float, float, float, Color> pixelFunc)
    {
        Texture2D t = new Texture2D(w, h, TextureFormat.RGB24, false);
        Color[] pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float v = y / (float)h;
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float n = Mathf.PerlinNoise(u * 26f + 1.3f, v * 26f + 7.9f);
                pixels[y * w + x] = pixelFunc(u, v, n);
            }
        }
        t.SetPixels(pixels);
        t.Apply();
        File.WriteAllBytes(Path.Combine(TexDir, fileName), t.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(t);
    }

    private static void ConfigureAllLevel2TextureAndroidOverrides()
    {
        AssetDatabase.Refresh();
        string[] dirs = { TexDir, "Assets/GODHAND_Assets/CreationLevel2" };
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", dirs))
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
            if (!androidPs.overridden || androidPs.maxTextureSize != 512 || androidPs.format != TextureImporterFormat.ASTC_6x6)
            {
                androidPs.overridden = true;
                androidPs.name = "Android";
                androidPs.maxTextureSize = 512;
                androidPs.format = TextureImporterFormat.ASTC_6x6;
                ti.SetPlatformTextureSettings(androidPs);
                changed = true;
            }
            if (changed) ti.SaveAndReimport();
        }
    }

    private static Material MakeSolidMat(Shader lit, string name, Color col, float smoothness)
    {
        string mp = $"{MatDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (m == null) { m = new Material(lit) { name = name }; AssetDatabase.CreateAsset(m, mp); }
        else m.shader = lit;
        m.enableInstancing = true;
        m.SetColor("_BaseColor", col);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material BuildCreatureMaterial(Shader lit, string name, string texFile, Color tint, float smooth)
    {
        Material m = MakeSolidMat(lit, name, tint, smooth);
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texFile}");
        if (tex != null) m.SetTexture("_BaseMap", tex);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material[] BuildHumanMaterials(Shader lit)
    {
        Material MakeClothMat(string matName, string prefix, Color tint)
        {
            Material m = MakeSolidMat(lit, matName, tint, 0.16f);
            Texture2D d = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{prefix}_Diffuse_1k.jpg");
            Texture2D n = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{prefix}_nor_gl_1k.jpg");
            if (d != null) m.SetTexture("_BaseMap", d);
            if (n != null) { m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 0.7f); m.EnableKeyword("_NORMALMAP"); }
            EditorUtility.SetDirty(m);
            return m;
        }

        return new[]
        {
            BuildCreatureMaterial(lit, "L2_HumanSkin", "human_skin_256.png", Color.white, 0.25f),
            BuildCreatureMaterial(lit, "L2_HumanHair", "human_hair_256.png", Color.white, 0.22f),
            MakeClothMat("L2_HumanJacket", "human_denim", new Color(0.38f, 0.56f, 0.72f)),
            MakeClothMat("L2_HumanTrousers", "human_denim", new Color(0.28f, 0.30f, 0.36f)),
            MakeClothMat("L2_HumanBoots", "leather_trim", new Color(0.32f, 0.22f, 0.16f))
        };
    }

    private static Mesh SaveMeshAsset(Mesh m, string assetName)
    {
        string path = $"{MeshDir}/{assetName}.asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
            AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Transform MakeBone(Transform parent, string name, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go.transform;
    }

    // ---------- 1. REALISTIC HUMANOID VILLAGER RIG + LOD0/LOD1 ----------
    private static void UpgradeHumanPrefab(Material[] mats) // 0=Skin, 1=Hair, 2=Jacket, 3=Trousers, 4=Boots
    {
        string prefabPath = $"{CreatureDir}/HumanCreature.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            for (int i = root.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            Transform visRoot = MakeBone(root.transform, "VisualRoot", Vector3.zero);
            Transform hips = MakeBone(visRoot, "mixamorig:Hips", new Vector3(0f, 0.90f, 0f));
            Transform spine = MakeBone(hips, "mixamorig:Spine", new Vector3(0f, 0.24f, 0f));
            Transform neck = MakeBone(spine, "mixamorig:Neck", new Vector3(0f, 0.34f, 0f));
            Transform head = MakeBone(neck, "mixamorig:Head", new Vector3(0f, 0.08f, 0f));

            Transform lUpArm = MakeBone(spine, "mixamorig:LeftArm", new Vector3(-0.22f, 0.27f, 0f));
            Transform lFore = MakeBone(lUpArm, "mixamorig:LeftForeArm", new Vector3(0f, -0.26f, 0f));
            Transform rUpArm = MakeBone(spine, "mixamorig:RightArm", new Vector3(0.22f, 0.27f, 0f));
            Transform rFore = MakeBone(rUpArm, "mixamorig:RightForeArm", new Vector3(0f, -0.26f, 0f));

            Transform lUpLeg = MakeBone(hips, "mixamorig:LeftUpLeg", new Vector3(-0.10f, -0.02f, 0f));
            Transform lLeg = MakeBone(lUpLeg, "mixamorig:LeftLeg", new Vector3(0f, -0.42f, 0f));
            Transform lFoot = MakeBone(lLeg, "mixamorig:LeftFoot", new Vector3(0f, -0.40f, 0f));
            Transform rUpLeg = MakeBone(hips, "mixamorig:RightUpLeg", new Vector3(0.10f, -0.02f, 0f));
            Transform rLeg = MakeBone(rUpLeg, "mixamorig:RightLeg", new Vector3(0f, -0.42f, 0f));
            Transform rFoot = MakeBone(rLeg, "mixamorig:RightFoot", new Vector3(0f, -0.40f, 0f));

            Renderer[] lodRends = new Renderer[2];
            for (int lod = 0; lod < 2; lod++)
            {
                int seg = lod == 0 ? 10 : 6;
                var b = new SkinnedSubMeshBuilder();
                int bHips = b.AddBone(hips), bSpine = b.AddBone(spine), bNeck = b.AddBone(neck), bHead = b.AddBone(head);
                int bLArm = b.AddBone(lUpArm), bLFore = b.AddBone(lFore), bRArm = b.AddBone(rUpArm), bRFore = b.AddBone(rFore);
                int bLULeg = b.AddBone(lUpLeg), bLLeg = b.AddBone(lLeg), bLFoot = b.AddBone(lFoot);
                int bRULeg = b.AddBone(rUpLeg), bRLeg = b.AddBone(rLeg), bRFoot = b.AddBone(rFoot);

                // Pelvis & sculpted athletic torso/jacket (consistent bone binding on jacket vs pelvis)
                b.AddLoftedProfile(3, new[] { bHips, bHips }, new[] { hips.position - Vector3.up * 0.06f, hips.position + Vector3.up * 0.08f }, new[] { new Vector2(0.14f, 0.10f), new Vector2(0.15f, 0.10f) }, seg, 1.5f);
                b.AddLoftedProfile(2,
                    new[] { bSpine, bSpine, bSpine, bSpine },
                    new[] { new Vector3(0f, 0.96f, 0f), new Vector3(0f, 1.18f, 0f), new Vector3(0f, 1.38f, 0f), new Vector3(0f, 1.46f, 0f) },
                    new[] { new Vector2(0.15f, 0.10f), new Vector2(0.16f, 0.11f), new Vector2(0.21f, 0.12f), new Vector2(0.17f, 0.10f) },
                    seg, 1.4f);

                // Neck + smoothly rounded sculpted cranium/jaw + rounded contoured hair cap
                b.AddTaperedLimb(0, bNeck, bSpine, neck.position + Vector3.up * 0.07f, neck.position - Vector3.up * 0.02f, 0.056f, 0.066f, seg, 2f);
                b.AddLoftedProfile(0,
                    new[] { bHead, bHead, bHead, bHead, bHead },
                    new[] { head.position + Vector3.down * 0.01f, head.position + Vector3.up * 0.05f, head.position + Vector3.up * 0.12f, head.position + Vector3.up * 0.19f, head.position + Vector3.up * 0.23f },
                    new[] { new Vector2(0.055f, 0.065f), new Vector2(0.082f, 0.095f), new Vector2(0.092f, 0.102f), new Vector2(0.082f, 0.092f), new Vector2(0.045f, 0.052f) },
                    seg, 2.2f);
                b.AddLoftedProfile(1,
                    new[] { bHead, bHead, bHead, bHead },
                    new[] { head.position + new Vector3(0f, 0.12f, -0.018f), head.position + new Vector3(0f, 0.17f, -0.015f), head.position + new Vector3(0f, 0.21f, -0.01f), head.position + new Vector3(0f, 0.242f, -0.005f) },
                    new[] { new Vector2(0.098f, 0.108f), new Vector2(0.096f, 0.105f), new Vector2(0.078f, 0.086f), new Vector2(0.036f, 0.042f) },
                    seg, 2f);
                b.AddBoxBone(0, bHead, head.position + new Vector3(0f, 0.09f, 0.102f), new Vector3(0.028f, 0.042f, 0.030f), 2f); // subtle nose bridge

                // Arms & hands
                b.AddTaperedLimb(2, bLArm, bLFore, lUpArm.position, lFore.position, 0.056f, 0.046f, seg, 1.8f);
                b.AddTaperedLimb(0, bLFore, bLFore, lFore.position, lFore.position + Vector3.down * 0.25f, 0.044f, 0.034f, seg, 2.0f);
                b.AddTaperedLimb(2, bRArm, bRFore, rUpArm.position, rFore.position, 0.056f, 0.046f, seg, 1.8f);
                b.AddTaperedLimb(0, bRFore, bRFore, rFore.position, rFore.position + Vector3.down * 0.25f, 0.044f, 0.034f, seg, 2.0f);

                // Legs & shoes/boots
                b.AddTaperedLimb(3, bLULeg, bLLeg, lUpLeg.position, lLeg.position, 0.080f, 0.062f, seg, 1.6f);
                b.AddTaperedLimb(3, bLLeg, bLFoot, lLeg.position, lFoot.position + Vector3.up * 0.06f, 0.060f, 0.044f, seg, 1.6f);
                b.AddBoxBone(4, bLFoot, lFoot.position + new Vector3(0f, 0.04f, 0.04f), new Vector3(0.095f, 0.08f, 0.20f), 1.8f);

                b.AddTaperedLimb(3, bRULeg, bRLeg, rUpLeg.position, rLeg.position, 0.080f, 0.062f, seg, 1.6f);
                b.AddTaperedLimb(3, bRLeg, bRFoot, rLeg.position, rFoot.position + Vector3.up * 0.06f, 0.060f, 0.044f, seg, 1.6f);
                b.AddBoxBone(4, bRFoot, rFoot.position + new Vector3(0f, 0.04f, 0.04f), new Vector3(0.095f, 0.08f, 0.20f), 1.8f);

                var built = b.Build($"L2_Human_LOD{lod}", root.transform);
                Mesh meshAsset = SaveMeshAsset(built.mesh, $"L2_Human_LOD{lod}");

                GameObject vis = new GameObject($"HumanMesh_LOD{lod}");
                vis.transform.SetParent(visRoot, false);
                SkinnedMeshRenderer smr = vis.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = meshAsset;
                smr.bones = built.bones;
                smr.rootBone = hips;
                smr.sharedMaterials = built.subSlots.Select(s => mats[s]).ToArray();
                lodRends[lod] = smr;
            }

            LODGroup lg = visRoot.gameObject.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.18f, new[] { lodRends[0] }), new LOD(0.01f, new[] { lodRends[1] }) });
            lg.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ---------- SHARED QUADRUPED BUILDER (DOG, COW, GOAT) ----------
    private static void BuildAndSaveQuadruped(string prefabName, string meshPrefix, Material coatMat, Material hornMat, Material eyeNoseMat,
        float bodyLen, float bodyR, float bodyY, float neckLen, float headLen, float headH, float snoutLen,
        float legUpLen, float legLowLen, float legR, float hornLen, float tailLen, bool udders)
    {
        string prefabPath = $"{CreatureDir}/{prefabName}.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            for (int i = root.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            Transform visRoot = MakeBone(root.transform, "VisualRoot", Vector3.zero);
            Transform hips = MakeBone(visRoot, "Hips", new Vector3(0f, bodyY, 0f));
            Transform spine = MakeBone(hips, "Spine", new Vector3(0f, 0f, bodyLen * 0.22f));
            Transform neck = MakeBone(spine, "Neck", new Vector3(0f, bodyR * 0.35f, bodyLen * 0.24f));
            Transform head = MakeBone(neck, "Head", new Vector3(0f, neckLen * 0.72f, neckLen * 0.55f));
            Transform tail1 = MakeBone(hips, "Tail_1", new Vector3(0f, bodyR * 0.42f, -bodyLen * 0.46f));
            Transform tail2 = MakeBone(tail1, "Tail_2", new Vector3(0f, -tailLen * 0.45f, -tailLen * 0.25f));

            float legX = bodyR * 0.62f;
            float legY = bodyY - bodyR * 0.35f;
            float fZ = bodyLen * 0.33f;
            float bZ = -bodyLen * 0.35f;

            Transform flUp = MakeBone(hips, "FrontUpperLeg_L", new Vector3(-legX, legY - bodyY, fZ));
            Transform flLo = MakeBone(flUp, "FrontLowerLeg_L", new Vector3(0f, -legUpLen, 0f));
            Transform frUp = MakeBone(hips, "FrontUpperLeg_R", new Vector3(legX, legY - bodyY, fZ));
            Transform frLo = MakeBone(frUp, "FrontLowerLeg_R", new Vector3(0f, -legUpLen, 0f));
            Transform blUp = MakeBone(hips, "BackUpperLeg_L", new Vector3(-legX, legY - bodyY, bZ));
            Transform blLo = MakeBone(blUp, "BackLowerLeg_L", new Vector3(0f, -legUpLen, 0f));
            Transform brUp = MakeBone(hips, "BackUpperLeg_R", new Vector3(legX, legY - bodyY, bZ));
            Transform brLo = MakeBone(brUp, "BackLowerLeg_R", new Vector3(0f, -legUpLen, 0f));

            Material[] matList = { coatMat, hornMat, eyeNoseMat };
            Renderer[] lodRends = new Renderer[2];

            for (int lod = 0; lod < 2; lod++)
            {
                int seg = lod == 0 ? 10 : 6;
                var b = new SkinnedSubMeshBuilder();
                int bHips = b.AddBone(hips), bSpine = b.AddBone(spine), bNeck = b.AddBone(neck), bHead = b.AddBone(head);
                int bT1 = b.AddBone(tail1), bT2 = b.AddBone(tail2);
                int bFLU = b.AddBone(flUp), bFLL = b.AddBone(flLo), bFRU = b.AddBone(frUp), bFRL = b.AddBone(frLo);
                int bBLU = b.AddBone(blUp), bBLL = b.AddBone(blLo), bBRU = b.AddBone(brUp), bBRL = b.AddBone(brLo);

                // Organic multi-ring torso (all bound consistently to bHips for zero seam distortion during motion)
                b.AddLoftedProfile(0,
                    new[] { bHips, bHips, bHips, bHips, bHips },
                    new[] { new Vector3(0f, bodyY, -bodyLen * 0.50f), new Vector3(0f, bodyY, -bodyLen * 0.30f), new Vector3(0f, bodyY, 0f), new Vector3(0f, bodyY + bodyR * 0.04f, bodyLen * 0.30f), new Vector3(0f, bodyY + bodyR * 0.06f, bodyLen * 0.50f) },
                    new[] { new Vector2(bodyR * 0.62f, bodyR * 0.72f), new Vector2(bodyR * 0.94f, bodyR * 0.98f), new Vector2(bodyR * 0.92f, bodyR * 1.04f), new Vector2(bodyR * 0.98f, bodyR * 1.08f), new Vector2(bodyR * 0.66f, bodyR * 0.74f) },
                    seg, 1.1f);

                // Smoothly tapered neck -> skull -> brow -> tapered snout/muzzle
                b.AddTaperedLimb(0, bHead, bNeck, head.position, neck.position, headH * 0.54f, bodyR * 0.56f, seg, 1.3f);
                b.AddLoftedProfile(0,
                    new[] { bHead, bHead, bHead, bHead, bHead },
                    new[] {
                        head.position + new Vector3(0f, 0.03f, -headLen * 0.25f),
                        head.position + new Vector3(0f, 0.04f, headLen * 0.15f),
                        head.position + new Vector3(0f, 0.00f, headLen * 0.50f),
                        head.position + new Vector3(0f, -headH * 0.14f, headLen * 0.58f + snoutLen * 0.55f),
                        head.position + new Vector3(0f, -headH * 0.16f, headLen * 0.58f + snoutLen * 0.95f)
                    },
                    new[] {
                        new Vector2(headH * 0.38f, headH * 0.42f),
                        new Vector2(headH * 0.56f, headH * 0.56f),
                        new Vector2(headH * 0.46f, headH * 0.46f),
                        new Vector2(headH * 0.32f, headH * 0.28f),
                        new Vector2(headH * 0.22f, headH * 0.18f)
                    },
                    seg, 1.4f);

                b.AddTaperedLimb(2, bHead, bHead, head.position + new Vector3(0f, -headH * 0.15f, headLen * 0.58f + snoutLen * 0.96f), head.position + new Vector3(0f, -headH * 0.15f, headLen * 0.58f + snoutLen * 0.78f), headH * 0.16f, headH * 0.20f, 6, 2f); // nose tip
                b.AddBoxBone(2, bHead, head.position + new Vector3(-headH * 0.46f, headH * 0.16f, headLen * 0.32f), new Vector3(0.045f, 0.050f, 0.050f), 2f); // L eye
                b.AddBoxBone(2, bHead, head.position + new Vector3(headH * 0.46f, headH * 0.16f, headLen * 0.32f), new Vector3(0.045f, 0.050f, 0.050f), 2f);  // R eye

                // Tapered organic ears + optional curved horns
                b.AddTaperedLimb(0, bHead, bHead, head.position + new Vector3(-headH * 0.70f, headH * 0.32f, -0.02f), head.position + new Vector3(-headH * 0.42f, headH * 0.40f, 0f), 0.025f, 0.065f, 6, 1.8f);
                b.AddTaperedLimb(0, bHead, bHead, head.position + new Vector3(headH * 0.70f, headH * 0.32f, -0.02f), head.position + new Vector3(headH * 0.42f, headH * 0.40f, 0f), 0.025f, 0.065f, 6, 1.8f);
                if (hornLen > 0.01f)
                {
                    b.AddTaperedLimb(1, bHead, bHead, head.position + new Vector3(-headH * 0.42f, headH * 0.52f + hornLen * 0.7f, -hornLen * 0.5f), head.position + new Vector3(-headH * 0.30f, headH * 0.45f, 0f), 0.016f, 0.042f, 6, 1.8f);
                    b.AddTaperedLimb(1, bHead, bHead, head.position + new Vector3(headH * 0.42f, headH * 0.52f + hornLen * 0.7f, -hornLen * 0.5f), head.position + new Vector3(headH * 0.30f, headH * 0.45f, 0f), 0.016f, 0.042f, 6, 1.8f);
                }

                // Tail & optional udder
                b.AddTaperedLimb(0, bT1, bT2, tail1.position, tail2.position, 0.045f, 0.032f, 6, 1.6f);
                b.AddTaperedLimb(1, bT2, bT2, tail2.position, tail2.position + new Vector3(0f, -tailLen * 0.45f, -tailLen * 0.1f), 0.032f, 0.045f, 6, 1.6f);
                if (udders)
                    b.AddBoxBone(0, bHips, new Vector3(0f, bodyY - bodyR * 0.88f, -bodyLen * 0.24f), new Vector3(bodyR * 0.55f, bodyR * 0.32f, bodyR * 0.65f), 1.5f);

                // 4 Articulated Legs (upper + lower + hoof/paw anchored right at y=0)
                void Limb(Transform up, Transform lo, int bU, int bL)
                {
                    Vector3 footPos = new Vector3(up.position.x, 0.03f, up.position.z);
                    b.AddTaperedLimb(0, bU, bL, up.position, lo.position, legR * 1.25f, legR * 0.85f, seg, 1.6f);
                    b.AddTaperedLimb(0, bL, bL, lo.position, footPos, legR * 0.82f, legR * 0.70f, seg, 1.6f);
                    b.AddBoxBone(1, bL, new Vector3(up.position.x, 0.03f, up.position.z + 0.02f), new Vector3(legR * 1.6f, 0.06f, legR * 1.9f), 2f);
                }
                Limb(flUp, flLo, bFLU, bFLL);
                Limb(frUp, frLo, bFRU, bFRL);
                Limb(blUp, blLo, bBLU, bBLL);
                Limb(brUp, brLo, bBRU, bBRL);

                var built = b.Build($"{meshPrefix}_LOD{lod}", root.transform);
                Mesh meshAsset = SaveMeshAsset(built.mesh, $"{meshPrefix}_LOD{lod}");
                GameObject vis = new GameObject($"{meshPrefix}_LOD{lod}");
                vis.transform.SetParent(visRoot, false);
                SkinnedMeshRenderer smr = vis.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = meshAsset;
                smr.bones = built.bones;
                smr.rootBone = hips;
                smr.sharedMaterials = built.subSlots.Select(s => matList[s]).ToArray();
                lodRends[lod] = smr;
            }

            LODGroup lg = visRoot.gameObject.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.20f, new[] { lodRends[0] }), new LOD(0.01f, new[] { lodRends[1] }) });
            lg.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void UpgradeDogPrefab(Material dogMat, Material pawMat, Material noseEyeMat) =>
        BuildAndSaveQuadruped("DogCreature", "L2_Dog", dogMat, pawMat, noseEyeMat,
            bodyLen: 0.92f, bodyR: 0.21f, bodyY: 0.56f, neckLen: 0.22f, headLen: 0.24f, headH: 0.20f, snoutLen: 0.16f,
            legUpLen: 0.24f, legLowLen: 0.23f, legR: 0.055f, hornLen: 0f, tailLen: 0.36f, udders: false);

    private static void UpgradeDogPrefab(Material dogMat, Material noseEyeMat) =>
        UpgradeDogPrefab(dogMat, MakeSolidMat(Shader.Find("Universal Render Pipeline/Lit"), "L2_DogPaws", new Color(0.28f, 0.22f, 0.17f), 0.18f), noseEyeMat);

    private static void UpgradeCowPrefab(Material cowMat, Material hornMat, Material noseEyeMat) =>
        BuildAndSaveQuadruped("CowCreature", "L2_Cow", cowMat, hornMat, noseEyeMat,
            bodyLen: 1.95f, bodyR: 0.46f, bodyY: 1.18f, neckLen: 0.42f, headLen: 0.38f, headH: 0.34f, snoutLen: 0.24f,
            legUpLen: 0.46f, legLowLen: 0.45f, legR: 0.095f, hornLen: 0.24f, tailLen: 0.72f, udders: true);

    private static void UpgradeGoatPrefab(Material goatMat, Material hornMat, Material noseEyeMat) =>
        BuildAndSaveQuadruped("GoatCreature", "L2_Goat", goatMat, hornMat, noseEyeMat,
            bodyLen: 1.05f, bodyR: 0.24f, bodyY: 0.68f, neckLen: 0.28f, headLen: 0.24f, headH: 0.20f, snoutLen: 0.15f,
            legUpLen: 0.28f, legLowLen: 0.26f, legR: 0.052f, hornLen: 0.28f, tailLen: 0.22f, udders: false);

    // ---------- CAT, BIRD & FISH EXISTING PREFAB POLISH ----------
    private static void PolishOrmMaterial(string matRelPath, string ormRelPath, float smooth)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(matRelPath);
        if (m == null) return;
        m.enableInstancing = true;
        Texture2D orm = AssetDatabase.LoadAssetAtPath<Texture2D>(ormRelPath);
        if (orm != null)
        {
            m.SetTexture("_OcclusionMap", orm);
            m.SetFloat("_OcclusionStrength", 0.65f);
        }
        m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
    }

    private static void UpgradeCatExistingAssets(Shader lit) =>
        PolishOrmMaterial($"{GenMatDir}/Cat_cat_mat.mat", "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/Textures/animal_cat_orm.png", 0.22f);

    private static void UpgradeBirdExistingAssets(Shader lit) =>
        PolishOrmMaterial($"{GenMatDir}/Bird_owl_mat.mat", "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/Textures/animal_owl_orm.png", 0.20f);

    private static void UpgradeFishExistingAssets(Shader lit)
    {
        Material fishMat = AssetDatabase.LoadAssetAtPath<Material>($"{GenMatDir}/Fish_Fish_Goldfish.mat");
        if (fishMat != null)
        {
            fishMat.enableInstancing = true;
            fishMat.SetFloat("_Smoothness", 0.82f);
            fishMat.SetFloat("_Metallic", 0.05f);
            EditorUtility.SetDirty(fishMat);
        }

        // Disable cartoon black Outline hull renderer inside FishCreature.prefab cleanly (keep original mesh asset non-destructively)
        string prefabPath = $"{CreatureDir}/FishCreature.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Outline")
                    t.gameObject.SetActive(false);
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void WriteSourcesAndLicensesDoc()
    {
        string doc = @"# GOD HAND 2.0 — Stage 7B Asset Sources & Licenses

- **Cloth & Leather PBR Textures** (`human_denim_Diffuse_1k.jpg`, `human_denim_nor_gl_1k.jpg`, `leather_trim_Diffuse_1k.jpg`, `leather_trim_nor_gl_1k.jpg`): Poly Haven (`https://polyhaven.com`), **CC0 1.0 Universal**.
- **Cat & Owl Base Meshes / Textures** (`animal_cat.fbx`, `animal_owl.fbx`): Cute Pets & Wildlife FREE Sample (`CC0`).
- **Fish Mesh / Texture** (`Fish_Goldfish.fbx`, `Tex_Goldfish.png`): Free Fish Sampler (existing project asset).
- **Articulated Human, Dog, Cow & Goat Rigged LOD Meshes & Fur/Hide Textures** (`Assets/GOD_HAND/Level2/`): Bespoke Quest-2-optimized SkinnedMeshRenderer LOD0/LOD1 assets & 512x512 ASTC_6x6 textures authored in-project under GOD HAND.";
        File.WriteAllText($"{RootGenDir}/SOURCES_AND_LICENSES.md", doc, Encoding.UTF8);
    }

    // ---------- PLAYERPREFS SNAPSHOT PROTECTION ----------
    private static void SnapshotPlayerPrefs()
    {
        EditorPrefs.SetInt(SessionKey + "_CU", PlayerPrefs.GetInt("CreationUnlockedLevel", -999));
        EditorPrefs.SetInt(SessionKey + "_DU", PlayerPrefs.GetInt("DestroyerUnlockedLevel", -999));
        EditorPrefs.SetInt(SessionKey + "_CM", PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999));
        EditorPrefs.SetInt(SessionKey + "_DM", PlayerPrefs.GetInt("DestroyerCompletedLevelsMask", -999));
    }

    private static void RestorePlayerPrefs()
    {
        RestoreKey("CreationUnlockedLevel", SessionKey + "_CU");
        RestoreKey("DestroyerUnlockedLevel", SessionKey + "_DU");
        RestoreKey("CreationCompletedLevelsMask", SessionKey + "_CM");
        RestoreKey("DestroyerCompletedLevelsMask", SessionKey + "_DM");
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
