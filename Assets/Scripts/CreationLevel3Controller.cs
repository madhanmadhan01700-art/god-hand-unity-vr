using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Creation Level 3: Build civilization infrastructure (Houses, Buildings, Roads, Bridge, Industry)
/// using grabbable VR seed tokens and matching physical placement plates.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class CreationLevel3Controller : MonoBehaviour
{
    private const string GeneratedRootName = "Created Level 3 Elements";
    private const string TokenRootName = "Creation Level 3 Seed Rack";

    [SerializeField] private CreationLevel3Config[] configs;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button returnToMenuButton;
    [SerializeField] private LevelCompletionPopup completionPopup;
    [SerializeField] private string nextLevelSceneName = "CreationLevel4";

    private readonly HashSet<CreationLevel3ElementKind> _placedKinds = new HashSet<CreationLevel3ElementKind>();
    // Keep retired Bridge save IDs intact without restoring or spawning the removed content.
    private readonly HashSet<int> _legacyPlacedKindIds = new HashSet<int>();
    private readonly List<CreationObjectSeedToken> _liveTokens = new List<CreationObjectSeedToken>();

    private MeshCollider _terrainCollider;
    private Transform _generatedRoot;
    private Transform _tokenRoot;
    private bool _completed;
    private bool _lockedOut;

    public int PlacedCount => _placedKinds.Count;
    public int TotalCount
    {
        get
        {
            if (configs == null) return 0;
            int count = 0;
            foreach (CreationLevel3Config cfg in configs)
                if (cfg != null) count++;
            return count;
        }
    }

    public void Configure(CreationLevel3Config[] elementConfigs, TMP_Text status,
        Button menuButton, LevelCompletionPopup popup, string nextScene)
    {
        configs = elementConfigs;
        statusText = status;
        returnToMenuButton = menuButton;
        completionPopup = popup;
        nextLevelSceneName = nextScene;
    }

    private void Awake()
    {
        if (!GameProgressManager.TryGuardLockedSceneAccess(GodHandGameMode.Creation, 3))
        {
            _lockedOut = true;
            return;
        }

        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        _terrainCollider = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        EnsureRoots();

        if (configs != null)
        {
            foreach (CreationLevel3Config cfg in configs)
            {
                if (cfg != null && cfg.placementZone != null)
                    cfg.placementZone.Initialize(TryAcceptToken);
            }
        }

        if (returnToMenuButton != null)
            returnToMenuButton.onClick.AddListener(ReturnToMenu);
    }

    private void Start()
    {
        if (_lockedOut)
            return;

        bool freshRepeat = LevelCompletionPopup.ConsumePendingFreshRepeat(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        if (freshRepeat)
        {
#if UNITY_EDITOR
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_level3.json");
#endif
        }
        else
        {
            RestoreSavedState();
        }
        ReconcileTokens();
        _completed = IsComplete();

        if (_completed)
        {
            GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 3);
            SetStatus("CIVILIZATION THRIVES  •  LEVEL 3 COMPLETE");
        }
        else if (_placedKinds.Count > 0)
        {
            SetStatus($"INFRASTRUCTURE RISING  •  {_placedKinds.Count} OF {TotalCount} PLACED");
        }
        else
        {
            SetStatus("BUILD THE WORLD  •  PLACE HOUSE, BUILDING, ROAD & INDUSTRY SEEDS");
        }
    }

    private void OnDestroy()
    {
        if (returnToMenuButton != null)
            returnToMenuButton.onClick.RemoveListener(ReturnToMenu);
    }

    public bool TryAcceptToken(CreationObjectSeedToken token, CreationObjectPlacementSocket zone)
    {
        if (_completed || token == null || zone == null || token.IsPlaced || !token.HasBeenGrabbed)
            return false;

        CreationLevel3Config cfg = FindConfig((CreationLevel3ElementKind)zone.RequiredCategoryIndex);
        if (cfg == null || cfg.placementZone != zone || cfg.elementPrefab == null)
            return false;

        if (_placedKinds.Contains(cfg.kind) || !token.PlaceAt((int)cfg.kind, zone.transform))
            return false;

        zone.ConsumeZone();
        SpawnElement(cfg);
        _placedKinds.Add(cfg.kind);
        SaveState();
        ReconcileTokens();

        if (IsComplete())
        {
            _completed = true;
            GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 3);
            SetStatus("CIVILIZATION THRIVES  •  LEVEL 3 COMPLETE");
            if (completionPopup != null)
                completionPopup.ShowCompleted(GodHandGameMode.Creation, 3, nextLevelSceneName);
        }
        else
        {
            SetStatus($"INFRASTRUCTURE RISING  •  {_placedKinds.Count} OF {TotalCount} PLACED");
        }

        return true;
    }

    private void SpawnElement(CreationLevel3Config cfg)
    {
        GameObject obj = Instantiate(cfg.elementPrefab, _generatedRoot);
        obj.name = "Created Level 3 " + cfg.kind;
        obj.transform.localPosition = cfg.spawnLocalPosition;
        obj.transform.localRotation = Quaternion.Euler(cfg.spawnEulerAngles);
        obj.transform.localScale = cfg.spawnScale;

        if (_terrainCollider != null && _terrainCollider.sharedMesh != null)
        {
            float yOffset = cfg.kind == CreationLevel3ElementKind.Road ? 0.05f : 0f;
            CreationLayerTerrainGrounding.GroundHierarchyToTerrain(obj.transform, _terrainCollider, yOffset);
        }
    }

    private void RestoreSavedState()
    {
        if (!CreationLayerSaveStore.TryLoadLevel3(out CreationLevel3SaveState state))
            return;

        foreach (int rawKind in state.placedKinds)
        {
            CreationLevel3ElementKind kind = (CreationLevel3ElementKind)rawKind;
            if (kind == CreationLevel3ElementKind.Bridge)
            {
                _legacyPlacedKindIds.Add(rawKind);
                continue;
            }
            if (_placedKinds.Contains(kind))
                continue;

            CreationLevel3Config cfg = FindConfig(kind);
            if (cfg == null || cfg.elementPrefab == null)
                continue;

            SpawnElement(cfg);
            cfg.placementZone?.ConsumeZone();
            _placedKinds.Add(kind);
        }
    }

    private void SaveState()
    {
        CreationLevel3SaveState state = new CreationLevel3SaveState();
        foreach (int legacyKindId in _legacyPlacedKindIds)
            state.placedKinds.Add(legacyKindId);
        foreach (CreationLevel3ElementKind kind in _placedKinds)
        {
            state.placedKinds.Add((int)kind);
            CreationLevel3Config cfg = FindConfig(kind);
            if (cfg != null)
            {
                state.elements.Add(new CreationLevel3ElementPlacementState
                {
                    kind = (int)kind,
                    localPosition = cfg.spawnLocalPosition,
                    localEulerAngles = cfg.spawnEulerAngles,
                    localScale = cfg.spawnScale == Vector3.zero ? Vector3.one : cfg.spawnScale
                });
            }
        }
        CreationLayerSaveStore.SaveLevel3(state);
    }

    private void ReconcileTokens()
    {
        if (configs == null)
            return;

        foreach (CreationLevel3Config cfg in configs)
        {
            if (cfg == null || cfg.seedPrefab == null)
                continue;

            bool needsSeed = !_placedKinds.Contains(cfg.kind);
            CreationObjectSeedToken existing = _liveTokens.Find(t => t != null && t.CategoryIndex == (int)cfg.kind && !t.IsPlaced);
            if (!needsSeed)
            {
                if (existing != null)
                    existing.gameObject.SetActive(false);
                continue;
            }

            if (existing == null)
            {
                Vector3 worldPos = _tokenRoot.TransformPoint(cfg.seedRackLocalPosition);
                GameObject seedObj = Instantiate(cfg.seedPrefab, worldPos, _tokenRoot.rotation, _tokenRoot);
                seedObj.name = cfg.kind.ToString().ToUpperInvariant() + " CREATION SEED";
                seedObj.transform.localPosition = cfg.seedRackLocalPosition;
                seedObj.transform.localRotation = Quaternion.identity;

                CreationObjectSeedToken token = seedObj.GetComponent<CreationObjectSeedToken>();
                if (token != null)
                {
                    token.ConfigureInstance((int)cfg.kind);
                    _liveTokens.Add(token);
                }
            }
        }
    }

    private CreationLevel3Config FindConfig(CreationLevel3ElementKind kind)
    {
        if (configs == null) return null;
        foreach (CreationLevel3Config cfg in configs)
            if (cfg != null && cfg.kind == kind) return cfg;
        return null;
    }

    private bool IsComplete()
    {
        if (configs == null || TotalCount == 0)
            return false;

        int completedRequired = 0;
        foreach (CreationLevel3Config cfg in configs)
            if (cfg != null && _placedKinds.Contains(cfg.kind))
                completedRequired++;
        return completedRequired >= TotalCount;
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

    private void ReturnToMenu() => GodHandMenuFlow.ReturnToModeSelection();

    private void SetStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
    }
}
