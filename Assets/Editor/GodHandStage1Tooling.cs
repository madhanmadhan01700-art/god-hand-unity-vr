#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Stage 1 audit, baseline capture, Quest 2 URP/lighting foundation optimizer, and Play Mode validator.
/// Non-intrusive: keeps gameplay, creature AI, hands, and save systems untouched.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage1Tooling
{
    private const string CommandFilePath = "Library/GOD_HAND_STAGE1_CMD.txt";
    private const string BaselineReportPath = "Library/GOD_HAND_STAGE1_BASELINE_REPORT.txt";
    private const string ValidationReportPath = "Library/GOD_HAND_STAGE1_VALIDATION_REPORT.txt";
    private const string PerfUrpPath = "Assets/Settings/Project Configuration/Performance URP Config.asset";
    private const string QualityUrpPath = "Assets/Settings/Project Configuration/Quality URP Config.asset";
    private const string SessionStateKey = "GODHAND_STAGE1_PLAY_VALIDATION_STATE";

    private static readonly string[] CreationScenes =
    {
        "Assets/Scenes/CreationLevel1.unity",
        "Assets/Scenes/CreationLevel2.unity",
        "Assets/Scenes/CreationLevel3.unity",
        "Assets/Scenes/CreationLevel4.unity"
    };

    private static string _pendingPlayMode; // "BASELINE" or "VALIDATE"
    private static int _playPhase; // 0 = wait menu, 1 = wait CL1 loaded, 2 = warmup, 3 = sampling
    private static double _phaseStartTime;
    private static int _sampleFrames;
    private static double _fpsSum;
    private static float _minFrameMs;
    private static float _maxFrameMs;
    private static long _drawCallsSum;
    private static long _batchesSum;
    private static long _setPassSum;
    private static long _trisSum;
    private static long _vertsSum;
    private static long _shadowCastersSum;
    private static long _staticBatchSum;
    private static long _dynamicBatchSum;
    private static long _instancedBatchSum;
    private static int _errorLogCount;
    private static readonly StringBuilder _capturedLogs = new StringBuilder();
    private static string _editModeAuditBuffer = string.Empty;

    static GodHandStage1Tooling()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        RestorePlayValidationStateIfReloaded();
    }

    [MenuItem("Tools/GOD HAND/Stage 1/1. Capture Visual & Performance Baseline")]
    public static void MenuCaptureBaseline()
    {
        StartBaselineOrValidate("BASELINE");
    }

    [MenuItem("Tools/GOD HAND/Stage 1/2. Optimize URP & Quest 2 Lighting Foundation")]
    public static void MenuApplyStage1Lighting()
    {
        ApplyStage1LightingFoundation();
    }

    [MenuItem("Tools/GOD HAND/Stage 1/3. Validate Compilation & Level 1 Play Mode")]
    public static void MenuValidateStage1()
    {
        StartBaselineOrValidate("VALIDATE");
    }

    private static void OnEditorUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CommandFilePath))
        {
            string cmd = File.ReadAllText(CommandFilePath).Trim();
            File.Delete(CommandFilePath);
            Debug.Log("[Stage1] Executing command: " + cmd);
            if (cmd == "BASELINE")
                StartBaselineOrValidate("BASELINE");
            else if (cmd == "APPLY_STAGE1_LIGHTING")
                ApplyStage1LightingFoundation();
            else if (cmd == "VALIDATE_STAGE1")
                StartBaselineOrValidate("VALIDATE");
        }

        if (!EditorApplication.isPlaying || string.IsNullOrEmpty(_pendingPlayMode))
            return;

        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        if (_playPhase == 0)
        {
            if (now - _phaseStartTime < 0.6d)
                return;

            // Load CreationLevel1 inside the live fresh Play Mode session cleanly.
            if (active.name != "CreationLevel1")
                SceneManager.LoadScene("CreationLevel1");
            _playPhase = 1;
            _phaseStartTime = now;
            return;
        }

        if (_playPhase == 1)
        {
            if (active.name != "CreationLevel1")
                return;
            if (now - _phaseStartTime < 1.5d)
                return;

            _playPhase = 2;
            _sampleFrames = 0;
            _fpsSum = 0d;
            _minFrameMs = float.MaxValue;
            _maxFrameMs = 0f;
            _drawCallsSum = 0;
            _batchesSum = 0;
            _setPassSum = 0;
            _trisSum = 0;
            _vertsSum = 0;
            _shadowCastersSum = 0;
            _staticBatchSum = 0;
            _dynamicBatchSum = 0;
            _instancedBatchSum = 0;
            _phaseStartTime = now;
            return;
        }

        if (_playPhase == 2)
        {
            float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            float ms = dt * 1000f;
            _fpsSum += 1.0d / dt;
            if (ms < _minFrameMs) _minFrameMs = ms;
            if (ms > _maxFrameMs) _maxFrameMs = ms;

            _drawCallsSum += UnityStats.drawCalls;
            _batchesSum += UnityStats.batches;
            _setPassSum += UnityStats.setPassCalls;
            _trisSum += UnityStats.triangles;
            _vertsSum += UnityStats.vertices;
            _shadowCastersSum += UnityStats.shadowCasters;
            _staticBatchSum += UnityStats.staticBatchedDrawCalls;
            _dynamicBatchSum += UnityStats.dynamicBatchedDrawCalls;
            _instancedBatchSum += UnityStats.instancedBatchedDrawCalls;
            _sampleFrames++;

            if (_sampleFrames >= 90)
            {
                FinalizePlayValidationAndExit();
            }
        }
    }

    private static void StartBaselineOrValidate(string mode)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Already in Play Mode.");

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 STAGE 1 REPORT (" + mode + ") ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("Unity: " + Application.unityVersion + " | BuildTarget: " + EditorUserBuildSettings.activeBuildTarget);
        AppendUrpAudit(sb);
        AppendCreationScenesAudit(sb);

        _editModeAuditBuffer = sb.ToString();
        _pendingPlayMode = mode;
        _playPhase = 0;
        _errorLogCount = 0;
        _capturedLogs.Clear();

        EditorPrefs.SetString(SessionStateKey + "_MODE", mode);
        EditorPrefs.SetString(SessionStateKey + "_AUDIT", _editModeAuditBuffer);

        Application.logMessageReceived -= OnPlayLogMessage;
        Application.logMessageReceived += OnPlayLogMessage;
        EditorApplication.isPlaying = true;
    }

    private static void RestorePlayValidationStateIfReloaded()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        string mode = EditorPrefs.GetString(SessionStateKey + "_MODE", "");
        if (string.IsNullOrEmpty(mode))
            return;

        _pendingPlayMode = mode;
        _editModeAuditBuffer = EditorPrefs.GetString(SessionStateKey + "_AUDIT", "");
        _playPhase = 0;
        _phaseStartTime = EditorApplication.timeSinceStartup;
        _errorLogCount = 0;
        _capturedLogs.Clear();
        Application.logMessageReceived -= OnPlayLogMessage;
        Application.logMessageReceived += OnPlayLogMessage;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            _phaseStartTime = EditorApplication.timeSinceStartup;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            Application.logMessageReceived -= OnPlayLogMessage;
            if (!string.IsNullOrEmpty(_pendingPlayMode))
            {
                _pendingPlayMode = null;
                EditorPrefs.DeleteKey(SessionStateKey + "_MODE");
                EditorPrefs.DeleteKey(SessionStateKey + "_AUDIT");
                // Leave CreationLevel1 open in Edit view for inspection.
                if (SceneManager.GetActiveScene().path != CreationScenes[0])
                    EditorSceneManager.OpenScene(CreationScenes[0], OpenSceneMode.Single);
            }
        }
    }

    private static void OnPlayLogMessage(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            _errorLogCount++;
            _capturedLogs.AppendLine("[" + type + "] " + condition);
        }
    }

    private static void FinalizePlayValidationAndExit()
    {
        StringBuilder sb = new StringBuilder();
        sb.Append(_editModeAuditBuffer);
        sb.AppendLine();
        sb.AppendLine("=== PLAY MODE RUNTIME CHECK (CreationLevel1) ===");
        sb.AppendLine("FramesSampled: " + _sampleFrames);
        double avgFps = _sampleFrames > 0 ? _fpsSum / _sampleFrames : 0d;
        double avgMs = avgFps > 0d ? 1000.0 / avgFps : 0d;
        sb.AppendLine($"AvgFPS: {avgFps:F1} | AvgFrameTimeMs: {avgMs:F2} | MinFrameMs: {_minFrameMs:F2} | MaxFrameMs: {_maxFrameMs:F2}");
        sb.AppendLine($"AvgDrawCalls: {_drawCallsSum / (double)_sampleFrames:F1} | AvgBatches: {_batchesSum / (double)_sampleFrames:F1} | AvgSetPassCalls: {_setPassSum / (double)_sampleFrames:F1}");
        sb.AppendLine($"AvgTriangles: {_trisSum / (double)_sampleFrames:F0} | AvgVertices: {_vertsSum / (double)_sampleFrames:F0} | AvgShadowCasters: {_shadowCastersSum / (double)_sampleFrames:F1}");
        sb.AppendLine($"AvgStaticBatched: {_staticBatchSum / (double)_sampleFrames:F1} | AvgDynamicBatched: {_dynamicBatchSum / (double)_sampleFrames:F1} | AvgInstancedBatched: {_instancedBatchSum / (double)_sampleFrames:F1}");

        CreationLevel1Controller l1Ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel1Controller>();
        CreationLevel1Socket[] sockets = UnityEngine.Object.FindObjectsByType<CreationLevel1Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        CreationLevel1Token[] tokens = UnityEngine.Object.FindObjectsByType<CreationLevel1Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        XROrigin xrOrigin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
        GodHandControllerHands handsDriver = UnityEngine.Object.FindFirstObjectByType<GodHandControllerHands>();
        GameObject pairedHandsMesh = GameObject.Find("GOD HAND Paired Hand Mesh");
        SkinnedMeshRenderer[] handRenderers = pairedHandsMesh != null
            ? pairedHandsMesh.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            : (xrOrigin != null ? xrOrigin.GetComponentsInChildren<SkinnedMeshRenderer>(true) : Array.Empty<SkinnedMeshRenderer>());
        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider terrainCol = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;

        sb.AppendLine($"CreationLevel1Controller: {(l1Ctrl != null ? "OK" : "MISSING")}");
        sb.AppendLine($"Sockets: {sockets.Length} | Tokens: {tokens.Length}");
        sb.AppendLine($"Terrain: {(terrainObj != null ? "OK" : "MISSING")} | MeshCollider: {(terrainCol != null && terrainCol.sharedMesh != null ? "OK bounds=" + terrainCol.bounds.size : "MISSING")}");
        sb.AppendLine($"XROrigin: {(xrOrigin != null ? xrOrigin.name : "MISSING")} | MainCamera: {(Camera.main != null ? Camera.main.name : "MISSING")}");
        sb.AppendLine($"GodHandControllerHands: {(handsDriver != null ? "OK active=" + handsDriver.gameObject.activeInHierarchy : "MISSING")} | PairedHandMesh={(pairedHandsMesh != null ? "OK active=" + pairedHandsMesh.activeInHierarchy : "MISSING")} | HandSkinnedRenderers={handRenderers.Length} (enabled={handRenderers.Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy)})");
        sb.AppendLine($"RuntimeErrorsOrExceptions: {_errorLogCount}");
        if (_capturedLogs.Length > 0)
            sb.AppendLine(_capturedLogs.ToString());

        string outPath = _pendingPlayMode == "BASELINE" ? BaselineReportPath : ValidationReportPath;
        File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage1] {_pendingPlayMode} report saved to {outPath}. AvgFPS={avgFps:F1}, DrawCalls={_drawCallsSum / (double)_sampleFrames:F1}, Batches={_batchesSum / (double)_sampleFrames:F1}, Tris={_trisSum / (double)_sampleFrames:F0}, Hands={(handsDriver != null)}, Errors={_errorLogCount}");

        EditorPrefs.DeleteKey(SessionStateKey + "_MODE");
        EditorPrefs.DeleteKey(SessionStateKey + "_AUDIT");
        EditorApplication.isPlaying = false;
    }

    private static void AppendUrpAudit(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("=== URP & QUALITY AUDIT ===");
        UniversalRenderPipelineAsset activeUrp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
            ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        sb.AppendLine("QualityLevel: " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " (AndroidDefault=" + QualitySettings.GetQualityLevel() + ")");
        if (activeUrp != null)
        {
            sb.AppendLine($"ActiveURP: {activeUrp.name} | MSAA={activeUrp.msaaSampleCount} | HDR={activeUrp.supportsHDR} | RenderScale={activeUrp.renderScale} | DepthTex={activeUrp.supportsCameraDepthTexture} | OpaqueTex={activeUrp.supportsCameraOpaqueTexture} | ShadowDist={activeUrp.shadowDistance} | ShadowCascades={activeUrp.shadowCascadeCount} | SRPBatcher={activeUrp.useSRPBatcher}");
        }
        LogUrpAssetDetails(sb, AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PerfUrpPath), "PerformanceURP");
        LogUrpAssetDetails(sb, AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(QualityUrpPath), "QualityURP");
    }

    private static void LogUrpAssetDetails(StringBuilder sb, UniversalRenderPipelineAsset urp, string label)
    {
        if (urp == null) return;
        SerializedObject so = new SerializedObject(urp);
        int shadowRes = so.FindProperty("m_MainLightShadowmapResolution")?.intValue ?? -1;
        float normalBias = so.FindProperty("m_ShadowNormalBias")?.floatValue ?? -1f;
        float depthBias = so.FindProperty("m_ShadowDepthBias")?.floatValue ?? -1f;
        int softQual = so.FindProperty("m_SoftShadowQuality")?.intValue ?? -1;
        sb.AppendLine($"{label} ({urp.name}): MSAA={urp.msaaSampleCount}, HDR={urp.supportsHDR}, ShadowDist={urp.shadowDistance}, ShadowRes={shadowRes}, Cascades={urp.shadowCascadeCount}, SoftQual={softQual}, DepthBias={depthBias}, NormalBias={normalBias}, SRPBatcher={urp.useSRPBatcher}");
    }

    private static void AppendCreationScenesAudit(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("=== CREATION LEVELS 1-4 VISUAL & GEOMETRY BASELINE ===");
        string origPath = SceneManager.GetActiveScene().path;
        foreach (string path in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            MeshRenderer[] mrs = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            SkinnedMeshRenderer[] smrs = UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            ReflectionProbe[] probes = UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            ParticleSystem[] pss = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            long totalTris = 0;
            long totalVerts = 0;
            HashSet<Material> mats = new HashSet<Material>();
            HashSet<string> shaders = new HashSet<string>();
            int shadowCasters = 0;
            foreach (MeshRenderer mr in mrs)
            {
                if (mr.shadowCastingMode != ShadowCastingMode.Off) shadowCasters++;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    totalVerts += mf.sharedMesh.vertexCount;
                    totalTris += GetSafeTriCount(mf.sharedMesh);
                }
                foreach (Material m in mr.sharedMaterials)
                {
                    if (m == null) continue;
                    mats.Add(m);
                    if (m.shader != null) shaders.Add(m.shader.name);
                }
            }
            Light dirLight = lights.FirstOrDefault(l => l.type == LightType.Directional);
            string skyName = RenderSettings.skybox != null ? RenderSettings.skybox.name + " (" + RenderSettings.skybox.shader.name + ")" : "None";

            sb.AppendLine($"[{s.name}] MeshRenderers={mrs.Length}, Skinned={smrs.Length}, Verts={totalVerts}, Tris={totalTris}, Mats={mats.Count}, Shaders={shaders.Count}, ShadowCasters={shadowCasters}, Lights={lights.Length}, ReflProbes={probes.Length}, ParticleSystems={pss.Length}");
            sb.AppendLine($"  Sky={skyName} | Fog={RenderSettings.fog} ({RenderSettings.fogMode} {RenderSettings.fogStartDistance}-{RenderSettings.fogEndDistance} col={RenderSettings.fogColor})");
            sb.AppendLine($"  AmbientMode={RenderSettings.ambientMode} Sky={RenderSettings.ambientSkyColor} Equator={RenderSettings.ambientEquatorColor} Ground={RenderSettings.ambientGroundColor}");
            if (dirLight != null)
            {
                sb.AppendLine($"  DirLight: int={dirLight.intensity:F2} col={dirLight.color} shadows={dirLight.shadows} strength={dirLight.shadowStrength:F2} bias={dirLight.shadowBias:F3} nBias={dirLight.shadowNormalBias:F2} rot={dirLight.transform.eulerAngles}");
            }
        }
        if (!string.IsNullOrEmpty(origPath) && File.Exists(origPath))
            EditorSceneManager.OpenScene(origPath, OpenSceneMode.Single);
    }

    private static long GetSafeTriCount(Mesh mesh)
    {
        if (mesh == null) return 0;
        long tris = 0;
        for (int i = 0; i < mesh.subMeshCount; i++)
            tris += mesh.GetIndexCount(i) / 3;
        return tris;
    }

    public static void ApplyStage1LightingFoundation()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before modifying URP/lighting settings.");

        // 1. Optimize Performance URP Config (Quest 2 Android target)
        OptimizeUrpAsset(PerfUrpPath, shadowRes: 2048, shadowDist: 38f, shadowCascades: 1, softQual: 1, normalBias: 1.0f);
        // 2. Optimize Quality URP Config (Editor / Desktop matching outdoor distance)
        OptimizeUrpAsset(QualityUrpPath, shadowRes: 2048, shadowDist: 55f, shadowCascades: 1, softQual: 2, normalBias: 1.0f);

        // 3. Optimize DayInTheClouds4k & CasualDay4K Android texture size override (1024px saves VRAM cleanly for Quest 2 skybox)
        SetAndroidTextureLimit("Assets/SkySeries Freebie/FreebieHdri/DayInTheClouds4k.hdr", 1024);
        SetAndroidTextureLimit("Assets/SkySeries Freebie/FreebieHdri/CasualDay4K.hdr", 1024);

        // 4. Optimize CreationLevel1..4 lighting foundation (zero object movement or terrain/prefab replacement)
        string origPath = SceneManager.GetActiveScene().path;
        foreach (string scenePath in CreationScenes)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Light dirLight = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(l => l.type == LightType.Directional);
            if (dirLight != null)
            {
                Undo.RecordObject(dirLight, "Stage 1 Quest 2 Lighting");
                dirLight.color = new Color(1.0f, 0.95f, 0.87f, 1.0f);
                dirLight.intensity = 1.25f;
                dirLight.shadows = LightShadows.Soft;
                dirLight.shadowStrength = 0.78f;
                dirLight.shadowBias = 0.03f;
                dirLight.shadowNormalBias = 0.6f;
                EditorUtility.SetDirty(dirLight);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.75f, 0.95f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.56f, 0.68f, 0.78f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.35f, 0.28f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.81f, 0.93f, 1f);
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 155f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.defaultReflectionResolution = 128;

            DynamicGI.UpdateEnvironment();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Failed to save scene: " + scenePath);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!string.IsNullOrEmpty(origPath) && File.Exists(origPath))
            EditorSceneManager.OpenScene(origPath, OpenSceneMode.Single);
        else
            EditorSceneManager.OpenScene(CreationScenes[0], OpenSceneMode.Single);

        Debug.Log("[Stage1] URP & Quest 2 lighting foundation applied across Performance/Quality URP configs, SkySeries Android overrides, and CreationLevel1-4.");
    }

    private static void OptimizeUrpAsset(string assetPath, int shadowRes, float shadowDist, int shadowCascades, int softQual, float normalBias)
    {
        UniversalRenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
        if (asset == null)
            throw new FileNotFoundException("Missing URP asset: " + assetPath);

        SerializedObject so = new SerializedObject(asset);
        SetIntIfPresent(so, "m_MainLightShadowmapResolution", shadowRes);
        SetFloatIfPresent(so, "m_ShadowDistance", shadowDist);
        SetIntIfPresent(so, "m_ShadowCascadeCount", shadowCascades);
        SetIntIfPresent(so, "m_SoftShadowQuality", softQual);
        SetFloatIfPresent(so, "m_ShadowNormalBias", normalBias);
        SetFloatIfPresent(so, "m_ShadowDepthBias", 1.0f);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
    }

    private static void SetIntIfPresent(SerializedObject so, string propName, int value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.intValue = value;
    }

    private static void SetFloatIfPresent(SerializedObject so, string propName, float value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null) prop.floatValue = value;
    }

    private static void SetAndroidTextureLimit(string texPath, int maxSize)
    {
        TextureImporter importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer == null) return;
        TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = maxSize;
        android.textureCompression = TextureImporterCompression.Compressed;
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }
}
#endif
