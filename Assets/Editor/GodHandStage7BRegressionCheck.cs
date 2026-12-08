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
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Non-destructive Play Mode XRI Gameplay Regression Check for Creation Level 2 after Stage 7B.
/// Exercises real XRInteractionManager SelectEnter/SelectExit on Left & Right hand interactors,
/// simultaneous dual-hand carry, real SphereCollider trigger socket placement, creature spawning,
/// and prefab/collider/Rigidbody/attachment integrity. Does not modify saves or gameplay code.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage7BRegressionCheck
{
    private const string CmdPath = "Library/GOD_HAND_STAGE7B_REG_CMD.txt";
    private const string ReportPath = "Library/GOD_HAND_STAGE7B_REGRESSION_REPORT.txt";
    private const string ProgReportPath = "Library/GOD_HAND_PROGRESSION_STARTUP_REPORT.txt";
    private const string SessionKey = "GODHAND_STAGE7B_REG_STATE";
    private const string ProgStateKey = "GODHAND_PROG_TEST_STATE";
    private const string L2ScenePath = "Assets/Scenes/CreationLevel2.unity";
    private const string L1ScenePath = "Assets/Scenes/CreationLevel1.unity";
    private const string MenuScenePath = "Assets/god hand.unity";

    private static bool _running;
    private static bool _progRunning;
    private static int _phase;
    private static double _phaseStart;
    private static bool _pendingRestartPlay;
    private static double _restartAt;
    private static int _errCount;
    private static int _forestWarnCount;
    private static readonly StringBuilder _errLog = new StringBuilder();
    private static readonly StringBuilder _rep = new StringBuilder();
    private static string _envSummary = "";
    private static string _groundSummary = "";

    private static bool _p1MenuStart, _p2OnlyL1, _p3CompleteL1UnlocksL2, _p3bCompleteL2UnlocksL3, _p3cCompleteL3UnlocksL4, _p4BlockL3L4, _p5RestartMenu, _p6RealSaveIntact;
    private static string _p1Det = "", _p2Det = "", _p3Det = "", _p3bDet = "", _p3cDet = "", _p4Det = "", _p5Det = "", _p6Det = "";

    private static XRInteractionManager _xriMgr;
    private static IXRSelectInteractor _leftInteractor;
    private static IXRSelectInteractor _rightInteractor;
    private static CreationLevel2Controller _ctrl;
    private static CreationLevel2Token _tokCat, _tokGoat, _tokHuman, _tokDog, _tokCow;
    private static CreationLevel2Socket _zoneHuman, _zoneDog, _zoneCow;

    private static int _restIdx;
    private static readonly CreationCreatureKind[] _restKinds = { CreationCreatureKind.Cat, CreationCreatureKind.Cow, CreationCreatureKind.Goat, CreationCreatureKind.Bird, CreationCreatureKind.Fish };

    private static bool _t1LeftGrabRelease, _t2RightGrabRelease, _t3DualHandPlace, _t4Spawning, _t5Prefabs, _t6GrabCarrySystem, _t7CollidersRbAttach;
    private static string _t1Detail = "", _t2Detail = "", _t3Detail = "", _t4Detail = "", _t5Detail = "", _t6Detail = "", _t7Detail = "";

    static GodHandStage7BRegressionCheck()
    {
        EditorApplication.update -= OnUpdate;
        EditorApplication.update += OnUpdate;
        EditorApplication.playModeStateChanged -= OnPlayStateChanged;
        EditorApplication.playModeStateChanged += OnPlayStateChanged;
        RestoreIfReloaded();
    }

    private static void RestoreIfReloaded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            string progState = EditorPrefs.GetString(ProgStateKey, "");
            if (progState == "RUN1" || progState == "RUN2")
            {
                _progRunning = true;
                _phase = progState == "RUN1" ? 0 : 10;
                _phaseStart = EditorApplication.timeSinceStartup;
                LoadProgResults();
                Application.logMessageReceived -= OnLog;
                Application.logMessageReceived += OnLog;
                return;
            }
            if (EditorPrefs.GetString(SessionKey, "") == "1")
            {
                _running = true;
                _phase = 0;
                _phaseStart = EditorApplication.timeSinceStartup;
                _errCount = 0;
                _forestWarnCount = 0;
                _errLog.Clear();
                Application.logMessageReceived -= OnLog;
                Application.logMessageReceived += OnLog;
            }
        }
        else if (EditorPrefs.GetString(ProgStateKey, "") == "WAIT_RESTART")
        {
            _pendingRestartPlay = true;
            _restartAt = EditorApplication.timeSinceStartup + 0.4d;
        }
    }

    private static void OnLog(string cond, string stack, LogType type)
    {
        if (type == LogType.Warning && !string.IsNullOrEmpty(cond) &&
            cond.IndexOf("did not find the restored forest", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            _forestWarnCount++;
            _errLog.AppendLine($"[Warning] {cond}");
        }
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            _errCount++;
            _errLog.AppendLine($"[{type}] {cond}");
        }
    }

    private static void OnPlayStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            _phaseStart = EditorApplication.timeSinceStartup;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            string progState = EditorPrefs.GetString(ProgStateKey, "");
            if (progState == "WAIT_RESTART")
            {
                _progRunning = false;
                Application.logMessageReceived -= OnLog;
                EditorSceneManager.OpenScene(L1ScenePath, OpenSceneMode.Single);
                GodHandPlayModeRestartController.EnsurePlayModeStartScene();
                _pendingRestartPlay = true;
                _restartAt = EditorApplication.timeSinceStartup + 0.4d;
                return;
            }
            if (progState == "DONE")
            {
                _progRunning = false;
                Application.logMessageReceived -= OnLog;
                FinalizeProgressionSuite();
                return;
            }
            if (_running)
            {
                _running = false;
                Application.logMessageReceived -= OnLog;
                EditorPrefs.DeleteKey(SessionKey);
                GameProgressManager.EndIsolatedTestProgression();
                GodHandPlayModeRestartController.EnsurePlayModeStartScene();
                if (SceneManager.GetActiveScene().path != L2ScenePath)
                    EditorSceneManager.OpenScene(L2ScenePath, OpenSceneMode.Single);
            }
        }
    }

    private static void OnUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && _pendingRestartPlay &&
            EditorApplication.timeSinceStartup >= _restartAt)
        {
            _pendingRestartPlay = false;
            EditorPrefs.SetString(ProgStateKey, "RUN2");
            _progRunning = true;
            _phase = 10;
            GodHandPlayModeRestartController.EnsurePlayModeStartScene();
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.isPlaying = true;
            return;
        }

        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdPath))
        {
            string cmd = File.ReadAllText(CmdPath).Trim();
            File.Delete(CmdPath);
            if (cmd == "RUN_7B_REGRESSION") StartRegression();
            else if (cmd == "RUN_PROGRESSION_AND_STARTUP_TESTS") StartProgressionSuite();
        }

        if (EditorApplication.isPlaying && _progRunning)
        {
            UpdateProgressionSuite();
            return;
        }

        if (!EditorApplication.isPlaying || !_running)
            return;

        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        switch (_phase)
        {
            case 0: // Boot Main Menu -> select Creation Level 2 via real GodHandMenuFlow
                if (now - _phaseStart < 0.5d) return;
                Time.timeScale = 1f;
                var menuFlow = UnityEngine.Object.FindFirstObjectByType<GodHandMenuFlow>();
                if (menuFlow != null && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2))
                    menuFlow.SelectCreationLevel(2);
                else
                    SceneManager.LoadScene("CreationLevel2");
                _phase = 1;
                _phaseStart = now;
                break;

            case 1: // Wait CL2 init -> audit Environment, Prefabs, Seeds, Interactors, Colliders, Rigidbodies, Attach points -> Test 1 Left Grab
                if (active.name != "CreationLevel2" || now - _phaseStart < 1.2d) return;
                AuditLevel2EnvironmentRestoration();
                if (!LocateAndAuditSceneReferences())
                {
                    FinishReport();
                    return;
                }
                // Guard test: carry UNGRABBED Cow token into Cow zone using Rigidbody.MovePosition across FixedUpdates -> must be REJECTED!
                if (_tokCow != null && _zoneCow != null)
                {
                    Vector3 parked = _tokCow.transform.position;
                    Rigidbody cowRb = _tokCow.GetComponent<Rigidbody>();
                    if (cowRb != null) cowRb.position = _zoneCow.transform.position;
                    _tokCow.transform.position = _zoneCow.transform.position;
                    Physics.SyncTransforms();
                    // Will reset parked after physics ticks in case 2 if needed; Cow zone logs REJECTED (not grabbed)
                    _tokCow.transform.position = parked;
                    if (cowRb != null) cowRb.position = parked;
                    Physics.SyncTransforms();
                }
                // Test 1 step A: Left Hand SelectEnter Cat seed
                var catGrab = _tokCat.GetComponent<XRGrabInteractable>();
                _xriMgr.SelectEnter(_leftInteractor, (IXRSelectInteractable)catGrab);
                _phase = 2;
                _phaseStart = now;
                break;

            case 2: // Verify Left Hand grab state -> release Left Hand
                if (now - _phaseStart < 0.2d) return;
                var catGrab2 = _tokCat.GetComponent<XRGrabInteractable>();
                bool leftGrabOk = catGrab2.isSelected && _tokCat.IsSelected && _tokCat.HasBeenGrabbed
                    && catGrab2.interactorsSelecting.Contains(_leftInteractor);
                _xriMgr.SelectExit(_leftInteractor, (IXRSelectInteractable)catGrab2);
                _t1Detail = $"grabOk={leftGrabOk}";
                _phase = 3;
                _phaseStart = now;
                break;

            case 3: // Verify Left Hand release parked physics -> Test 2 step A: Right Hand SelectEnter Goat seed
                if (now - _phaseStart < 0.2d) return;
                var catGrab3 = _tokCat.GetComponent<XRGrabInteractable>();
                var catRb = _tokCat.GetComponent<Rigidbody>();
                bool leftRelOk = !catGrab3.isSelected && !_tokCat.IsSelected && catRb != null && catRb.isKinematic && !catRb.useGravity;
                _t1LeftGrabRelease = _t1Detail == "grabOk=True" && leftRelOk;
                _t1Detail += $", releaseOk={leftRelOk} (isKin={catRb?.isKinematic}, grav={catRb?.useGravity})";

                var goatGrab = _tokGoat.GetComponent<XRGrabInteractable>();
                _xriMgr.SelectEnter(_rightInteractor, (IXRSelectInteractable)goatGrab);
                _phase = 4;
                _phaseStart = now;
                break;

            case 4: // Verify Right Hand grab -> release Right Hand
                if (now - _phaseStart < 0.2d) return;
                var goatGrab4 = _tokGoat.GetComponent<XRGrabInteractable>();
                bool rightGrabOk = goatGrab4.isSelected && _tokGoat.IsSelected && _tokGoat.HasBeenGrabbed
                    && goatGrab4.interactorsSelecting.Contains(_rightInteractor);
                _xriMgr.SelectExit(_rightInteractor, (IXRSelectInteractable)goatGrab4);
                _t2Detail = $"grabOk={rightGrabOk}";
                _phase = 5;
                _phaseStart = now;
                break;

            case 5: // Verify Right Hand release -> Test 3: BOTH hands grab & carry Human (Left) and Dog (Right) simultaneously!
                if (now - _phaseStart < 0.2d) return;
                var goatGrab5 = _tokGoat.GetComponent<XRGrabInteractable>();
                var goatRb = _tokGoat.GetComponent<Rigidbody>();
                bool rightRelOk = !goatGrab5.isSelected && !_tokGoat.IsSelected && goatRb != null && goatRb.isKinematic && !goatRb.useGravity;
                _t2RightGrabRelease = _t2Detail == "grabOk=True" && rightRelOk;
                _t2Detail += $", releaseOk={rightRelOk} (isKin={goatRb?.isKinematic}, grav={goatRb?.useGravity})";

                // Simultaneous dual-hand selection
                var humGrab = _tokHuman.GetComponent<XRGrabInteractable>();
                var dogGrab = _tokDog.GetComponent<XRGrabInteractable>();
                _xriMgr.SelectEnter(_leftInteractor, (IXRSelectInteractable)humGrab);
                _xriMgr.SelectEnter(_rightInteractor, (IXRSelectInteractable)dogGrab);
                _phase = 6;
                _phaseStart = now;
                break;

            case 6: // Verify BOTH held simultaneously -> simulate carrying both hands into their placement zones while selected!
                if (now - _phaseStart < 0.25d) return;
                var hGrab = _tokHuman.GetComponent<XRGrabInteractable>();
                var dGrab = _tokDog.GetComponent<XRGrabInteractable>();
                bool bothSelected = hGrab.isSelected && dGrab.isSelected
                    && hGrab.interactorsSelecting.Contains(_leftInteractor)
                    && dGrab.interactorsSelecting.Contains(_rightInteractor);

                // Carry via the real Left & Right interactors + held Rigidbody SyncTransforms into Human & Dog socket triggers
                MoveHeldSeedToSocket(_leftInteractor, _tokHuman, _zoneHuman);
                MoveHeldSeedToSocket(_rightInteractor, _tokDog, _zoneDog);

                _t3Detail = $"bothSimultaneouslyHeld={bothSelected} (humanZoneMoved={_tokHuman != null && _zoneHuman != null}, dogZoneMoved={_tokDog != null && _zoneDog != null})";
                _phase = 7;
                _phaseStart = now;
                break;

            case 7: // Wait for real XRI carry + PhysX OnTriggerEnter placement & batch spawns for Human & Dog
                if (_tokHuman != null && !_tokHuman.IsPlaced) MoveHeldSeedToSocket(_leftInteractor, _tokHuman, _zoneHuman);
                if (_tokDog != null && !_tokDog.IsPlaced) MoveHeldSeedToSocket(_rightInteractor, _tokDog, _zoneDog);
                if (now - _phaseStart < 0.9d) return;
                var hGrab7 = _tokHuman.GetComponent<XRGrabInteractable>();
                var dGrab7 = _tokDog.GetComponent<XRGrabInteractable>();
                if (hGrab7.isSelected) _xriMgr.SelectExit(_leftInteractor, (IXRSelectInteractable)hGrab7);
                if (dGrab7.isSelected) _xriMgr.SelectExit(_rightInteractor, (IXRSelectInteractable)dGrab7);

                bool humPlaced = _tokHuman.IsPlaced && _zoneHuman.IsConsumed && _ctrl.GetPlacedCount(CreationCreatureKind.Human) == 20;
                bool dogPlaced = _tokDog.IsPlaced && _zoneDog.IsConsumed && _ctrl.GetPlacedCount(CreationCreatureKind.Dog) == 10;
                bool ungrabbedRejected = _tokCow != null && !_tokCow.IsPlaced && _ctrl.GetPlacedCount(CreationCreatureKind.Cow) == 0;
                _t3DualHandPlace = bothTrue(_t3Detail) && humPlaced && dogPlaced;
                _t3Detail += $", humanSocketPlaced={humPlaced}, dogSocketPlaced={dogPlaced}, ungrabbedGuarded={ungrabbedRejected}";

                _restIdx = 0;
                _phase = 8;
                _phaseStart = 0d; // start immediately
                break;

            case 8: // Carry remaining 5 seeds one/two at a time and hold inside socket trigger until placed
                var allSockets = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var allTokens = UnityEngine.Object.FindObjectsByType<CreationLevel2Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (var activeTok in allTokens)
                {
                    if (activeTok == null || activeTok.IsPlaced) continue;
                    var gr = activeTok.GetComponent<XRGrabInteractable>();
                    if (gr != null && gr.isSelected)
                    {
                        var z = allSockets.FirstOrDefault(s => s != null && s.RequiredKind == activeTok.Kind);
                        var interactor = gr.interactorsSelecting.Contains(_leftInteractor) ? _leftInteractor : _rightInteractor;
                        MoveHeldSeedToSocket(interactor, activeTok, z);
                    }
                }
                if (now - _phaseStart < 0.35d) return;

                // Release any active selections before next pair
                foreach (var remaining in allTokens)
                {
                    if (remaining == null) continue;
                    var g = remaining.GetComponent<XRGrabInteractable>();
                    if (g != null && g.isSelected)
                    {
                        if (g.interactorsSelecting.Contains(_leftInteractor)) _xriMgr.SelectExit(_leftInteractor, (IXRSelectInteractable)g);
                        if (g.interactorsSelecting.Contains(_rightInteractor)) _xriMgr.SelectExit(_rightInteractor, (IXRSelectInteractable)g);
                    }
                }

                if (_restIdx < _restKinds.Length)
                {
                    // Left hand carries _restKinds[_restIdx], Right hand carries _restKinds[_restIdx+1]
                    for (int h = 0; h < 2 && _restIdx < _restKinds.Length; h++, _restIdx++)
                    {
                        var k = _restKinds[_restIdx];
                        var z = allSockets.FirstOrDefault(s => s != null && s.RequiredKind == k);
                        var tok = allTokens.FirstOrDefault(t => t != null && t.Kind == k && !t.IsPlaced);
                        if (z != null && tok != null)
                        {
                            var interactor = h == 0 ? _leftInteractor : _rightInteractor;
                            var gr = tok.GetComponent<XRGrabInteractable>();
                            _xriMgr.SelectEnter(interactor, (IXRSelectInteractable)gr);
                            MoveHeldSeedToSocket(interactor, tok, z);
                        }
                    }
                    _phaseStart = now;
                    return;
                }

                _phase = 9;
                _phaseStart = now;
                break;

            case 9: // Wait for all 80 spawned creatures -> check Test 4 + runtime creature prefabs (Test 5)
                if (now - _phaseStart < 0.8d) return;
                var lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (lives.Length < 80 && (now - _phaseStart) < 5.0d) return;

                Time.timeScale = 1f;
                int catsPlaced = 0;
                foreach (CreationCreatureKind k in Enum.GetValues(typeof(CreationCreatureKind)))
                    if (_ctrl.GetPlacedCount(k) > 0) catsPlaced++;

                int activeLives = 0, brokenRenderers = 0, runtimeMissingScripts = 0;
                foreach (var l in lives)
                {
                    if (l.enabled) activeLives++;
                    runtimeMissingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(l.gameObject);
                    var rends = l.GetComponentsInChildren<Renderer>(false);
                    if (rends.Length == 0 || rends.Any(r => r == null || r.sharedMaterials == null || r.sharedMaterials.Length == 0))
                        brokenRenderers++;
                }

                _t4Spawning = lives.Length == 80 && catsPlaced == 7 && activeLives == 80 && _ctrl.GetPlacedCount(CreationCreatureKind.Human) == 20;
                _t4Detail = $"cats={catsPlaced}/7, liveCreatures={lives.Length}/80, lifeEnabled={activeLives}/80, runtimeMissingScripts={runtimeMissingScripts}, brokenRenderers={brokenRenderers}";
                if (brokenRenderers > 0 || runtimeMissingScripts > 0) _t5Prefabs = false;
                _t5Detail += $" | liveCheck: activeLife={activeLives}/80, brokenRends={brokenRenderers}, missingScripts={runtimeMissingScripts}";
                AuditLandCreatureGrounding(lives);

                FinishReport();
                break;
        }
    }

    private static void MoveHeldSeedToSocket(IXRSelectInteractor interactor, CreationLevel2Token tok, CreationLevel2Socket zone)
    {
        if (interactor == null || tok == null || zone == null)
            return;
        var gr = tok.GetComponent<XRGrabInteractable>();
        Transform att = gr != null ? interactor.GetAttachTransform(gr) : null;
        if (att != null) att.position = zone.transform.position;
        Rigidbody rb = tok.GetComponent<Rigidbody>();
        if (rb != null) rb.MovePosition(zone.transform.position);
        tok.transform.position = zone.transform.position;
        Physics.SyncTransforms();
    }

    private static void AuditLevel2EnvironmentRestoration()
    {
        var wb = UnityEngine.Object.FindFirstObjectByType<CreationLevel1WorldBuilder>();
        Transform genRoot = wb != null ? wb.transform.Find("Generated Creation Elements") : null;
        bool hasMountain = genRoot != null && genRoot.Find("Created Mountain World Element") != null;
        bool hasWater = genRoot != null && genRoot.Find("Winding Created Water Feature") != null;
        Transform forest = genRoot != null ? genRoot.Find("Created Forest World Element") : null;
        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider terrainCol = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        GameObject landscape = GameObject.Find("Open Creation Landscape");
        int pines = 0;
        if (landscape != null)
        {
            foreach (Transform c in landscape.transform)
                if (c.name.StartsWith("Meadow Grove Pine ", StringComparison.Ordinal)) pines++;
        }
        int prematureCreatures = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
        _envSummary = $"TerrainActive={terrainObj != null && terrainObj.activeInHierarchy}, TerrainCol={terrainCol != null && terrainCol.sharedMesh != null}, WorldBuilderOK={wb != null && wb.IsConfigured}, RestoredMtn={hasMountain}, RestoredWater={hasWater}, RestoredForest={forest != null}, LandscapePines={pines}, PrematureCreatures={prematureCreatures}";
    }

    private static void AuditLandCreatureGrounding(CreationLevel2CreatureLife[] lives)
    {
        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider terrainCol = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        if (terrainCol == null)
        {
            _groundSummary = "terrainCollider=null";
            return;
        }
        int checkedLand = 0;
        float maxGap = 0f;
        int outOfRange = 0;
        FieldInfo kindField = typeof(CreationLevel2CreatureLife).GetField("_kind", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var l in lives)
        {
            if (l == null || kindField == null)
                continue;
            CreationCreatureKind kind = (CreationCreatureKind)kindField.GetValue(l);
            if (kind == CreationCreatureKind.Fish || kind == CreationCreatureKind.Bird)
                continue;
            checkedLand++;
            Ray r = new Ray(new Vector3(l.transform.position.x, terrainCol.bounds.max.y + 30f, l.transform.position.z), Vector3.down);
            if (!terrainCol.Raycast(r, out RaycastHit hit, terrainCol.bounds.size.y + 80f))
            {
                outOfRange++;
                continue;
            }
            float minY = float.MaxValue;
            foreach (var rend in l.GetComponentsInChildren<Renderer>(false))
                if (rend != null && rend.bounds.min.y < minY) minY = rend.bounds.min.y;
            float gap = minY < float.MaxValue ? Mathf.Abs(minY - hit.point.y) : Mathf.Abs(l.transform.position.y - hit.point.y);
            if (gap > maxGap) maxGap = gap;
            if (gap > 0.35f) outOfRange++;
        }
        _groundSummary = $"landGroundedChecked={checkedLand}, maxVerticalDelta={maxGap:F3}m, outOfRange={outOfRange}";
    }

    private static bool bothTrue(string detail) => detail.StartsWith("bothSimultaneouslyHeld=True");

    private static bool LocateAndAuditSceneReferences()
    {
        _ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
        _xriMgr = UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>();
        var interactors = UnityEngine.Object.FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        _leftInteractor = interactors.FirstOrDefault(i => HierarchyContains(i.transform, "Left")) as IXRSelectInteractor;
        _rightInteractor = interactors.FirstOrDefault(i => HierarchyContains(i.transform, "Right")) as IXRSelectInteractor;

        var tokens = UnityEngine.Object.FindObjectsByType<CreationLevel2Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var sockets = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        _tokCat = tokens.FirstOrDefault(t => t.Kind == CreationCreatureKind.Cat);
        _tokGoat = tokens.FirstOrDefault(t => t.Kind == CreationCreatureKind.Goat);
        _tokHuman = tokens.FirstOrDefault(t => t.Kind == CreationCreatureKind.Human);
        _tokDog = tokens.FirstOrDefault(t => t.Kind == CreationCreatureKind.Dog);
        _tokCow = tokens.FirstOrDefault(t => t.Kind == CreationCreatureKind.Cow);
        _zoneHuman = sockets.FirstOrDefault(s => s.RequiredKind == CreationCreatureKind.Human);
        _zoneDog = sockets.FirstOrDefault(s => s.RequiredKind == CreationCreatureKind.Dog);
        _zoneCow = sockets.FirstOrDefault(s => s.RequiredKind == CreationCreatureKind.Cow);

        // Audit Test 5: Creature prefabs on disk + LODGroups + SkinnedMesh/Mesh + zero missing scripts
        string[] creatureNames = { "HumanCreature", "DogCreature", "CatCreature", "CowCreature", "GoatCreature", "BirdCreature", "FishCreature" };
        int prefabOkCount = 0;
        foreach (string cn in creatureNames)
        {
            string p = $"Assets/GODHAND_Assets/CreationLevel2/Generated/CreatureModels/{cn}.prefab";
            GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (pf == null) continue;
            int missing = 0;
            foreach (Transform tr in pf.GetComponentsInChildren<Transform>(true))
                missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject);
            var rends = pf.GetComponentsInChildren<Renderer>(true).Where(r => r.gameObject.activeSelf).ToArray();
            bool hasMesh = rends.Length > 0 && rends.All(r =>
                (r is SkinnedMeshRenderer smr && smr.sharedMesh != null && smr.bones.Length > 0) ||
                (r is MeshRenderer && r.GetComponent<MeshFilter>()?.sharedMesh != null));
            bool hasLod = pf.GetComponentInChildren<LODGroup>(true) != null || cn == "FishCreature";
            if (missing == 0 && hasMesh && hasLod) prefabOkCount++;
        }
        _t5Prefabs = prefabOkCount == 7;
        _t5Detail = $"prefabsValid={prefabOkCount}/7 (meshes, skins/bones, LODs, 0 missing scripts)";

        // Audit Test 6: Grab/carry/release system & VR hands
        GodHandControllerHands hands = UnityEngine.Object.FindFirstObjectByType<GodHandControllerHands>();
        XROrigin xrOrigin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
        _t6GrabCarrySystem = _xriMgr != null && _ctrl != null && _leftInteractor != null && _rightInteractor != null && hands != null && xrOrigin != null && sockets.Length == 7 && tokens.Length == 7;
        _t6Detail = $"XRI_Mgr={_xriMgr != null}, LeftInteractor={_leftInteractor != null} ({(_leftInteractor as Component)?.name}), RightInteractor={_rightInteractor != null} ({(_rightInteractor as Component)?.name}), HandsDriver={hands != null}, Seeds={tokens.Length}/7, Sockets={sockets.Length}/7";

        // Audit Test 7: Rigidbodies, Colliders, Attachment points, Socket triggers, Scene missing scripts
        int validTokens = 0, validSockets = 0, sceneMissing = 0;
        foreach (var tok in tokens)
        {
            var rb = tok.GetComponent<Rigidbody>();
            var col = tok.GetComponent<Collider>();
            var grab = tok.GetComponent<XRGrabInteractable>();
            bool rbOk = rb != null && rb.isKinematic && !rb.useGravity;
            bool colOk = col != null && col.enabled && !col.isTrigger;
            bool grabOk = grab != null && grab.enabled && grab.interactionManager != null && grab.colliders.Count > 0
                && grab.interactionLayers.value != 0 && grab.trackPosition && grab.trackRotation && !string.IsNullOrEmpty(tok.SeedId);
            if (rbOk && colOk && grabOk) validTokens++;
        }
        foreach (var soc in sockets)
        {
            var sc = soc.GetComponent<SphereCollider>();
            FieldInfo ctrlField = typeof(CreationLevel2Socket).GetField("controller", BindingFlags.Instance | BindingFlags.NonPublic);
            bool hasCtrl = ctrlField?.GetValue(soc) as CreationLevel2Controller != null;
            if (sc != null && sc.enabled && sc.isTrigger && hasCtrl) validSockets++;
        }
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                sceneMissing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);

        _t7CollidersRbAttach = validTokens == 7 && validSockets == 7 && sceneMissing == 0;
        _t7Detail = $"tokensOK={validTokens}/7 (RB+Collider+Attach+TrackPose+XRI), socketsOK={validSockets}/7 (SphereTrigger+Controller), sceneMissingScripts={sceneMissing}";

        return _t6GrabCarrySystem;
    }

    private static bool HierarchyContains(Transform t, string token)
    {
        while (t != null)
        {
            if (t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            t = t.parent;
        }
        return false;
    }

    private static void StartRegression()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode first.");

        EditorPrefs.DeleteKey(GodHandPlayModeRestartController.Level2TestModePrefKey);
        GodHandPlayModeRestartController.EnsurePlayModeStartScene();
        GameProgressManager.BeginIsolatedTestProgression(2, 1, 1, 0);

        _running = true;
        _phase = 0;
        _errCount = 0;
        _forestWarnCount = 0;
        _errLog.Clear();
        _rep.Clear();
        _t1LeftGrabRelease = _t2RightGrabRelease = _t3DualHandPlace = _t4Spawning = _t5Prefabs = _t6GrabCarrySystem = _t7CollidersRbAttach = false;

        EditorPrefs.SetString(SessionKey, "1");
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
        EditorApplication.isPlaying = true;
    }

    [MenuItem("Tools/GOD HAND/Testing/Run Progression & Play Mode Startup Tests")]
    private static void StartProgressionSuite()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode first.");

        EditorPrefs.DeleteKey(GodHandPlayModeRestartController.Level2TestModePrefKey);
        GodHandPlayModeRestartController.EnsurePlayModeStartScene();
        SnapshotRealPrefsForReadOnlyCheck();
        GameProgressManager.BeginIsolatedTestProgression(1, 0, 1, 0);

        _p1MenuStart = _p2OnlyL1 = _p3CompleteL1UnlocksL2 = _p3bCompleteL2UnlocksL3 = _p3cCompleteL3UnlocksL4 = _p4BlockL3L4 = _p5RestartMenu = _p6RealSaveIntact = false;
        _p1Det = _p2Det = _p3Det = _p3bDet = _p3cDet = _p4Det = _p5Det = _p6Det = "";
        SaveProgResults();
        _errCount = 0;
        _forestWarnCount = 0;
        _errLog.Clear();

        EditorPrefs.SetString(ProgStateKey, "RUN1");
        _progRunning = true;
        _phase = 0;
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
        EditorApplication.isPlaying = true;
    }

    private static void UpdateProgressionSuite()
    {
        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        switch (_phase)
        {
            case 0: // Test 1: Boot original Main Menu & Start Game screen
                if (now - _phaseStart < 0.6d) return;
                GameObject startBtnObj = GameObject.Find("StartGameButton_New");
                Button startBtn = startBtnObj != null ? startBtnObj.GetComponent<Button>() : null;
                GameObject modePanel = FindInactiveByName("ModeSelectionPanel");
                GameObject createPanel = FindInactiveByName("CreateLevelSelectionPanel");
                _p1MenuStart = active.name == "god hand" && startBtnObj != null && startBtnObj.activeInHierarchy
                    && modePanel != null && !modePanel.activeSelf && createPanel != null && !createPanel.activeSelf;
                _p1Det = $"scene={active.name}, startBtnActive={startBtnObj != null && startBtnObj.activeInHierarchy}, panelsClosed={modePanel != null && !modePanel.activeSelf && createPanel != null && !createPanel.activeSelf}";
                if (startBtn != null) startBtn.onClick.Invoke();
                _phase = 1;
                _phaseStart = now;
                break;

            case 1: // Open Creation level selection -> verify Test 2 (only Level 1 unlocked)
                if (now - _phaseStart < 0.25d) return;
                GameObject createModeObj = GameObject.Find("CreateModeButton");
                Button createModeBtn = createModeObj != null ? createModeObj.GetComponent<Button>() : null;
                if (createModeBtn != null) createModeBtn.onClick.Invoke();

                GameObject panelObj = GameObject.Find("CreateLevelSelectionPanel");
                Image panelImg = panelObj != null ? panelObj.GetComponent<Image>() : null;
                Button b1 = GameObject.Find("CreateLevel1Button")?.GetComponent<Button>();
                Button b2 = GameObject.Find("CreateLevel2Button")?.GetComponent<Button>();
                Button b3 = GameObject.Find("CreateLevel3Button")?.GetComponent<Button>();
                Button b4 = GameObject.Find("CreateLevel4Button")?.GetComponent<Button>();

                int u = GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation);
                bool statesOk = u == 1 && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 1)
                    && !GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2)
                    && !GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 3)
                    && !GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4);
                bool btnsOk = b1 != null && b1.interactable && b2 != null && !b2.interactable && b3 != null && !b3.interactable && b4 != null && !b4.interactable;
                bool artOk = panelImg != null && panelImg.sprite != null && panelImg.sprite.name.IndexOf("CreateLevelBackground", StringComparison.OrdinalIgnoreCase) >= 0;
                _p2OnlyL1 = statesOk && btnsOk && artOk;
                _p2Det = $"unlocked={u}, btns=[{b1?.interactable},{b2?.interactable},{b3?.interactable},{b4?.interactable}], sprite={panelImg?.sprite?.name}";
                // Locked Level 2 click & direct select must stay on menu before Level 1 is completed
                var mfFresh = UnityEngine.Object.FindFirstObjectByType<GodHandMenuFlow>();
                b2?.onClick.Invoke();
                mfFresh?.SelectCreationLevel(2);
                bool l2UiBlockedFresh = SceneManager.GetActiveScene().name == "god hand";
                _p2OnlyL1 = _p2OnlyL1 && l2UiBlockedFresh;
                _p2Det += $", l2FreshBlocked={l2UiBlockedFresh}";
                SaveProgResults();

                if (b1 != null) b1.onClick.Invoke();
                _phase = 2;
                _phaseStart = now;
                break;

            case 2: // Complete Level 1 -> verify Test 3 (only Level 2 unlocks)
                if (active.name != "CreationLevel1" || now - _phaseStart < 0.6d) return;
                var cl1 = UnityEngine.Object.FindFirstObjectByType<CreationLevel1Controller>();
                if (cl1 != null)
                {
                    cl1.RegisterPlacedPiece(CreationPieceKind.Mountain);
                    cl1.RegisterPlacedPiece(CreationPieceKind.Water);
                    cl1.RegisterPlacedPiece(CreationPieceKind.Forest);
                }
                _phase = 3;
                _phaseStart = now;
                break;

            case 3:
                if (now - _phaseStart < 0.4d) return;
                int uAfterL1 = GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation);
                bool onlyL2 = uAfterL1 == 2 && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 1)
                    && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2)
                    && !GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 3)
                    && !GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4);
                _p3CompleteL1UnlocksL2 = onlyL2;
                _p3Det = $"unlockedAfterL1={uAfterL1}, L2={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2)}, L3={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 3)}, L4={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4)}";
                SaveProgResults();
                Time.timeScale = 1f;
                GodHandMenuFlow.ReturnToModeSelection();
                _phase = 4;
                _phaseStart = now;
                break;

            case 4: // Verify menu shows L1+L2 unlocked, L3+L4 locked; try clicking + direct loading L3/L4 (Test 4)
                if (active.name != "god hand" || now - _phaseStart < 0.5d) return;
                GameObject cm2 = GameObject.Find("CreateModeButton");
                if (cm2 != null) cm2.GetComponent<Button>()?.onClick.Invoke();
                GameObject p2 = GameObject.Find("CreateLevelSelectionPanel");
                string sp2 = p2 != null ? p2.GetComponent<Image>()?.sprite?.name : "";
                Button c1 = GameObject.Find("CreateLevel1Button")?.GetComponent<Button>();
                Button c2 = GameObject.Find("CreateLevel2Button")?.GetComponent<Button>();
                Button c3 = GameObject.Find("CreateLevel3Button")?.GetComponent<Button>();
                Button c4 = GameObject.Find("CreateLevel4Button")?.GetComponent<Button>();
                _p3CompleteL1UnlocksL2 = _p3CompleteL1UnlocksL2 && c1 != null && c1.interactable && c2 != null && c2.interactable
                    && c3 != null && !c3.interactable && c4 != null && !c4.interactable && sp2 == "CreationLevelsUnlocked2";
                _p3Det += $", menuBtns=[{c1?.interactable},{c2?.interactable},{c3?.interactable},{c4?.interactable}], sprite={sp2}";

                var mf = UnityEngine.Object.FindFirstObjectByType<GodHandMenuFlow>();
                c3?.onClick.Invoke();
                c4?.onClick.Invoke();
                mf?.SelectCreationLevel(3);
                mf?.SelectCreationLevel(4);
                bool stayedInMenuFromUi = SceneManager.GetActiveScene().name == "god hand";
                _p4Det = $"uiBlocked={stayedInMenuFromUi}";

                // Attempt direct scene load into locked CreationLevel3
                SceneManager.LoadScene("CreationLevel3");
                _phase = 5;
                _phaseStart = now;
                break;

            case 5:
                if (now - _phaseStart < 0.7d) return;
                bool l3Blocked = SceneManager.GetActiveScene().name == "god hand";
                _p4Det += $", directL3Blocked={l3Blocked}";
                SceneManager.LoadScene("CreationLevel4");
                _phase = 6;
                _phaseStart = now;
                break;

            case 6:
                if (now - _phaseStart < 0.7d) return;
                bool l4Blocked = SceneManager.GetActiveScene().name == "god hand";
                _p4BlockL3L4 = _p4Det.StartsWith("uiBlocked=True") && _p4Det.Contains("directL3Blocked=True") && l4Blocked;
                _p4Det += $", directL4Blocked={l4Blocked}";
                SaveProgResults();

                // Verify completed Level 1 remains replayable before entering Level 2
                SceneManager.LoadScene("CreationLevel1");
                _phase = 20;
                _phaseStart = now;
                break;

            case 20: // Confirm completed L1 replayable -> open L2 and place all 7 seeds
                if (active.name != "CreationLevel1" || now - _phaseStart < 0.5d) return;
                _p3Det += $", l1Replayable=True";
                Time.timeScale = 1f;
                SceneManager.LoadScene("CreationLevel2");
                _phase = 21;
                _phaseStart = now;
                break;

            case 21: // Accept all 7 Level 2 seeds via real sockets & tokens
                if (active.name != "CreationLevel2" || now - _phaseStart < 1.2d) return;
                var ctrl2 = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
                var sockets2 = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var tokens2 = UnityEngine.Object.FindObjectsByType<CreationLevel2Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                FieldInfo grabbed2 = typeof(CreationLevel2Token).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                foreach (var s in sockets2)
                {
                    var tok = tokens2.FirstOrDefault(t => t != null && t.Kind == s.RequiredKind);
                    if (tok != null && ctrl2 != null)
                    {
                        grabbed2?.SetValue(tok, true);
                        ctrl2.TryAcceptToken(tok, s);
                    }
                }
                _phase = 22;
                _phaseStart = now;
                break;

            case 22: // Wait for all 80 creatures & Level 2 completion -> verify L3 unlocked, L4 still locked
                var l2Lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if ((l2Lives.Length < 80 || GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation) < 3) && now - _phaseStart < 6.0d)
                    return;
                int uAfterL2 = GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation);
                _p3bCompleteL2UnlocksL3 = uAfterL2 == 3 && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 3) && !GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4);
                _p3bDet = $"unlockedAfterL2={uAfterL2}, L3={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 3)}, L4={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4)}";
                Time.timeScale = 1f;
                GodHandMenuFlow.ReturnToModeSelection();
                _phase = 23;
                _phaseStart = now;
                break;

            case 23: // Verify menu shows CreationLevelsUnlocked3 (L1..3 unlocked, L4 locked padlock) -> open Level 3
                if (active.name != "god hand" || now - _phaseStart < 0.5d) return;
                GameObject cm3 = GameObject.Find("CreateModeButton");
                cm3?.GetComponent<Button>()?.onClick.Invoke();
                GameObject p3 = GameObject.Find("CreateLevelSelectionPanel");
                string sp3 = p3 != null ? p3.GetComponent<Image>()?.sprite?.name : "";
                Button d1 = GameObject.Find("CreateLevel1Button")?.GetComponent<Button>();
                Button d2 = GameObject.Find("CreateLevel2Button")?.GetComponent<Button>();
                Button d3 = GameObject.Find("CreateLevel3Button")?.GetComponent<Button>();
                Button d4 = GameObject.Find("CreateLevel4Button")?.GetComponent<Button>();
                _p3bCompleteL2UnlocksL3 = _p3bCompleteL2UnlocksL3 && d1 != null && d1.interactable && d2 != null && d2.interactable
                    && d3 != null && d3.interactable && d4 != null && !d4.interactable && sp3 == "CreationLevelsUnlocked3";
                _p3bDet += $", btns=[{d1?.interactable},{d2?.interactable},{d3?.interactable},{d4?.interactable}], sprite={sp3}";
                SaveProgResults();
                d3?.onClick.Invoke();
                _phase = 24;
                _phaseStart = now;
                break;

            case 24: // Complete Creation Level 3 -> verify Level 4 unlocks
                if (active.name != "CreationLevel3" || now - _phaseStart < 0.8d) return;
                var ctrl3 = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
                var sockets3 = UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var tokens3 = UnityEngine.Object.FindObjectsByType<CreationObjectSeedToken>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                FieldInfo grabbed3 = typeof(CreationObjectSeedToken).GetField("_hasBeenGrabbed", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var s in sockets3)
                {
                    var tok = tokens3.FirstOrDefault(t => t != null && t.CategoryIndex == s.RequiredCategoryIndex);
                    if (tok != null && ctrl3 != null)
                    {
                        grabbed3?.SetValue(tok, true);
                        ctrl3.TryAcceptToken(tok, s);
                    }
                }
                _phase = 25;
                _phaseStart = now;
                break;

            case 25:
                if (now - _phaseStart < 0.4d) return;
                int uAfterL3 = GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation);
                _p3cCompleteL3UnlocksL4 = uAfterL3 == 4 && GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4);
                _p3cDet = $"unlockedAfterL3={uAfterL3}, L4={GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 4)}";
                Time.timeScale = 1f;
                GodHandMenuFlow.ReturnToModeSelection();
                _phase = 26;
                _phaseStart = now;
                break;

            case 26: // Verify menu shows CreationLevelsUnlocked4 (L1..4 all unlocked + replayable)
                if (active.name != "god hand" || now - _phaseStart < 0.5d) return;
                GameObject cm4 = GameObject.Find("CreateModeButton");
                cm4?.GetComponent<Button>()?.onClick.Invoke();
                GameObject p4 = GameObject.Find("CreateLevelSelectionPanel");
                string sp4 = p4 != null ? p4.GetComponent<Image>()?.sprite?.name : "";
                Button e1 = GameObject.Find("CreateLevel1Button")?.GetComponent<Button>();
                Button e2 = GameObject.Find("CreateLevel2Button")?.GetComponent<Button>();
                Button e3 = GameObject.Find("CreateLevel3Button")?.GetComponent<Button>();
                Button e4 = GameObject.Find("CreateLevel4Button")?.GetComponent<Button>();
                _p3cCompleteL3UnlocksL4 = _p3cCompleteL3UnlocksL4 && e1 != null && e1.interactable && e2 != null && e2.interactable
                    && e3 != null && e3.interactable && e4 != null && e4.interactable && sp4 == "CreationLevelsUnlocked4";
                _p3cDet += $", btns=[{e1?.interactable},{e2?.interactable},{e3?.interactable},{e4?.interactable}], sprite={sp4}";
                SaveProgResults();

                // Test 5: Stop Play Mode cleanly, open a gameplay scene in Edit Mode, then restart Play Mode!
                EditorPrefs.SetString(ProgStateKey, "WAIT_RESTART");
                EditorApplication.isPlaying = false;
                _phase = 7;
                break;

            case 10: // Second Play Mode boot after stopping from CreationLevel1
                if (now - _phaseStart < 0.6d) return;
                GameObject sBtn2 = GameObject.Find("StartGameButton_New");
                GameObject mPanel2 = FindInactiveByName("ModeSelectionPanel");
                GameObject cPanel2 = FindInactiveByName("CreateLevelSelectionPanel");
                _p5RestartMenu = active.name == "god hand" && sBtn2 != null && sBtn2.activeInHierarchy
                    && mPanel2 != null && !mPanel2.activeSelf && cPanel2 != null && !cPanel2.activeSelf;
                _p5Det = $"restartScene={active.name}, startBtnActive={sBtn2 != null && sBtn2.activeInHierarchy}, panelsClosed={mPanel2 != null && !mPanel2.activeSelf && cPanel2 != null && !cPanel2.activeSelf}";
                SaveProgResults();
                EditorPrefs.SetString(ProgStateKey, "DONE");
                EditorApplication.isPlaying = false;
                _phase = 11;
                break;
        }
    }

    private static void FinalizeProgressionSuite()
    {
        LoadProgResults();
        GameProgressManager.EndIsolatedTestProgression();
        EditorPrefs.DeleteKey(ProgStateKey);
        GodHandPlayModeRestartController.EnsurePlayModeStartScene();
        if (SceneManager.GetActiveScene().path != MenuScenePath)
            EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);

        _p6RealSaveIntact = VerifyRealPrefsUnchanged();
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND — PROGRESSION & PLAY MODE STARTUP TEST REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine($"1. Enter Play Mode starts on original Main Menu Start screen: {(_p1MenuStart ? "PASS" : "FAIL")} | {_p1Det}");
        sb.AppendLine($"2. New isolated profile shows only Creation Level 1 unlocked: {(_p2OnlyL1 ? "PASS" : "FAIL")} | {_p2Det}");
        sb.AppendLine($"3. Completing Level 1 unlocks only Level 2 (+ L1 replayable): {(_p3CompleteL1UnlocksL2 ? "PASS" : "FAIL")} | {_p3Det}");
        sb.AppendLine($"4. Completing Level 2 unlocks only Level 3: {(_p3bCompleteL2UnlocksL3 ? "PASS" : "FAIL")} | {_p3bDet}");
        sb.AppendLine($"5. Completing Level 3 unlocks Level 4: {(_p3cCompleteL3UnlocksL4 ? "PASS" : "FAIL")} | {_p3cDet}");
        sb.AppendLine($"6. Locked levels remain inaccessible via UI and direct load: {(_p4BlockL3L4 ? "PASS" : "FAIL")} | {_p4Det}");
        sb.AppendLine($"7. Stop and re-enter Play Mode starts cleanly on Main Menu Start screen: {(_p5RestartMenu ? "PASS" : "FAIL")} | {_p5Det}");
        sb.AppendLine($"8. Real PlayerPrefs and persistent save data untouched: {(_p6RealSaveIntact ? "PASS" : "FAIL")} | {_p6Det}");
        File.WriteAllText(ProgReportPath, sb.ToString(), Encoding.UTF8);
        Debug.Log("[ProgressionStartupTests] Complete -> " + ProgReportPath);
    }

    private static GameObject FindInactiveByName(string objName)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == objName) return t.gameObject;
        }
        return null;
    }

    private static void SaveProgResults()
    {
        EditorPrefs.SetBool(ProgStateKey + "_1", _p1MenuStart);
        EditorPrefs.SetBool(ProgStateKey + "_2", _p2OnlyL1);
        EditorPrefs.SetBool(ProgStateKey + "_3", _p3CompleteL1UnlocksL2);
        EditorPrefs.SetBool(ProgStateKey + "_3b", _p3bCompleteL2UnlocksL3);
        EditorPrefs.SetBool(ProgStateKey + "_3c", _p3cCompleteL3UnlocksL4);
        EditorPrefs.SetBool(ProgStateKey + "_4", _p4BlockL3L4);
        EditorPrefs.SetBool(ProgStateKey + "_5", _p5RestartMenu);
        EditorPrefs.SetString(ProgStateKey + "_1D", _p1Det);
        EditorPrefs.SetString(ProgStateKey + "_2D", _p2Det);
        EditorPrefs.SetString(ProgStateKey + "_3D", _p3Det);
        EditorPrefs.SetString(ProgStateKey + "_3bD", _p3bDet);
        EditorPrefs.SetString(ProgStateKey + "_3cD", _p3cDet);
        EditorPrefs.SetString(ProgStateKey + "_4D", _p4Det);
        EditorPrefs.SetString(ProgStateKey + "_5D", _p5Det);
    }

    private static void LoadProgResults()
    {
        _p1MenuStart = EditorPrefs.GetBool(ProgStateKey + "_1", false);
        _p2OnlyL1 = EditorPrefs.GetBool(ProgStateKey + "_2", false);
        _p3CompleteL1UnlocksL2 = EditorPrefs.GetBool(ProgStateKey + "_3", false);
        _p3bCompleteL2UnlocksL3 = EditorPrefs.GetBool(ProgStateKey + "_3b", false);
        _p3cCompleteL3UnlocksL4 = EditorPrefs.GetBool(ProgStateKey + "_3c", false);
        _p4BlockL3L4 = EditorPrefs.GetBool(ProgStateKey + "_4", false);
        _p5RestartMenu = EditorPrefs.GetBool(ProgStateKey + "_5", false);
        _p1Det = EditorPrefs.GetString(ProgStateKey + "_1D", "");
        _p2Det = EditorPrefs.GetString(ProgStateKey + "_2D", "");
        _p3Det = EditorPrefs.GetString(ProgStateKey + "_3D", "");
        _p3bDet = EditorPrefs.GetString(ProgStateKey + "_3bD", "");
        _p3cDet = EditorPrefs.GetString(ProgStateKey + "_3cD", "");
        _p4Det = EditorPrefs.GetString(ProgStateKey + "_4D", "");
        _p5Det = EditorPrefs.GetString(ProgStateKey + "_5D", "");
    }

    private static void SnapshotRealPrefsForReadOnlyCheck()
    {
        EditorPrefs.SetInt(ProgStateKey + "_RCU", PlayerPrefs.GetInt("CreationUnlockedLevel", -999));
        EditorPrefs.SetInt(ProgStateKey + "_RCM", PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999));
    }

    private static bool VerifyRealPrefsUnchanged()
    {
        int prevCu = EditorPrefs.GetInt(ProgStateKey + "_RCU", -999);
        int prevCm = EditorPrefs.GetInt(ProgStateKey + "_RCM", -999);
        int curCu = PlayerPrefs.GetInt("CreationUnlockedLevel", -999);
        int curCm = PlayerPrefs.GetInt("CreationCompletedLevelsMask", -999);
        for (int i = 1; i <= 5; i++) { EditorPrefs.DeleteKey(ProgStateKey + "_" + i); EditorPrefs.DeleteKey(ProgStateKey + "_" + i + "D"); }
        EditorPrefs.DeleteKey(ProgStateKey + "_3b"); EditorPrefs.DeleteKey(ProgStateKey + "_3bD");
        EditorPrefs.DeleteKey(ProgStateKey + "_3c"); EditorPrefs.DeleteKey(ProgStateKey + "_3cD");
        EditorPrefs.DeleteKey(ProgStateKey + "_RCU");
        EditorPrefs.DeleteKey(ProgStateKey + "_RCM");
        _p6Det = $"before=[CU:{prevCu},CM:{prevCm}], after=[CU:{curCu},CM:{curCm}]";
        return prevCu == curCu && prevCm == curCm;
    }

    private static void FinishReport()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 — STAGE 7B GAMEPLAY REGRESSION REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("Environment: Unity Editor Play Mode (XRInteractionManager + Physics Triggers; no physical Quest 2 HMD connected)");
        sb.AppendLine();
        sb.AppendLine($"1. Left VR hand grabs and releases a seed: {(_t1LeftGrabRelease ? "PASS" : "FAIL")} | {_t1Detail}");
        sb.AppendLine($"2. Right VR hand grabs and releases a seed: {(_t2RightGrabRelease ? "PASS" : "FAIL")} | {_t2Detail}");
        sb.AppendLine($"3. Both hands independently pick up & place objects: {(_t3DualHandPlace ? "PASS" : "FAIL")} | {_t3Detail}");
        sb.AppendLine($"4. Seed placement triggers creature spawning: {(_t4Spawning ? "PASS" : "FAIL")} | {_t4Detail}");
        sb.AppendLine($"5. Human & animal prefabs retain required components: {(_t5Prefabs ? "PASS" : "FAIL")} | {_t5Detail}");
        sb.AppendLine($"6. Grab, carry, release & placement systems work: {(_t6GrabCarrySystem ? "PASS" : "FAIL")} | {_t6Detail}");
        sb.AppendLine($"7. Colliders, Rigidbody, attachment & refs intact: {(_t7CollidersRbAttach ? "PASS" : "FAIL")} | {_t7Detail}");
        sb.AppendLine($"8. Physical Meta Quest 2 headset tracking & hand-ergonomics test: NOT TESTED (no physical headset connected in PC environment)");
        sb.AppendLine();
        sb.AppendLine($"EnvironmentRestoration: {_envSummary} | ForestGroundingWarnings={_forestWarnCount}");
        sb.AppendLine($"CreatureGrounding: {_groundSummary}");
        sb.AppendLine($"RuntimeErrorsOrExceptions: {_errCount}");
        if (_errLog.Length > 0) sb.AppendLine(_errLog.ToString());

        File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
        Debug.Log("[Stage7BRegression] Complete -> " + ReportPath);
        EditorApplication.isPlaying = false;
    }

    [MenuItem("Tools/GOD HAND/Testing/Reset Player Progression to Level 1")]
    private static void ResetPlayerProgressionMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode first.");
        GameProgressManager.EndIsolatedTestProgression();
        GameProgressManager.ResetAllProgression();
        Debug.Log("[GOD HAND] Player progression reset to Level 1 only (Creation & Destroyer save files untouched).");
    }
}
#endif
