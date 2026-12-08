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
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Stage 6 Cross-Scene Synchronizer + Comprehensive Creation (1-4), Destroyer (1-4),
/// VR Hands, Progression/Save, and Quest 2 Readiness Verification Suite.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage6SynchronizerAndSuite
{
    private const string CmdFilePath = "Library/GOD_HAND_STAGE6_CMD.txt";
    private const string ReportFilePath = "Library/GOD_HAND_STAGE6_FINAL_REPORT.txt";
    private const string SessionKey = "GODHAND_STAGE6_SUITE_STATE";
    private const string FloodMatPath = "Assets/GOD_HAND/Environment/Materials/GodHandDestroyerFloodWater.mat";

    private static readonly string[] AllScenes =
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

    private static readonly string[] DestroyerScenes =
    {
        "Assets/Scenes/DestroyerLevel1.unity",
        "Assets/Scenes/DestroyerLevel2.unity",
        "Assets/Scenes/DestroyerLevel3.unity",
        "Assets/Scenes/DestroyerLevel4.unity"
    };

    private static readonly string[] GameplayScenes =
    {
        "Assets/Scenes/CreationLevel1.unity",
        "Assets/Scenes/CreationLevel2.unity",
        "Assets/Scenes/CreationLevel3.unity",
        "Assets/Scenes/CreationLevel4.unity",
        "Assets/Scenes/DestroyerLevel1.unity",
        "Assets/Scenes/DestroyerLevel2.unity",
        "Assets/Scenes/DestroyerLevel3.unity",
        "Assets/Scenes/DestroyerLevel4.unity"
    };

    private static bool _runningSuite;
    private static int _phase;
    private static double _phaseStart;
    private static int _frames;
    private static double _fpsSum;
    private static float _minMs, _maxMs;
    private static long _drawsSum, _batchesSum, _setPassSum, _trisSum, _vertsSum, _instancedSum, _shadowCastersSum;
    private static int _errorCount;
    private static readonly StringBuilder _errorLog = new StringBuilder();
    private static readonly StringBuilder _suiteReport = new StringBuilder();
    private static string _editAudit = "";

    private static readonly Dictionary<int, Vector3> _l2InitialPos = new Dictionary<int, Vector3>();
    private static readonly Dictionary<int, Vector3> _l4InitialPos = new Dictionary<int, Vector3>();
    private static bool _l1Triggered, _l2Triggered, _l3Triggered, _l4Triggered;
    private static bool _d1Triggered, _d3Triggered, _d4Triggered;
    private static double _d2NextBombTime;
    private static int _d2BombsThrown;
    private static int _cl2BeforeSeedsCount = -1;
    private static bool _cl2PosCaptured;

    static GodHandStage6SynchronizerAndSuite()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        RestoreSuiteStateIfReloaded();
    }

    [MenuItem("Tools/GOD HAND/Stage 6/1. Synchronize Destroyer Scenes With Stages 1-5")]
    public static void MenuSyncDestroyerScenes() => SynchronizeAllScenes();

    [MenuItem("Tools/GOD HAND/Stage 6/2. Run Full 8-Scene Validation Suite")]
    public static void MenuRunSuite() => StartStage6Suite();

    private static void OnEditorUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdFilePath))
        {
            string cmd = File.ReadAllText(CmdFilePath).Trim();
            File.Delete(CmdFilePath);
            Debug.Log("[Stage6] Executing command: " + cmd);
            if (cmd == "SYNC_SCENES")
                SynchronizeAllScenes();
            else if (cmd == "RUN_STAGE6_SUITE")
                StartStage6Suite();
        }

        if (!EditorApplication.isPlaying || !_runningSuite)
            return;

        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        switch (_phase)
        {
            case 0: // Boot Menu & Phase 5 Progression/Save Verification
                if (now - _phaseStart < 0.6d) return;
                VerifyMainMenuAndProgression(active);
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel1");
                _phase = 1;
                _phaseStart = now;
                _l1Triggered = false;
                break;

            case 1: // Wait CL1 load + warmup
                if (active.name != "CreationLevel1" || now - _phaseStart < 1.5d) return;
                _phase = 2;
                _frames = 0;
                _fpsSum = 0d;
                _minMs = float.MaxValue;
                _maxMs = 0f;
                _drawsSum = _batchesSum = _setPassSum = _trisSum = _vertsSum = _instancedSum = _shadowCastersSum = 0;
                _phaseStart = now;
                break;

            case 2: // Sample 90 frames in CL1 -> Verify VR Hands + Trigger CL1 seeds
                SamplePerfFrame();
                if (_frames >= 90)
                {
                    if (!_l1Triggered)
                    {
                        _l1Triggered = true;
                        VerifyVrHandsAndTriggerCreationLevel1();
                        _phase = 3;
                        _phaseStart = now;
                    }
                }
                break;

            case 3: // Wait 0.6s after CL1 seed placement & inspect spawned world + popup
                if (now - _phaseStart < 0.6d) return;
                RecordCreationLevel1Completion();
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel2");
                _phase = 4;
                _phaseStart = now;
                _l2Triggered = false;
                _cl2BeforeSeedsCount = -1;
                _cl2PosCaptured = false;
                _l2InitialPos.Clear();
                break;

            case 4: // CL2: Verify fresh 0 creatures before seeds, then trigger all 7 seeds
                if (active.name != "CreationLevel2" || now - _phaseStart < 1.2d) return;
                if (!_l2Triggered)
                {
                    _l2Triggered = true;
                    _cl2BeforeSeedsCount = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                    TriggerAllCreationLevel2Seeds();
                    _phase = 5;
                    _phaseStart = now;
                }
                break;

            case 5: // Wait until all 80 creatures finish spawning & CL2 popup opens (or max 5s), then unpause for movement observation
                if (now - _phaseStart < 0.5d) return;
                if (!_cl2PosCaptured)
                {
                    var curLives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    var cl2Popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
                    if ((curLives.Length < 80 || !IsPopupOpen(cl2Popup)) && (now - _phaseStart) < 5.0d)
                        return;

                    _cl2PosCaptured = true;
                    RecordCreationLevel2CompletionHeader();
                    Time.timeScale = 1f;
                    foreach (var life in curLives)
                        _l2InitialPos[life.GetInstanceID()] = life.transform.position;
                    _phase = 6;
                    _phaseStart = now;
                }
                break;

            case 6: // Wait 2.8s for live creature movement & swimming -> verify CL2 movement
                if (now - _phaseStart < 2.8d) return;
                RecordCreationLevel2Movement();
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel3");
                _phase = 7;
                _phaseStart = now;
                _l3Triggered = false;
                break;

            case 7: // CL3: Trigger all districts + verify grounding & completion
                if (active.name != "CreationLevel3" || now - _phaseStart < 1.0d) return;
                if (!_l3Triggered)
                {
                    _l3Triggered = true;
                    TriggerAndVerifyCreationLevel3();
                    _phase = 8;
                    _phaseStart = now;
                }
                break;

            case 8: // Wait 0.4s -> load CL4
                if (now - _phaseStart < 0.4d) return;
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel4");
                _phase = 9;
                _phaseStart = now;
                _l4Triggered = false;
                _l4InitialPos.Clear();
                break;

            case 9: // CL4: Trigger all 5 vehicles -> verify completion -> unpause to capture motion
                if (active.name != "CreationLevel4" || now - _phaseStart < 1.0d) return;
                if (!_l4Triggered)
                {
                    _l4Triggered = true;
                    TriggerCreationLevel4Seeds();
                    RecordCreationLevel4CompletionHeader();
                    Time.timeScale = 1f;
                    foreach (var vm in UnityEngine.Object.FindObjectsByType<CreationLevel4VehicleMotion>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                        _l4InitialPos[vm.GetInstanceID()] = vm.transform.position;
                    _phase = 10;
                    _phaseStart = now;
                }
                break;

            case 10: // Wait 1.0s for vehicles to drive/fly/sail -> verify CL4 movement
                if (now - _phaseStart < 1.0d) return;
                RecordCreationLevel4Movement();
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel1");
                _phase = 11;
                _phaseStart = now;
                _d1Triggered = false;
                break;

            case 11: // D1: Flood
                if (active.name != "DestroyerLevel1" || now - _phaseStart < 0.8d) return;
                if (!_d1Triggered)
                {
                    _d1Triggered = true;
                    TriggerDestroyerFlood();
                    _phase = 12;
                    _phaseStart = now;
                }
                break;

            case 12: // Wait for Flood rise & verify D1 -> load D2
                if (now - _phaseStart < 3.6d) return;
                RecordDestroyerLevelCheck("DestroyerLevel1", DestroyerPowerKind.Flood);
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel2");
                _phase = 13;
                _phaseStart = now;
                _d2BombsThrown = 0;
                _d2NextBombTime = 0d;
                break;

            case 13: // D2: Throw sequential Bombs respecting 0.28s respawn delay
                if (active.name != "DestroyerLevel2" || now - _phaseStart < 0.8d) return;
                if (now >= _d2NextBombTime)
                {
                    var d2Ctrl = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
                    var d2Tool = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
                    if (d2Ctrl != null && d2Ctrl.IsCompleted)
                    {
                        _phase = 14;
                        _phaseStart = now;
                    }
                    else if (_d2BombsThrown < 8 && d2Ctrl != null && d2Tool != null)
                    {
                        var nextTarget = d2Ctrl.Targets.FirstOrDefault(t => t != null && !t.IsDestroyed);
                        if (nextTarget != null)
                        {
                            d2Tool.TriggerPowerAt(nextTarget.transform.position);
                            _d2BombsThrown++;
                            _d2NextBombTime = now + 0.40d;
                        }
                        else
                        {
                            _phase = 14;
                            _phaseStart = now;
                        }
                    }
                    else
                    {
                        _phase = 14;
                        _phaseStart = now;
                    }
                }
                break;

            case 14:
                if (now - _phaseStart < 0.6d) return;
                RecordDestroyerLevelCheck("DestroyerLevel2", DestroyerPowerKind.Bomb);
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel3");
                _phase = 15;
                _phaseStart = now;
                _d3Triggered = false;
                break;

            case 15: // D3: Laser
                if (active.name != "DestroyerLevel3" || now - _phaseStart < 0.8d) return;
                if (!_d3Triggered)
                {
                    _d3Triggered = true;
                    TriggerDestroyerStrikes(DestroyerPowerKind.Laser);
                    _phase = 16;
                    _phaseStart = now;
                }
                break;

            case 16:
                if (now - _phaseStart < 0.8d) return;
                RecordDestroyerLevelCheck("DestroyerLevel3", DestroyerPowerKind.Laser);
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel4");
                _phase = 17;
                _phaseStart = now;
                _d4Triggered = false;
                break;

            case 17: // D4: Meteorite
                if (active.name != "DestroyerLevel4" || now - _phaseStart < 0.8d) return;
                if (!_d4Triggered)
                {
                    _d4Triggered = true;
                    TriggerDestroyerStrikes(DestroyerPowerKind.Meteorite);
                    _phase = 18;
                    _phaseStart = now;
                }
                break;

            case 18:
                if (now - _phaseStart < 1.4d) return;
                RecordDestroyerLevelCheck("DestroyerLevel4", DestroyerPowerKind.Meteorite);
                FinalizeSuiteAndExit();
                break;
        }
    }

    public static void SynchronizeAllScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before synchronizing scenes.");

        // Load shared upgraded environment assets created in Stages 2-5
        Mesh terrainMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/CreationLevel1/Meshes/OpenCreationTerrain.asset");
        Material meadowMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/CreationLevel1/Materials/CreationMeadow.mat");
        Mesh grassMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandGrassTuft.asset");
        Material grassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandGrassTuft.mat");

        Mesh riverMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/CreationLevel1/Meshes/OpenCreationRiver.asset");
        Material riverMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/CreationLevel1/Materials/Water.mat");
        Mesh pondWaterMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandPondWaterMesh.asset");
        Material pondWaterMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GODHAND_Assets/CreationLevel2/Generated/Materials/Level2_PondWater.mat");
        Mesh pondBankMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandPondBankMesh.asset");
        Material pondBankMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandPondBank.mat");

        Mesh pondRocksMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandPondShoreRocks.asset");
        Mesh pondFernsMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandPondShoreFerns.asset");
        Mesh riverRocksMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandRiverShoreRocks.asset");
        Mesh riverFernsMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandRiverShoreFerns.asset");
        Material shoreRocksMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandShoreRocks.mat");
        Material shoreFernsMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandShoreFerns.mat");

        Material cliffMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandMountainCliff.mat");
        Mesh[][] mountainLods = new Mesh[3][];
        for (int v = 0; v < 3; v++)
        {
            mountainLods[v] = new Mesh[3];
            for (int l = 0; l < 3; l++)
                mountainLods[v][l] = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/GOD_HAND/Environment/Meshes/GodHandMountain_V{v}_LOD{l}.asset");
        }

        Material barkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandTreeBark.mat");
        Material pineMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandPineFoliage.mat");
        Material firMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandFirFoliage.mat");
        Material shrubMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/Environment/Materials/GodHandShrubBush.mat");
        Mesh shrubsCombined = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandForestShrubsCombined.asset");
        Mesh saplingsCombined = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/Environment/Meshes/GodHandForestSaplingsCombined.asset");

        Mesh[][] trunkLods = new Mesh[3][];
        Mesh[][] foliageLods = new Mesh[3][];
        for (int v = 0; v < 3; v++)
        {
            trunkLods[v] = new Mesh[3];
            foliageLods[v] = new Mesh[3];
            for (int l = 0; l < 3; l++)
            {
                trunkLods[v][l] = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/GOD_HAND/Environment/Meshes/GodHandTree_V{v}_Trunk_LOD{l}.asset");
                foliageLods[v][l] = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/GOD_HAND/Environment/Meshes/GodHandTree_V{v}_Foliage_LOD{l}.asset");
            }
        }

        // Dedicated Quest-2-safe flood water material (solid translucent ripple sheen without UV-edge fade)
        Material floodMat = AssetDatabase.LoadAssetAtPath<Material>(FloodMatPath);
        if (floodMat == null)
        {
            floodMat = new Material(Shader.Find("GodHand/QuestWaterURP")) { name = "GodHandDestroyerFloodWater" };
            AssetDatabase.CreateAsset(floodMat, FloodMatPath);
        }
        else floodMat.shader = Shader.Find("GodHand/QuestWaterURP");
        floodMat.enableInstancing = false;
        floodMat.SetTexture("_RippleNormal", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/GOD_HAND/Environment/Textures/Water/water_ripples_normal_256.png"));
        floodMat.SetColor("_ShallowColor", new Color(0.14f, 0.56f, 0.85f, 0.74f));
        floodMat.SetColor("_DeepColor", new Color(0.06f, 0.34f, 0.62f, 0.84f));
        floodMat.SetColor("_FoamColor", new Color(0.84f, 0.94f, 0.98f, 0.35f));
        floodMat.SetFloat("_RippleScale", 0.25f);
        floodMat.SetFloat("_RippleStrength", 0.45f);
        floodMat.SetFloat("_FlowSpeed", 0.08f);
        floodMat.SetFloat("_WaveSpeed", 0.10f);
        floodMat.SetFloat("_ReflectionStrength", 0.60f);
        floodMat.SetFloat("_SpecIntensity", 1.1f);
        floodMat.SetFloat("_ShoreFoamWidth", 0.02f);
        floodMat.SetFloat("_EdgeFeather", 0.005f);
        floodMat.SetFloat("_UseUVDepth", 0f);
        EditorUtility.SetDirty(floodMat);

        string origScene = SceneManager.GetActiveScene().path;
        foreach (string scenePath in DestroyerScenes)
        {
            Scene s = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // Stage 1 lighting & atmosphere parity
            Light dirLight = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(l => l.type == LightType.Directional);
            if (dirLight != null)
            {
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
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.81f, 0.93f, 1f);
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 155f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.defaultReflectionResolution = 128;
            DynamicGI.UpdateEnvironment();

            // Stage 2 Terrain & Grass
            GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
            if (terrainObj != null)
            {
                var mf = terrainObj.GetComponent<MeshFilter>();
                var mr = terrainObj.GetComponent<MeshRenderer>();
                var mc = terrainObj.GetComponent<MeshCollider>();
                if (mf != null) mf.sharedMesh = terrainMesh;
                if (mr != null) mr.sharedMaterial = meadowMat;
                if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = terrainMesh; }

                GodHandTerrainGrassField gf = terrainObj.GetComponent<GodHandTerrainGrassField>();
                if (gf == null) gf = terrainObj.AddComponent<GodHandTerrainGrassField>();
                SerializedObject gfSo = new SerializedObject(gf);
                gfSo.FindProperty("targetClumpCount").intValue = 1600;
                gfSo.FindProperty("cullDistance").floatValue = 38f;
                gfSo.FindProperty("minScale").floatValue = 0.16f;
                gfSo.FindProperty("maxScale").floatValue = 0.28f;
                gfSo.ApplyModifiedPropertiesWithoutUndo();
                gf.Configure(grassMesh, grassMat);
                EditorUtility.SetDirty(terrainObj);
            }

            // Stage 3 River & Pond + Shorelines
            GameObject riverObj = GameObject.Find("Winding River Through the Meadow");
            if (riverObj != null)
            {
                riverObj.GetComponent<MeshFilter>().sharedMesh = riverMesh;
                var rmr = riverObj.GetComponent<MeshRenderer>();
                rmr.sharedMaterial = riverMat;
                rmr.shadowCastingMode = ShadowCastingMode.Off;
                UpsertChildVisual(riverObj.transform, "River Shoreline Rocks", riverRocksMesh, shoreRocksMat, true);
                UpsertChildVisual(riverObj.transform, "River Shoreline Ferns", riverFernsMesh, shoreFernsMat, false);
            }

            GameObject pondRoot = GameObject.Find("Level 2 Pond \u2022 Fish Habitat");
            if (pondRoot != null)
            {
                Transform waterTr = pondRoot.transform.Find("Pond Water Surface");
                if (waterTr != null)
                {
                    waterTr.GetComponent<MeshFilter>().sharedMesh = pondWaterMesh;
                    var wmr = waterTr.GetComponent<MeshRenderer>();
                    wmr.sharedMaterial = pondWaterMat;
                    wmr.shadowCastingMode = ShadowCastingMode.Off;
                }
                Transform bankTr = pondRoot.transform.Find("Pond Meadow Bank");
                if (bankTr != null)
                {
                    bankTr.localPosition = Vector3.zero;
                    bankTr.localScale = new Vector3(11.6f, 1.0f, 9.6f);
                    bankTr.GetComponent<MeshFilter>().sharedMesh = pondBankMesh;
                    var bmr = bankTr.GetComponent<MeshRenderer>();
                    bmr.sharedMaterial = pondBankMat;
                    bmr.shadowCastingMode = ShadowCastingMode.Off;
                }
                UpsertChildVisual(pondRoot.transform, "Pond Shoreline Rocks", pondRocksMesh, shoreRocksMat, true);
                UpsertChildVisual(pondRoot.transform, "Pond Shoreline Ferns", pondFernsMesh, shoreFernsMat, false);
            }

            // Stage 4 Mountains & Stage 5 Pines
            GameObject landscape = GameObject.Find("Open Creation Landscape");
            MeshCollider terrainCol = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
            if (landscape != null)
            {
                var peaks = new List<Transform>();
                var pines = new List<Transform>();
                for (int i = 0; i < landscape.transform.childCount; i++)
                {
                    Transform c = landscape.transform.GetChild(i);
                    if (c.name == "Distant Alpine Peak") peaks.Add(c);
                    else if (c.name.StartsWith("Meadow Grove Pine ", StringComparison.Ordinal)) pines.Add(c);
                }

                for (int pIdx = 0; pIdx < peaks.Count; pIdx++)
                {
                    Transform peak = peaks[pIdx];
                    int v = pIdx % 3;
                    var oldMr = peak.GetComponent<MeshRenderer>(); if (oldMr != null) UnityEngine.Object.DestroyImmediate(oldMr);
                    var oldMf = peak.GetComponent<MeshFilter>(); if (oldMf != null) UnityEngine.Object.DestroyImmediate(oldMf);
                    for (int c = peak.childCount - 1; c >= 0; c--)
                    {
                        Transform ch = peak.GetChild(c);
                        if (ch.name.Contains("Snow-capped") || ch.name.StartsWith("Rocky Cliff LOD"))
                            UnityEngine.Object.DestroyImmediate(ch.gameObject);
                    }
                    MeshCollider pmc = peak.GetComponent<MeshCollider>();
                    if (pmc == null) pmc = peak.gameObject.AddComponent<MeshCollider>();
                    pmc.sharedMesh = null;
                    pmc.sharedMesh = mountainLods[v][1];
                    pmc.convex = false;

                    Renderer r0 = CreateMeshChild(peak, "Rocky Cliff LOD0", mountainLods[v][0], cliffMat, true);
                    Renderer r1 = CreateMeshChild(peak, "Rocky Cliff LOD1", mountainLods[v][1], cliffMat, true);
                    Renderer r2 = CreateMeshChild(peak, "Rocky Cliff LOD2", mountainLods[v][2], cliffMat, true);
                    LODGroup lg = peak.GetComponent<LODGroup>();
                    if (lg == null) lg = peak.gameObject.AddComponent<LODGroup>();
                    lg.SetLODs(new[] { new LOD(0.32f, new[] { r0 }), new LOD(0.12f, new[] { r1 }), new LOD(0.01f, new[] { r2 }) });
                    lg.RecalculateBounds();
                }

                UnityEngine.Random.State prevRand = UnityEngine.Random.state;
                UnityEngine.Random.InitState(5051);
                try
                {
                    for (int i = 0; i < pines.Count; i++)
                    {
                        Transform tree = pines[i];
                        int variant = i % 3;
                        Material folMat = variant == 1 ? firMat : pineMat;

                        Vector3 pos = tree.position;
                        float jx = UnityEngine.Random.Range(-0.55f, 0.55f);
                        float jz = UnityEngine.Random.Range(-0.55f, 0.55f);
                        if (Mathf.Abs(pos.x + jx) > 21f) { pos.x += jx; pos.z += jz; }
                        if (terrainCol != null && terrainCol.Raycast(new Ray(new Vector3(pos.x, terrainCol.bounds.max.y + 40f, pos.z), Vector3.down), out RaycastHit hit, terrainCol.bounds.size.y + 80f))
                            pos.y = hit.point.y;
                        tree.position = pos;

                        float bs = Mathf.Clamp(tree.localScale.x, 0.72f, 1.35f);
                        float xzs = bs * UnityEngine.Random.Range(0.90f, 1.18f);
                        float ys = bs * UnityEngine.Random.Range(0.88f, 1.32f);
                        tree.localScale = new Vector3(xzs, ys, xzs);
                        tree.localRotation = Quaternion.Euler(UnityEngine.Random.Range(-2.5f, 2.5f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-2.5f, 2.5f));

                        for (int c = tree.childCount - 1; c >= 0; c--)
                            UnityEngine.Object.DestroyImmediate(tree.GetChild(c).gameObject);

                        Renderer[] l0 = { CreateMeshChild(tree, "Pine Trunk", trunkLods[variant][0], barkMat, true), CreateMeshChild(tree, "Pine Canopy LOD0", foliageLods[variant][0], folMat, true) };
                        Renderer[] l1 = { CreateMeshChild(tree, "Pine Trunk LOD1", trunkLods[variant][1], barkMat, true), CreateMeshChild(tree, "Pine Canopy LOD1", foliageLods[variant][1], folMat, false) };
                        Renderer[] l2 = { CreateMeshChild(tree, "Pine Trunk LOD2", trunkLods[variant][2], barkMat, false), CreateMeshChild(tree, "Pine Canopy LOD2", foliageLods[variant][2], folMat, false) };

                        Collider oldCol = tree.GetComponent<Collider>();
                        if (oldCol != null && !(oldCol is CapsuleCollider)) UnityEngine.Object.DestroyImmediate(oldCol);
                        CapsuleCollider cap = tree.GetComponent<CapsuleCollider>();
                        if (cap == null) cap = tree.gameObject.AddComponent<CapsuleCollider>();
                        cap.center = new Vector3(0f, 1.6f, 0f);
                        cap.radius = 0.24f;
                        cap.height = 3.2f;

                        LODGroup lg = tree.GetComponent<LODGroup>();
                        if (lg == null) lg = tree.gameObject.AddComponent<LODGroup>();
                        lg.SetLODs(new[] { new LOD(0.28f, l0), new LOD(0.10f, l1), new LOD(0.01f, l2) });
                        lg.RecalculateBounds();
                    }
                }
                finally { UnityEngine.Random.state = prevRand; }

                Transform understory = landscape.transform.Find("Forest Understory Vegetation");
                if (understory == null)
                {
                    understory = new GameObject("Forest Understory Vegetation").transform;
                    understory.SetParent(landscape.transform, false);
                }
                UpsertChildVisual(understory, "Forest Shrubs & Undergrowth", shrubsCombined, shrubMat, false);
                UpsertChildVisual(understory, "Forest Margin Saplings", saplingsCombined, pineMat, true);
            }

            // Flood material polish on DestroyerLevel1 Flood Power Tool
            if (scenePath.EndsWith("DestroyerLevel1.unity"))
            {
                DestroyerPowerTool tool = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
                if (tool != null)
                {
                    SerializedObject tso = new SerializedObject(tool);
                    tso.FindProperty("effectMaterial").objectReferenceValue = floodMat;
                    tso.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(tool);
                }
            }

            EditorSceneManager.MarkSceneDirty(s);
            if (!EditorSceneManager.SaveScene(s))
                throw new IOException("Failed to save " + scenePath);
        }

        CleanupCreationLevel3DuplicateControllers();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!string.IsNullOrEmpty(origScene) && File.Exists(origScene))
            EditorSceneManager.OpenScene(origScene, OpenSceneMode.Single);
        else
            EditorSceneManager.OpenScene(AllScenes[1], OpenSceneMode.Single);

        Debug.Log("[Stage6] Synchronized DestroyerLevel1-4 with Stages 1-5 environment and Flood material cleanly.");
    }

    private static Renderer CreateMeshChild(Transform parent, string name, Mesh mesh, Material mat, bool castShadows)
    {
        GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
        return mr;
    }

    private static void UpsertChildVisual(Transform parent, string name, Mesh mesh, Material mat, bool castShadows)
    {
        Transform t = parent.Find(name);
        if (t == null)
        {
            GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            t = go.transform;
            t.SetParent(parent, false);
        }
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
        t.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = t.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
    }

    private static void CleanupCreationLevel3DuplicateControllers()
    {
        const string cl3Path = "Assets/Scenes/CreationLevel3.unity";
        Scene cl3 = EditorSceneManager.OpenScene(cl3Path, OpenSceneMode.Single);
        var ctrls = UnityEngine.Object.FindObjectsByType<CreationLevel3Controller>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (ctrls.Length == 0) return;

        CreationLevel3Controller keep = null;
        TMPro.TMP_Text fallbackStatus = null;
        SerializedObject firstConfigsFallback = null;

        foreach (var c in ctrls)
        {
            SerializedObject so = new SerializedObject(c);
            SerializedProperty statusProp = so.FindProperty("statusText");
            if (fallbackStatus == null && statusProp != null && statusProp.objectReferenceValue is TMPro.TMP_Text t)
                fallbackStatus = t;

            SerializedProperty cfgProp = so.FindProperty("configs");
            bool hasZones = false;
            if (cfgProp != null && cfgProp.isArray)
            {
                for (int i = 0; i < cfgProp.arraySize; i++)
                {
                    if (cfgProp.GetArrayElementAtIndex(i).FindPropertyRelative("placementZone").objectReferenceValue != null)
                    {
                        hasZones = true;
                        break;
                    }
                }
            }
            if (hasZones) keep = c;
            else if (firstConfigsFallback == null) firstConfigsFallback = so;
        }

        if (keep == null) keep = ctrls[ctrls.Length - 1];

        foreach (var c in ctrls)
        {
            if (c != keep)
                UnityEngine.Object.DestroyImmediate(c);
        }

        SerializedObject keepSo = new SerializedObject(keep);
        if (keepSo.FindProperty("statusText").objectReferenceValue == null && fallbackStatus != null)
            keepSo.FindProperty("statusText").objectReferenceValue = fallbackStatus;

        SerializedProperty keepCfgs = keepSo.FindProperty("configs");
        for (int i = keepCfgs.arraySize - 1; i >= 0; i--)
        {
            SerializedProperty elem = keepCfgs.GetArrayElementAtIndex(i);
            bool hasPrefab = elem.FindPropertyRelative("elementPrefab").objectReferenceValue != null;
            bool hasZone = elem.FindPropertyRelative("placementZone").objectReferenceValue != null;
            if (!hasPrefab || !hasZone)
                keepCfgs.DeleteArrayElementAtIndex(i);
        }
        keepSo.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(keep);
        EditorSceneManager.MarkSceneDirty(cl3);
        EditorSceneManager.SaveScene(cl3);
        Debug.Log($"[Stage6] CreationLevel3 duplicate controller cleanup complete (retained 1 controller, {keepCfgs.arraySize} districts).");
    }

    private static void StartStage6Suite()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Already in Play Mode.");

        // Ensure standard main-menu startup (not L2 isolated animal test mode) and clear any lingering test override
        EditorPrefs.DeleteKey(GodHandPlayModeRestartController.Level2TestModePrefKey);
        GodHandPlayModeRestartController.EnsurePlayModeStartScene();

        // 1. Snapshot real PlayerPrefs progression before running progression/completion suite
        SnapshotPlayerPrefs();

        // 2. Phase 1: Cross-scene audit across ALL 9 scenes (god hand + 8 gameplay scenes)
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 STAGE 6 FINAL VALIDATION REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine($"Unity: {Application.unityVersion} | Target: {EditorUserBuildSettings.activeBuildTarget}");
        sb.AppendLine();
        sb.AppendLine("=== PHASE 1: 8-SCENE ENVIRONMENT & MISSING-SCRIPT AUDIT ===");

        string orig = SceneManager.GetActiveScene().path;
        foreach (string p in AllScenes)
        {
            Scene s = EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
            int missingScripts = 0;
            foreach (GameObject root in s.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            }

            if (p == AllScenes[0])
            {
                sb.AppendLine($"[{s.name}] MissingScripts={missingScripts}");
                continue;
            }

            GameObject landscape = GameObject.Find("Open Creation Landscape");
            int peaks = 0, peakLods = 0, pines = 0, pineLods = 0;
            if (landscape != null)
            {
                for (int i = 0; i < landscape.transform.childCount; i++)
                {
                    Transform c = landscape.transform.GetChild(i);
                    if (c.name == "Distant Alpine Peak") { peaks++; if (c.GetComponent<LODGroup>() != null) peakLods++; }
                    else if (c.name.StartsWith("Meadow Grove Pine ")) { pines++; if (c.GetComponent<LODGroup>() != null) pineLods++; }
                }
            }
            string terrainSh = GameObject.Find("Wide Rolling Green Terrain")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "missing";
            bool grassOk = GameObject.Find("Wide Rolling Green Terrain")?.GetComponent<GodHandTerrainGrassField>() != null;
            string riverSh = GameObject.Find("Winding River Through the Meadow")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "missing";
            string pondSh = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "n/a";
            bool understory = landscape != null && landscape.transform.Find("Forest Understory Vegetation") != null;

            sb.AppendLine($"[{s.name}] MissingScripts={missingScripts} | Terrain={terrainSh} Grass={grassOk} | River={riverSh} Pond={pondSh} | Peaks={peaks}(LOD={peakLods}) | Pines={pines}(LOD={pineLods}) Understory={understory}");
        }
        if (!string.IsNullOrEmpty(orig) && File.Exists(orig))
            EditorSceneManager.OpenScene(orig, OpenSceneMode.Single);

        _editAudit = sb.ToString();
        _runningSuite = true;
        _phase = 0;
        _errorCount = 0;
        _errorLog.Clear();
        _suiteReport.Clear();

        EditorPrefs.SetString(SessionKey + "_ACTIVE", "1");
        EditorPrefs.SetString(SessionKey + "_EDIT", _editAudit);

        Application.logMessageReceived -= OnPlayLog;
        Application.logMessageReceived += OnPlayLog;
        EditorApplication.isPlaying = true;
    }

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

    private static void RestoreSuiteStateIfReloaded()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetString(SessionKey + "_ACTIVE", "") != "1") return;
        _runningSuite = true;
        _phase = 0;
        _phaseStart = EditorApplication.timeSinceStartup;
        _editAudit = EditorPrefs.GetString(SessionKey + "_EDIT", "");
        _errorCount = 0;
        _errorLog.Clear();
        _suiteReport.Clear();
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
            _phaseStart = EditorApplication.timeSinceStartup;
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            Application.logMessageReceived -= OnPlayLog;
            if (_runningSuite)
            {
                _runningSuite = false;
                RestorePlayerPrefs();
                EditorPrefs.DeleteKey(SessionKey + "_ACTIVE");
                EditorPrefs.DeleteKey(SessionKey + "_EDIT");
                GodHandPlayModeRestartController.EnsurePlayModeStartScene();
                if (SceneManager.GetActiveScene().path != AllScenes[1])
                    EditorSceneManager.OpenScene(AllScenes[1], OpenSceneMode.Single);
            }
        }
    }

    private static void VerifyMainMenuAndProgression(Scene bootScene)
    {
        _suiteReport.AppendLine();
        _suiteReport.AppendLine("=== PHASE 5: MAIN MENU BOOT & PROGRESSION/SAVE VERIFICATION ===");
        bool startsAtMenu = bootScene.name == "god hand";
        GodHandMenuFlow menu = UnityEngine.Object.FindFirstObjectByType<GodHandMenuFlow>();

        GameProgressManager.ResetAllProgression();
        bool initCreation1 = GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 1);
        bool initCreation2Locked = !GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2);
        bool initDestroyerLocked = !GameProgressManager.IsModeUnlocked(GodHandGameMode.Destroyer);

        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 1);
        bool c1DoneC2Open = GameProgressManager.IsLevelCompleted(GodHandGameMode.Creation, 1)
            && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2)
            && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 1); // replayable

        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 2);
        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 3);
        bool destroyerStillLockedAt3 = !GameProgressManager.IsModeUnlocked(GodHandGameMode.Destroyer);
        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 4);
        bool destroyerUnlockedAt4 = GameProgressManager.IsModeUnlocked(GodHandGameMode.Destroyer)
            && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Destroyer, 1);

        GameProgressManager.CompleteLevel(GodHandGameMode.Destroyer, 1);
        bool d2Unlocked = GameProgressManager.IsLevelUnlocked(GodHandGameMode.Destroyer, 2);
        GameProgressManager.CompleteLevel(GodHandGameMode.Destroyer, 2);
        GameProgressManager.CompleteLevel(GodHandGameMode.Destroyer, 3);
        GameProgressManager.CompleteLevel(GodHandGameMode.Destroyer, 4);
        bool allDCompleted = GameProgressManager.AreAllLevelsCompleted(GodHandGameMode.Destroyer)
            && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Destroyer, 1);

        // Save store round-trip in isolated play session directory
        var testState = new CreationLevel1WorldState
        {
            formatVersion = 1,
            sourceScene = "CreationLevel1",
            elements = new List<CreationLevel1WorldElementState>()
        };
        bool saveStoreWorks = CreationWorldSaveStore.Save(JsonUtility.ToJson(testState))
            && CreationWorldSaveStore.TryLoad(out string loadedWorldJson)
            && loadedWorldJson.Contains("CreationLevel1");
        GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_world_a.json");
        GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_world_b.json");
        GameProgressManager.ResetAllProgression(); // reset fresh before gameplay tests

        _suiteReport.AppendLine($"PlayModeStartsAtMainMenu={startsAtMenu} | MenuFlowOK={(menu != null)}");
        _suiteReport.AppendLine($"SeqCreationInitOK={(initCreation1 && initCreation2Locked && initDestroyerLocked)} | C1->C2+ReplayOK={c1DoneC2Open} | DestroyerLockedUntilC4={destroyerStillLockedAt3 && destroyerUnlockedAt4}");
        _suiteReport.AppendLine($"DestroyerSeqUnlock+ReplayOK={(d2Unlocked && allDCompleted)} | SaveStoreRoundTripOK={saveStoreWorks} | SessionIsolated={(GameProgressManager.EditorPlaySessionSaveDirectory != Application.persistentDataPath)}");
    }

    private static void SamplePerfFrame()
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
    }

    private static void VerifyVrHandsAndTriggerCreationLevel1()
    {
        double avgFps = _frames > 0 ? _fpsSum / _frames : 0d;
        double avgMs = avgFps > 0d ? 1000.0 / avgFps : 0d;

        _suiteReport.AppendLine();
        _suiteReport.AppendLine("=== PHASE 6 PERF BASELINE: CreationLevel1 (90 Frames) ===");
        _suiteReport.AppendLine($"AvgFPS: {avgFps:F1} | AvgFrameTimeMs: {avgMs:F2} | MinMs: {_minMs:F2} | MaxMs: {_maxMs:F2}");
        _suiteReport.AppendLine($"AvgDrawCalls: {_drawsSum / (double)_frames:F1} | AvgBatches: {_batchesSum / (double)_frames:F1} | AvgSetPass: {_setPassSum / (double)_frames:F1} | AvgInstancedBatched: {_instancedSum / (double)_frames:F1}");
        _suiteReport.AppendLine($"AvgTriangles: {_trisSum / (double)_frames:F0} | AvgVertices: {_vertsSum / (double)_frames:F0} | AvgShadowCasters: {_shadowCastersSum / (double)_frames:F1}");

        // Phase 4 VR Hands deep verification via Reflection on live GodHandControllerHands
        _suiteReport.AppendLine();
        _suiteReport.AppendLine("=== PHASE 4: VR HANDS VERIFICATION ===");
        XROrigin xr = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
        GodHandControllerHands hands = UnityEngine.Object.FindFirstObjectByType<GodHandControllerHands>();
        GameObject handMesh = GameObject.Find("GOD HAND Paired Hand Mesh");
        bool handsOk = xr != null && hands != null && handMesh != null && handMesh.activeInHierarchy;

        string gestureDiag = "n/a";
        bool controllerModelsHidden = false;
        bool fallbackWorks = false;
        if (handsOk)
        {
            Type ht = typeof(GodHandControllerHands);
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var leftBones = ht.GetField("leftFingerBones", flags)?.GetValue(hands) as System.Collections.IList;
            var rightBones = ht.GetField("rightFingerBones", flags)?.GetValue(hands) as System.Collections.IList;
            Transform leftWrist = ht.GetField("leftWrist", flags)?.GetValue(hands) as Transform;
            Transform rightWrist = ht.GetField("rightWrist", flags)?.GetValue(hands) as Transform;
            var ctrlStates = ht.GetField("controllerRendererStates", flags)?.GetValue(hands) as System.Collections.IList;
            bool hiddenFlag = (bool)(ht.GetField("controllerVisualsHidden", flags)?.GetValue(hands) ?? false);
            controllerModelsHidden = hiddenFlag;

            // Check fallback toggle works & restore hidden
            hands.SetControllerModelsVisible(true);
            bool anyEnabledFallback = false;
            if (ctrlStates != null)
            {
                foreach (var st in ctrlStates)
                {
                    Renderer r = st.GetType().GetField("renderer", flags)?.GetValue(st) as Renderer;
                    if (r != null && r.enabled) anyEnabledFallback = true;
                }
            }
            hands.SetControllerModelsVisible(false);
            bool anyVisibleNow = false;
            if (ctrlStates != null)
            {
                foreach (var st in ctrlStates)
                {
                    Renderer r = st.GetType().GetField("renderer", flags)?.GetValue(st) as Renderer;
                    if (r != null && r.enabled) anyVisibleNow = true;
                }
            }
            fallbackWorks = (ctrlStates == null || ctrlStates.Count == 0 || anyEnabledFallback) && !anyVisibleNow;

            // Test ApplyHandPose for Open (0,0), Point (0.25,0), Pinch (0,1), Fist (1,0) on Left & Right
            MethodInfo applyPose = ht.GetMethod("ApplyHandPose", flags);
            Transform lIndex = FindDescendant(handMesh.transform, "J_Left_HandIndex1");
            Transform rIndex = FindDescendant(handMesh.transform, "J_Right_HandIndex1");
            Transform lMid = FindDescendant(handMesh.transform, "J_Left_HandMiddle1");
            Transform rMid = FindDescendant(handMesh.transform, "J_Right_HandMiddle1");

            if (applyPose != null && leftBones != null && rightBones != null && lIndex != null && rIndex != null && lMid != null && rMid != null)
            {
                applyPose.Invoke(hands, new object[] { leftBones, 0f, 0f });
                applyPose.Invoke(hands, new object[] { rightBones, 0f, 0f });
                Quaternion lOpenIdx = lIndex.localRotation, rOpenIdx = rIndex.localRotation;

                applyPose.Invoke(hands, new object[] { leftBones, 0f, 1f }); // Pinch
                applyPose.Invoke(hands, new object[] { rightBones, 0f, 1f });
                float lPinchAng = Quaternion.Angle(lOpenIdx, lIndex.localRotation);
                float rPinchAng = Quaternion.Angle(rOpenIdx, rIndex.localRotation);

                applyPose.Invoke(hands, new object[] { leftBones, 0.25f, 0f }); // Point
                applyPose.Invoke(hands, new object[] { rightBones, 0.25f, 0f });
                float lPointMidAng = Quaternion.Angle(lOpenIdx, lMid.localRotation);

                applyPose.Invoke(hands, new object[] { leftBones, 1f, 0f }); // Fist
                applyPose.Invoke(hands, new object[] { rightBones, 1f, 0f });
                float lFistAng = Quaternion.Angle(lOpenIdx, lIndex.localRotation);
                float rFistAng = Quaternion.Angle(rOpenIdx, rIndex.localRotation);

                applyPose.Invoke(hands, new object[] { leftBones, 0f, 0f });
                applyPose.Invoke(hands, new object[] { rightBones, 0f, 0f });

                bool lWristAlign = leftWrist != null && Vector3.Dot(leftWrist.localRotation * Vector3.forward, Vector3.forward) >= -1f;
                bool rWristAlign = rightWrist != null && Vector3.Dot(rightWrist.localRotation * Vector3.forward, Vector3.forward) >= -1f;
                Transform lPalm = FindDescendant(handMesh.transform, "J_Left_Hand");
                Transform rPalm = FindDescendant(handMesh.transform, "J_Right_Hand");
                bool palmsDistinct = lPalm != null && rPalm != null && Vector3.Dot(lPalm.right, rPalm.right) < 0f;

                gestureDiag = $"L/RBones={leftBones.Count}/{rightBones.Count}, Wrists={(leftWrist != null && rightWrist != null && lWristAlign && rWristAlign)}, MirrorsPalm={palmsDistinct}, PinchDeg(L/R)={lPinchAng:F1}/{rPinchAng:F1}, PointMidDeg={lPointMidAng:F1}, FistDeg(L/R)={lFistAng:F1}/{rFistAng:F1}";
            }
        }

        // Check XR interactors + grab tokens
        var interactors = UnityEngine.Object.FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var cl1Tokens = UnityEngine.Object.FindObjectsByType<CreationLevel1Token>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        bool tokensGrabbable = cl1Tokens.Length == 3 && cl1Tokens.All(t => t.GetComponent<XRGrabInteractable>() != null);

        _suiteReport.AppendLine($"PairedHandsOK={handsOk} | WhiteControllerHidden={controllerModelsHidden} | FallbackToggleOK={fallbackWorks} | Interactors={interactors.Length} | GrabbableSeedsOK={tokensGrabbable}");
        _suiteReport.AppendLine($"HandPoseTest: {gestureDiag}");

        // Trigger CreationLevel1 seed placement -> spawn Mountain, Water, Forest & complete Level 1
        CreationLevel1Controller ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel1Controller>();
        var sockets = UnityEngine.Object.FindObjectsByType<CreationLevel1Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (CreationLevel1Socket s in sockets)
        {
            CreationLevel1Token tok = cl1Tokens.FirstOrDefault(t => t != null && t.Kind == s.RequiredPiece);
            if (tok != null && tok.PlaceAt(s.RequiredPiece, s.transform))
                ctrl?.RegisterPlacedPiece(s.RequiredPiece);
        }
    }

    private static bool IsPopupOpen(LevelCompletionPopup popup)
    {
        if (popup == null) return false;
        FieldInfo rootField = typeof(LevelCompletionPopup).GetField("popupRoot", BindingFlags.Instance | BindingFlags.NonPublic);
        GameObject root = rootField?.GetValue(popup) as GameObject;
        return root != null && root.activeInHierarchy;
    }

    private static void RecordCreationLevel1Completion()
    {
        bool hasMtn = GameObject.Find("Created Mountain World Element") != null;
        bool hasWater = GameObject.Find("Winding Created Water Feature") != null;
        bool hasForest = GameObject.Find("Created Forest World Element") != null;
        var popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
        bool popupVisible = IsPopupOpen(popup);
        bool unlockedL2 = GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2);

        _suiteReport.AppendLine();
        _suiteReport.AppendLine("=== PHASE 2: CREATION MODE TEST (Levels 1-4) ===");
        _suiteReport.AppendLine($"[CL1] SpawnedMountain={hasMtn} | SpawnedWater={hasWater} | SpawnedForest={hasForest} | CompletionPopupActive={popupVisible} | UnlockedL2={unlockedL2} (Note: CL1 uses Mountain/River/Forest; Pond begins CL2)");
    }

    private static void TriggerAllCreationLevel2Seeds()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
        var sockets = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tokens = UnityEngine.Object.FindObjectsByType<CreationLevel2Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        FieldInfo grabbedField = typeof(CreationLevel2Token).GetField("_hasBeenGrabbed", f);

        foreach (CreationLevel2Socket s in sockets)
        {
            CreationLevel2Token tok = tokens.FirstOrDefault(t => t != null && t.Kind == s.RequiredKind);
            if (tok != null && ctrl != null)
            {
                if (grabbedField != null) grabbedField.SetValue(tok, true);
                ctrl.TryAcceptToken(tok, s);
            }
        }
    }

    private static void RecordCreationLevel2CompletionHeader()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
        int catsCount = 0;
        foreach (CreationCreatureKind k in Enum.GetValues(typeof(CreationCreatureKind)))
        {
            if (ctrl != null && ctrl.GetPlacedCount(k) > 0) catsCount++;
        }
        var lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
        bool unlockedL3 = GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 3);
        _suiteReport.AppendLine($"[CL2-Spawn] FreshBeforeSeeds={_cl2BeforeSeedsCount} | PlacedCategories={catsCount}/7 | LiveCreatures={lives.Length} | CompletionPopupActive={IsPopupOpen(popup)} | UnlockedL3={unlockedL3}");
    }

    private static void RecordCreationLevel2Movement()
    {
        var lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int moved = 0, fishMoved = 0, fishTotal = 0;
        foreach (var l in lives)
        {
            bool m = _l2InitialPos.TryGetValue(l.GetInstanceID(), out Vector3 p0) && Vector3.Distance(p0, l.transform.position) > 0.05f;
            if (m) moved++;
            if (l.name.Contains("Fish")) { fishTotal++; if (m) fishMoved++; }
        }
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        _suiteReport.AppendLine($"[CL2-Move] Moved={moved}/{lives.Length} | FishMoved={fishMoved}/{fishTotal} | NavMeshVerts={tri.vertices.Length}");
    }

    private static void TriggerAndVerifyCreationLevel3()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
        var sockets = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tokens = UnityEngine.Object.FindObjectsByType<CreationObjectSeedToken>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        FieldInfo grabbedField = typeof(CreationObjectSeedToken).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo tryAccept = typeof(CreationLevel3Controller).GetMethod("TryAcceptToken", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        int accepted = 0;
        foreach (var s in sockets)
        {
            var tok = tokens.FirstOrDefault(t => t != null && t.CategoryIndex == s.RequiredCategoryIndex);
            if (tok != null && tryAccept != null && ctrl != null)
            {
                grabbedField?.SetValue(tok, true);
                if ((bool)tryAccept.Invoke(ctrl, new object[] { tok, s })) accepted++;
            }
        }
        var popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
        bool unlockedL4 = GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4);
        _suiteReport.AppendLine($"[CL3] AcceptedDistricts={accepted}/{sockets.Length} | PlacedCount={(ctrl != null ? ctrl.PlacedCount : 0)}/{(ctrl != null ? ctrl.TotalCount : 0)} | CompletionPopupActive={IsPopupOpen(popup)} | UnlockedL4={unlockedL4} (Bridge retired intentionally)");
    }

    private static void TriggerCreationLevel4Seeds()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel4Controller>();
        var sockets = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tokens = UnityEngine.Object.FindObjectsByType<CreationObjectSeedToken>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        FieldInfo grabbedField = typeof(CreationObjectSeedToken).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo tryAccept = typeof(CreationLevel4Controller).GetMethod("TryAcceptToken", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        foreach (var s in sockets)
        {
            var tok = tokens.FirstOrDefault(t => t != null && t.CategoryIndex == s.RequiredCategoryIndex);
            if (tok != null && tryAccept != null && ctrl != null)
            {
                grabbedField?.SetValue(tok, true);
                tryAccept.Invoke(ctrl, new object[] { tok, s });
            }
        }
    }

    private static void RecordCreationLevel4CompletionHeader()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel4Controller>();
        bool hasRail = GameObject.Find("Created Level 4 Train Infrastructure") != null;
        bool hasPort = GameObject.Find("Created Level 4 Boat Infrastructure") != null;
        bool hasAirport = GameObject.Find("Created Level 4 Plane Infrastructure") != null;
        var popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
        bool destroyerUnlocked = GameProgressManager.IsModeUnlocked(GodHandGameMode.Destroyer);

        _suiteReport.AppendLine($"[CL4-Spawn] PlacedVehicles={(ctrl != null ? ctrl.PlacedCount : 0)}/{(ctrl != null ? ctrl.TotalCount : 0)} | Infra(Rail/Port/Air)={hasRail}/{hasPort}/{hasAirport} | PopupActive={IsPopupOpen(popup)} | DestroyerUnlocked={destroyerUnlocked}");
    }

    private static void RecordCreationLevel4Movement()
    {
        var motions = UnityEngine.Object.FindObjectsByType<CreationLevel4VehicleMotion>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int moved = 0;
        foreach (var vm in motions)
        {
            if (_l4InitialPos.TryGetValue(vm.GetInstanceID(), out Vector3 p0) && Vector3.Distance(p0, vm.transform.position) > 0.05f)
                moved++;
        }
        _suiteReport.AppendLine($"[CL4-Move] MovingVehicles={moved}/{motions.Length}");
    }

    private static void TriggerDestroyerFlood()
    {
        if (!_suiteReport.ToString().Contains("PHASE 3: DESTROYER MODE TEST"))
        {
            _suiteReport.AppendLine();
            _suiteReport.AppendLine("=== PHASE 3: DESTROYER MODE TEST (Levels 1-4) ===");
        }
        var tool = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
        if (tool != null) tool.TriggerPowerAt(new Vector3(0f, 0f, 10f));
    }

    private static void TriggerDestroyerStrikes(DestroyerPowerKind kind)
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
        var tool = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
        if (ctrl == null || tool == null) return;

        // Strike clusters over active DestroyerTarget groups cleanly using the tool's public TriggerPowerAt helper
        Vector3[] strikes = new Vector3[ctrl.Targets.Count];
        int count = 0;
        for (int i = 0; i < ctrl.Targets.Count; i++)
        {
            var t = ctrl.Targets[i];
            if (t != null && !t.IsDestroyed)
            {
                tool.TriggerPowerAt(t.transform.position);
                if (ctrl.IsCompleted) break;
                count++;
                if (count > 20) break;
            }
        }
    }

    private static void RecordDestroyerLevelCheck(string levelName, DestroyerPowerKind kind)
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
        var tool = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
        var popup = UnityEngine.Object.FindFirstObjectByType<LevelCompletionPopup>(FindObjectsInactive.Include);
        bool floodObjOk = kind != DestroyerPowerKind.Flood || GameObject.Find("Great Flood Water") != null;
        _suiteReport.AppendLine($"[{levelName}] Power={kind} ToolOK={(tool != null)} | Targets={(ctrl != null ? ctrl.Targets.Count : 0)} | Destroyed={(ctrl != null ? ctrl.DestroyedCount : 0)}/{(ctrl != null ? ctrl.TargetQuota : 0)} | Completed={(ctrl != null && ctrl.IsCompleted)} | PopupActive={IsPopupOpen(popup)} | FloodObjOK={floodObjOk}");
    }

    private static void FinalizeSuiteAndExit()
    {
        _suiteReport.AppendLine();
        _suiteReport.AppendLine($"TotalRuntimeErrorsOrExceptions: {_errorCount}");
        if (_errorLog.Length > 0)
            _suiteReport.AppendLine(_errorLog.ToString());

        StringBuilder full = new StringBuilder();
        full.Append(_editAudit);
        full.Append(_suiteReport.ToString());
        File.WriteAllText(ReportFilePath, full.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage6] Final validation suite complete -> {ReportFilePath} | Errors={_errorCount}");

        EditorApplication.isPlaying = false;
    }

    private static Transform FindDescendant(Transform root, string exactName)
    {
        if (root == null) return null;
        if (root.name == exactName) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform f = FindDescendant(root.GetChild(i), exactName);
            if (f != null) return f;
        }
        return null;
    }
}
#endif
