#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

/// <summary>
/// GOD HAND 2.0 Final Android / Quest 2 Pre-Build Auditor and Safe APK Builder.
/// Never clears or modifies PlayerPrefs, progression, persistent save data, or prior APKs.
/// </summary>
[InitializeOnLoad]
public static class GodHandQuest2FinalBuilder
{
    private const string CmdFilePath = "Library/GOD_HAND_BUILD_CMD.txt";
    private const string AuditReportPath = "Library/GOD_HAND_FINAL_PREBUILD_AUDIT.txt";
    private const string BuildReportPath = "Library/GOD_HAND_FINAL_BUILD_REPORT.txt";
    private const string OutputApkPath = "Builds/GOD_HAND_2.0_Quest2.apk";

    private static readonly string[] RequiredGameplayScenes =
    {
        "Assets/god hand.unity",
        "Assets/Scenes/CreationLevel1.unity",
        "Assets/Scenes/CreationLevel2.unity",
        "Assets/Scenes/CreationLevel3.unity",
        "Assets/Scenes/CreationLevel4.unity",
        "Assets/Scenes/DestroyerLevel1.unity",
        "Assets/Scenes/DestroyerLevel2.unity",
        "Assets/Scenes/DestroyerLevel3.unity",
        "Assets/Scenes/DestroyerLevel4.unity"
    };

    static GodHandQuest2FinalBuilder()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
    }

    private static void OnEditorUpdate()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling || !File.Exists(CmdFilePath))
            return;

        string cmd = File.ReadAllText(CmdFilePath).Trim();
        File.Delete(CmdFilePath);
        Debug.Log("[Quest2FinalBuilder] Executing command: " + cmd);

        if (cmd == "PREBUILD_AUDIT")
            RunPrebuildAudit();
        else if (cmd == "BUILD_APK")
            BuildFinalQuest2Apk();
    }

    [MenuItem("Tools/GOD HAND/Final Build/1. Run Pre-Build Audit")]
    public static void RunPrebuildAudit()
    {
        AssetDatabase.SaveAssets();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 FINAL ANDROID PRE-BUILD AUDIT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine($"Unity: {Application.unityVersion} | ActiveBuildTarget: {EditorUserBuildSettings.activeBuildTarget}");

        // 1. Open scenes dirty check
        bool anyDirtyScene = false;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            if (SceneManager.GetSceneAt(i).isDirty)
                anyDirtyScene = true;
        }
        sb.AppendLine($"OpenScenesClean (NotDirty): {!anyDirtyScene}");

        // 2. Build Settings check
        var enabledScenes = EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToList();
        sb.AppendLine();
        sb.AppendLine("=== BUILD SETTINGS SCENES ===");
        bool all9Included = true;
        foreach (string req in RequiredGameplayScenes)
        {
            bool inc = enabledScenes.Contains(req);
            if (!inc) all9Included = false;
            sb.AppendLine($"Scene {req}: Enabled={inc}");
        }
        sb.AppendLine($"AllMainAnd8GameplayScenesIncluded={all9Included} (TotalEnabled={enabledScenes.Count})");

        // 3. Android, ARM64, IL2CPP, AppID & Graphics APIs
        sb.AppendLine();
        sb.AppendLine("=== ANDROID PLAYER & XR SETTINGS ===");
        string appId = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
        ScriptingImplementation backend = PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android);
        AndroidArchitecture arch = PlayerSettings.Android.targetArchitectures;
        GraphicsDeviceType[] gfxApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
        AndroidSdkVersions minSdk = PlayerSettings.Android.minSdkVersion;
        AndroidSdkVersions tgtSdk = PlayerSettings.Android.targetSdkVersion;

        XRGeneralSettings androidXr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
        string activeLoaders = androidXr != null && androidXr.Manager != null && androidXr.Manager.activeLoaders != null
            ? string.Join(", ", androidXr.Manager.activeLoaders.Select(l => l != null ? l.name : "<null>"))
            : "<none>";
        OpenXRSettings oxrAndroid = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        string renderMode = oxrAndroid != null ? oxrAndroid.renderMode.ToString() : "<null>";

        sb.AppendLine($"ApplicationId={appId} | Backend={backend} | Arch={arch} | MinSDK={minSdk} | TargetSDK={tgtSdk}");
        sb.AppendLine($"GraphicsAPIs={string.Join(", ", gfxApis)} | MobileTextureSubtarget={EditorUserBuildSettings.androidBuildSubtarget}");
        sb.AppendLine($"XRAndroidLoaders=[{activeLoaders}] | OpenXRRenderMode={renderMode}");

        // 4. URP, Lighting, Texture Compression & Shaders
        sb.AppendLine();
        sb.AppendLine("=== URP, LIGHTING, TEXTURES, SHADERS & LODS ===");
        UniversalRenderPipelineAsset activeUrp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset ??
                                                GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        if (activeUrp != null)
        {
            sb.AppendLine($"ActiveURP={activeUrp.name} | HDR={activeUrp.supportsHDR} | MSAA={activeUrp.msaaSampleCount} | RenderScale={activeUrp.renderScale:F2} | ShadowDist={activeUrp.shadowDistance:F1} | ShadowCascades={activeUrp.shadowCascadeCount}");
        }
        sb.AppendLine($"QualityLevel={QualitySettings.names[QualitySettings.GetQualityLevel()]} | ColorSpace={PlayerSettings.colorSpace} | MipmapStreaming={QualitySettings.streamingMipmapsActive}");

        string[] customShaders =
        {
            "GodHand/QuestTerrainSplatURP",
            "GodHand/GrassFoliageURP",
            "GodHand/QuestWaterURP",
            "GodHand/MountainCliffURP"
        };
        int shaderErrors = 0;
        foreach (string shName in customShaders)
        {
            Shader sh = Shader.Find(shName);
            bool hasErr = sh == null || ShaderUtil.ShaderHasError(sh);
            if (hasErr) shaderErrors++;
            sb.AppendLine($"Shader {shName}: Found={sh != null} HasError={hasErr}");
        }

        // Check textures under Assets/GOD_HAND
        int texTotal = 0, texOver2k = 0, texAndroidOverridden = 0, texUncompressed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/GOD_HAND" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            TextureImporter imp = AssetImporter.GetAtPath(p) as TextureImporter;
            if (imp == null) continue;
            texTotal++;
            TextureImporterPlatformSettings androidPS = imp.GetPlatformTextureSettings("Android");
            int maxSz = androidPS.overridden ? androidPS.maxTextureSize : imp.maxTextureSize;
            if (maxSz > 2048) texOver2k++;
            if (androidPS.overridden) texAndroidOverridden++;
            if (imp.textureCompression == TextureImporterCompression.Uncompressed &&
                (!androidPS.overridden || androidPS.format == TextureImporterFormat.RGBA32 || androidPS.format == TextureImporterFormat.RGB24))
                texUncompressed++;
        }
        sb.AppendLine($"GOD_HAND Textures={texTotal} | MaxSize>2048={texOver2k} | AndroidOverrideCount={texAndroidOverridden} | Uncompressed={texUncompressed}");

        // Check LODGroups across CreationLevel1 & DestroyerLevel1 quickly
        string orig = SceneManager.GetActiveScene().path;
        Scene cl1 = EditorSceneManager.OpenScene("Assets/Scenes/CreationLevel1.unity", OpenSceneMode.Single);
        int lodCount = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.AppendLine($"CreationLevel1: LODGroups={lodCount} | Lights={lights.Length} (Dir={lights.Count(l => l.type == LightType.Directional)})");
        if (!string.IsNullOrEmpty(orig) && File.Exists(orig))
            EditorSceneManager.OpenScene(orig, OpenSceneMode.Single);

        // 5. Save & Previous APKs preservation check
        sb.AppendLine();
        sb.AppendLine("=== SAVE COMPATIBILITY & PREVIOUS APKS ===");
        sb.AppendLine($"PlayerPrefsKeysPresent: CU={PlayerPrefs.HasKey("CreationUnlockedLevel")} DU={PlayerPrefs.HasKey("DestroyerUnlockedLevel")} CM={PlayerPrefs.HasKey("CreationCompletedLevelsMask")} DM={PlayerPrefs.HasKey("DestroyerCompletedLevelsMask")}");
        sb.AppendLine($"PersistentDataPath={Application.persistentDataPath}");
        sb.AppendLine($"ExistingV1={File.Exists("Builds/GOD_HAND_Quest2.apk")} | ExistingV2={File.Exists("Builds/GOD_HAND_Quest2_v2.apk")} | TargetAPK={OutputApkPath}");
        sb.AppendLine($"ShaderErrors={shaderErrors}");

        File.WriteAllText(AuditReportPath, sb.ToString(), Encoding.UTF8);
        Debug.Log("[Quest2FinalBuilder] Pre-build audit saved to " + AuditReportPath);
    }

    [MenuItem("Tools/GOD HAND/Final Build/2. Build GOD_HAND_2.0_Quest2.apk")]
    public static void BuildFinalQuest2Apk()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before building the Quest 2 APK.");

        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Builds");

        string fullApkPath = Path.Combine(Directory.GetCurrentDirectory(), OutputApkPath);
        string[] scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled && File.Exists(s.path))
            .Select(s => s.path)
            .ToArray();

        if (scenes.Length < 9)
            throw new InvalidOperationException($"Expected >= 9 enabled scenes in Build Settings, found {scenes.Length}.");

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = fullApkPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        BuildSummary sum = report.summary;

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 FINAL QUEST 2 APK BUILD REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine($"Result: {sum.result}");
        sb.AppendLine($"OutputPath: {sum.outputPath}");
        sb.AppendLine($"SizeBytes: {sum.totalSize} ({sum.totalSize / (1024f * 1024f):F2} MB)");
        sb.AppendLine($"TotalTimeSec: {sum.totalTime.TotalSeconds:F1}");
        sb.AppendLine($"TotalErrors: {sum.totalErrors} | TotalWarnings: {sum.totalWarnings}");
        sb.AppendLine($"ScenesBuilt ({scenes.Length}): {string.Join(", ", scenes)}");

        // Capture any warning or error messages emitted in build steps
        sb.AppendLine();
        sb.AppendLine("=== BUILD STEP DIAGNOSTICS (WARNINGS & ERRORS) ===");
        int msgCount = 0;
        foreach (BuildStep step in report.steps)
        {
            foreach (BuildStepMessage m in step.messages)
            {
                if (m.type == LogType.Warning || m.type == LogType.Error || m.type == LogType.Exception || m.type == LogType.Assert)
                {
                    sb.AppendLine($"[{m.type}] ({step.name}) {m.content}");
                    msgCount++;
                }
            }
        }
        if (msgCount == 0)
            sb.AppendLine("No step warnings or errors recorded.");

        File.WriteAllText(BuildReportPath, sb.ToString(), Encoding.UTF8);
        Debug.Log($"[Quest2FinalBuilder] Build finished: Result={sum.result}, Errors={sum.totalErrors}, Warnings={sum.totalWarnings}, Size={sum.totalSize / (1024f * 1024f):F2} MB -> {OutputApkPath}");
    }
}
#endif
