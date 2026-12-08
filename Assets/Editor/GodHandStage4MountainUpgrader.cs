#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Stage 4 Realistic Rocky Mountains & Cliffs Upgrader + Multi-Level Validator.
/// Replaces the 11 cone-based Distant Alpine Peak objects with 3 LOD-equipped craggy cliff variants,
/// CC0 PBR rock/cliff/snow materials, and MeshColliders while keeping terrain, water, trees, and AI intact.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage4MountainUpgrader
{
    private const string CmdFilePath = "Library/GOD_HAND_STAGE4_CMD.txt";
    private const string ReportFilePath = "Library/GOD_HAND_STAGE4_VALIDATION_REPORT.txt";
    private const string SessionKey = "GODHAND_STAGE4_VALIDATE_STATE";
    private const string PrevL2TestModeKey = "GODHAND_STAGE4_PREV_L2_TEST_MODE";

    private const string MountainTexRoot = "Assets/GOD_HAND/Environment/Textures/Mountains";
    private const string MountainMatPath = "Assets/GOD_HAND/Environment/Materials/GodHandMountainCliff.mat";
    private const string MountainShaderName = "GodHand/MountainCliffURP";
    private const string MeshDir = "Assets/GOD_HAND/Environment/Meshes";

    private static readonly string[] CreationScenes =
    {
        "Assets/Scenes/CreationLevel1.unity",
        "Assets/Scenes/CreationLevel2.unity",
        "Assets/Scenes/CreationLevel3.unity",
        "Assets/Scenes/CreationLevel4.unity"
    };

    private static bool _validatingPlay;
    private static int _phase; // 0=boot, 1=wait CL1, 2=sample CL1(90f), 3=wait CL2, 4=sample CL2(2.5s), 5=CL3, 6=CL4
    private static double _phaseStart;
    private static int _frames;
    private static double _fpsSum;
    private static float _minMs, _maxMs;
    private static long _drawsSum, _batchesSum, _setPassSum, _trisSum, _vertsSum, _instancedSum, _shadowCastersSum;
    private static readonly Dictionary<int, Vector3> _l2InitialPositions = new Dictionary<int, Vector3>();
    private static int _errorCount;
    private static readonly StringBuilder _errorLog = new StringBuilder();
    private static readonly StringBuilder _playReport = new StringBuilder();
    private static string _editSummary = "";

    static GodHandStage4MountainUpgrader()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        RestorePlayState();
    }

    [MenuItem("Tools/GOD HAND/Stage 4/1. Upgrade 11 Distant Mountains to Rocky Cliffs")]
    public static void MenuApplyStage4() => ApplyStage4Upgrade();

    [MenuItem("Tools/GOD HAND/Stage 4/2. Validate Creation Levels 1-4, Collisions & NavMesh")]
    public static void MenuValidateStage4() => StartStage4Validation();

    private static void OnEditorUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdFilePath))
        {
            string cmd = File.ReadAllText(CmdFilePath).Trim();
            File.Delete(CmdFilePath);
            Debug.Log("[Stage4] Executing command: " + cmd);
            if (cmd == "APPLY_STAGE4")
                ApplyStage4Upgrade();
            else if (cmd == "VALIDATE_STAGE4")
                StartStage4Validation();
        }

        if (!EditorApplication.isPlaying || !_validatingPlay)
            return;

        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        if (_phase == 0)
        {
            if (now - _phaseStart < 0.6d) return;
            if (active.name != "CreationLevel1")
                SceneManager.LoadScene("CreationLevel1");
            _phase = 1;
            _phaseStart = now;
            return;
        }

        if (_phase == 1)
        {
            if (active.name != "CreationLevel1" || now - _phaseStart < 1.5d) return;
            _phase = 2;
            _frames = 0;
            _fpsSum = 0d;
            _minMs = float.MaxValue;
            _maxMs = 0f;
            _drawsSum = _batchesSum = _setPassSum = _trisSum = _vertsSum = _instancedSum = _shadowCastersSum = 0;
            _phaseStart = now;
            return;
        }

        if (_phase == 2)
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
            _instancedSum += UnityStats.instancedBatchedDrawCalls;
            _shadowCastersSum += UnityStats.shadowCasters;
            _frames++;

            if (_frames >= 90)
            {
                RecordCreationLevel1Checks();
                SceneManager.LoadScene("CreationLevel2");
                _phase = 3;
                _phaseStart = now;
            }
            return;
        }

        if (_phase == 3)
        {
            if (active.name != "CreationLevel2" || now - _phaseStart < 1.5d) return;
            CaptureLevel2InitialPositions();
            _phase = 4;
            _phaseStart = now;
            return;
        }

        if (_phase == 4)
        {
            if (now - _phaseStart < 2.8d) return;
            RecordCreationLevel2Checks();
            SceneManager.LoadScene("CreationLevel3");
            _phase = 5;
            _phaseStart = now;
            return;
        }

        if (_phase == 5)
        {
            if (active.name != "CreationLevel3" || now - _phaseStart < 1.0d) return;
            RecordCreationLevel3Checks();
            SceneManager.LoadScene("CreationLevel4");
            _phase = 6;
            _phaseStart = now;
            return;
        }

        if (_phase == 6)
        {
            if (active.name != "CreationLevel4" || now - _phaseStart < 1.0d) return;
            FinalizeCreationLevel4AndExit();
        }
    }

    public static void ApplyStage4Upgrade()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before applying Stage 4 upgrade.");

        Directory.CreateDirectory(MeshDir);
        Directory.CreateDirectory("Assets/GOD_HAND/Environment/Materials");

        // 1. Configure CC0 PBR rock, cliff, and snow texture importers (1K ASTC compressed)
        ConfigureTexture($"{MountainTexRoot}/cliff_side_Diffuse_1k.jpg", false, 1024);
        ConfigureTexture($"{MountainTexRoot}/cliff_side_nor_gl_1k.jpg", true, 1024);
        ConfigureTexture($"{MountainTexRoot}/rock_face_03_Diffuse_1k.jpg", false, 1024);
        ConfigureTexture($"{MountainTexRoot}/rock_face_03_nor_gl_1k.jpg", true, 1024);
        ConfigureTexture($"{MountainTexRoot}/snow_02_Diffuse_1k.jpg", false, 1024);
        ConfigureTexture($"{MountainTexRoot}/snow_02_nor_gl_1k.jpg", true, 1024);

        // 2. Build Material
        Material cliffMat = CreateOrUpdateMountainMaterial();

        // 3. Build 3 distinct rocky mountain variants, each with LOD0 / LOD1 / LOD2 meshes
        // Preserving exact unit footprint (XZ [-0.5..+0.5], Y [-0.08..+1.0]) so existing scales/positions hold!
        Mesh[][] variants = new Mesh[3][];
        for (int v = 0; v < 3; v++)
        {
            variants[v] = new Mesh[3];
            variants[v][0] = BuildMountainLodMesh($"{MeshDir}/GodHandMountain_V{v}_LOD0.asset", $"Mountain_V{v}_LOD0", v, radialSegs: 40, heightRings: 16);
            variants[v][1] = BuildMountainLodMesh($"{MeshDir}/GodHandMountain_V{v}_LOD1.asset", $"Mountain_V{v}_LOD1", v, radialSegs: 24, heightRings: 10);
            variants[v][2] = BuildMountainLodMesh($"{MeshDir}/GodHandMountain_V{v}_LOD2.asset", $"Mountain_V{v}_LOD2", v, radialSegs: 12, heightRings: 6);
        }

        // 4. Upgrade all 11 Distant Alpine Peak instances in CreationLevel1..4
        string origScene = SceneManager.GetActiveScene().path;
        foreach (string scenePath in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject landscape = GameObject.Find("Open Creation Landscape");
            if (landscape == null)
                throw new InvalidOperationException("Open Creation Landscape missing in " + scenePath);

            List<Transform> peaks = new List<Transform>();
            for (int i = 0; i < landscape.transform.childCount; i++)
            {
                Transform c = landscape.transform.GetChild(i);
                if (c.name == "Distant Alpine Peak")
                    peaks.Add(c);
            }

            if (peaks.Count != 11)
                Debug.LogWarning($"[Stage4] Expected 11 Distant Alpine Peak objects in {scenePath}, found {peaks.Count}.");

            for (int pIdx = 0; pIdx < peaks.Count; pIdx++)
            {
                Transform peak = peaks[pIdx];
                int variant = pIdx % 3;
                Mesh lod0 = variants[variant][0];
                Mesh lod1 = variants[variant][1];
                Mesh lod2 = variants[variant][2];

                // Clear old root cone renderer/filter & primitive Snow-capped Summit cone child,
                // keeping peak Transform (localPosition, localRotation, localScale) untouched!
                MeshRenderer oldRootMr = peak.GetComponent<MeshRenderer>();
                if (oldRootMr != null) UnityEngine.Object.DestroyImmediate(oldRootMr);
                MeshFilter oldRootMf = peak.GetComponent<MeshFilter>();
                if (oldRootMf != null) UnityEngine.Object.DestroyImmediate(oldRootMf);

                for (int c = peak.childCount - 1; c >= 0; c--)
                {
                    Transform child = peak.GetChild(c);
                    if (child.name.Contains("Snow-capped") || child.name.StartsWith("Rocky Cliff LOD"))
                        UnityEngine.Object.DestroyImmediate(child.gameObject);
                }

                // Physics MeshCollider on root using airtight LOD1 mesh so creatures & objects never enter mountain interiors
                MeshCollider mc = peak.GetComponent<MeshCollider>();
                if (mc == null) mc = peak.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = null;
                mc.sharedMesh = lod1;
                mc.convex = false;

                // Setup LODGroup with 3 LOD children
                Renderer r0 = CreateLodChild(peak, "Rocky Cliff LOD0", lod0, cliffMat);
                Renderer r1 = CreateLodChild(peak, "Rocky Cliff LOD1", lod1, cliffMat);
                Renderer r2 = CreateLodChild(peak, "Rocky Cliff LOD2", lod2, cliffMat);

                LODGroup lodGroup = peak.GetComponent<LODGroup>();
                if (lodGroup == null) lodGroup = peak.gameObject.AddComponent<LODGroup>();
                LOD[] lods = new LOD[]
                {
                    new LOD(0.32f, new[] { r0 }),
                    new LOD(0.12f, new[] { r1 }),
                    new LOD(0.01f, new[] { r2 })
                };
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();
                EditorUtility.SetDirty(peak.gameObject);
            }

            EditorSceneManager.MarkSceneDirty(s);
            if (!EditorSceneManager.SaveScene(s))
                throw new IOException("Failed to save " + scenePath);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!string.IsNullOrEmpty(origScene) && File.Exists(origScene))
            EditorSceneManager.OpenScene(origScene, OpenSceneMode.Single);
        else
            EditorSceneManager.OpenScene(CreationScenes[0], OpenSceneMode.Single);

        Debug.Log("[Stage4] Replaced all 11 Distant Alpine Peak cone assemblies with 3-LOD craggy cliff mountains & snow-blended PBR shader across CreationLevel1-4.");
    }

    private static Renderer CreateLodChild(Transform parent, string name, Mesh mesh, Material mat)
    {
        GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        MeshFilter mf = go.GetComponent<MeshFilter>();
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mf.sharedMesh = mesh;
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;
        return mr;
    }

    private static Mesh BuildMountainLodMesh(string assetPath, string meshName, int variant, int radialSegs, int heightRings)
    {
        // Build sculpted craggy mountain ridge + shoulders + ledges inside unit footprint XZ [-0.5..0.5], Y [-0.08..1.0].
        // Vertex Color.r = normalized height [0..1] for snow line; Color.g = ridge/gully AO [0..1].
        float seed = 10f + variant * 37.3f;
        float mainSpineAngle = variant * 1.15f + 0.4f;
        float shoulderAngle = mainSpineAngle + 1.85f;

        int ringCount = heightRings + 1; // r=0 skirt (-0.08) -> r=heightRings summit (1.0)
        List<Vector3> verts = new List<Vector3>();
        List<Color> cols = new List<Color>();
        List<int> tris = new List<int>();

        for (int r = 0; r < ringCount; r++)
        {
            float ht = r / (float)heightRings; // 0 at skirt base, 1 at peak apex
            // Slightly steeper lower cliffs transitioning to jagged rocky shoulder & sharp ridge summit
            float profileR = 0.50f * Mathf.Pow(1f - ht, 0.88f);
            float baseY = Mathf.Lerp(-0.08f, 0.96f, Mathf.Pow(ht, 1.04f));

            if (r == heightRings)
            {
                // Jagged peak ridge apex (slightly offset per variant so peaks look asymmetric, not geometric cones)
                Vector2 apexOffset = new Vector2(Mathf.Cos(mainSpineAngle), Mathf.Sin(mainSpineAngle)) * 0.045f;
                verts.Add(new Vector3(apexOffset.x, 1.0f, apexOffset.y));
                cols.Add(new Color(1.0f, 1.0f, 0f, 1f));
                continue;
            }

            for (int s = 0; s < radialSegs; s++)
            {
                float ang = (s / (float)radialSegs) * Mathf.PI * 2f;
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));

                // Dominant ridge spurs create irregular rocky buttresses & eroded gullies
                float spine = Mathf.Abs(Mathf.Cos(ang - mainSpineAngle));
                float spur2 = Mathf.Max(0f, Mathf.Cos((ang - shoulderAngle) * 2f));
                float ridgeFactor = spine * 0.24f + spur2 * 0.16f;

                // Ridged multi-octave Perlin noise
                float n1 = Mathf.PerlinNoise(dir.x * 2.2f + seed + ht * 1.1f, dir.y * 2.2f + seed * 0.7f - ht * 0.8f);
                float n2 = Mathf.PerlinNoise(dir.x * 5.4f + seed * 1.9f, dir.y * 5.4f + ht * 3.2f);
                float crag = (1f - Mathf.Abs(n1 * 2f - 1f)) * 0.24f + (n2 - 0.5f) * 0.10f;

                float radiusWeight = Mathf.Lerp(1.0f, 0.2f, ht * ht);
                float rMod = profileR * (0.78f + (ridgeFactor + crag) * radiusWeight);
                rMod = Mathf.Clamp(rMod, 0.01f, 0.50f);

                // Terrace steps along rock strata
                float terrace = Mathf.Sin(ht * 18f + n1 * 4f) * 0.022f * Mathf.Sin(ht * Mathf.PI);
                float y = baseY + (crag - 0.10f) * 0.11f * Mathf.Sin(ht * Mathf.PI) + terrace;
                if (r == 0) y = -0.08f; // ensure entire skirt locks seamlessly beneath terrain surface

                // Slight peak lean along ridge spine for organic geological tilt
                Vector2 lean = new Vector2(Mathf.Cos(mainSpineAngle), Mathf.Sin(mainSpineAngle)) * (0.045f * ht * ht);

                verts.Add(new Vector3(dir.x * rMod + lean.x, y, dir.y * rMod + lean.y));

                float normHeight = Mathf.Clamp01((y + 0.02f) / 1.02f);
                float gullyAO = Mathf.Clamp01(0.45f + ridgeFactor * 1.1f + crag * 1.4f);
                cols.Add(new Color(normHeight, gullyAO, 0f, 1f));
            }
        }

        int apexIndex = verts.Count - 1;
        for (int r = 0; r < heightRings - 1; r++)
        {
            int rowStart = r * radialSegs;
            int nextRowStart = (r + 1) * radialSegs;
            for (int s = 0; s < radialSegs; s++)
            {
                int ns = (s + 1) % radialSegs;
                int a = rowStart + s;
                int b = rowStart + ns;
                int c = nextRowStart + s;
                int d = nextRowStart + ns;
                // Outward-facing counter-clockwise winding seen from outside:
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }

        // Summit cap connecting last ring to apexIndex
        int topRingStart = (heightRings - 1) * radialSegs;
        for (int s = 0; s < radialSegs; s++)
        {
            int ns = (s + 1) % radialSegs;
            tris.Add(topRingStart + s);
            tris.Add(apexIndex);
            tris.Add(topRingStart + ns);
        }

        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = meshName, indexFormat = IndexFormat.UInt16 };
            AssetDatabase.CreateAsset(mesh, assetPath);
        }

        mesh.Clear();
        mesh.name = meshName;
        mesh.vertices = verts.ToArray();
        mesh.colors = cols.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Material CreateOrUpdateMountainMaterial()
    {
        Shader shader = Shader.Find(MountainShaderName);
        if (shader == null)
            throw new InvalidOperationException("Missing shader: " + MountainShaderName);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MountainMatPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "GodHandMountainCliff" };
            AssetDatabase.CreateAsset(mat, MountainMatPath);
        }
        else
        {
            mat.shader = shader;
        }

        mat.enableInstancing = true;
        mat.SetTexture("_CliffAlbedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{MountainTexRoot}/cliff_side_Diffuse_1k.jpg"));
        mat.SetTexture("_CliffNormal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{MountainTexRoot}/cliff_side_nor_gl_1k.jpg"));
        mat.SetColor("_CliffTint", new Color(0.76f, 0.77f, 0.80f, 1f));
        mat.SetFloat("_CliffScale", 0.085f);

        mat.SetTexture("_SlopeAlbedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{MountainTexRoot}/rock_face_03_Diffuse_1k.jpg"));
        mat.SetTexture("_SlopeNormal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{MountainTexRoot}/rock_face_03_nor_gl_1k.jpg"));
        mat.SetColor("_SlopeTint", new Color(0.86f, 0.84f, 0.80f, 1f));
        mat.SetFloat("_SlopeScale", 0.11f);

        mat.SetTexture("_SnowAlbedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{MountainTexRoot}/snow_02_Diffuse_1k.jpg"));
        mat.SetTexture("_SnowNormal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{MountainTexRoot}/snow_02_nor_gl_1k.jpg"));
        mat.SetColor("_SnowTint", new Color(0.95f, 0.97f, 1.00f, 1f));
        mat.SetFloat("_SnowScale", 0.16f);
        mat.SetFloat("_SnowLine", 0.59f);
        mat.SetFloat("_SnowBlend", 0.13f);
        mat.SetFloat("_NormalStrength", 1.05f);
        mat.SetFloat("_FoothillDarken", 0.28f);
        mat.SetFloat("_GullyAO", 0.42f);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureTexture(string path, bool isNormal, int maxSize)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) throw new FileNotFoundException("Missing texture: " + path);

        imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.sRGBTexture = !isNormal;
        imp.mipmapEnabled = true;
        imp.anisoLevel = isNormal ? 2 : 4;
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.maxTextureSize = maxSize;
        imp.textureCompression = TextureImporterCompression.Compressed;

        TextureImporterPlatformSettings android = imp.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = maxSize;
        android.textureCompression = TextureImporterCompression.Compressed;
        imp.SetPlatformTextureSettings(android);
        imp.SaveAndReimport();
    }

    private static void StartStage4Validation()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Already in Play Mode.");

        bool prevL2 = EditorPrefs.GetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, false);
        EditorPrefs.SetBool(PrevL2TestModeKey, prevL2);
        EditorPrefs.SetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, true);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 STAGE 4 VALIDATION REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

        string orig = SceneManager.GetActiveScene().path;
        foreach (string p in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
            GameObject landscape = GameObject.Find("Open Creation Landscape");
            int peakCount = 0, lodCount = 0, colCount = 0;
            bool allCliffShader = true;
            if (landscape != null)
            {
                for (int i = 0; i < landscape.transform.childCount; i++)
                {
                    Transform c = landscape.transform.GetChild(i);
                    if (c.name != "Distant Alpine Peak") continue;
                    peakCount++;
                    if (c.GetComponent<LODGroup>() != null) lodCount++;
                    MeshCollider mc = c.GetComponent<MeshCollider>();
                    if (mc != null && mc.sharedMesh != null) colCount++;
                    foreach (Renderer r in c.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.sharedMaterial == null || r.sharedMaterial.shader.name != MountainShaderName)
                            allCliffShader = false;
                    }
                }
            }
            string terrainShader = GameObject.Find("Wide Rolling Green Terrain")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "missing";
            string riverShader = GameObject.Find("Winding River Through the Meadow")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "missing";
            string pondShader = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "n/a";
            sb.AppendLine($"[{s.name}] Peaks={peakCount} LODGroups={lodCount} MeshColliders={colCount} CliffShaderOK={allCliffShader} | Terrain={terrainShader} River={riverShader} Pond={pondShader}");
        }
        if (!string.IsNullOrEmpty(orig) && File.Exists(orig))
            EditorSceneManager.OpenScene(orig, OpenSceneMode.Single);

        _editSummary = sb.ToString();
        _validatingPlay = true;
        _phase = 0;
        _errorCount = 0;
        _errorLog.Clear();
        _playReport.Clear();
        _l2InitialPositions.Clear();

        EditorPrefs.SetString(SessionKey + "_ACTIVE", "1");
        EditorPrefs.SetString(SessionKey + "_EDIT", _editSummary);

        Application.logMessageReceived -= OnPlayLog;
        Application.logMessageReceived += OnPlayLog;
        EditorApplication.isPlaying = true;
    }

    private static void RestorePlayState()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetString(SessionKey + "_ACTIVE", "") != "1") return;

        _validatingPlay = true;
        _phase = 0;
        _phaseStart = EditorApplication.timeSinceStartup;
        _editSummary = EditorPrefs.GetString(SessionKey + "_EDIT", "");
        _errorCount = 0;
        _errorLog.Clear();
        _playReport.Clear();
        _l2InitialPositions.Clear();
        Application.logMessageReceived -= OnPlayLog;
        Application.logMessageReceived += OnPlayLog;
    }

    private static void OnPlayLog(string cond, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            _errorCount++;
            _errorLog.AppendLine($"[{type}] {cond}");
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            _phaseStart = EditorApplication.timeSinceStartup;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            Application.logMessageReceived -= OnPlayLog;
            if (_validatingPlay)
            {
                _validatingPlay = false;
                bool prev = EditorPrefs.GetBool(PrevL2TestModeKey, false);
                if (prev) EditorPrefs.SetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, true);
                else EditorPrefs.DeleteKey(GodHandPlayModeRestartController.Level2TestModePrefKey);
                EditorPrefs.DeleteKey(PrevL2TestModeKey);
                EditorPrefs.DeleteKey(SessionKey + "_ACTIVE");
                EditorPrefs.DeleteKey(SessionKey + "_EDIT");
                GodHandPlayModeRestartController.EnsurePlayModeStartScene();
                if (SceneManager.GetActiveScene().path != CreationScenes[0])
                    EditorSceneManager.OpenScene(CreationScenes[0], OpenSceneMode.Single);
            }
        }
    }

    private static void RecordCreationLevel1Checks()
    {
        double avgFps = _frames > 0 ? _fpsSum / _frames : 0d;
        double avgMs = avgFps > 0d ? 1000.0 / avgFps : 0d;
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel1 (90 Frames) ===");
        _playReport.AppendLine($"AvgFPS: {avgFps:F1} | AvgFrameTimeMs: {avgMs:F2} | MinMs: {_minMs:F2} | MaxMs: {_maxMs:F2}");
        _playReport.AppendLine($"AvgDrawCalls: {_drawsSum / (double)_frames:F1} | AvgBatches: {_batchesSum / (double)_frames:F1} | AvgSetPass: {_setPassSum / (double)_frames:F1} | AvgInstancedBatched: {_instancedSum / (double)_frames:F1}");
        _playReport.AppendLine($"AvgTriangles: {_trisSum / (double)_frames:F0} | AvgVertices: {_vertsSum / (double)_frames:F0} | AvgShadowCasters: {_shadowCastersSum / (double)_frames:F1}");

        // Physics raycast check against mountain colliders & ground
        int mountainRayHits = 0;
        GameObject landscape = GameObject.Find("Open Creation Landscape");
        if (landscape != null)
        {
            for (int i = 0; i < landscape.transform.childCount; i++)
            {
                Transform p = landscape.transform.GetChild(i);
                if (p.name != "Distant Alpine Peak") continue;
                MeshCollider mc = p.GetComponent<MeshCollider>();
                if (mc != null && mc.Raycast(new Ray(p.position + Vector3.up * 60f, Vector3.down), out _, 90f))
                    mountainRayHits++;
            }
        }
        GameObject hands = GameObject.Find("GOD HAND Paired Hand Mesh");
        _playReport.AppendLine($"CL1Controller={(UnityEngine.Object.FindFirstObjectByType<CreationLevel1Controller>() != null)} | Sockets={UnityEngine.Object.FindObjectsByType<CreationLevel1Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length} | PairedHands={(hands != null && hands.activeInHierarchy)} | MountainColliderRaycasts={mountainRayHits}/11");
    }

    private static void CaptureLevel2InitialPositions()
    {
        _l2InitialPositions.Clear();
        foreach (var life in UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            _l2InitialPositions[life.GetInstanceID()] = life.transform.position;
    }

    private static void RecordCreationLevel2Checks()
    {
        CreationLevel2CreatureLife[] lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int fishCount = 0, fishMoved = 0, landCount = 0, landMoved = 0, insideMountain = 0;

        GameObject landscape = GameObject.Find("Open Creation Landscape");
        List<Collider> mountainCols = new List<Collider>();
        if (landscape != null)
        {
            for (int i = 0; i < landscape.transform.childCount; i++)
            {
                Transform c = landscape.transform.GetChild(i);
                if (c.name == "Distant Alpine Peak")
                {
                    Collider col = c.GetComponent<Collider>();
                    if (col != null) mountainCols.Add(col);
                }
            }
        }

        foreach (var life in lives)
        {
            bool moved = _l2InitialPositions.TryGetValue(life.GetInstanceID(), out Vector3 p0) && Vector3.Distance(p0, life.transform.position) > 0.05f;
            if (life.name.Contains("Fish"))
            {
                fishCount++;
                if (moved) fishMoved++;
            }
            else
            {
                landCount++;
                if (moved) landMoved++;
                // Check non-bird land creatures aren't inside mountain peak interiors
                if (!life.name.Contains("Bird"))
                {
                    foreach (Collider mc in mountainCols)
                    {
                        if (mc.bounds.Contains(life.transform.position) && Vector2.Distance(new Vector2(life.transform.position.x, life.transform.position.z), new Vector2(mc.transform.position.x, mc.transform.position.z)) < 5f)
                            insideMountain++;
                    }
                }
            }
        }

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        bool mountainPeakBlocked = !NavMesh.SamplePosition(new Vector3(-52f, 0f, 43f), out NavMeshHit peakHit, 2.0f, NavMesh.AllAreas);
        bool peakInteriorClear = !NavMesh.SamplePosition(new Vector3(-64f, 0f, 65f), out _, 2.0f, NavMesh.AllAreas);
        bool meadowWalkable = NavMesh.SamplePosition(new Vector3(40f, 0f, 42f), out _, 4f, NavMesh.AllAreas);

        StringBuilder peakDiag = new StringBuilder();
        if (landscape != null)
        {
            for (int i = 0; i < landscape.transform.childCount; i++)
            {
                Transform c = landscape.transform.GetChild(i);
                if (c.name != "Distant Alpine Peak") continue;
                var rens = c.GetComponentsInChildren<Renderer>(true);
                peakDiag.Append($"[{i}: pos={c.position} rens=({string.Join(",", rens.Select(r => r.enabled + ":" + r.bounds.center + "/" + r.bounds.extents))})] ");
                break;
            }
        }

        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel2 (Mountains, NavMesh & Creatures) ===");
        _playReport.AppendLine($"FishMoved={fishMoved}/{fishCount} | LandAndBirdMoved={landMoved}/{landCount} | LandCreaturesInsideMountain={insideMountain}");
        _playReport.AppendLine($"RuntimeNavMeshVerts={tri.vertices.Length} | MountainCenter(-52,43)Blocked={mountainPeakBlocked} (hit={peakHit.position} d={peakHit.distance:F2}) | Peak(-64,65)Blocked={peakInteriorClear} | EastMeadowWalkable={meadowWalkable}");
        _playReport.AppendLine($"FirstPeakRendererDiag: {peakDiag}");
    }

    private static void RecordCreationLevel3Checks()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel3 ===");
        _playReport.AppendLine($"CL3Controller={(ctrl != null ? "OK" : "MISSING")} | Zones={UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}");
    }

    private static void FinalizeCreationLevel4AndExit()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel4Controller>();
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel4 ===");
        _playReport.AppendLine($"CL4Controller={(ctrl != null ? "OK" : "MISSING")} | Zones={UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}");
        _playReport.AppendLine($"TotalRuntimeErrorsOrExceptions: {_errorCount}");
        if (_errorLog.Length > 0)
            _playReport.AppendLine(_errorLog.ToString());

        StringBuilder full = new StringBuilder();
        full.Append(_editSummary);
        full.Append(_playReport.ToString());
        File.WriteAllText(ReportFilePath, full.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage4] Validation complete -> {ReportFilePath} | Errors={_errorCount}");

        EditorApplication.isPlaying = false;
    }
}
#endif
