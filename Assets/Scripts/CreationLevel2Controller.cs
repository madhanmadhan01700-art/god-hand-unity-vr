using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
public sealed class CreationLevel2Controller : MonoBehaviour
{
    private const int HumanPopulationTarget = 20;
    private const int AnimalPopulationTarget = 10;
    private const int SpawnBatchSize = 4;
    private const string GeneratedRootName = "Created Level 2 Creatures";
    private const string TokenRootName = "Creation Level 2 Seed Rack";

    [SerializeField] private CreationLevel2CreatureConfig[] creatureConfigs;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text[] creatureCountTexts;
    [SerializeField] private Button[] decreaseTargetButtons;
    [SerializeField] private Button[] increaseTargetButtons;
    [SerializeField] private Button returnToMenuButton;
    [SerializeField] private LevelCompletionPopup completionPopup;
    [SerializeField] private string nextLevelSceneName = "CreationLevel3";

    private readonly Dictionary<CreationCreatureKind, int> _targets = new Dictionary<CreationCreatureKind, int>();
    private readonly Dictionary<CreationCreatureKind, int> _restoredCounts = new Dictionary<CreationCreatureKind, int>();
    private readonly Dictionary<CreationCreatureKind, int> _newlySpawnedCounts = new Dictionary<CreationCreatureKind, int>();
    private readonly List<CreationLevel2CreatureState> _creatures = new List<CreationLevel2CreatureState>();
    private readonly HashSet<CreationCreatureKind> _placedKinds = new HashSet<CreationCreatureKind>();
    private readonly HashSet<string> _placedSeedIds = new HashSet<string>();
    private readonly HashSet<CreationCreatureKind> _pendingPopulations = new HashSet<CreationCreatureKind>();
    private readonly List<Button> _boundButtons = new List<Button>();
    private readonly List<UnityEngine.Events.UnityAction> _boundActions = new List<UnityEngine.Events.UnityAction>();
    private readonly List<CreationLevel2Token> _liveTokens = new List<CreationLevel2Token>();

    private CreationLevel1WorldBuilder _level1WorldBuilder;
    private MeshCollider _level2TerrainCollider;
    private Renderer _pondWaterSurface;
    private Transform _generatedRoot;
    private Transform _tokenRoot;
    private bool _completed;
    private bool _editorMovementTestModeActive;
    private bool _lockedOut;

    public int CategoryCount => creatureConfigs != null ? creatureConfigs.Length : 0;
    public int GetTargetCount(CreationCreatureKind kind) => _targets.TryGetValue(kind, out int value) ? value : 0;
    public int GetPlacedCount(CreationCreatureKind kind) => _creatures.Count(creature => creature.kind == kind);
    public int GetRestoredCount(CreationCreatureKind kind) => _restoredCounts.TryGetValue(kind, out int value) ? value : 0;
    public int GetNewlySpawnedCount(CreationCreatureKind kind) => _newlySpawnedCounts.TryGetValue(kind, out int value) ? value : 0;

    public void Configure(CreationLevel2CreatureConfig[] configs, TMP_Text status,
        TMP_Text[] countTexts, Button[] decreaseButtons, Button[] increaseButtons,
        Button menuButton, LevelCompletionPopup popup, string nextScene)
    {
        creatureConfigs = configs;
        statusText = status;
        creatureCountTexts = countTexts;
        decreaseTargetButtons = decreaseButtons;
        increaseTargetButtons = increaseButtons;
        returnToMenuButton = menuButton;
        completionPopup = popup;
        nextLevelSceneName = nextScene;
    }

    private void Awake()
    {
#if UNITY_EDITOR
        bool allowAnimalTestMode = UnityEditor.EditorPrefs.GetBool("GODHAND_L2_AnimalTestMode", false) &&
            !GameProgressManager.IsIsolatedTestProgressionActive;
#else
        bool allowAnimalTestMode = false;
#endif
        if (!GameProgressManager.TryGuardLockedSceneAccess(GodHandGameMode.Creation, 2, allowAnimalTestMode))
        {
            _lockedOut = true;
            return;
        }

        _level1WorldBuilder = FindObjectOfType<CreationLevel1WorldBuilder>();
        GameObject terrainObject = GameObject.Find("Wide Rolling Green Terrain");
        _level2TerrainCollider = terrainObject != null ? terrainObject.GetComponent<MeshCollider>() : null;
        GameObject pondWaterObject = GameObject.Find("Pond Water Surface");
        _pondWaterSurface = pondWaterObject != null ? pondWaterObject.GetComponent<Renderer>() : null;
        EnsureRoots();
        ClearUnauthorizedGeneratedChildren();

        if (creatureConfigs == null || creatureConfigs.Length != 7)
        {
            Debug.LogError("Creation Level 2 requires exactly seven configured creature categories.", this);
            return;
        }

        foreach (CreationLevel2CreatureConfig config in creatureConfigs)
        {
            if (config == null || !Enum.IsDefined(typeof(CreationCreatureKind), config.kind))
                continue;
            _targets[config.kind] = GetRequiredPopulation(config.kind);
            if (config.placementZone != null)
                config.placementZone.Initialize(this);
        }
if (returnToMenuButton != null)
            returnToMenuButton.onClick.AddListener(ReturnToMenu);
    }

    private IEnumerator Start()
    {
        if (_lockedOut || creatureConfigs == null || creatureConfigs.Length != 7)
            yield break;

        if (_level1WorldBuilder == null || !_level1WorldBuilder.IsConfigured)
            Debug.LogError("Creation Level 2 could not find the configured Level 1 world builder. The shared world will be incomplete.", this);

        bool freshRepeat = LevelCompletionPopup.ConsumePendingFreshRepeat(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
#if UNITY_EDITOR
        _editorMovementTestModeActive = !freshRepeat && UnityEditor.EditorPrefs.GetBool("GODHAND_L2_AnimalTestMode", false);
        if (_editorMovementTestModeActive)
        {
            yield return LoadCreaturesForEditorMovementTest();
            ReconcileSeedTokens();
            RefreshHud();
            SetStatus("EDITOR TEST MODE  •  OBSERVING LEVEL 2 ANIMAL MOVEMENT");
            yield break;
        }
#endif
        if (freshRepeat)
        {
            CreationLevel2WorldSaveStore.ClearSavedState();
#if UNITY_EDITOR
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_level2_a.json");
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_level2_b.json");
#endif
        }
        else if (GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2))
        {
            yield return RestoreSavedLevel2State();
        }
        ReconcileSeedTokens();
        RefreshHud();

        _completed = AreAllTargetsMet();
        if (_completed)
        {
            GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 2);
            SetStatus("LIFE FLOURISHES  •  LEVEL 2 COMPLETE");
        }
        else
        {
            SetStatus("BRING LIFE TO THE WORLD  •  PLACE EACH CREATURE SEED");
        }
    }
    private void OnDestroy()
    {
        for (int i = 0; i < _boundButtons.Count; i++)
        {
            if (_boundButtons[i] != null)
                _boundButtons[i].onClick.RemoveListener(_boundActions[i]);
        }
        if (returnToMenuButton != null)
            returnToMenuButton.onClick.RemoveListener(ReturnToMenu);
    }

    /// <summary>Accepts a matching seed and begins a bounded, saved population spawn for its category.</summary>
    public bool TryAcceptToken(CreationLevel2Token token, CreationLevel2Socket zone)
    {
        if (_completed)
            return RejectToken(token, zone, "level already complete");
        if (token == null)
            return RejectToken(null, zone, "missing token");
        if (zone == null)
            return RejectToken(token, null, "missing placement zone");
        if (token.Kind != zone.RequiredKind)
            return RejectToken(token, zone, "wrong category");
        if (token.IsPlaced)
            return RejectToken(token, zone, "already placed");
        if (!token.HasBeenGrabbed)
            return RejectToken(token, zone, "seed was not intentionally grabbed");
        if (string.IsNullOrWhiteSpace(token.SeedId))
            return RejectToken(token, zone, "invalid seed ID (empty or whitespace)");
        if (_placedSeedIds.Contains(token.SeedId))
            return RejectToken(token, zone, "seed ID already registered");
        if (!token.CanPlaceAs(zone.RequiredKind))
            return RejectToken(token, zone, "token.CanPlaceAs returned false after category, placed-state, and ID checks");

        CreationLevel2CreatureConfig config = FindConfig(zone.RequiredKind);
        if (config == null)
            return RejectToken(token, zone, "missing creature configuration for category");
        if (config.creaturePrefab == null)
            return RejectToken(token, zone, "missing creature prefab");
        if (config.placementZone != zone)
            return RejectToken(token, zone, "zone is not the configured placement zone for this category");
        if (_pendingPopulations.Contains(config.kind))
            return RejectToken(token, zone, "category population is already spawning");

        int placedBefore = GetPlacedCount(config.kind);
        int targetCount = GetTargetCount(config.kind);
        if (placedBefore >= targetCount)
            return RejectToken(token, zone, $"target already full ({placedBefore}/{targetCount})");
        if (!token.PlaceAt(config.kind, zone.transform))
            return RejectToken(token, zone, "token.PlaceAt refused placement after validation");

        zone.ConsumeZone();
        _placedKinds.Add(config.kind);
        _placedSeedIds.Add(token.SeedId);
        _pendingPopulations.Add(config.kind);
        ReconcileSeedTokens();
        LogPlacement($"ACCEPTED token='{token.name}' kind={config.kind} seedId='{token.SeedId}' zone='{zone.name}' populationTarget={targetCount}");
        SetStatus("CREATION AWAKENS  •  " + GetTotalPlaced() + " OF " + GetTotalTarget() + " CREATURES PLACED");
        StartCoroutine(SpawnPopulation(config, token.SeedId));
        return true;
    }
    private bool RejectToken(CreationLevel2Token token, CreationLevel2Socket zone, string reason)
    {
        string tokenName = token != null ? token.name : "<null>";
        string kind = token != null ? token.Kind.ToString() : "<unknown>";
        string seedId = token != null ? token.SeedId : "<none>";
        string zoneName = zone != null ? zone.name : "<null>";
        LogPlacement($"REJECTED token='{tokenName}' kind={kind} seedId='{seedId}' zone='{zoneName}' reason={reason}", true);
        return false;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void LogPlacement(string message, bool warning = false)
    {
        string formatted = "[CreationLevel2Diag] " + message;
        if (warning)
            Debug.LogWarning(formatted, this);
        else
            Debug.Log(formatted, this);
    }
    public void AdjustTarget(CreationCreatureKind kind, int delta)
    {
        // Population goals are fixed by the Level 2 design; old +/- controls cannot change them.
        if (_targets.ContainsKey(kind) && delta != 0)
            SetStatus(kind.ToString().ToUpperInvariant() + " POPULATION GOAL IS FIXED");
    }

    private IEnumerator RestoreSavedLevel2State()
    {
        if (!GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2) ||
            !CreationLevel2WorldSaveStore.TryLoad(out CreationLevel2WorldState savedState) ||
            savedState.placedKinds == null || savedState.placedKinds.Count == 0)
            yield break;

        HashSet<CreationCreatureKind> provenPlacedKinds = new HashSet<CreationCreatureKind>();
        foreach (int rawKind in savedState.placedKinds)
        {
            if (Enum.IsDefined(typeof(CreationCreatureKind), rawKind))
                provenPlacedKinds.Add((CreationCreatureKind)rawKind);
        }

        if (provenPlacedKinds.Count == 0)
            yield break;

        // Restore only creatures whose category is explicitly proven placed in saved placement data.
        HashSet<string> restoredObjectIds = new HashSet<string>(StringComparer.Ordinal);
        int restoredSinceYield = 0;
        foreach (CreationLevel2CreatureState savedCreature in savedState.creatures)
        {
            if (savedCreature == null || !provenPlacedKinds.Contains(savedCreature.kind))
                continue;

            CreationLevel2CreatureConfig config = FindConfig(savedCreature.kind);
            string expectedSeedPrefix = savedCreature.kind.ToString().ToLowerInvariant() + "-seed-";
            string expectedObjectPrefix = "god-hand.creation-level-2." + savedCreature.kind.ToString().ToLowerInvariant() + ".";
            if (config == null || config.creaturePrefab == null ||
                string.IsNullOrWhiteSpace(savedCreature.objectId) || !savedCreature.objectId.StartsWith(expectedObjectPrefix, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(savedCreature.sourceSeedId) || !savedCreature.sourceSeedId.StartsWith(expectedSeedPrefix, StringComparison.Ordinal) ||
                !restoredObjectIds.Add(savedCreature.objectId) ||
                GetPlacedCount(savedCreature.kind) >= GetRequiredPopulation(savedCreature.kind))
            {
                Debug.LogError("A saved Level 2 creature could not be reconstructed because its mapping, population count, or ID is invalid.", this);
                continue;
            }

            GameObject creatureObject = Instantiate(config.creaturePrefab, _generatedRoot);
            creatureObject.name = "Restored " + savedCreature.kind + " " + (GetPlacedCount(savedCreature.kind) + 1);
            creatureObject.transform.localPosition = savedCreature.localPosition;
            creatureObject.transform.localRotation = savedCreature.localRotation;
            creatureObject.transform.localScale = savedCreature.localScale;
            ConfigureCreatureLife(creatureObject, config);
            _placedKinds.Add(savedCreature.kind);
            _placedSeedIds.Add(savedCreature.sourceSeedId);
            _restoredCounts[savedCreature.kind] = GetRestoredCount(savedCreature.kind) + 1;
            CreationLevel2CreatureState restored = CopyState(savedCreature);
            restored.localPosition = creatureObject.transform.localPosition;
            _creatures.Add(restored);

            restoredSinceYield++;
            if (restoredSinceYield >= SpawnBatchSize)
            {
                restoredSinceYield = 0;
                yield return null;
            }
        }

        if (_creatures.Count > 0)
            LogPlacement($"RESTORED FROM SAVE total={_creatures.Count} restoredHuman={GetRestoredCount(CreationCreatureKind.Human)} restoredFish={GetRestoredCount(CreationCreatureKind.Fish)}");

        if (creatureConfigs != null)
        {
            foreach (CreationLevel2CreatureConfig config in creatureConfigs)
            {
                if (config != null && config.placementZone != null &&
                    _placedKinds.Contains(config.kind) &&
                    GetPlacedCount(config.kind) >= GetTargetCount(config.kind))
                {
                    config.placementZone.ConsumeZone();
                }
            }
        }
    }

    private IEnumerator SpawnPopulation(CreationLevel2CreatureConfig config, string sourceSeedId)
    {
        if (config == null || config.creaturePrefab == null || string.IsNullOrWhiteSpace(sourceSeedId))
        {
            if (config != null)
                _pendingPopulations.Remove(config.kind);
            yield break;
        }

        int targetCount = GetTargetCount(config.kind);
        while (GetPlacedCount(config.kind) < targetCount)
        {
            int spawnedThisBatch = 0;
            while (spawnedThisBatch < SpawnBatchSize && GetPlacedCount(config.kind) < targetCount)
            {
                int ordinal = GetPlacedCount(config.kind);
                Vector3 localSpawn = GetPopulationSpawnLocalPosition(config, ordinal, targetCount);
                GameObject creatureObject = Instantiate(config.creaturePrefab, _generatedRoot);
                creatureObject.name = "Created " + config.kind + " " + (ordinal + 1);
                creatureObject.transform.localPosition = localSpawn;
                creatureObject.transform.localRotation = Quaternion.Euler(config.creatureEulerAngles);
                creatureObject.transform.localScale = config.creatureScale;
                ConfigureCreatureLife(creatureObject, config);
                _newlySpawnedCounts[config.kind] = GetNewlySpawnedCount(config.kind) + 1;

                _creatures.Add(new CreationLevel2CreatureState
                {
                    objectId = BuildCreatureObjectId(config.kind, sourceSeedId, ordinal),
                    sourceSeedId = sourceSeedId,
                    kind = config.kind,
                    localPosition = creatureObject.transform.localPosition,
                    localRotation = creatureObject.transform.localRotation,
                    localScale = config.creatureScale
                });
                spawnedThisBatch++;
            }

            // Small checkpoints limit frame spikes and let a restart finish only the missing slots.
            SaveCurrentState();
            RefreshHud();
            if (GetPlacedCount(config.kind) < targetCount)
                yield return null;
        }

        _pendingPopulations.Remove(config.kind);
        ReconcileSeedTokens();
        RefreshHud();
        LogPlacement($"POPULATION COMPLETE kind={config.kind} newlySpawned={GetNewlySpawnedCount(config.kind)} restored={GetRestoredCount(config.kind)} count={GetPlacedCount(config.kind)}/{targetCount} seedId='{sourceSeedId}'");
        if (AreAllTargetsMet())
        {
            CompleteLevel();
        }
        else
        {
            SetStatus("CREATION AWAKENS  •  " + GetTotalPlaced() + " OF " + GetTotalTarget() + " CREATURES PLACED");
        }
    }

    private Vector3 GetPopulationSpawnLocalPosition(CreationLevel2CreatureConfig config, int ordinal, int targetCount)
    {
        float radius = config.kind == CreationCreatureKind.Human ? 5.0f :
            config.kind == CreationCreatureKind.Fish ? 1.65f :
            config.kind == CreationCreatureKind.Bird ? 3.2f : 3.5f;
        float radialFraction = Mathf.Sqrt((ordinal + 1f) / (targetCount + 1f));
        float angle = ordinal * 2.39996323f;
        Vector3 offset = new Vector3(Mathf.Cos(angle) * radius * radialFraction, 0f,
            Mathf.Sin(angle) * radius * radialFraction);
        return config.creatureSpawnLocalPosition + offset;
    }

    private static string BuildCreatureObjectId(CreationCreatureKind kind, string seedId, int ordinal)
    {
        return "god-hand.creation-level-2." + kind.ToString().ToLowerInvariant() + "." + seedId + "." +
               (ordinal + 1).ToString("D2");
    }

    private static int GetRequiredPopulation(CreationCreatureKind kind)
    {
        return kind == CreationCreatureKind.Human ? HumanPopulationTarget : AnimalPopulationTarget;
    }

    private void ReconcileSeedTokens()
    {
        foreach (CreationLevel2CreatureConfig config in creatureConfigs)
        {
            List<CreationLevel2Token> active = _liveTokens
                .Where(token => token != null && token.gameObject.activeSelf && !token.IsPlaced && token.Kind == config.kind)
                .ToList();
            int needed = GetPlacedCount(config.kind) < GetTargetCount(config.kind) && !_pendingPopulations.Contains(config.kind) ? 1 : 0;

            while (active.Count > needed)
            {
                CreationLevel2Token removable = active.LastOrDefault(token => !token.IsSelected);
                if (removable == null)
                    break;
                removable.gameObject.SetActive(false);
                active.Remove(removable);
            }

            while (active.Count < needed)
            {
                if (config.seedPrefab == null)
                {
                    Debug.LogError("The " + config.kind + " seed prefab is missing.", this);
                    break;
                }

                int seedNumber = 1;
                string stableSeedId;
                do
                {
                    stableSeedId = config.kind.ToString().ToLowerInvariant() + "-seed-" + seedNumber.ToString("D2");
                    seedNumber++;
                }
                while (_placedSeedIds.Contains(stableSeedId) || active.Any(token => token.SeedId == stableSeedId));

                Vector3 seedWorldPosition = _tokenRoot.TransformPoint(config.seedRackLocalPosition);
                Quaternion seedWorldRotation = _tokenRoot.rotation;
                GameObject seedObject = Instantiate(config.seedPrefab, seedWorldPosition, seedWorldRotation, _tokenRoot);
                seedObject.name = config.kind.ToString().ToUpperInvariant() + " CREATION SEED " + (seedNumber - 1);
                seedObject.transform.localPosition = config.seedRackLocalPosition;
                seedObject.transform.localRotation = Quaternion.identity;
                CreationLevel2Token token = seedObject.GetComponent<CreationLevel2Token>();
                if (token == null)
                {
                    Debug.LogError("A Level 2 seed prefab is missing CreationLevel2Token.", seedObject);
                    Destroy(seedObject);
                    break;
                }

                token.ConfigureInstance(config.kind, stableSeedId);
                _liveTokens.Add(token);
                active.Add(token);
            }
        }
    }
    private void CompleteLevel()
    {
        if (_lockedOut || _completed || _editorMovementTestModeActive)
            return;

        _completed = true;
        SaveCurrentState();
        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 2);
        SetStatus("LIFE FLOURISHES  •  LEVEL 2 COMPLETE");
        if (completionPopup != null)
            completionPopup.ShowCompleted(GodHandGameMode.Creation, 2, nextLevelSceneName);
    }

    private bool AreAllTargetsMet()
    {
        if (creatureConfigs == null || creatureConfigs.Length != 7)
            return false;
        return creatureConfigs.All(config => config != null && GetPlacedCount(config.kind) >= GetTargetCount(config.kind));
    }

    private void ConfigureCreatureLife(GameObject creatureObject, CreationLevel2CreatureConfig config)
    {
        if (creatureObject == null || config == null)
            return;

        CreationLevel2CreatureLife life = creatureObject.GetComponent<CreationLevel2CreatureLife>();
        if (life == null)
            life = creatureObject.AddComponent<CreationLevel2CreatureLife>();

        SphereCollider fishZone = null;
        if (config.kind == CreationCreatureKind.Fish && config.placementZone != null)
        {
            SphereCollider candidate = config.placementZone.GetComponent<SphereCollider>();
            if (candidate != null && (_pondWaterSurface == null ||
                Vector2.Distance(new Vector2(candidate.transform.position.x, candidate.transform.position.z),
                    new Vector2(_pondWaterSurface.transform.position.x, _pondWaterSurface.transform.position.z)) < 3f))
            {
                fishZone = candidate;
            }
        }
        Vector3 habitatCenter = _generatedRoot != null
            ? _generatedRoot.TransformPoint(config.creatureSpawnLocalPosition)
            : config.creatureSpawnLocalPosition;
        life.Initialize(this, config.kind, _level2TerrainCollider, _pondWaterSurface, fishZone, habitatCenter);
    }

    private void ClearUnauthorizedGeneratedChildren()
    {
        if (_generatedRoot == null)
            return;

        for (int i = _generatedRoot.childCount - 1; i >= 0; i--)
        {
            Destroy(_generatedRoot.GetChild(i).gameObject);
        }
    }

    private void SaveCurrentState()
    {
        if (_editorMovementTestModeActive)
            return;

        CreationLevel2WorldState state = new CreationLevel2WorldState();
        foreach (CreationCreatureKind kind in _placedKinds)
            state.placedKinds.Add((int)kind);
        foreach (CreationLevel2CreatureConfig config in creatureConfigs)
        {
            state.targets.Add(new CreationLevel2TargetState { kind = config.kind, targetCount = GetTargetCount(config.kind) });
        }
        foreach (CreationLevel2CreatureState creature in _creatures)
            state.creatures.Add(CopyState(creature));

        CreationLevel2WorldSaveStore.Save(state);
    }

#if UNITY_EDITOR
    private IEnumerator LoadCreaturesForEditorMovementTest()
    {
        // Fresh isolated test: never restore existing creatures.
        // Never automatically spawn animals.
        // ReconcileSeedTokens() in Start() creates the seven
        // category seeds after this coroutine completes.

        Debug.Log(
            "[L2MovementTest] Fresh placement test initialized. " +
            "No saved creatures restored. Waiting for intentional seed placement."
        );

        yield return null;
    }
#endif

    private void RefreshHud()
    {
        if (creatureCountTexts == null || creatureConfigs == null)
            return;

        for (int i = 0; i < Mathf.Min(creatureCountTexts.Length, creatureConfigs.Length); i++)
        {
            if (creatureCountTexts[i] != null && creatureConfigs[i] != null)
            {
                CreationCreatureKind kind = creatureConfigs[i].kind;
                creatureCountTexts[i].text = kind.ToString().ToUpperInvariant() + "   " + GetPlacedCount(kind) + "/" + GetTargetCount(kind);
            }
        }
    }

    private int GetTotalPlaced() => _creatures.Count;

    private int GetTotalTarget()
    {
        int total = 0;
        foreach (int count in _targets.Values) total += count;
        return total;
    }

    private CreationLevel2CreatureConfig FindConfig(CreationCreatureKind kind)
    {
        return creatureConfigs != null ? Array.Find(creatureConfigs, config => config != null && config.kind == kind) : null;
    }

    private void BindTargetButtons()
    {
        for (int i = 0; i < creatureConfigs.Length; i++)
        {
            CreationCreatureKind kind = creatureConfigs[i].kind;
            BindTargetButton(decreaseTargetButtons, i, () => AdjustTarget(kind, -1));
            BindTargetButton(increaseTargetButtons, i, () => AdjustTarget(kind, 1));
        }
    }

    private void BindTargetButton(Button[] buttons, int index, UnityEngine.Events.UnityAction action)
    {
        if (buttons == null || index >= buttons.Length || buttons[index] == null)
            return;
        buttons[index].onClick.AddListener(action);
        _boundButtons.Add(buttons[index]);
        _boundActions.Add(action);
    }

    private void EnsureRoots()
    {
        _generatedRoot = transform.Find(GeneratedRootName);
        if (_generatedRoot == null)
        {
            GameObject generated = new GameObject(GeneratedRootName);
            _generatedRoot = generated.transform;
            _generatedRoot.SetParent(transform, false);
        }

        _tokenRoot = transform.Find(TokenRootName);
        if (_tokenRoot == null)
        {
            GameObject tokens = new GameObject(TokenRootName);
            _tokenRoot = tokens.transform;
            _tokenRoot.SetParent(transform, false);
        }
    }

    private void ReturnToMenu()
    {
        GodHandMenuFlow.ReturnToModeSelection();
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
    }

    private static CreationLevel2CreatureState CopyState(CreationLevel2CreatureState source)
    {
        return new CreationLevel2CreatureState
        {
            objectId = source.objectId,
            sourceSeedId = source.sourceSeedId,
            kind = source.kind,
            localPosition = source.localPosition,
            localRotation = source.localRotation,
            localScale = source.localScale
        };
    }
}
