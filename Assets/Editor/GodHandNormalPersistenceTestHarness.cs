#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Safe Play Mode & Edit Mode verification harness for non-isolated normal persistence.
/// Uses a SessionState-backed mandatory disposable persistent override under %TEMP%/GODHAND_NormalPersistenceTest
/// so real LocalLow player saves and PlayerPrefs are never modified.
/// </summary>
[InitializeOnLoad]
public static class GodHandNormalPersistenceTestHarness
{
    private const string CmdPath = "Library/GOD_HAND_NORMAL_PERSISTENCE_CMD.txt";
    private const string PreflightPath = "Library/GOD_HAND_NORMAL_PERSISTENCE_PREFLIGHT.txt";
    private const string ReportPath = "Library/GOD_HAND_NORMAL_PERSISTENCE_REPORT.txt";
    private const string StatePrefix = "GODHAND_NP_HARNESS_";
    private const double PhaseTimeoutSeconds = 25.0d;

    private static string SessionSaveDir =>
        Path.Combine(Application.temporaryCachePath, "GODHAND_PlaySessionSaves");

    private static string TestRootDir =>
        Path.Combine(Path.GetTempPath(), "GODHAND_NormalPersistenceTest");

    private static string DisposablePersistentDir =>
        Path.Combine(TestRootDir, "Persistent");

    static GodHandNormalPersistenceTestHarness()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem("Tools/GOD HAND/Testing/Run Normal Persistence Harness (Disposable)")]
    public static void StartHarness()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before running the Normal Persistence Harness.");

        string[] activeWorkflows = GameProgressManager.GetActiveIsolatedTestWorkflowKeys();
        if (activeWorkflows.Length > 0)
        {
            AbortImmediateWithoutPlay("INCONCLUSIVE: Active workflow key(s) detected (" + string.Join(", ", activeWorkflows) + "); refusing to interfere.");
            return;
        }

        if (!GameProgressManager.AreAllLevelsCompleted(GodHandGameMode.Creation) ||
            GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation) < GameProgressManager.LevelCount)
        {
            AbortImmediateWithoutPlay("INCONCLUSIVE: Real PlayerPrefs Creation progression is not 4/4; aborting to preserve real PlayerPrefs.");
            return;
        }

        string realHashesBefore = CaptureDirectoryHashes(Application.persistentDataPath);
        int cu = PlayerPrefs.GetInt("CreationUnlockedLevel", -999);
        int cm = PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999);
        int du = PlayerPrefs.GetInt("DestroyerUnlockedLevel", -999);
        int dm = PlayerPrefs.GetInt("DestroyerCompletedLevelsMask", -999);

        try
        {
            SessionState.SetString(StatePrefix + "ORIG_SCENE", SceneManager.GetActiveScene().path);
            SessionState.SetString(StatePrefix + "PREV_START_SCENE", EditorSceneManager.playModeStartScene != null ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) : "");
            SessionState.SetString(StatePrefix + "REAL_HASHES", realHashesBefore);
            SessionState.SetInt(StatePrefix + "CU", cu);
            SessionState.SetInt(StatePrefix + "CM", cm);
            SessionState.SetInt(StatePrefix + "DU", du);
            SessionState.SetInt(StatePrefix + "DM", dm);
            SessionState.SetString(StatePrefix + "PREV_OVR", GameProgressManager.EditorPersistentDirectoryOverride ?? "");
            SessionState.SetBool(StatePrefix + "PREV_REQ", GameProgressManager.RequireEditorPersistentDirectoryOverride);
            SessionState.SetString(StatePrefix + "PREV_L1_OVR", CreationWorldSaveStore.EditorDirectoryOverride ?? "");
            SessionState.SetString(StatePrefix + "PREV_L2_OVR", CreationLevel2WorldSaveStore.EditorDirectoryOverride ?? "");
            SessionState.SetString(StatePrefix + "PREV_L34_OVR", CreationLayerSaveStore.EditorDirectoryOverride ?? "");
            SessionState.SetString(StatePrefix + "LOG", "");
            SessionState.SetBool(StatePrefix + "FAILED", false);
            SessionState.SetBool(StatePrefix + "INCONCLUSIVE", false);
            SessionState.SetBool(StatePrefix + "POST_EXIT_PENDING", false);

            GameProgressManager.AssertSafeNonRealPersistentDirectory(DisposablePersistentDir, "PreCreateDisposableDir");
            if (Directory.Exists(TestRootDir))
                Directory.Delete(TestRootDir, true);
            Directory.CreateDirectory(DisposablePersistentDir);

            // Activate mandatory disposable override BEFORE any store operation.
            GameProgressManager.EditorPersistentDirectoryOverride = DisposablePersistentDir;
            GameProgressManager.RequireEditorPersistentDirectoryOverride = true;
            AssertResolvedNotRealPersistentDataPath("StartHarness");

            // Seed byte-for-byte Level 1 and Level 2 copies from LocalLow.
            SeedFromRealLocalLow("godhand_creation_world_a.json", true);
            SeedFromRealLocalLow("godhand_creation_world_b.json", false);
            SeedFromRealLocalLow("godhand_creation_level2_a.json", true);
            SeedFromRealLocalLow("godhand_creation_level2_b.json", false);

            int seededL2PlacedKinds = 0;
            bool seededL2Valid = CreationLevel2WorldSaveStore.TryLoad(out CreationLevel2WorldState seededL2State);
            if (seededL2Valid && seededL2State.placedKinds != null)
                seededL2PlacedKinds = seededL2State.placedKinds.Count;
            SessionState.SetInt(StatePrefix + "SEEDED_L2_KINDS", seededL2PlacedKinds);

            string seededHashes = CaptureDirectoryHashes(DisposablePersistentDir);
            SessionState.SetString(StatePrefix + "SEEDED_HASHES", seededHashes);
            AppendReportLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            AppendReportLine($"DisposableDir: {DisposablePersistentDir}");
            AppendReportLine($"ResolvedDirConfirmedNotLocalLow: {GameProgressManager.GetResolvedPersistentDataDirectory("StartHarnessVerify")}");
            AppendReportLine($"SeededL2Valid: {seededL2Valid}, SeededL2PlacedKinds: {seededL2PlacedKinds}");
            AppendReportLine("SeededDisposableHashes:\n" + seededHashes);

            SetPhase("RUN1_WAIT_BOOT", EditorApplication.timeSinceStartup);
            GodHandPlayModeRestartController.EnsurePlayModeStartScene();
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            MarkInconclusive("StartHarness exception: " + ex);
            FinalizeAndCleanup();
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        string phase = SessionState.GetString(StatePrefix + "PHASE", "");
        if (string.IsNullOrEmpty(phase))
            return;

        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetFloat(StatePrefix + "PHASE_START", (float)EditorApplication.timeSinceStartup);
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            if (phase == "RUN1_STOPPING" || phase == "RUN2_STOPPING" || phase == "ABORT_STOPPING")
            {
                SessionState.SetBool(StatePrefix + "POST_EXIT_PENDING", true);
            }
            else
            {
                MarkInconclusive($"Unexpected Play Mode exit during phase '{phase}'.");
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
            if (cmd == "INSPECT_AND_CLEAN_L2_KEY")
                InspectPlayModeStartSceneAndCleanStaleL2Key();
            else if (cmd == "RUN_NORMAL_PERSISTENCE_TEST")
                StartHarness();
            return;
        }

        string phase = SessionState.GetString(StatePrefix + "PHASE", "");
        if (string.IsNullOrEmpty(phase))
            return;

        if (SessionState.GetBool(StatePrefix + "POST_EXIT_PENDING", false) && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (GameProgressManager.EditorPlaySessionSaveDirectory != null)
                return; // Wait until GodHandPlayModeRestartController finishes EndEditorPlaySessionSaves().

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
            if (now - started > PhaseTimeoutSeconds)
            {
                MarkInconclusive($"Timeout after {PhaseTimeoutSeconds:F0}s in phase '{phase}'.");
                RequestSafePlayStop("ABORT_STOPPING");
                return;
            }

            TickPlayModePhase(phase, now, started);
        }
        catch (Exception ex)
        {
            MarkFailed($"Exception during Play Mode phase '{phase}': {ex}");
            RequestSafePlayStop("ABORT_STOPPING");
        }
    }

    private static void TickPlayModePhase(string phase, double now, double started)
    {
        AssertResolvedNotRealPersistentDataPath(phase);
        if (string.IsNullOrWhiteSpace(GameProgressManager.EditorPlaySessionSaveDirectory) ||
            string.Equals(Path.GetFullPath(GameProgressManager.EditorPlaySessionSaveDirectory).TrimEnd(Path.DirectorySeparatorChar),
                          Path.GetFullPath(Application.persistentDataPath).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("EditorPlaySessionSaveDirectory is missing or points to real LocalLow.");
        }

        Scene active = SceneManager.GetActiveScene();
        switch (phase)
        {
            case "RUN1_WAIT_BOOT":
                if (now - started < 0.6d || active.name != "god hand") return;
                bool normalPath = !GameProgressManager.IsIsolatedTestProgressionActive &&
                                  !SessionState.GetBool("GODHAND_EditorSessionSavesIsolated", true) &&
                                  string.Equals(
                                      Path.GetFullPath(GameProgressManager.EditorPlaySessionSaveDirectory).TrimEnd(Path.DirectorySeparatorChar),
                                      Path.GetFullPath(SessionSaveDir).TrimEnd(Path.DirectorySeparatorChar),
                                      StringComparison.OrdinalIgnoreCase);
                RecordCheck("Run1_NormalEntryNotIsolated", normalPath,
                    $"sessionDir={GameProgressManager.EditorPlaySessionSaveDirectory}, sessionIsolatedLatch={SessionState.GetBool("GODHAND_EditorSessionSavesIsolated", true)}");
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel1");
                SetPhase("RUN1_WAIT_CL1", now);
                break;

            case "RUN1_WAIT_CL1":
                if (active.name != "CreationLevel1" || now - started < 0.8d) return;
                var wb = UnityEngine.Object.FindFirstObjectByType<CreationLevel1WorldBuilder>();
                bool cl1Ok = wb != null &&
                             wb.HasGeneratedElement(CreationPieceKind.Mountain) &&
                             wb.HasGeneratedElement(CreationPieceKind.Water) &&
                             wb.HasGeneratedElement(CreationPieceKind.Forest);
                RecordCheck("Run1_CL1Restore", cl1Ok, $"worldBuilder={(wb != null)}, M/W/F={cl1Ok}");
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel2");
                SetPhase("RUN1_WAIT_CL2", now);
                break;

            case "RUN1_WAIT_CL2":
                if (active.name != "CreationLevel2") return;
                var ctrl2 = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
                int seededL2Kinds = SessionState.GetInt(StatePrefix + "SEEDED_L2_KINDS", 0);
                if (seededL2Kinds > 0)
                {
                    int lives2 = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                    if ((ctrl2 == null || lives2 < 80) && now - started < 12.0d) return;
                    bool cl2Ok = ctrl2 != null && lives2 == 80 && ctrl2.GetRestoredCount(CreationCreatureKind.Human) == 20;
                    RecordCheck("Run1_CL2Restore", cl2Ok, $"liveCreatures={lives2}, restoredHumans={ctrl2?.GetRestoredCount(CreationCreatureKind.Human)}, seededPlacedKinds={seededL2Kinds}");
                    Time.timeScale = 1f;
                    SceneManager.LoadScene("CreationLevel3");
                    SetPhase("RUN1_TRIGGER_CL3", now);
                    break;
                }

                var l2SocketsReady = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                int readyTokens = UnityEngine.Object.FindObjectsByType<CreationLevel2Token>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Count(t => t != null && t.gameObject.activeInHierarchy && !t.IsPlaced && !string.IsNullOrWhiteSpace(t.SeedId));
                if ((ctrl2 == null || l2SocketsReady.Length < 7 || readyTokens < 7 || now - started < 0.4d) && now - started < 5.0d) return;

                TriggerAllLevel2Seeds(ctrl2, out int acceptedL2);
                SessionState.SetInt(StatePrefix + "L2_ACCEPTED", acceptedL2);
                SetPhase("RUN1_WAIT_CL2_SPAWN", now);
                break;

            case "RUN1_WAIT_CL2_SPAWN":
                if (active.name != "CreationLevel2") return;
                var spawnCtrl2 = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
                int spawnLives2 = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                int spawnHumans2 = spawnCtrl2 != null ? spawnCtrl2.GetPlacedCount(CreationCreatureKind.Human) : 0;
                var spawnSockets2 = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                bool spawnZonesConsumed = spawnSockets2.Length == 7 && spawnSockets2.All(s => s.IsConsumed);
                bool spawnL2Loaded = CreationLevel2WorldSaveStore.TryLoad(out CreationLevel2WorldState spawnL2State);
                int spawnSavedKinds = spawnL2Loaded && spawnL2State.placedKinds != null ? spawnL2State.placedKinds.Count : 0;
                int spawnSavedCreatures = spawnL2Loaded && spawnL2State.creatures != null ? spawnL2State.creatures.Count : 0;
                if ((spawnCtrl2 == null || spawnLives2 < 80 || spawnHumans2 < 20 || !spawnZonesConsumed ||
                     !spawnL2Loaded || spawnSavedKinds < 7 || spawnSavedCreatures < 80) && now - started < 12.0d)
                {
                    return;
                }

                int acceptedCount = SessionState.GetInt(StatePrefix + "L2_ACCEPTED", 0);
                bool cl2LegacyOk = acceptedCount == 7 &&
                                   spawnZonesConsumed &&
                                   spawnCtrl2 != null &&
                                   spawnLives2 == 80 &&
                                   spawnHumans2 == 20 &&
                                   spawnL2Loaded &&
                                   spawnSavedKinds == 7 &&
                                   spawnSavedCreatures == 80;
                RecordCheck("Run1_CL2LegacyTriggerAndSave", cl2LegacyOk,
                    $"seededPlacedKinds=0, accepted={acceptedCount}/7, zonesConsumed={spawnZonesConsumed}, liveCreatures={spawnLives2}, humans={spawnHumans2}, l2Loaded={spawnL2Loaded}, savedPlacedKinds={spawnSavedKinds}, savedCreatures={spawnSavedCreatures}");
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel3");
                SetPhase("RUN1_TRIGGER_CL3", now);
                break;

            case "RUN1_TRIGGER_CL3":
                if (active.name != "CreationLevel3" || now - started < 0.8d) return;
                var ctrl3 = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
                var sockets3 = TriggerAllLevel3Seeds(ctrl3);
                bool l3ZonesOk = sockets3.Length == 4 && sockets3.All(s => s.IsConsumed);
                bool l3Saved = CreationLayerSaveStore.TryLoadLevel3(out CreationLevel3SaveState l3State) &&
                               l3State.placedKinds.Count == 4 && l3State.elements.Count == 4;
                RecordCheck("Run1_CL3TriggerAndSessionSave", ctrl3 != null && ctrl3.PlacedCount == 4 && l3ZonesOk && l3Saved,
                    $"placed={ctrl3?.PlacedCount}, zonesConsumed={l3ZonesOk}, jsonKinds={l3State?.placedKinds?.Count}, jsonElems={l3State?.elements?.Count}");
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel4");
                SetPhase("RUN1_TRIGGER_CL4", now);
                break;

            case "RUN1_TRIGGER_CL4":
                if (active.name != "CreationLevel4" || now - started < 0.8d) return;
                var ctrl4 = UnityEngine.Object.FindFirstObjectByType<CreationLevel4Controller>();
                bool l3CtxOk = VerifyLevel3ContextInLevel4(ctrl4);
                var sockets4 = TriggerAllLevel4Seeds(ctrl4);
                bool l4Saved = CreationLayerSaveStore.TryLoadLevel4(out CreationLevel4SaveState l4State) &&
                               l4State.placedKinds.Count == 5;
                bool zonesConsumed = sockets4.Length == 5 && sockets4.All(s => s.IsConsumed);
                RecordCheck("Run1_CL4ContextAndVehicles", l3CtxOk && ctrl4 != null && ctrl4.PlacedCount == 5 && zonesConsumed && l4Saved,
                    $"l3CtxOk={l3CtxOk}, placed={ctrl4?.PlacedCount}, zonesConsumed={zonesConsumed}, l4JsonKinds={l4State?.placedKinds?.Count}");
                Time.timeScale = 1f;
                RequestSafePlayStop("RUN1_STOPPING");
                break;

            case "RUN2_WAIT_BOOT":
                if (now - started < 0.6d || active.name != "god hand") return;
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel2");
                SetPhase("RUN2_VERIFY_CL2", now);
                break;

            case "RUN2_VERIFY_CL2":
                if (active.name != "CreationLevel2") return;
                var r2Ctrl2 = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
                int r2Lives2 = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                var r2Sockets2 = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                bool r2Zones2Ready = r2Sockets2.Length == 7 && r2Sockets2.All(s => s.IsConsumed);
                if ((r2Ctrl2 == null || r2Lives2 < 80 || !r2Zones2Ready) && now - started < 12.0d) return;
                int r2RestoredHumans = r2Ctrl2 != null ? r2Ctrl2.GetRestoredCount(CreationCreatureKind.Human) : 0;
                int r2NewlySpawnedHumans = r2Ctrl2 != null ? r2Ctrl2.GetNewlySpawnedCount(CreationCreatureKind.Human) : 0;
                bool r2L2Ok = r2Ctrl2 != null &&
                              r2Lives2 == 80 &&
                              r2RestoredHumans == 20 &&
                              r2NewlySpawnedHumans == 0 &&
                              r2Zones2Ready;
                RecordCheck("Run2_StopPlay_CL2RestoredAndZonesConsumed", r2L2Ok,
                    $"liveCreatures={r2Lives2}, restoredHumans={r2RestoredHumans}, newlySpawnedHumans={r2NewlySpawnedHumans}, consumedSockets={r2Sockets2.Count(s => s.IsConsumed)}/{r2Sockets2.Length}");
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel3");
                SetPhase("RUN2_VERIFY_CL3", now);
                break;

            case "RUN2_VERIFY_CL3":
                if (active.name != "CreationLevel3" || now - started < 0.8d) return;
                var r2Ctrl3 = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
                var r2Sockets3 = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                bool r2L3Ok = r2Ctrl3 != null && r2Ctrl3.PlacedCount == 4 && r2Sockets3.Length == 4 && r2Sockets3.All(s => s.IsConsumed);
                RecordCheck("Run2_StopPlay_CL3Restored", r2L3Ok, $"placed={r2Ctrl3?.PlacedCount}, consumed={r2Sockets3.Count(s => s.IsConsumed)}/{r2Sockets3.Length}");
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel4");
                SetPhase("RUN2_VERIFY_CL4", now);
                break;

            case "RUN2_VERIFY_CL4":
                if (active.name != "CreationLevel4" || now - started < 0.8d) return;
                var r2Ctrl4 = UnityEngine.Object.FindFirstObjectByType<CreationLevel4Controller>();
                bool r2CtxOk = VerifyLevel3ContextInLevel4(r2Ctrl4);
                var r2Sockets4 = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Transform genRoot4 = r2Ctrl4 != null ? r2Ctrl4.transform.Find("Created Level 4 Vehicles") : null;
                bool r2L4Ok = r2CtxOk && r2Ctrl4 != null && r2Ctrl4.PlacedCount == 5 &&
                              r2Sockets4.Length == 5 && r2Sockets4.All(s => s.IsConsumed) &&
                              genRoot4 != null && genRoot4.childCount == 17;
                RecordCheck("Run2_StopPlay_CL4RestoredAndZonesConsumed", r2L4Ok,
                    $"l3Ctx={r2CtxOk}, placed={r2Ctrl4?.PlacedCount}, consumed={r2Sockets4.Count(s => s.IsConsumed)}/{r2Sockets4.Length}, generatedChildren={genRoot4?.childCount}");
                Time.timeScale = 1f;
                RequestSafePlayStop("RUN2_STOPPING");
                break;
        }
    }

    private static void HandlePostExitInEditMode(string phase)
    {
        try
        {
            if (phase == "RUN1_STOPPING")
            {
                AssertResolvedNotRealPersistentDataPath("PostRun1");
                int sessFiles = Directory.Exists(SessionSaveDir) ? Directory.GetFiles(SessionSaveDir, "godhand_*.json").Length : 0;
                string l3Path = Path.Combine(DisposablePersistentDir, "godhand_creation_level3.json");
                string l4Path = Path.Combine(DisposablePersistentDir, "godhand_creation_level4.json");
                bool synced = File.Exists(l3Path) && new FileInfo(l3Path).Length > 0 &&
                              File.Exists(l4Path) && new FileInfo(l4Path).Length > 0;
                bool l2Synced = CreationLevel2WorldSaveStore.TryLoad(out CreationLevel2WorldState syncedL2) &&
                                syncedL2.placedKinds != null && syncedL2.placedKinds.Count == 7 &&
                                syncedL2.creatures != null && syncedL2.creatures.Count == 80;
                RecordCheck("Run1_OutboundSyncAndCleanup", sessFiles == 0 && synced && l2Synced,
                    $"sessionRemaining={sessFiles}, l2Synced={l2Synced}, l2Kinds={syncedL2?.placedKinds?.Count}, l2Creatures={syncedL2?.creatures?.Count}, l3Synced={File.Exists(l3Path)}, l4Synced={File.Exists(l4Path)}");
                AppendReportLine("PostRun1_DisposableHashes:\n" + CaptureDirectoryHashes(DisposablePersistentDir));

                SetPhase("RUN2_WAIT_BOOT", EditorApplication.timeSinceStartup);
                EditorApplication.isPlaying = true;
                return;
            }

            if (phase == "RUN2_STOPPING")
            {
                int sessFiles = Directory.Exists(SessionSaveDir) ? Directory.GetFiles(SessionSaveDir, "godhand_*.json").Length : 0;
                RecordCheck("Run2_SessionCleanedUp", sessFiles == 0, $"sessionRemaining={sessFiles}");
                RunIndependentNegativeTests();
                FinalizeAndCleanup();
                return;
            }

            FinalizeAndCleanup();
        }
        catch (Exception ex)
        {
            MarkInconclusive("Post-exit Edit Mode exception: " + ex);
            FinalizeAndCleanup();
        }
    }

    private static void RunIndependentNegativeTests()
    {
        AssertResolvedNotRealPersistentDataPath("RunIndependentNegativeTests");
        string beforeDisposableHashes = CaptureDirectoryHashes(DisposablePersistentDir);
        string realHashesBeforeNeg = SessionState.GetString(StatePrefix + "REAL_HASHES", "");

        RunSingleNegativeCase("Neg1_MissingFiles", () =>
        {
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_level3.json");
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_level4.json");
        }, beforeDisposableHashes);

        RunSingleNegativeCase("Neg2_ZeroByteFile", () =>
        {
            File.WriteAllBytes(Path.Combine(SessionSaveDir, "godhand_creation_level3.json"), Array.Empty<byte>());
        }, beforeDisposableHashes);

        RunSingleNegativeCase("Neg3_MalformedJson", () =>
        {
            File.WriteAllText(Path.Combine(SessionSaveDir, "godhand_creation_level4.json"), "{broken_json", Encoding.UTF8);
        }, beforeDisposableHashes);

        RunSingleNegativeCase("Neg4_IncompleteL1", () =>
        {
            GameProgressManager.RunInMandatorySessionDirectoryScope(() =>
            {
                CreationWorldSaveStore.Save("{\"formatVersion\":1,\"sourceScene\":\"CreationLevel1\",\"elements\":[]}");
            });
        }, beforeDisposableHashes);

        RunSingleNegativeCase("Neg5_IncompleteL2", () =>
        {
            GameProgressManager.RunInMandatorySessionDirectoryScope(() =>
            {
                CreationLevel2WorldSaveStore.Save(new CreationLevel2WorldState());
            });
        }, beforeDisposableHashes);

        RunSingleNegativeCase("Neg6_IncompleteL3", () =>
        {
            File.WriteAllText(Path.Combine(SessionSaveDir, "godhand_creation_level3.json"),
                "{\"formatVersion\":1,\"placedKinds\":[],\"elements\":[]}", Encoding.UTF8);
        }, beforeDisposableHashes);

        RunNegativeMissingAndStaleOverrideTest(beforeDisposableHashes, realHashesBeforeNeg);
    }

    private static void RunSingleNegativeCase(string name, Action corruptSessionAction, string expectedHashes)
    {
        GameProgressManager.BeginFreshEditorPlaySessionSaves();
        corruptSessionAction();
        GameProgressManager.EndEditorPlaySessionSaves();
        string afterHashes = CaptureDirectoryHashes(DisposablePersistentDir);
        int sessRemaining = Directory.Exists(SessionSaveDir) ? Directory.GetFiles(SessionSaveDir, "godhand_*.json").Length : 0;
        RecordCheck(name, afterHashes == expectedHashes && sessRemaining == 0 && GameProgressManager.EditorPlaySessionSaveDirectory == null,
            $"hashesUnchanged={afterHashes == expectedHashes}, sessRemaining={sessRemaining}");
    }

    private static void RunNegativeMissingAndStaleOverrideTest(string expectedDisposableHashes, string expectedRealHashes)
    {
        AssertResolvedNotRealPersistentDataPath("BeforeN7");
        GameProgressManager.BeginFreshEditorPlaySessionSaves();

        string prevWorldOverride = CreationWorldSaveStore.EditorDirectoryOverride;
        bool directResolverThrew = false;
        bool l1Blocked = false;
        bool l2Blocked = false;
        bool l3SaveBlocked = false;
        bool l3LoadBlocked = false;
        bool staleIgnored = false;
        bool endSyncCompletedCleanly = false;

        Debug.Log("[NormalPersistenceHarness] BEGIN expected N7 negative guard check (the following 2 Directory-is-null errors are intentional fail-closed verification).");
        try
        {
            GameProgressManager.EditorPersistentDirectoryOverride = null;

            try { GameProgressManager.GetResolvedPersistentDataDirectory("N7_Direct"); }
            catch (InvalidOperationException) { directResolverThrew = true; }

            try { l1Blocked = !CreationWorldSaveStore.TryLoad(out _); }
            catch (InvalidOperationException) { l1Blocked = true; }

            try { l2Blocked = !CreationLevel2WorldSaveStore.TryLoad(out _); }
            catch (InvalidOperationException) { l2Blocked = true; }

            try
            {
                var dummyL3 = new CreationLevel3SaveState { formatVersion = 1 };
                dummyL3.placedKinds.Add(0);
                l3SaveBlocked = !CreationLayerSaveStore.SaveLevel3(dummyL3);
            }
            catch (InvalidOperationException) { l3SaveBlocked = true; }

            try { l3LoadBlocked = !CreationLayerSaveStore.TryLoadLevel3(out _); }
            catch (InvalidOperationException) { l3LoadBlocked = true; }

            GameProgressManager.EndEditorPlaySessionSaves();
            endSyncCompletedCleanly = GameProgressManager.EditorPlaySessionSaveDirectory == null;

            GameProgressManager.EditorPersistentDirectoryOverride = DisposablePersistentDir;
            CreationWorldSaveStore.EditorDirectoryOverride = Application.persistentDataPath;
            string resolvedEditTarget = GameProgressManager.ResolveSaveStoreDirectory(
                CreationWorldSaveStore.EditorDirectoryOverride, "N7_StaleEdit");
            staleIgnored = string.Equals(
                Path.GetFullPath(resolvedEditTarget).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(DisposablePersistentDir).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CreationWorldSaveStore.EditorDirectoryOverride = prevWorldOverride;
            GameProgressManager.RequireEditorPersistentDirectoryOverride = true;
            GameProgressManager.EditorPersistentDirectoryOverride = DisposablePersistentDir;
            Debug.Log("[NormalPersistenceHarness] END expected N7 negative guard check.");
        }

        int sessRemaining = Directory.Exists(SessionSaveDir) ? Directory.GetFiles(SessionSaveDir, "godhand_*.json").Length : 0;
        string afterDisposableHashes = CaptureDirectoryHashes(DisposablePersistentDir);
        string afterRealHashes = CaptureDirectoryHashes(Application.persistentDataPath);

        bool passed = directResolverThrew &&
                      l1Blocked &&
                      l2Blocked &&
                      l3SaveBlocked &&
                      l3LoadBlocked &&
                      endSyncCompletedCleanly &&
                      staleIgnored &&
                      sessRemaining == 0 &&
                      afterDisposableHashes == expectedDisposableHashes &&
                      afterRealHashes == expectedRealHashes;

        RecordCheck("Neg7_MissingAndStaleMandatoryOverride", passed,
            $"directThrow={directResolverThrew}, blocked(L1/L2/L3Save/L3Load)={l1Blocked}/{l2Blocked}/{l3SaveBlocked}/{l3LoadBlocked}, endClean={endSyncCompletedCleanly}, staleIgnored={staleIgnored}, sessRemaining={sessRemaining}, dispUnchanged={afterDisposableHashes == expectedDisposableHashes}, realUnchanged={afterRealHashes == expectedRealHashes}");
    }

    private static void FinalizeAndCleanup()
    {
        try
        {
            string realHashesAfter = CaptureDirectoryHashes(Application.persistentDataPath);
            string realHashesBefore = SessionState.GetString(StatePrefix + "REAL_HASHES", "");
            int cuAfter = PlayerPrefs.GetInt("CreationUnlockedLevel", -999);
            int cmAfter = PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999);
            int duAfter = PlayerPrefs.GetInt("DestroyerUnlockedLevel", -999);
            int dmAfter = PlayerPrefs.GetInt("DestroyerCompletedLevelsMask", -999);
            bool prefsUnchanged = cuAfter == SessionState.GetInt(StatePrefix + "CU", -999) &&
                                  cmAfter == SessionState.GetInt(StatePrefix + "CM", -999) &&
                                  duAfter == SessionState.GetInt(StatePrefix + "DU", -999) &&
                                  dmAfter == SessionState.GetInt(StatePrefix + "DM", -999);
            RecordCheck("RealLocalLowUnchanged", realHashesBefore == realHashesAfter, "SHA256 exact match");
            RecordCheck("RealPlayerPrefsUnchanged", prefsUnchanged, $"CU={cuAfter},CM={cmAfter},DU={duAfter},DM={dmAfter}");
            AppendReportLine("AfterRealLocalLowHashes:\n" + realHashesAfter);

            string origScene = SessionState.GetString(StatePrefix + "ORIG_SCENE", "");
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !string.IsNullOrEmpty(origScene) && File.Exists(origScene))
                EditorSceneManager.OpenScene(origScene, OpenSceneMode.Single);
        }
        finally
        {
            string prevL1Ovr = SessionState.GetString(StatePrefix + "PREV_L1_OVR", "");
            string prevL2Ovr = SessionState.GetString(StatePrefix + "PREV_L2_OVR", "");
            string prevL34Ovr = SessionState.GetString(StatePrefix + "PREV_L34_OVR", "");
            CreationWorldSaveStore.EditorDirectoryOverride = string.IsNullOrEmpty(prevL1Ovr) ? null : prevL1Ovr;
            CreationLevel2WorldSaveStore.EditorDirectoryOverride = string.IsNullOrEmpty(prevL2Ovr) ? null : prevL2Ovr;
            CreationLayerSaveStore.EditorDirectoryOverride = string.IsNullOrEmpty(prevL34Ovr) ? null : prevL34Ovr;

            string prevStart = SessionState.GetString(StatePrefix + "PREV_START_SCENE", "");
            if (!string.IsNullOrEmpty(prevStart) && File.Exists(prevStart))
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(prevStart);

            bool prevReq = SessionState.GetBool(StatePrefix + "PREV_REQ", false);
            string prevOvr = SessionState.GetString(StatePrefix + "PREV_OVR", "");
            GameProgressManager.RequireEditorPersistentDirectoryOverride = prevReq;
            GameProgressManager.EditorPersistentDirectoryOverride = string.IsNullOrEmpty(prevOvr) ? null : prevOvr;
            SessionState.EraseString(StatePrefix + "PHASE");

            bool inconclusive = SessionState.GetBool(StatePrefix + "INCONCLUSIVE", false);
            bool failed = SessionState.GetBool(StatePrefix + "FAILED", false);
            string verdict = inconclusive ? "INCONCLUSIVE" : (failed ? "FAIL" : "PASS");
            AppendReportLine($"FINAL_VERDICT: {verdict}");
            File.WriteAllText(ReportPath, SessionState.GetString(StatePrefix + "LOG", ""), Encoding.UTF8);
            Debug.Log($"[NormalPersistenceHarness] {verdict} -> {ReportPath}");
        }
    }

    public static bool InspectPlayModeStartSceneAndCleanStaleL2Key()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before inspecting playModeStartScene.");

        string currentStartPath = EditorSceneManager.playModeStartScene != null
            ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)
            : "<null>";
        bool l2ModeActive = EditorPrefs.GetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, false);
        bool hadPrevKey = EditorPrefs.HasKey("GODHAND_L2_PrevStartScenePath");
        string prevKeyVal = EditorPrefs.GetString("GODHAND_L2_PrevStartScenePath", "");

        var sb = new StringBuilder();
        sb.AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"playModeStartScene: {currentStartPath}");
        sb.AppendLine($"GODHAND_L2_AnimalTestMode: {l2ModeActive}");
        sb.AppendLine($"GODHAND_L2_PrevStartScenePath_Present: {hadPrevKey}");
        sb.AppendLine($"GODHAND_L2_PrevStartScenePath_Value: {prevKeyVal}");

        if (l2ModeActive)
        {
            sb.AppendLine("Result: STOPPED_L2_ACTIVE");
            File.WriteAllText(PreflightPath, sb.ToString(), Encoding.UTF8);
            Debug.LogWarning("[NormalPersistencePreflight] STOPPED: GODHAND_L2_AnimalTestMode is active.");
            return false;
        }

        if (!string.Equals(currentStartPath, GodHandPlayModeRestartController.MainMenuScenePath, StringComparison.Ordinal))
        {
            sb.AppendLine("Result: STOPPED_UNEXPECTED_START_SCENE");
            File.WriteAllText(PreflightPath, sb.ToString(), Encoding.UTF8);
            Debug.LogWarning($"[NormalPersistencePreflight] STOPPED: playModeStartScene is '{currentStartPath}', expected '{GodHandPlayModeRestartController.MainMenuScenePath}'. Key was NOT deleted.");
            return false;
        }

        if (hadPrevKey)
        {
            EditorPrefs.DeleteKey("GODHAND_L2_PrevStartScenePath");
            sb.AppendLine("Action: Deleted ONLY GODHAND_L2_PrevStartScenePath via EditorPrefs.DeleteKey().");
        }
        else
        {
            sb.AppendLine("Action: GODHAND_L2_PrevStartScenePath already absent.");
        }

        bool stillPresent = EditorPrefs.HasKey("GODHAND_L2_PrevStartScenePath");
        sb.AppendLine($"GODHAND_L2_PrevStartScenePath_AfterDelete: {stillPresent}");
        sb.AppendLine(stillPresent ? "Result: FAILED_DELETE" : "Result: PREFLIGHT_PASS");
        File.WriteAllText(PreflightPath, sb.ToString(), Encoding.UTF8);
        Debug.Log($"[NormalPersistencePreflight] playModeStartScene='{currentStartPath}', cleanedOrphanedKey={!stillPresent}");
        return !stillPresent;
    }

    private static CreationLevel2Socket[] TriggerAllLevel2Seeds(CreationLevel2Controller ctrl, out int acceptedCount)
    {
        acceptedCount = 0;
        var sockets = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (ctrl == null) return sockets;
        var tokens = UnityEngine.Object.FindObjectsByType<CreationLevel2Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        FieldInfo grabbed = typeof(CreationLevel2Token).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        foreach (CreationLevel2Socket s in sockets)
        {
            CreationLevel2Token tok = tokens.FirstOrDefault(t => t != null && t.gameObject.activeInHierarchy && !t.IsPlaced && t.Kind == s.RequiredKind);
            if (tok != null)
            {
                grabbed?.SetValue(tok, true);
                if (ctrl.TryAcceptToken(tok, s))
                    acceptedCount++;
            }
        }
        return sockets;
    }

    private static CreationObjectPlacementSocket[] TriggerAllLevel3Seeds(CreationLevel3Controller ctrl)
    {
        var sockets = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (ctrl == null) return sockets;
        var tokens = UnityEngine.Object.FindObjectsByType<CreationObjectSeedToken>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        FieldInfo grabbed = typeof(CreationObjectSeedToken).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (CreationObjectPlacementSocket s in sockets)
        {
            CreationObjectSeedToken tok = tokens.FirstOrDefault(t => t != null && t.CategoryIndex == s.RequiredCategoryIndex);
            if (tok != null)
            {
                grabbed?.SetValue(tok, true);
                ctrl.TryAcceptToken(tok, s);
            }
        }
        return sockets;
    }

    private static CreationObjectPlacementSocket[] TriggerAllLevel4Seeds(CreationLevel4Controller ctrl)
    {
        var sockets = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (ctrl == null) return sockets;
        var tokens = UnityEngine.Object.FindObjectsByType<CreationObjectSeedToken>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        FieldInfo grabbed = typeof(CreationObjectSeedToken).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (CreationObjectPlacementSocket s in sockets)
        {
            CreationObjectSeedToken tok = tokens.FirstOrDefault(t => t != null && t.CategoryIndex == s.RequiredCategoryIndex);
            if (tok != null)
            {
                grabbed?.SetValue(tok, true);
                ctrl.TryAcceptToken(tok, s);
            }
        }
        return sockets;
    }

    private static bool VerifyLevel3ContextInLevel4(CreationLevel4Controller ctrl4)
    {
        Transform ctx = ctrl4 != null ? ctrl4.transform.Find("Restored Level 3 Context") : null;
        if (ctx == null) return false;
        string[] expected = { "Restored Level 3 House", "Restored Level 3 Road", "Restored Level 3 Industry", "Restored Level 3 Building" };
        return ctx.childCount == 4 &&
               ctx.Find("Restored Level 3 Bridge") == null &&
               expected.All(n => ctx.Find(n) != null);
    }

    private static void SeedFromRealLocalLow(string fileName, bool required)
    {
        string src = Path.Combine(Application.persistentDataPath, fileName);
        if (!File.Exists(src))
        {
            if (required) throw new FileNotFoundException("Missing required real save to copy from: " + src);
            return;
        }
        string dst = Path.Combine(DisposablePersistentDir, fileName);
        File.Copy(src, dst, true);
        if (ComputeSha256(src) != ComputeSha256(dst))
            throw new IOException("Seeded byte-for-byte SHA256 verification failed for " + fileName);
    }

    private static void AssertResolvedNotRealPersistentDataPath(string context)
    {
        string resolved = Path.GetFullPath(GameProgressManager.GetResolvedPersistentDataDirectory(context))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string real = Path.GetFullPath(Application.persistentDataPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(resolved, real, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"[{context}] Resolved persistent path matched real Application.persistentDataPath!");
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

    private static void RequestSafePlayStop(string stopPhase)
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
        AppendReportLine($"{name}: {(passed ? "PASS" : "FAIL")} | {details}");
    }

    private static void MarkFailed(string msg) { SessionState.SetBool(StatePrefix + "FAILED", true); AppendReportLine("FAIL: " + msg); }
    private static void MarkInconclusive(string msg) { SessionState.SetBool(StatePrefix + "INCONCLUSIVE", true); AppendReportLine("INCONCLUSIVE: " + msg); }
    private static void AbortImmediateWithoutPlay(string msg) { File.WriteAllText(ReportPath, msg + "\nFINAL_VERDICT: INCONCLUSIVE\n", Encoding.UTF8); Debug.LogWarning("[NormalPersistenceHarness] " + msg); }
    private static void AppendReportLine(string line) => SessionState.SetString(StatePrefix + "LOG", SessionState.GetString(StatePrefix + "LOG", "") + line + Environment.NewLine);
}
#endif
