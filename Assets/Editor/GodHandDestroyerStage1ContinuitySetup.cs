#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Stage 1C Editor setup and Play Mode verification harness for Destroyer Creator World Continuity.
/// Wires DestroyerCreatorWorldLoader prefabs across DestroyerLevel1-4.unity and verifies Level 1-4
/// read-only restoration, moving vehicles, creature reactions, target destruction, and save/PlayerPrefs safety.
/// </summary>
[InitializeOnLoad]
public static class GodHandDestroyerStage1ContinuitySetup
{
    private const string CmdPath = "Library/GOD_HAND_DESTROYER_STAGE1_CMD.txt";
    private const string ReportPath = "Library/GOD_HAND_DESTROYER_STAGE1_REPORT.txt";
    private const string StatePrefix = "GODHAND_DS1_TEST_";

    private static readonly string[] DestroyerScenes =
    {
        "Assets/Scenes/DestroyerLevel1.unity",
        "Assets/Scenes/DestroyerLevel2.unity",
        "Assets/Scenes/DestroyerLevel3.unity",
        "Assets/Scenes/DestroyerLevel4.unity"
    };

    private static string TestRootDir =>
        Path.Combine(Path.GetTempPath(), "GODHAND_DestroyerStage1Test");

    private static string DisposablePersistentDir =>
        Path.Combine(TestRootDir, "Persistent");

    private static string SessionSaveDir =>
        Path.Combine(Application.temporaryCachePath, "GODHAND_PlaySessionSaves");

    static GodHandDestroyerStage1ContinuitySetup()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;

        if (!string.IsNullOrEmpty(SessionState.GetString(StatePrefix + "PHASE", "")))
            EnsureLogListenerAttached();
    }

    [MenuItem("Tools/GOD HAND/Wire Destroyer Creator World Continuity (Stage 1C)")]
    public static void WireAllDestroyerScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before wiring Destroyer scenes.");

        DestroyerLevel2CreatureAsset[] l2Assets = BuildLevel2Assets();
        DestroyerLevel3StructureAsset[] l3Assets = BuildLevel3Assets();
        DestroyerLevel4TransportAsset[] l4Assets = BuildLevel4Assets();

        string originalScene = SceneManager.GetActiveScene().path;
        int wiredCount = 0;

        try
        {
            foreach (string scenePath in DestroyerScenes)
            {
                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                DestroyerLevelController ctrl = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
                if (ctrl == null)
                    throw new MissingComponentException($"DestroyerLevelController missing in {scenePath}");

                DestroyerCreatorWorldLoader loader = ctrl.GetComponent<DestroyerCreatorWorldLoader>();
                if (loader == null)
                    loader = ctrl.gameObject.AddComponent<DestroyerCreatorWorldLoader>();

                loader.Configure(l2Assets, l3Assets, l4Assets, 2f);

                SerializedObject ctrlSo = new SerializedObject(ctrl);
                ctrlSo.FindProperty("worldLoader").objectReferenceValue = loader;
                ctrlSo.ApplyModifiedPropertiesWithoutUndo();

                EditorUtility.SetDirty(loader);
                EditorUtility.SetDirty(ctrl);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                    throw new IOException($"Failed saving {scenePath}");
                wiredCount++;
            }

            AssetDatabase.SaveAssets();
        }
        finally
        {
            if (!string.IsNullOrEmpty(originalScene) && File.Exists(originalScene))
                EditorSceneManager.OpenScene(originalScene, OpenSceneMode.Single);
        }

        Debug.Log($"[DestroyerStage1C] Wired DestroyerCreatorWorldLoader cleanly across {wiredCount} Destroyer scenes.");
    }

    [MenuItem("Tools/GOD HAND/Testing/Run Destroyer Stage 1 Continuity Test (Disposable)")]
    public static void StartContinuityTest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before running Destroyer Stage 1 continuity test.");

        string[] activeWorkflows = GameProgressManager.GetActiveIsolatedTestWorkflowKeys();
        if (activeWorkflows.Length > 0)
        {
            File.WriteAllText(ReportPath, "INCONCLUSIVE: Active workflow key(s): " + string.Join(", ", activeWorkflows) + "\nFINAL_VERDICT: INCONCLUSIVE\n", Encoding.UTF8);
            return;
        }

        string realHashes = CaptureDirectoryHashes(Application.persistentDataPath);
        int cu = PlayerPrefs.GetInt("CreationUnlockedLevel", -999);
        int cm = PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999);
        int du = PlayerPrefs.GetInt("DestroyerUnlockedLevel", -999);
        int dm = PlayerPrefs.GetInt("DestroyerCompletedLevelsMask", -999);

        try
        {
            SessionState.SetString(StatePrefix + "ORIG_SCENE", SceneManager.GetActiveScene().path);
            SessionState.SetString(StatePrefix + "PREV_START_SCENE", EditorSceneManager.playModeStartScene != null ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) : "");
            SessionState.SetString(StatePrefix + "REAL_HASHES", realHashes);
            SessionState.SetInt(StatePrefix + "CU", cu);
            SessionState.SetInt(StatePrefix + "CM", cm);
            SessionState.SetInt(StatePrefix + "DU", du);
            SessionState.SetInt(StatePrefix + "DM", dm);
            SessionState.SetString(StatePrefix + "PREV_OVR", GameProgressManager.EditorPersistentDirectoryOverride ?? "");
            SessionState.SetBool(StatePrefix + "PREV_REQ", GameProgressManager.RequireEditorPersistentDirectoryOverride);
            SessionState.SetString(StatePrefix + "LOG", "");
            SessionState.SetBool(StatePrefix + "FAILED", false);
            SessionState.SetBool(StatePrefix + "INCONCLUSIVE", false);
            SessionState.SetBool(StatePrefix + "POST_EXIT_PENDING", false);
            SessionState.SetBool(StatePrefix + "FINALIZED", false);
            SessionState.SetBool(StatePrefix + "DOMAIN_RELOADING", true);
            SessionState.SetInt(StatePrefix + "ERRORS", 0);
            SessionState.SetInt(StatePrefix + "IGNORED_EDITOR_ERRORS", 0);

            GameProgressManager.AssertSafeNonRealPersistentDirectory(DisposablePersistentDir, "Stage1PreCreate");
            if (Directory.Exists(TestRootDir))
                Directory.Delete(TestRootDir, true);
            Directory.CreateDirectory(DisposablePersistentDir);

            GameProgressManager.EditorPersistentDirectoryOverride = DisposablePersistentDir;
            GameProgressManager.RequireEditorPersistentDirectoryOverride = true;
            AssertResolvedNotLocalLow("Stage1Start");

            SeedDisposableCreatorWorld(DisposablePersistentDir);
            SessionState.SetString(StatePrefix + "DISP_HASHES", CaptureDirectoryHashes(DisposablePersistentDir));

            AppendReport($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            AppendReport($"DisposableDir: {DisposablePersistentDir}");
            AppendReport($"CreationUnlocked={cu}, CreationMask={cm}, DestroyerUnlocked={du}, DestroyerMask={dm}");

            SetPhase("P1_NORMAL_D1_BOOT", EditorApplication.timeSinceStartup);
            EnsureLogListenerAttached();
            GodHandPlayModeRestartController.EnsurePlayModeStartScene();
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            AppendReport("INCONCLUSIVE: StartContinuityTest exception: " + ex);
            SessionState.SetBool(StatePrefix + "INCONCLUSIVE", true);
            FinalizeAndCleanup();
        }
    }

    private static void EnsureLogListenerAttached()
    {
        Application.logMessageReceived -= OnLogMessage;
        Application.logMessageReceived += OnLogMessage;
    }

    private static bool IsKnownInspectorDomainReloadError(string condition, string stackTrace)
    {
        bool duringDomainReloadTransition = SessionState.GetBool(StatePrefix + "DOMAIN_RELOADING", false) ||
                                             (EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying);
        if (!duringDomainReloadTransition || string.IsNullOrEmpty(condition) || string.IsNullOrEmpty(stackTrace))
            return false;

        if (condition.Contains("NullReferenceException") &&
            stackTrace.Contains("UnityEditor.GameObjectInspector.OnDisable"))
            return true;

        if (condition.Contains("SerializedObjectNotCreatableException") &&
            stackTrace.Contains("UnityEditor.TransformInspector.OnEnable"))
            return true;

        if (condition.Contains("ArgumentNullException") &&
            condition.Contains("componentOrGameObject") &&
            stackTrace.Contains("UnityEditor.GameObjectInspector.OnEnable"))
            return true;

        return false;
    }

    private static string ExtractFirstStackFrame(string stackTrace)
    {
        if (string.IsNullOrWhiteSpace(stackTrace))
            return "<no stack>";
        string[] lines = stackTrace.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        return lines.Length > 0 ? lines[0].Trim() : "<no stack>";
    }

    private static void OnLogMessage(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Exception && type != LogType.Error)
            return;

        string phase = SessionState.GetString(StatePrefix + "PHASE", "");
        if (string.IsNullOrEmpty(phase))
            return;

        if (IsKnownInspectorDomainReloadError(condition, stackTrace))
        {
            int ignoredCount = SessionState.GetInt(StatePrefix + "IGNORED_EDITOR_ERRORS", 0) + 1;
            SessionState.SetInt(StatePrefix + "IGNORED_EDITOR_ERRORS", ignoredCount);
            AppendReport($"IGNORED_EDITOR_INSPECTOR_ERROR[{ignoredCount}] (phase={phase}): {condition} @ {ExtractFirstStackFrame(stackTrace)}");
            return;
        }

        int count = SessionState.GetInt(StatePrefix + "ERRORS", 0) + 1;
        SessionState.SetInt(StatePrefix + "ERRORS", count);
        AppendReport($"RUNTIME_ERROR[{count}] (phase={phase}): {condition} @ {ExtractFirstStackFrame(stackTrace)}");
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        string phase = SessionState.GetString(StatePrefix + "PHASE", "");
        if (string.IsNullOrEmpty(phase))
            return;

        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetBool(StatePrefix + "DOMAIN_RELOADING", false);
            EnsureLogListenerAttached();
            SessionState.SetFloat(StatePrefix + "PHASE_START", (float)EditorApplication.timeSinceStartup);
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(StatePrefix + "DOMAIN_RELOADING", false);
            if (phase == "P1_STOPPING" || phase == "P2_STOPPING" || phase == "ABORT_STOPPING")
                SessionState.SetBool(StatePrefix + "POST_EXIT_PENDING", true);
            else
            {
                SessionState.SetBool(StatePrefix + "INCONCLUSIVE", true);
                AppendReport($"INCONCLUSIVE: Unexpected Play Mode exit during phase '{phase}'.");
                SessionState.SetString(StatePrefix + "PHASE", "ABORT_STOPPING");
                SessionState.SetBool(StatePrefix + "POST_EXIT_PENDING", true);
            }
        }
    }

    private static void OnEditorUpdate()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling &&
            File.Exists(CmdPath))
        {
            string cmd = File.ReadAllText(CmdPath).Trim();
            File.Delete(CmdPath);
            if (cmd == "WIRE_SCENES")
                WireAllDestroyerScenes();
            else if (cmd == "RUN_STAGE1_CONTINUITY_TEST")
                StartContinuityTest();
            return;
        }

        string phase = SessionState.GetString(StatePrefix + "PHASE", "");
        if (string.IsNullOrEmpty(phase))
            return;

        if (SessionState.GetBool(StatePrefix + "POST_EXIT_PENDING", false) && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (GameProgressManager.EditorPlaySessionSaveDirectory != null)
                return;

            SessionState.SetBool(StatePrefix + "POST_EXIT_PENDING", false);
            HandlePostExitInEditMode(phase);
            return;
        }

        if (!EditorApplication.isPlaying)
            return;

        try
        {
            double now = EditorApplication.timeSinceStartup;
            double started = SessionState.GetFloat(StatePrefix + "PHASE_START", (float)now);
            if (now - started > 25.0d)
            {
                SessionState.SetBool(StatePrefix + "INCONCLUSIVE", true);
                AppendReport($"INCONCLUSIVE: Timeout in phase {phase}");
                RequestStop("ABORT_STOPPING");
                return;
            }

            TickPlayMode(phase, now, started);
        }
        catch (Exception ex)
        {
            SessionState.SetBool(StatePrefix + "FAILED", true);
            AppendReport($"FAIL: Play Mode exception in {phase}: {ex}");
            RequestStop("ABORT_STOPPING");
        }
    }

    private static Vector3 _carPos0, _truckPos0, _trainPos0, _planePos0;
    private static double _nextBombTime;
    private static int _bombsLaunched;

    private static void TickPlayMode(string phase, double now, double started)
    {
        AssertResolvedNotLocalLow(phase);
        Scene active = SceneManager.GetActiveScene();

        switch (phase)
        {
            case "P1_NORMAL_D1_BOOT":
                if (now - started < 0.6d || active.name != "god hand") return;
                bool normalNotIsolated = !GameProgressManager.IsIsolatedTestProgressionActive &&
                                         !SessionState.GetBool("GODHAND_EditorSessionSavesIsolated", true);
                RecordCheck("Phase1_NormalEntryNotIsolated", normalNotIsolated,
                    $"sessionIsolatedLatch={SessionState.GetBool("GODHAND_EditorSessionSavesIsolated", true)}");
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel1");
                SetPhase("P1_NORMAL_D1_WAIT", now);
                break;

            case "P1_NORMAL_D1_WAIT":
                if (active.name != "DestroyerLevel1" || now - started < 0.8d) return;
                RecordCheck("Phase1_D1_ContinuityCounts", CheckContinuity(out var ctrl1),
                    FormatContinuityDetails(ctrl1));

                _carPos0 = FindPos("Restored Level 4 Car 1");
                _truckPos0 = FindPos("Restored Level 4 Truck 1");
                _trainPos0 = FindPos("Restored Level 4 Train 1");
                _planePos0 = FindPos("Restored Level 4 Plane 1");
                SetPhase("P1_NORMAL_D1_MOTION", now);
                break;

            case "P1_NORMAL_D1_MOTION":
                if (active.name != "DestroyerLevel1" || now - started < 0.85d) return;
                float carDist = Vector3.Distance(_carPos0, FindPos("Restored Level 4 Car 1"));
                float truckDist = Vector3.Distance(_truckPos0, FindPos("Restored Level 4 Truck 1"));
                float trainDist = Vector3.Distance(_trainPos0, FindPos("Restored Level 4 Train 1"));
                float planeDist = Vector3.Distance(_planePos0, FindPos("Restored Level 4 Plane 1"));
                bool movedOk = carDist > 0.2f && truckDist > 0.2f && trainDist > 0.2f && planeDist > 0.2f;
                RecordCheck("Phase1_D1_Level4VehiclesMoving", movedOk,
                    $"car={carDist:F2}m, truck={truckDist:F2}m, train={trainDist:F2}m, plane={planeDist:F2}m");

                // Destroy 2 targets without finishing D1 quota so real PlayerPrefs stays untouched in non-isolated run.
                var d1Ctrl = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
                if (d1Ctrl != null)
                {
                    var houseTarget = d1Ctrl.Targets.FirstOrDefault(t => t != null && !t.IsDestroyed && t.name.StartsWith("House_"));
                    if (houseTarget != null)
                        d1Ctrl.DestroyTargetsInRadius(houseTarget.transform.position, 2.0f, 6f);
                }
                RecordCheck("Phase1_D1_EphemeralDestruction", d1Ctrl != null && d1Ctrl.DestroyedCount > 0 && !d1Ctrl.IsCompleted,
                    $"destroyed={d1Ctrl?.DestroyedCount}/{d1Ctrl?.TargetQuota}, completed={d1Ctrl?.IsCompleted}");
                RequestStop("P1_STOPPING");
                break;

            case "P2_ISOLATED_BOOT":
                if (now - started < 0.6d || active.name != "god hand") return;
                SeedSessionSavesFromDisposable();
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel1");
                SetPhase("P2_D1_FLOOD", now);
                break;

            case "P2_D1_FLOOD":
                if (active.name != "DestroyerLevel1" || now - started < 0.8d) return;
                var t1 = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
                t1?.TriggerPowerAt(new Vector3(0f, 0f, 10f));
                SetPhase("P2_D1_WAIT_COMPLETE", now);
                break;

            case "P2_D1_WAIT_COMPLETE":
                if (active.name != "DestroyerLevel1") return;
                bool d1Cont = CheckContinuity(out var c1);
                if (c1 != null && !c1.IsCompleted && now - started < 8.0d) return;
                var planesSurviveFlood = c1 != null && c1.Targets.Where(t => t != null && t.name.StartsWith("Restored Level 4 Plane")).All(t => !t.IsDestroyed);
                int d1CivReact = CountCiviliansOutOfCalm(c1);
                RecordCheck("Phase2_D1_FloodCompleteAndCiviliansReact", d1Cont && c1 != null && c1.IsCompleted && planesSurviveFlood && d1CivReact > 0,
                    $"completed={c1?.IsCompleted}, destroyed={c1?.DestroyedCount}/{c1?.TargetQuota}, planesUnaffected={planesSurviveFlood}, civiliansReacted={d1CivReact}/20, " + FormatContinuityDetails(c1));
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel2");
                _nextBombTime = 0d;
                _bombsLaunched = 0;
                SetPhase("P2_D2_BOMB", now);
                break;

            case "P2_D2_BOMB":
                if (active.name != "DestroyerLevel2" || now - started < 0.8d) return;
                var c2 = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
                var t2 = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
                if (_bombsLaunched == 0 && c2 != null && t2 != null && c2.Civilians.Count > 0)
                {
                    // Trigger one initial bomb near a civilian group to verify Bomb emergency AI reactions.
                    t2.TriggerPowerAt(c2.Civilians[0].transform.position + Vector3.forward * 3.0f);
                    _bombsLaunched++;
                    _nextBombTime = now + 0.36d;
                }
                if (c2 != null && !c2.IsCompleted && _bombsLaunched < 18 && now >= _nextBombTime)
                {
                    var nextBombTarget = c2.Targets.FirstOrDefault(x => x != null && !x.IsDestroyed && x.CanFloodSubmerge)
                                         ?? c2.Targets.FirstOrDefault(x => x != null && !x.IsDestroyed);
                    if (nextBombTarget != null && t2 != null)
                    {
                        t2.TriggerPowerAt(nextBombTarget.transform.position);
                        _bombsLaunched++;
                        _nextBombTime = now + 0.36d;
                    }
                }
                if (c2 != null && !c2.IsCompleted && _bombsLaunched < 18 && now - started < 10.0d) return;
                bool d2Cont = CheckContinuity(out c2);
                int d2CivReact = CountCiviliansOutOfCalm(c2);
                RecordCheck("Phase2_D2_BombCompleteAndCiviliansReact", d2Cont && c2 != null && c2.IsCompleted && d2CivReact > 0,
                    $"completed={c2?.IsCompleted}, bombs={_bombsLaunched}, destroyed={c2?.DestroyedCount}/{c2?.TargetQuota}, civiliansReacted={d2CivReact}/20, " + FormatContinuityDetails(c2));
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel3");
                SetPhase("P2_D3_LASER", now);
                break;

            case "P2_D3_LASER":
                if (active.name != "DestroyerLevel3" || now - started < 0.8d) return;
                var c3 = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
                var t3 = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
                if (c3 != null && t3 != null)
                {
                    if (c3.Civilians.Count > 0)
                        c3.RegisterHazard(DestroyerHazardKind.LaserBeam, c3.Civilians[0].transform.position + Vector3.back * 6f, 4.5f, 1.5f, c3.Civilians[0].transform.position + Vector3.forward * 6f);
                    foreach (var target in c3.Targets.Where(x => x != null && !x.IsDestroyed).ToArray())
                    {
                        t3.TriggerPowerAt(target.transform.position);
                        if (c3.IsCompleted) break;
                    }
                }
                SetPhase("P2_D3_WAIT", now);
                break;

            case "P2_D3_WAIT":
                if (active.name != "DestroyerLevel3" || now - started < 0.7d) return;
                bool d3Cont = CheckContinuity(out var c3Done);
                int d3CivReact = CountCiviliansOutOfCalm(c3Done);
                RecordCheck("Phase2_D3_LaserCompleteAndCiviliansAvoid", d3Cont && c3Done != null && c3Done.IsCompleted && d3CivReact > 0,
                    $"completed={c3Done?.IsCompleted}, destroyed={c3Done?.DestroyedCount}/{c3Done?.TargetQuota}, civiliansReacted={d3CivReact}/20, " + FormatContinuityDetails(c3Done));
                Time.timeScale = 1f;
                SceneManager.LoadScene("DestroyerLevel4");
                SetPhase("P2_D4_METEOR", now);
                break;

            case "P2_D4_METEOR":
                if (active.name != "DestroyerLevel4" || now - started < 0.8d) return;
                _carPos0 = FindPos("Restored Level 4 Car 1");
                _truckPos0 = FindPos("Restored Level 4 Truck 1");
                _trainPos0 = FindPos("Restored Level 4 Train 1");
                _planePos0 = FindPos("Restored Level 4 Plane 1");

                var c4 = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
                var t4 = UnityEngine.Object.FindFirstObjectByType<DestroyerPowerTool>();
                if (c4 != null && t4 != null)
                {
                    if (c4.Civilians.Count > 0)
                        t4.TriggerPowerAt(c4.Civilians[0].transform.position + Vector3.right * 3.0f);
                    foreach (var target in c4.Targets.Where(x => x != null && !x.IsDestroyed && x.CanFloodSubmerge &&
                             (x.name.StartsWith("House_") || x.name.StartsWith("Building_") || x.name.StartsWith("Factory_"))).Take(16).ToArray())
                    {
                        t4.TriggerPowerAt(target.transform.position);
                    }
                }
                SetPhase("P2_D4_WAIT_COMPLETE", now);
                break;

            case "P2_D4_WAIT_COMPLETE":
                if (active.name != "DestroyerLevel4") return;
                bool d4Cont = CheckContinuity(out var c4Done);
                if (c4Done != null && (!c4Done.IsCompleted || now - started < 2.2d) && now - started < 5.0d) return;

                float d4CarDist = Vector3.Distance(_carPos0, FindPos("Restored Level 4 Car 1"));
                float d4TruckDist = Vector3.Distance(_truckPos0, FindPos("Restored Level 4 Truck 1"));
                float d4TrainDist = Vector3.Distance(_trainPos0, FindPos("Restored Level 4 Train 1"));
                float d4PlaneDist = Vector3.Distance(_planePos0, FindPos("Restored Level 4 Plane 1"));
                bool d4VehiclesOk = VerifyAllActiveVehiclesClearAndMoving(d4CarDist, d4TruckDist, d4TrainDist, d4PlaneDist, out string vehDetails);

                int d4CivReact = CountCiviliansOutOfCalm(c4Done);
                int helpCount = DestroyerCivilianEmergencyAI.TotalHelpsCompleted;
                int injuredCount = DestroyerCivilianEmergencyAI.TotalInjuredEvents;
                string observedStates = string.Join(",", DestroyerCivilianEmergencyAI.ObservedStates.Select(s => s.ToString()).OrderBy(s => s));

                RecordCheck("Phase2_D4_MeteoriteCompleteAndCiviliansEvade", d4Cont && c4Done != null && c4Done.IsCompleted && d4CivReact > 0,
                    $"completed={c4Done?.IsCompleted}, destroyed={c4Done?.DestroyedCount}/{c4Done?.TargetQuota}, civiliansReacted={d4CivReact}/20, helpsCompleted={helpCount}, injuredEvents={injuredCount}, observedStates=[{observedStates}], " + FormatContinuityDetails(c4Done));
                RecordCheck("Phase2_D4_Level4VehiclesVerified", d4VehiclesOk, vehDetails);
                RequestStop("P2_STOPPING");
                break;
        }
    }

    private static void HandlePostExitInEditMode(string phase)
    {
        bool shouldFinalize = true;
        try
        {
            if (phase == "P1_STOPPING")
            {
                string afterDisp = CaptureDirectoryHashes(DisposablePersistentDir);
                bool dispUnchanged = afterDisp == SessionState.GetString(StatePrefix + "DISP_HASHES", "");
                RecordCheck("Phase1_CreatorDisposableSavesUnchanged", dispUnchanged, $"unchanged={dispUnchanged}");

                shouldFinalize = false;
                GameProgressManager.BeginIsolatedTestProgression(4, 15, 4, 15);
                SessionState.SetBool(StatePrefix + "DOMAIN_RELOADING", true);
                EnsureLogListenerAttached();
                SetPhase("P2_ISOLATED_BOOT", EditorApplication.timeSinceStartup);
                EditorApplication.isPlaying = true;
                return;
            }

            if (phase == "P2_STOPPING")
            {
                string afterDisp = CaptureDirectoryHashes(DisposablePersistentDir);
                bool dispUnchanged = afterDisp == SessionState.GetString(StatePrefix + "DISP_HASHES", "");
                RecordCheck("Phase2_CreatorDisposableSavesUnchanged", dispUnchanged, $"unchanged={dispUnchanged}");
            }
        }
        catch (Exception ex)
        {
            shouldFinalize = true;
            SessionState.SetBool(StatePrefix + "INCONCLUSIVE", true);
            AppendReport($"INCONCLUSIVE: HandlePostExitInEditMode({phase}) exception: {ex}");
        }
        finally
        {
            if (shouldFinalize)
                FinalizeAndCleanup();
        }
    }

    private static bool CheckContinuity(out DestroyerLevelController ctrl)
    {
        ctrl = UnityEngine.Object.FindFirstObjectByType<DestroyerLevelController>();
        if (ctrl == null) return false;

        var wb = UnityEngine.Object.FindFirstObjectByType<CreationLevel1WorldBuilder>();
        bool l1Ok = wb != null &&
                    wb.HasGeneratedElement(CreationPieceKind.Mountain) &&
                    wb.HasGeneratedElement(CreationPieceKind.Water) &&
                    wb.HasGeneratedElement(CreationPieceKind.Forest);

        bool noFallback = !ctrl.UsedFallbackHardcodedTargets && GameObject.Find("DestroyTarget_1_VillageHouses") == null;
        bool noBridgeOrBoat = GameObject.Find("Restored Level 3 Bridge") == null &&
                              GameObject.Find("Restored Level 4 Boat 1") == null &&
                              GameObject.Find("Restored Level 4 Boat Infrastructure") == null;
        bool noCreatureTargets = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .All(c => c != null && c.GetComponent<DestroyerTarget>() == null) &&
            ctrl.Civilians.All(c => c != null && c.GetComponent<DestroyerTarget>() == null) &&
            !ctrl.Targets.Any(t => t != null && (t.GetComponent<CreationLevel2CreatureLife>() != null || t.GetComponent<DestroyerCivilianEmergencyAI>() != null));

        return l1Ok &&
               noFallback &&
               noBridgeOrBoat &&
               noCreatureTargets &&
               ctrl.RestoredHumanCount == 20 &&
               ctrl.RestoredAnimalCount == 60 &&
               ctrl.RestoredCreatureCount == 80 &&
               ctrl.RestoredLevel3ElementCount == 4 &&
               ctrl.RestoredLevel4VehicleCount == 11 && // 4 Car + 3 Truck + 2 Train + 2 Plane (Boat skipped)
               ctrl.RestoredLevel4InfrastructureCount == 2; // Railway + Airport (HarborPort skipped)
    }

    private static int CountCiviliansOutOfCalm(DestroyerLevelController ctrl)
    {
        if (ctrl == null) return 0;
        int reacted = 0;
        for (int i = 0; i < ctrl.Civilians.Count; i++)
        {
            var c = ctrl.Civilians[i];
            if (c != null && c.CurrentState != CivilianEmergencyState.IdleNormalLife && c.CurrentState != CivilianEmergencyState.WalkingRoaming)
                reacted++;
        }
        return reacted;
    }

    private static bool VerifyAllActiveVehiclesClearAndMoving(float carDist, float truckDist, float trainDist, float planeDist, out string details)
    {
        var motions = UnityEngine.Object.FindObjectsByType<CreationLevel4VehicleMotion>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider terrain = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        Camera cam = Camera.main;

        int activeCount = 0;
        int groundedClear = 0;
        int clearOfCamera = 0;
        foreach (var m in motions)
        {
            if (m == null) continue;
            activeCount++;
            Renderer[] rends = m.GetComponentsInChildren<Renderer>(true);
            float minY = rends.Length > 0 ? rends.Min(r => r.bounds.min.y) : m.transform.position.y;
            bool aboveGround = true;
            if (terrain != null && terrain.sharedMesh != null)
            {
                Bounds tb = terrain.bounds;
                if (terrain.Raycast(new Ray(new Vector3(m.transform.position.x, tb.max.y + 40f, m.transform.position.z), Vector3.down), out RaycastHit hit, tb.size.y + 80f))
                    aboveGround = minY >= hit.point.y - 0.15f;
            }
            if (aboveGround) groundedClear++;
            if (cam == null || Vector3.Distance(m.transform.position, cam.transform.position) > 1.5f) clearOfCamera++;
        }

        bool moved = carDist > 0.25f && truckDist > 0.25f && trainDist > 0.25f && planeDist > 0.25f;
        details = $"car={carDist:F2}m, truck={truckDist:F2}m, train={trainDist:F2}m, plane={planeDist:F2}m, vehicles={activeCount}, aboveTerrain={groundedClear}/{activeCount}, clearOfCam={clearOfCamera}/{activeCount}";
        return moved && activeCount == 11 && groundedClear == activeCount && clearOfCamera == activeCount;
    }

    private static string FormatContinuityDetails(DestroyerLevelController ctrl)
    {
        if (ctrl == null) return "ctrl=null";
        int navCount = ctrl.Civilians.Count(c => c != null && c.UsesNavMeshAgent);
        return $"Humans={ctrl.RestoredHumanCount}(Nav={navCount}), Animals={ctrl.RestoredAnimalCount}, " +
               $"L3Elems={ctrl.RestoredLevel3ElementCount}, L4Vehicles={ctrl.RestoredLevel4VehicleCount}, " +
               $"L4Infra={ctrl.RestoredLevel4InfrastructureCount}, Targets={ctrl.Targets.Count}, Quota={ctrl.TargetQuota}, Fallback={ctrl.UsedFallbackHardcodedTargets}";
    }

    private static Vector3 FindPos(string objectName)
    {
        GameObject go = GameObject.Find(objectName);
        return go != null ? go.transform.position : Vector3.zero;
    }

    private static void SeedSessionSavesFromDisposable()
    {
        AssertResolvedNotLocalLow("SeedSessionFromDisposable");
        if (!Directory.Exists(DisposablePersistentDir) || string.IsNullOrWhiteSpace(SessionSaveDir))
            return;

        foreach (string file in Directory.GetFiles(DisposablePersistentDir, "godhand_*.json"))
        {
            string dst = Path.Combine(SessionSaveDir, Path.GetFileName(file));
            File.Copy(file, dst, true);
        }
    }

    private static void SeedDisposableCreatorWorld(string disposableDir)
    {
        // Level 1: exact byte-for-byte copy from LocalLow
        foreach (string l1File in new[] { "godhand_creation_world_a.json", "godhand_creation_world_b.json" })
        {
            string src = Path.Combine(Application.persistentDataPath, l1File);
            if (!File.Exists(src))
                throw new FileNotFoundException("Missing real Level 1 save to copy: " + src);
            File.Copy(src, Path.Combine(disposableDir, l1File), true);
        }

        // Level 2: valid 80-creature modern fixture matching CreationLevel2Controller layout
        CreationLevel2WorldState l2 = new CreationLevel2WorldState();
        int[] counts = { 20, 10, 10, 10, 10, 10, 10 };
        Vector3[] origins =
        {
            new Vector3(-1.2f, 0f, 8.2f), new Vector3(1.8f, 0f, 8.3f), new Vector3(3.7f, 0f, 8.3f),
            new Vector3(-7f, 0f, 16.8f), new Vector3(-4.8f, 0f, 20.2f), new Vector3(-7.5f, 1f, 5f),
            new Vector3(25.5f, 0.1f, 16f)
        };
        float[] scales = { 0.84f, 0.56f, 0.52f, 0.55f, 0.65f, 0.58f, 0.34f };

        for (int k = 0; k < 7; k++)
        {
            CreationCreatureKind kind = (CreationCreatureKind)k;
            l2.placedKinds.Add(k);
            l2.targets.Add(new CreationLevel2TargetState { kind = kind, targetCount = counts[k] });
            string seedId = kind.ToString().ToLowerInvariant() + "-seed-01";
            for (int i = 0; i < counts[k]; i++)
            {
                l2.creatures.Add(new CreationLevel2CreatureState
                {
                    objectId = "god-hand.creation-level-2." + kind.ToString().ToLowerInvariant() + "." + seedId + "." + (i + 1).ToString("D2"),
                    sourceSeedId = seedId,
                    kind = kind,
                    localPosition = origins[k] + new Vector3((i % 5) * 0.6f, 0f, (i / 5) * 0.6f),
                    localRotation = Quaternion.identity,
                    localScale = Vector3.one * scales[k]
                });
            }
        }
        CreationLevel2WorldSaveStore.Save(l2);

        // Level 3: saved House, Road, Industry, Building + historical Bridge ID (2)
        CreationLevel3SaveState l3 = new CreationLevel3SaveState { formatVersion = 1 };
        l3.placedKinds.AddRange(new[] { 0, 1, 2, 3, 4 });
        foreach (int k in new[] { 0, 1, 3, 4 })
        {
            l3.elements.Add(new CreationLevel3ElementPlacementState
            {
                kind = k,
                localPosition = Vector3.zero,
                localEulerAngles = Vector3.zero,
                localScale = Vector3.one
            });
        }
        CreationLayerSaveStore.SaveLevel3(l3);

        // Level 4: all active kinds + historical Boat ID (3) to verify retired Boat remains skipped
        CreationLevel4SaveState l4 = new CreationLevel4SaveState { formatVersion = 1 };
        l4.placedKinds.AddRange(new[] { 0, 1, 2, 3, 4 });
        CreationLayerSaveStore.SaveLevel4(l4);
    }

    private static void FinalizeAndCleanup()
    {
        if (SessionState.GetBool(StatePrefix + "FINALIZED", false))
            return;
        SessionState.SetBool(StatePrefix + "FINALIZED", true);

        Application.logMessageReceived -= OnLogMessage;
        try
        {
            GameProgressManager.EndIsolatedTestProgression();
            string prevOvr = SessionState.GetString(StatePrefix + "PREV_OVR", "");
            bool prevReq = SessionState.GetBool(StatePrefix + "PREV_REQ", false);
            GameProgressManager.RequireEditorPersistentDirectoryOverride = prevReq;
            GameProgressManager.EditorPersistentDirectoryOverride = string.IsNullOrEmpty(prevOvr) ? null : prevOvr;

            string prevStart = SessionState.GetString(StatePrefix + "PREV_START_SCENE", "");
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(prevStart)
                ? null
                : AssetDatabase.LoadAssetAtPath<SceneAsset>(prevStart);

            string origScene = SessionState.GetString(StatePrefix + "ORIG_SCENE", "");
            if (!string.IsNullOrEmpty(origScene) && File.Exists(origScene) && SceneManager.GetActiveScene().path != origScene)
                EditorSceneManager.OpenScene(origScene, OpenSceneMode.Single);

            if (Directory.Exists(TestRootDir))
                Directory.Delete(TestRootDir, true);

            bool disposableDeleted = !Directory.Exists(TestRootDir);
            int sessRemaining = Directory.Exists(SessionSaveDir) ? Directory.GetFiles(SessionSaveDir, "godhand_*.json").Length : 0;
            RecordCheck("DisposableAndSessionCleanedUp", disposableDeleted && sessRemaining == 0,
                $"disposableDeleted={disposableDeleted}, sessRemaining={sessRemaining}");

            string afterRealHashes = CaptureDirectoryHashes(Application.persistentDataPath);
            bool realOk = afterRealHashes == SessionState.GetString(StatePrefix + "REAL_HASHES", "");
            RecordCheck("RealLocalLowUnchanged", realOk, $"SHA256 exact match={realOk}");

            int cu = PlayerPrefs.GetInt("CreationUnlockedLevel", -999);
            int cm = PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999);
            int du = PlayerPrefs.GetInt("DestroyerUnlockedLevel", -999);
            int dm = PlayerPrefs.GetInt("DestroyerCompletedLevelsMask", -999);
            bool prefsOk = cu == SessionState.GetInt(StatePrefix + "CU", -999) &&
                           cm == SessionState.GetInt(StatePrefix + "CM", -999) &&
                           du == SessionState.GetInt(StatePrefix + "DU", -999) &&
                           dm == SessionState.GetInt(StatePrefix + "DM", -999);
            RecordCheck("RealPlayerPrefsUnchanged", prefsOk, $"CU={cu},CM={cm},DU={du},DM={dm}");

            int ignoredErrors = SessionState.GetInt(StatePrefix + "IGNORED_EDITOR_ERRORS", 0);
            AppendReport($"IgnoredEditorInspectorErrors: {ignoredErrors}");

            int errors = SessionState.GetInt(StatePrefix + "ERRORS", 0);
            RecordCheck("ZeroRuntimeErrors", errors == 0, $"errors={errors}");

            bool inconclusive = SessionState.GetBool(StatePrefix + "INCONCLUSIVE", false);
            bool failed = SessionState.GetBool(StatePrefix + "FAILED", false);
            string verdict = inconclusive ? "INCONCLUSIVE" : (failed ? "FAIL" : "PASS");
            AppendReport($"FINAL_VERDICT: {verdict}");
            File.WriteAllText(ReportPath, SessionState.GetString(StatePrefix + "LOG", ""), Encoding.UTF8);
            Debug.Log($"[DestroyerStage1Test] {verdict} -> {ReportPath}");
        }
        catch (Exception ex)
        {
            Debug.LogError("[DestroyerStage1Test] Cleanup error: " + ex);
        }
        finally
        {
            ClearHarnessSessionState();
        }
    }

    private static void ClearHarnessSessionState()
    {
        SessionState.EraseString(StatePrefix + "PHASE");
        SessionState.EraseFloat(StatePrefix + "PHASE_START");
        SessionState.EraseBool(StatePrefix + "POST_EXIT_PENDING");
        SessionState.EraseBool(StatePrefix + "DOMAIN_RELOADING");
        SessionState.EraseBool(StatePrefix + "FAILED");
        SessionState.EraseBool(StatePrefix + "INCONCLUSIVE");
        SessionState.EraseInt(StatePrefix + "ERRORS");
        SessionState.EraseInt(StatePrefix + "IGNORED_EDITOR_ERRORS");
        SessionState.EraseString(StatePrefix + "LOG");
        SessionState.EraseString(StatePrefix + "ORIG_SCENE");
        SessionState.EraseString(StatePrefix + "PREV_START_SCENE");
        SessionState.EraseString(StatePrefix + "REAL_HASHES");
        SessionState.EraseString(StatePrefix + "DISP_HASHES");
        SessionState.EraseString(StatePrefix + "PREV_OVR");
        SessionState.EraseBool(StatePrefix + "PREV_REQ");
        SessionState.EraseInt(StatePrefix + "CU");
        SessionState.EraseInt(StatePrefix + "CM");
        SessionState.EraseInt(StatePrefix + "DU");
        SessionState.EraseInt(StatePrefix + "DM");
        SessionState.EraseBool(StatePrefix + "FINALIZED");
    }

    private static DestroyerLevel2CreatureAsset[] BuildLevel2Assets()
    {
        return new[]
        {
            MakeCreature(CreationCreatureKind.Human, "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/HumanCreature.prefab", new Vector3(-1.2f, 0f, 8.2f)),
            MakeCreature(CreationCreatureKind.Dog, "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/DogCreature.prefab", new Vector3(1.8f, 0f, 8.3f)),
            MakeCreature(CreationCreatureKind.Cat, "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/CatCreature.prefab", new Vector3(3.7f, 0f, 8.3f)),
            MakeCreature(CreationCreatureKind.Cow, "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/CowCreature.prefab", new Vector3(-7f, 0f, 16.8f)),
            MakeCreature(CreationCreatureKind.Goat, "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/GoatCreature.prefab", new Vector3(-4.8f, 0f, 20.2f)),
            MakeCreature(CreationCreatureKind.Bird, "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/BirdCreature.prefab", new Vector3(-7.5f, 1f, 5f)),
            MakeCreature(CreationCreatureKind.Fish, "Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/FishCreature.prefab", new Vector3(25.5f, 0.101212785f, 16f))
        };
    }

    private static DestroyerLevel3StructureAsset[] BuildLevel3Assets()
    {
        return new[]
        {
            MakeL3(CreationLevel3ElementKind.House, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/Level3/Level3_VillageHouses.prefab"),
            MakeL3(CreationLevel3ElementKind.Road, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/Level3/Level3_RoadNetwork.prefab"),
            MakeL3(CreationLevel3ElementKind.Industry, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/Level3/Level3_WorkshopIndustry.prefab"),
            MakeL3(CreationLevel3ElementKind.Building, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/Level3/Level3_TownBuildings.prefab")
        };
    }

    private static DestroyerLevel4TransportAsset[] BuildLevel4Assets()
    {
        return new[]
        {
            MakeL4(CreationLevel4VehicleKind.Car, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/LowPolyCar.prefab", null, 4, Vector3.zero),
            MakeL4(CreationLevel4VehicleKind.Truck, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/LowPolyTruck.prefab", null, 3, Vector3.zero),
            MakeL4(CreationLevel4VehicleKind.Train, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/LowPolyTrain.prefab", "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/RailwayTrackAndStation.prefab", 2, Vector3.zero),
            MakeL4(CreationLevel4VehicleKind.Plane, "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/LowPolyPlane.prefab", "Assets/GODHAND_Assets/CreationLevel3_4/Prefabs/AirportAndRunway.prefab", 2, new Vector3(11.5f, 0.03f, 4f))
        };
    }

    private static DestroyerLevel2CreatureAsset MakeCreature(CreationCreatureKind kind, string path, Vector3 habitat)
    {
        return new DestroyerLevel2CreatureAsset
        {
            kind = kind,
            creaturePrefab = RequireAsset(path),
            habitatLocalPosition = habitat
        };
    }

    private static DestroyerLevel3StructureAsset MakeL3(CreationLevel3ElementKind kind, string path)
    {
        return new DestroyerLevel3StructureAsset
        {
            kind = kind,
            elementPrefab = RequireAsset(path)
        };
    }

    private static DestroyerLevel4TransportAsset MakeL4(CreationLevel4VehicleKind kind, string vehiclePath, string infraPath,
        int count, Vector3 infraPos)
    {
        return new DestroyerLevel4TransportAsset
        {
            kind = kind,
            vehiclePrefab = RequireAsset(vehiclePath),
            infrastructurePrefab = string.IsNullOrEmpty(infraPath) ? null : RequireAsset(infraPath),
            spawnCount = count,
            infrastructureLocalPosition = infraPos,
            infrastructureEulerAngles = Vector3.zero,
            spawnScale = Vector3.one
        };
    }

    private static GameObject RequireAsset(string path)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
            throw new FileNotFoundException("Missing required prefab asset: " + path);
        return prefab;
    }

    private static void AssertResolvedNotLocalLow(string ctx)
    {
        string resolved = Path.GetFullPath(GameProgressManager.GetResolvedPersistentDataDirectory(ctx))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string real = Path.GetFullPath(Application.persistentDataPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(resolved, real, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"[{ctx}] Resolved persistent directory matched real LocalLow.");
    }

    private static string CaptureDirectoryHashes(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return "<missing>";
        StringBuilder sb = new StringBuilder();
        foreach (string file in Directory.GetFiles(dir, "godhand_*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            FileInfo fi = new FileInfo(file);
            sb.AppendLine($"{fi.Name}|{fi.Length}|{fi.LastWriteTime:yyyy-MM-dd HH:mm:ss}|{ComputeSha256(file)}");
        }
        return sb.ToString();
    }

    private static string ComputeSha256(string path)
    {
        using (var sha = SHA256.Create())
        using (var fs = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
    }

    private static void RequestStop(string stopPhase)
    {
        SessionState.SetString(StatePrefix + "PHASE", stopPhase);
        EditorApplication.isPlaying = false;
    }

    private static void SetPhase(string phase, double now)
    {
        SessionState.SetString(StatePrefix + "PHASE", phase);
        SessionState.SetFloat(StatePrefix + "PHASE_START", (float)now);
    }

    private static void RecordCheck(string name, bool passed, string details)
    {
        if (!passed) SessionState.SetBool(StatePrefix + "FAILED", true);
        AppendReport($"{name}: {(passed ? "PASS" : "FAIL")} | {details}");
    }

    private static void AppendReport(string line) =>
        SessionState.SetString(StatePrefix + "LOG", SessionState.GetString(StatePrefix + "LOG", "") + line + Environment.NewLine);
}
#endif
