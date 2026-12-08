using System;
using UnityEngine;

/// <summary>
/// Persists independent, monotonic completion and unlock progress for both modes.
/// Legacy unlocked-level keys remain supported and are migrated without discarding progress.
/// </summary>
public enum GodHandGameMode
{
    Creation = 0,
    Destroyer = 1
}

public static class GameProgressManager
{
    public const int LevelCount = 4;

    private const string CreationProgressKey = "CreationUnlockedLevel";
    private const string DestroyerProgressKey = "DestroyerUnlockedLevel";
    private const string CreationCompletionKey = "CreationCompletedLevelsMask";
    private const string DestroyerCompletionKey = "DestroyerCompletedLevelsMask";

    private const int AllLevelsCompletedMask = (1 << LevelCount) - 1;
    public static event Action<GodHandGameMode, int> ProgressChanged;

#if UNITY_EDITOR
    private const string IsolatedTestActivePrefKey = "GODHAND_TestProfile_Active";
    private const string IsolatedTestPrefix = "GODHAND_TestProfile_";
    private const string Level2AnimalTestModePrefKey = "GODHAND_L2_AnimalTestMode";
    private const string SessionSavesIsolatedStateKey = "GODHAND_EditorSessionSavesIsolated";
    private const string PersistentDirOverrideStateKey = "GODHAND_EditorPersistentDirOverride";
    private const string RequirePersistentOverrideStateKey = "GODHAND_RequirePersistentDirOverride";
    private static readonly string[] IsolatedSuiteStringPrefKeys =
    {
        "GODHAND_STAGE6_SUITE_STATE_ACTIVE",
        "GODHAND_STAGE7B_REG_STATE",
        "GODHAND_PROG_TEST_STATE",
        "GODHAND_STAGE1_PLAY_VALIDATION_STATE",
        "GODHAND_STAGE1_PLAY_VALIDATION_STATE_MODE",
        "GODHAND_STAGE2_VALIDATE_STATE",
        "GODHAND_STAGE2_VALIDATE_STATE_ACTIVE",
        "GODHAND_STAGE3_VALIDATE_STATE",
        "GODHAND_STAGE3_VALIDATE_STATE_ACTIVE",
        "GODHAND_STAGE4_VALIDATE_STATE",
        "GODHAND_STAGE4_VALIDATE_STATE_ACTIVE",
        "GODHAND_STAGE5_VALIDATE_STATE",
        "GODHAND_STAGE5_VALIDATE_STATE_ACTIVE",
        "GODHAND_STAGE7A_PLAY_STATE",
        "GODHAND_STAGE7B_PLAY_STATE"
    };

    public static bool IsIsolatedTestProgressionActive =>
        UnityEditor.EditorPrefs.GetBool(IsolatedTestActivePrefKey, false);

    public static void BeginIsolatedTestProgression(int creationUnlocked = 1, int creationCompletedMask = 0,
        int destroyerUnlocked = 1, int destroyerCompletedMask = 0)
    {
        UnityEditor.EditorPrefs.SetBool(IsolatedTestActivePrefKey, true);
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
            UnityEditor.SessionState.SetBool(SessionSavesIsolatedStateKey, true);
        UnityEditor.EditorPrefs.SetInt(IsolatedTestPrefix + CreationProgressKey, Mathf.Clamp(creationUnlocked, 1, LevelCount));
        UnityEditor.EditorPrefs.SetInt(IsolatedTestPrefix + CreationCompletionKey, Mathf.Clamp(creationCompletedMask, 0, AllLevelsCompletedMask));
        UnityEditor.EditorPrefs.SetInt(IsolatedTestPrefix + DestroyerProgressKey, Mathf.Clamp(destroyerUnlocked, 1, LevelCount));
        UnityEditor.EditorPrefs.SetInt(IsolatedTestPrefix + DestroyerCompletionKey, Mathf.Clamp(destroyerCompletedMask, 0, AllLevelsCompletedMask));
    }

    public static void EndIsolatedTestProgression()
    {
        UnityEditor.EditorPrefs.DeleteKey(IsolatedTestActivePrefKey);
        UnityEditor.EditorPrefs.DeleteKey(IsolatedTestPrefix + CreationProgressKey);
        UnityEditor.EditorPrefs.DeleteKey(IsolatedTestPrefix + CreationCompletionKey);
        UnityEditor.EditorPrefs.DeleteKey(IsolatedTestPrefix + DestroyerProgressKey);
        UnityEditor.EditorPrefs.DeleteKey(IsolatedTestPrefix + DestroyerCompletionKey);
    }
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntimeEvents()
    {
        ProgressChanged = null;
#if UNITY_EDITOR
        EditorPlaySessionSaveDirectory = null;
#endif
    }

#if UNITY_EDITOR
    private enum MandatoryStoreScope
    {
        Default = 0,
        SessionDirectory = 1,
        PersistentOverride = 2
    }

    [ThreadStatic]
    private static MandatoryStoreScope _mandatoryStoreScope;

    public static string EditorPlaySessionSaveDirectory { get; private set; }

    public static string EditorPersistentDirectoryOverride
    {
        get => UnityEditor.SessionState.GetString(PersistentDirOverrideStateKey, null);
        set
        {
            if (string.IsNullOrWhiteSpace(value))
                UnityEditor.SessionState.EraseString(PersistentDirOverrideStateKey);
            else
                UnityEditor.SessionState.SetString(PersistentDirOverrideStateKey, value);
        }
    }

    public static bool RequireEditorPersistentDirectoryOverride
    {
        get => UnityEditor.SessionState.GetBool(RequirePersistentOverrideStateKey, false);
        set => UnityEditor.SessionState.SetBool(RequirePersistentOverrideStateKey, value);
    }

    public static void RunInMandatorySessionDirectoryScope(Action action)
    {
        MandatoryStoreScope prev = _mandatoryStoreScope;
        _mandatoryStoreScope = MandatoryStoreScope.SessionDirectory;
        try { action(); }
        finally { _mandatoryStoreScope = prev; }
    }

    private static T RunInMandatoryScope<T>(MandatoryStoreScope scope, Func<T> func)
    {
        MandatoryStoreScope prev = _mandatoryStoreScope;
        _mandatoryStoreScope = scope;
        try { return func(); }
        finally { _mandatoryStoreScope = prev; }
    }

    public static string AssertSafeNonRealPersistentDirectory(string candidateDir, string context)
    {
        if (string.IsNullOrWhiteSpace(candidateDir))
            throw new InvalidOperationException($"[{context}] Directory is null or empty while disposable override is mandatory.");

        if (candidateDir.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            candidateDir.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new InvalidOperationException($"[{context}] Disallowed device/UNC prefix on path '{candidateDir}'.");

        string candidateFull = System.IO.Path.GetFullPath(candidateDir)
            .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        if (!System.IO.Path.IsPathRooted(candidateFull))
            throw new InvalidOperationException($"[{context}] Path '{candidateDir}' must be rooted.");

        string realFull = System.IO.Path.GetFullPath(Application.persistentDataPath)
            .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);

        if (string.Equals(candidateFull, realFull, StringComparison.OrdinalIgnoreCase) ||
            candidateFull.StartsWith(realFull + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"[{context}] Path '{candidateFull}' resolves to or inside real Application.persistentDataPath.");
        }

        AssertNoReparsePointsInHierarchy(candidateFull, context);
        return candidateFull;
    }

    private static void AssertNoReparsePointsInHierarchy(string fullPath, string context)
    {
        string current = fullPath;
        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                // Inspect the filesystem entry directly without Directory.Exists/File.Exists so
                // dangling symbolic links and broken junctions are never skipped.
                System.IO.FileAttributes attrs = System.IO.File.GetAttributes(current);
                if ((int)attrs == -1 || (attrs & System.IO.FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException($"[{context}] Reparse point / junction / symlink detected at '{current}'.");
            }
            catch (System.IO.FileNotFoundException)
            {
                // Entry genuinely does not exist yet on disk; continue verifying ancestors up to root.
            }
            catch (System.IO.DirectoryNotFoundException)
            {
                // Entry or uncreated leaf folder does not exist yet; continue verifying existing ancestors.
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Inaccessible or unverifiable entries (UnauthorizedAccessException, IOException, SecurityException, etc.) fail closed.
                throw new InvalidOperationException($"[{context}] Could not verify reparse-point safety at '{current}': {ex.Message}", ex);
            }

            string parent = System.IO.Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                break;
            current = parent;
        }
    }

    public static string GetResolvedPersistentDataDirectory(string context = "GameProgressManager")
    {
        string overrideDir = EditorPersistentDirectoryOverride;
        if (RequireEditorPersistentDirectoryOverride)
            return AssertSafeNonRealPersistentDirectory(overrideDir, context);

        return string.IsNullOrWhiteSpace(overrideDir)
            ? Application.persistentDataPath
            : overrideDir;
    }

    public static string ResolveSaveStoreDirectory(string storeOverride, string storeName)
    {
        if (RequireEditorPersistentDirectoryOverride)
        {
            if (_mandatoryStoreScope == MandatoryStoreScope.PersistentOverride)
                return GetResolvedPersistentDataDirectory(storeName + ".MandatoryPersistent");

            if (_mandatoryStoreScope == MandatoryStoreScope.SessionDirectory ||
                UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return AssertSafeNonRealPersistentDirectory(EditorPlaySessionSaveDirectory, storeName + ".MandatorySession");
            }

            return GetResolvedPersistentDataDirectory(storeName + ".MandatoryEditMode");
        }

        if (!string.IsNullOrWhiteSpace(storeOverride))
            return storeOverride;
        if (!string.IsNullOrWhiteSpace(EditorPlaySessionSaveDirectory))
            return EditorPlaySessionSaveDirectory;
        return GetResolvedPersistentDataDirectory(storeName + ".Default");
    }

    public static string[] GetActiveIsolatedTestWorkflowKeys()
    {
        var active = new System.Collections.Generic.List<string>();
        if (IsIsolatedTestProgressionActive)
            active.Add(IsolatedTestActivePrefKey);
        bool l2AnimalTestMode = UnityEditor.EditorPrefs.GetBool(Level2AnimalTestModePrefKey, false);
        if (l2AnimalTestMode)
        {
            active.Add(Level2AnimalTestModePrefKey);
            if (!string.IsNullOrEmpty(UnityEditor.EditorPrefs.GetString("GODHAND_L2_PrevStartScenePath", "")))
                active.Add("GODHAND_L2_PrevStartScenePath");
        }
        for (int i = 0; i < IsolatedSuiteStringPrefKeys.Length; i++)
        {
            if (!string.IsNullOrEmpty(UnityEditor.EditorPrefs.GetString(IsolatedSuiteStringPrefKeys[i], "")))
                active.Add(IsolatedSuiteStringPrefKeys[i]);
        }
        return active.ToArray();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void InitializeEditorPlaySessionStorage()
    {
        BeginFreshEditorPlaySessionSaves();
    }

    public static void BeginFreshEditorPlaySessionSaves()
    {
        string dir = System.IO.Path.Combine(Application.temporaryCachePath, "GODHAND_PlaySessionSaves");
        bool l2AnimalTestMode = false;
        bool isolatedTest = true;
        try
        {
            l2AnimalTestMode = UnityEditor.EditorPrefs.GetBool(Level2AnimalTestModePrefKey, false);
            bool preLatched = UnityEditor.EditorApplication.isPlaying &&
                              UnityEditor.SessionState.GetBool(SessionSavesIsolatedStateKey, false);
            isolatedTest = l2AnimalTestMode || preLatched || IsIsolatedEditorTestSessionActive();
            UnityEditor.SessionState.SetBool(SessionSavesIsolatedStateKey, isolatedTest);
        }
        catch (Exception ex)
        {
            isolatedTest = true;
            try { UnityEditor.SessionState.SetBool(SessionSavesIsolatedStateKey, true); } catch { }
            Debug.LogError("GOD HAND could not determine Editor session isolation; defaulting to isolated mode: " + ex.Message);
        }

        // Assign session directory before any save-store read/write so stores never fall back to persistentDataPath.
        EditorPlaySessionSaveDirectory = dir;

        try
        {
            if (RequireEditorPersistentDirectoryOverride)
                dir = AssertSafeNonRealPersistentDirectory(dir, "BeginSessionDir");

            System.IO.Directory.CreateDirectory(dir);
            ClearEditorSessionJsonFiles(dir);

            string persistentDir = GetResolvedPersistentDataDirectory("BeginFreshSession.SourceDir");
            if (!string.IsNullOrWhiteSpace(persistentDir) && System.IO.Directory.Exists(persistentDir))
            {
                if (l2AnimalTestMode)
                {
                    foreach (string sourceFile in System.IO.Directory.GetFiles(persistentDir, "godhand_*.json"))
                    {
                        if (new System.IO.FileInfo(sourceFile).Length <= 0)
                            continue;
                        string fileName = System.IO.Path.GetFileName(sourceFile);
                        CopyValidPersistentFileToSession(dir, fileName);
                    }
                }
                else if (isolatedTest)
                {
                    if (IsLevelUnlocked(GodHandGameMode.Creation, 2))
                    {
                        CopyValidPersistentFileToSession(dir, "godhand_creation_world_a.json");
                        CopyValidPersistentFileToSession(dir, "godhand_creation_world_b.json");
                    }
                }
                else
                {
                    if (ShouldCopyPersistentLevel1ToSession())
                    {
                        CopyValidPersistentFileToSession(dir, "godhand_creation_world_a.json");
                        CopyValidPersistentFileToSession(dir, "godhand_creation_world_b.json");
                    }
                    if (IsLevelUnlocked(GodHandGameMode.Creation, 2))
                    {
                        CopyValidPersistentFileToSession(dir, "godhand_creation_level2_a.json");
                        CopyValidPersistentFileToSession(dir, "godhand_creation_level2_b.json");
                    }
                    if (IsLevelUnlocked(GodHandGameMode.Creation, 3))
                    {
                        CopyValidPersistentFileToSession(dir, "godhand_creation_level3.json");
                    }
                    if (IsLevelUnlocked(GodHandGameMode.Creation, 4))
                    {
                        CopyValidPersistentFileToSession(dir, "godhand_creation_level4.json");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            // Keep session directory assigned and latch isolation fail-closed so partial state cannot sync to LocalLow.
            EditorPlaySessionSaveDirectory = dir;
            try { UnityEditor.SessionState.SetBool(SessionSavesIsolatedStateKey, true); } catch { }
            try { ClearEditorSessionJsonFiles(dir); } catch { }
            Debug.LogError("GOD HAND failed to initialize Editor Play-Session save directory safely; keeping session isolated: " + ex.Message);
        }
    }

    private static bool IsIsolatedEditorTestSessionActive()
    {
        if (IsIsolatedTestProgressionActive)
            return true;

        for (int i = 0; i < IsolatedSuiteStringPrefKeys.Length; i++)
        {
            if (!string.IsNullOrEmpty(UnityEditor.EditorPrefs.GetString(IsolatedSuiteStringPrefKeys[i], "")))
                return true;
        }
        return false;
    }

    private static bool ShouldCopyPersistentLevel1ToSession()
    {
        if (IsLevelUnlocked(GodHandGameMode.Creation, 2))
            return true;

        string prevOverride = CreationWorldSaveStore.EditorDirectoryOverride;
        try
        {
            string persistentDir = GetResolvedPersistentDataDirectory("ShouldCopyL1");
            CreationWorldSaveStore.EditorDirectoryOverride = persistentDir;
            return RunInMandatoryScope(MandatoryStoreScope.PersistentOverride, () =>
            {
                if (!CreationWorldSaveStore.TryLoad(out string worldJson))
                    return false;
                CreationLevel1WorldState state = JsonUtility.FromJson<CreationLevel1WorldState>(worldJson);
                return state != null && state.elements != null && state.elements.Count > 0 && state.elements.Count < 3;
            });
        }
        catch
        {
            return false;
        }
        finally
        {
            CreationWorldSaveStore.EditorDirectoryOverride = prevOverride;
        }
    }

    private static void CopyValidPersistentFileToSession(string targetDirectory, string fileName)
    {
        string sourceDirectory = GetResolvedPersistentDataDirectory("InboundCopy:" + fileName);
        if (RequireEditorPersistentDirectoryOverride)
            targetDirectory = AssertSafeNonRealPersistentDirectory(targetDirectory, "InboundCopyTarget:" + fileName);

        string sourceFile = System.IO.Path.Combine(sourceDirectory, fileName);
        if (!System.IO.File.Exists(sourceFile))
            return;

        System.IO.FileInfo info = new System.IO.FileInfo(sourceFile);
        if (info.Length <= 0)
            return;

        string destination = System.IO.Path.Combine(targetDirectory, fileName);
        System.IO.File.Copy(sourceFile, destination, true);
    }

    public static void EndEditorPlaySessionSaves()
    {
        bool wasIsolated = true;
        try
        {
            wasIsolated = UnityEditor.SessionState.GetBool(SessionSavesIsolatedStateKey, false) ||
                          UnityEditor.EditorPrefs.GetBool(Level2AnimalTestModePrefKey, false) ||
                          IsIsolatedEditorTestSessionActive();
        }
        catch (Exception ex)
        {
            wasIsolated = true;
            Debug.LogError("GOD HAND could not verify Editor session isolation on cleanup; skipping persistent sync: " + ex.Message);
        }

        string sessionDir = EditorPlaySessionSaveDirectory;
        try
        {
            if (!wasIsolated &&
                !string.IsNullOrWhiteSpace(sessionDir) &&
                System.IO.Directory.Exists(sessionDir))
            {
                if (RequireEditorPersistentDirectoryOverride)
                    AssertSafeNonRealPersistentDirectory(sessionDir, "EndSessionDir");
                GetResolvedPersistentDataDirectory("EndSessionSync");
                SyncValidCreationSessionSavesToPersistent(sessionDir);
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("GOD HAND failed while synchronizing Play-Session saves to persistent storage: " + ex.Message);
        }
        finally
        {
            try
            {
                UnityEditor.SessionState.EraseBool(SessionSavesIsolatedStateKey);
            }
            catch (Exception ex)
            {
                Debug.LogError("GOD HAND could not clear Editor Play-Session isolation flag: " + ex.Message);
            }

            if (!string.IsNullOrWhiteSpace(sessionDir) && System.IO.Directory.Exists(sessionDir))
            {
                try
                {
                    if (RequireEditorPersistentDirectoryOverride)
                        AssertSafeNonRealPersistentDirectory(sessionDir, "ClearSessionDir");
                    ClearEditorSessionJsonFiles(sessionDir);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("GOD HAND could not clean temporary Editor Play-Session JSON files: " + ex.Message);
                }
            }

            EditorPlaySessionSaveDirectory = null;
        }
    }

    private static void SyncValidCreationSessionSavesToPersistent(string sessionDirectory)
    {
        string initialPersistentDir = GetResolvedPersistentDataDirectory("OutboundSync.Init");
        if (string.IsNullOrWhiteSpace(initialPersistentDir))
            return;

        // Level 1 (dual-slot)
        string prevL1Override = CreationWorldSaveStore.EditorDirectoryOverride;
        try
        {
            string sessionL1Json = null;
            bool loadedL1 = RunInMandatoryScope(MandatoryStoreScope.SessionDirectory, () =>
            {
                CreationWorldSaveStore.EditorDirectoryOverride = sessionDirectory;
                return CreationWorldSaveStore.TryLoad(out sessionL1Json);
            });

            if (loadedL1)
            {
                CreationLevel1WorldState l1State = JsonUtility.FromJson<CreationLevel1WorldState>(sessionL1Json);
                if (l1State != null && l1State.elements != null && l1State.elements.Count > 0)
                {
                    string persistentDir = GetResolvedPersistentDataDirectory("OutboundSync:Level1");
                    RunInMandatoryScope(MandatoryStoreScope.PersistentOverride, () =>
                    {
                        CreationWorldSaveStore.EditorDirectoryOverride = persistentDir;
                        if (!CreationWorldSaveStore.TryLoad(out string existingL1Json) || existingL1Json != sessionL1Json)
                            CreationWorldSaveStore.Save(sessionL1Json);
                        return true;
                    });
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("GOD HAND failed to synchronize Level 1 save to persistent storage: " + ex.Message);
        }
        finally
        {
            CreationWorldSaveStore.EditorDirectoryOverride = prevL1Override;
        }

        // Level 2 (dual-slot)
        string prevL2Override = CreationLevel2WorldSaveStore.EditorDirectoryOverride;
        try
        {
            CreationLevel2WorldState sessionL2State = null;
            bool loadedL2 = RunInMandatoryScope(MandatoryStoreScope.SessionDirectory, () =>
            {
                CreationLevel2WorldSaveStore.EditorDirectoryOverride = sessionDirectory;
                return CreationLevel2WorldSaveStore.TryLoad(out sessionL2State);
            });

            if (loadedL2 && HasNonEmptyLevel2Content(sessionL2State))
            {
                string sessionL2Json = JsonUtility.ToJson(sessionL2State);
                string persistentDir = GetResolvedPersistentDataDirectory("OutboundSync:Level2");
                RunInMandatoryScope(MandatoryStoreScope.PersistentOverride, () =>
                {
                    CreationLevel2WorldSaveStore.EditorDirectoryOverride = persistentDir;
                    if (!CreationLevel2WorldSaveStore.TryLoad(out CreationLevel2WorldState existingL2State) ||
                        JsonUtility.ToJson(existingL2State) != sessionL2Json)
                    {
                        CreationLevel2WorldSaveStore.Save(sessionL2State);
                    }
                    return true;
                });
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("GOD HAND failed to synchronize Level 2 save to persistent storage: " + ex.Message);
        }
        finally
        {
            CreationLevel2WorldSaveStore.EditorDirectoryOverride = prevL2Override;
        }

        // Levels 3 & 4
        string prevLayerOverride = CreationLayerSaveStore.EditorDirectoryOverride;
        try
        {
            CreationLevel3SaveState sessionL3State = null;
            CreationLevel4SaveState sessionL4State = null;
            RunInMandatoryScope(MandatoryStoreScope.SessionDirectory, () =>
            {
                CreationLayerSaveStore.EditorDirectoryOverride = sessionDirectory;
                CreationLayerSaveStore.TryLoadLevel3(out sessionL3State);
                CreationLayerSaveStore.TryLoadLevel4(out sessionL4State);
                return true;
            });

            bool hasL3 = sessionL3State != null && sessionL3State.placedKinds != null && sessionL3State.placedKinds.Count > 0;
            bool hasL4 = sessionL4State != null && sessionL4State.placedKinds != null && sessionL4State.placedKinds.Count > 0;

            if (hasL3 || hasL4)
            {
                string persistentDir = GetResolvedPersistentDataDirectory("OutboundSync:Layers3_4");
                RunInMandatoryScope(MandatoryStoreScope.PersistentOverride, () =>
                {
                    CreationLayerSaveStore.EditorDirectoryOverride = persistentDir;
                    if (hasL3)
                    {
                        string sessionL3Json = JsonUtility.ToJson(sessionL3State);
                        if (!CreationLayerSaveStore.TryLoadLevel3(out CreationLevel3SaveState existingL3State) ||
                            JsonUtility.ToJson(existingL3State) != sessionL3Json)
                        {
                            CreationLayerSaveStore.SaveLevel3(sessionL3State);
                        }
                    }
                    if (hasL4)
                    {
                        string sessionL4Json = JsonUtility.ToJson(sessionL4State);
                        if (!CreationLayerSaveStore.TryLoadLevel4(out CreationLevel4SaveState existingL4State) ||
                            JsonUtility.ToJson(existingL4State) != sessionL4Json)
                        {
                            CreationLayerSaveStore.SaveLevel4(sessionL4State);
                        }
                    }
                    return true;
                });
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("GOD HAND failed to synchronize Level 3/4 saves to persistent storage: " + ex.Message);
        }
        finally
        {
            CreationLayerSaveStore.EditorDirectoryOverride = prevLayerOverride;
        }
    }

    private static bool HasNonEmptyLevel2Content(CreationLevel2WorldState state)
    {
        if (state == null)
            return false;
        if (state.creatures != null && state.creatures.Count > 0)
            return true;
        return state.placedKinds != null && state.placedKinds.Count > 0;
    }

    public static void ClearCurrentEditorPlaySessionFile(string fileName)
    {
        if (string.IsNullOrWhiteSpace(EditorPlaySessionSaveDirectory) || string.IsNullOrWhiteSpace(fileName))
            return;
        if (RequireEditorPersistentDirectoryOverride)
            AssertSafeNonRealPersistentDirectory(EditorPlaySessionSaveDirectory, "ClearSessionFile");
        string path = System.IO.Path.Combine(EditorPlaySessionSaveDirectory, fileName);
        if (System.IO.File.Exists(path))
        {
            try { System.IO.File.Delete(path); } catch { }
        }
    }

    private static void ClearEditorSessionJsonFiles(string dir)
    {
        foreach (string file in System.IO.Directory.GetFiles(dir, "godhand_*.json"))
        {
            try { System.IO.File.Delete(file); } catch { }
        }
    }
#endif

    /// <summary>
    /// Clears only GOD HAND's level-unlock and completion progression keys without
    /// deleting unrelated PlayerPrefs settings or external player save files.
    /// </summary>
    public static void ResetAllProgression()
    {
        DeletePrefKey(CreationProgressKey);
        DeletePrefKey(DestroyerProgressKey);
        DeletePrefKey(CreationCompletionKey);
        DeletePrefKey(DestroyerCompletionKey);
        SavePrefsIfLive();
        ProgressChanged = null;
    }

    /// <summary>
    /// Returns the highest sequentially unlocked level guaranteed by completed prerequisites.
    /// Level 1 is always unlocked. Level N (2..4) unlocks only after levels 1..(N-1) complete.
    /// </summary>
    public static int GetUnlockedLevel(GodHandGameMode mode)
    {
        int completedMask = GetCompletedLevelsMask(mode);
        int contiguousUnlocked = 1;
        while (contiguousUnlocked < LevelCount && (completedMask & (1 << (contiguousUnlocked - 1))) != 0)
        {
            contiguousUnlocked++;
        }
        return contiguousUnlocked;
    }

    /// <summary>Creation is always available; Destroyer requires all Creation levels completed.</summary>
    public static bool IsModeUnlocked(GodHandGameMode mode)
    {
        switch (mode)
        {
            case GodHandGameMode.Creation:
                return true;
            case GodHandGameMode.Destroyer:
                return (GetCompletedLevelsMask(GodHandGameMode.Creation) & AllLevelsCompletedMask) == AllLevelsCompletedMask;
            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown GOD HAND mode.");
        }
    }

    /// <summary>
    /// A level can be selected only when its mode is available and it is at or below
    /// the highest sequentially unlocked level. This keeps all prior levels replayable.
    /// </summary>
    public static bool IsLevelUnlocked(GodHandGameMode mode, int level)
    {
        if (level < 1 || level > LevelCount || !IsModeUnlocked(mode))
        {
            return false;
        }

        return level <= GetUnlockedLevel(mode);
    }

    public static bool IsLevelCompleted(GodHandGameMode mode, int level)
    {
        if (level < 1 || level > LevelCount)
        {
            return false;
        }

        int completedMask = GetCompletedLevelsMask(mode);
        return (completedMask & (1 << (level - 1))) != 0;
    }

    public static bool AreAllLevelsCompleted(GodHandGameMode mode)
    {
        return (GetCompletedLevelsMask(mode) & AllLevelsCompletedMask) == AllLevelsCompletedMask;
    }

    /// <summary>
    /// Call only after a level is completed. Completion is recorded for all valid,
    /// currently unlocked levels, including Level 4. Unlock state only moves forward.
    /// </summary>
    /// <summary>
    /// Blocks entry into locked level scenes even when navigated directly via SceneManager.
    /// </summary>
    public static bool TryGuardLockedSceneAccess(GodHandGameMode mode, int level, bool allowEditorOverride = false)
    {
        if (allowEditorOverride || IsLevelUnlocked(mode, level))
            return true;

        Debug.LogWarning($"Blocked entry to locked {mode} Level {level}; returning to Main Menu.");
        Time.timeScale = 1f;
        if (Application.CanStreamedLevelBeLoaded("god hand"))
            UnityEngine.SceneManagement.SceneManager.LoadScene("god hand");
        return false;
    }

    public static void CompleteLevel(GodHandGameMode mode, int completedLevel)
    {
#if UNITY_EDITOR
        if (!IsIsolatedTestProgressionActive &&
            UnityEditor.EditorPrefs.GetBool(Level2AnimalTestModePrefKey, false))
        {
            return;
        }
#endif
        if (completedLevel < 1 || completedLevel > LevelCount ||
            !IsModeUnlocked(mode) ||
            !IsLevelUnlocked(mode, completedLevel))
        {
            return;
        }

        string progressKey = GetProgressKey(mode);
        string completionKey = GetCompletionKey(mode);
        int completedMask = GetCompletedLevelsMask(mode);
        int updatedCompletedMask = completedMask | (1 << (completedLevel - 1));

        int currentUnlockedLevel = GetUnlockedLevel(mode);
        int nextSequentialLevel = Mathf.Min(completedLevel + 1, LevelCount);
        int updatedUnlockedLevel = Mathf.Max(currentUnlockedLevel, nextSequentialLevel);

        if (updatedCompletedMask == completedMask && GetPrefInt(progressKey, 1) == updatedUnlockedLevel)
        {
            return;
        }

        SetPrefInt(completionKey, updatedCompletedMask);
        SetPrefInt(progressKey, updatedUnlockedLevel);
        SavePrefsIfLive();
        ProgressChanged?.Invoke(mode, updatedUnlockedLevel);
    }

    private static int GetCompletedLevelsMask(GodHandGameMode mode)
    {
        string completionKey = GetCompletionKey(mode);
        if (HasPrefKey(completionKey))
        {
            int storedMask = GetPrefInt(completionKey, 0);
            int sanitizedMask = storedMask < 0 || storedMask > AllLevelsCompletedMask ? 0 : storedMask;
            if (sanitizedMask != storedMask)
            {
                SetPrefInt(completionKey, sanitizedMask);
                SavePrefsIfLive();
            }

            return sanitizedMask;
        }

        // In the previous save format, advancing the unlocked level only happened
        // after completing the preceding level. Preserve that proven history.
        int legacyUnlockedLevel = Mathf.Clamp(GetPrefInt(GetProgressKey(mode), 1), 1, LevelCount);
        int migratedMask = (1 << (legacyUnlockedLevel - 1)) - 1;
        SetPrefInt(completionKey, migratedMask);
        SavePrefsIfLive();
        return migratedMask;
    }

    private static bool HasPrefKey(string key)
    {
#if UNITY_EDITOR
        if (IsIsolatedTestProgressionActive)
            return UnityEditor.EditorPrefs.HasKey(IsolatedTestPrefix + key);
#endif
        return PlayerPrefs.HasKey(key);
    }

    private static int GetPrefInt(string key, int defaultValue)
    {
#if UNITY_EDITOR
        if (IsIsolatedTestProgressionActive)
            return UnityEditor.EditorPrefs.GetInt(IsolatedTestPrefix + key, defaultValue);
#endif
        return PlayerPrefs.GetInt(key, defaultValue);
    }

    private static void SetPrefInt(string key, int value)
    {
#if UNITY_EDITOR
        if (IsIsolatedTestProgressionActive)
        {
            UnityEditor.EditorPrefs.SetInt(IsolatedTestPrefix + key, value);
            return;
        }
#endif
        PlayerPrefs.SetInt(key, value);
    }

    private static void DeletePrefKey(string key)
    {
#if UNITY_EDITOR
        if (IsIsolatedTestProgressionActive)
        {
            UnityEditor.EditorPrefs.DeleteKey(IsolatedTestPrefix + key);
            return;
        }
#endif
        PlayerPrefs.DeleteKey(key);
    }

    private static void SavePrefsIfLive()
    {
#if UNITY_EDITOR
        if (!IsIsolatedTestProgressionActive)
            PlayerPrefs.Save();
#else
        PlayerPrefs.Save();
#endif
    }

    private static string GetProgressKey(GodHandGameMode mode)
    {
        switch (mode)
        {
            case GodHandGameMode.Creation:
                return CreationProgressKey;
            case GodHandGameMode.Destroyer:
                return DestroyerProgressKey;
            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown GOD HAND mode.");
        }
    }

    private static string GetCompletionKey(GodHandGameMode mode)
    {
        switch (mode)
        {
            case GodHandGameMode.Creation:
                return CreationCompletionKey;
            case GodHandGameMode.Destroyer:
                return DestroyerCompletionKey;
            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown GOD HAND mode.");
        }
    }
}
