using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Creation Level 4: Add living transport (Cars, Trucks, Trains + Railway, Planes + Airport, Boats + Ports).
/// Completing Level 4 unlocks Destroyer Mode via GameProgressManager.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class CreationLevel4Controller : MonoBehaviour
{
    private const string GeneratedRootName = "Created Level 4 Vehicles";
    private const string TokenRootName = "Creation Level 4 Seed Rack";

    [SerializeField] private CreationLevel4Config[] configs;
    [SerializeField] private GameObject[] level3ReferencePrefabs;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button returnToMenuButton;
    [SerializeField] private LevelCompletionPopup completionPopup;

    private readonly HashSet<CreationLevel4VehicleKind> _placedKinds = new HashSet<CreationLevel4VehicleKind>();
    private readonly List<CreationObjectSeedToken> _liveTokens = new List<CreationObjectSeedToken>();

    private MeshCollider _terrainCollider;
    private Transform _generatedRoot;
    private Transform _tokenRoot;
    private bool _completed;
    private bool _lockedOut;
    [SerializeField, Min(1f)] private float seedVisualScaleMultiplier = 2f;
    [SerializeField, Min(1f)] private float finalVehicleScaleMultiplier = 2f;

    public int PlacedCount => _placedKinds.Count;
    public int TotalCount => configs != null ? configs.Length : 0;

    public void Configure(CreationLevel4Config[] vehicleConfigs, GameObject[] level3Prefabs,
        TMP_Text status, Button menuButton, LevelCompletionPopup popup)
    {
        configs = vehicleConfigs;
        level3ReferencePrefabs = level3Prefabs;
        statusText = status;
        returnToMenuButton = menuButton;
        completionPopup = popup;
    }

    private void Awake()
    {
        if (!GameProgressManager.TryGuardLockedSceneAccess(GodHandGameMode.Creation, 4))
        {
            _lockedOut = true;
            return;
        }

        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        _terrainCollider = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        EnsureRoots();

        if (configs != null)
        {
            foreach (CreationLevel4Config cfg in configs)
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

        RestoreLevel3Context();
        bool freshRepeat = LevelCompletionPopup.ConsumePendingFreshRepeat(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        if (freshRepeat)
        {
#if UNITY_EDITOR
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_level4.json");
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
            GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 4);
            SetStatus("WORLD COMPLETE  •  DESTROYER MODE UNLOCKED");
        }
        else if (_placedKinds.Count > 0)
        {
            SetStatus($"TRANSPORT ACTIVE  •  {_placedKinds.Count} OF {TotalCount} PLACED");
        }
        else
        {
            SetStatus("BRING MOTION TO THE WORLD  •  PLACE CAR, TRUCK, TRAIN, PLANE & BOAT SEEDS");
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

        CreationLevel4Config cfg = FindConfig((CreationLevel4VehicleKind)zone.RequiredCategoryIndex);
        if (cfg == null || cfg.placementZone != zone || cfg.vehiclePrefab == null)
            return false;

        if (_placedKinds.Contains(cfg.kind) || !token.PlaceAt((int)cfg.kind, zone.transform))
            return false;

        zone.ConsumeZone();
        SpawnVehicles(cfg);
        _placedKinds.Add(cfg.kind);
        SaveState();
        ReconcileTokens();

        if (IsComplete())
        {
            _completed = true;
            GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 4);
            SetStatus("WORLD COMPLETE  •  DESTROYER MODE UNLOCKED");
            if (completionPopup != null)
                completionPopup.ShowCompleted(GodHandGameMode.Creation, 4, string.Empty);
        }
        else
        {
            SetStatus($"TRANSPORT ACTIVE  •  {_placedKinds.Count} OF {TotalCount} PLACED");
        }

        return true;
    }

    private void SpawnVehicles(CreationLevel4Config cfg)
    {
        if (cfg.infrastructurePrefab != null && _generatedRoot.Find("Created Level 4 " + cfg.kind + " Infrastructure") == null)
            SpawnInfrastructure(cfg);

        int count = Mathf.Max(1, cfg.spawnCount);
        Vector3[] route = BuildRouteForKind(cfg.kind);
        float speed = GetVehicleSpeed(cfg.kind);

        bool airborne = cfg.kind == CreationLevel4VehicleKind.Plane;
        bool followTerrain = cfg.kind != CreationLevel4VehicleKind.Boat;

        for (int i = 0; i < count; i++)
        {
            string vehicleName = "Created Level 4 " + cfg.kind + " " + (i + 1);
            if (_generatedRoot.Find(vehicleName) != null)
                continue;

            GameObject vehicle = Instantiate(cfg.vehiclePrefab, _generatedRoot);
            vehicle.name = vehicleName;
            vehicle.transform.localScale = cfg.spawnScale * finalVehicleScaleMultiplier;

            CreationLevel4VehicleMotion motion = vehicle.GetComponent<CreationLevel4VehicleMotion>();
            if (motion == null)
                motion = vehicle.AddComponent<CreationLevel4VehicleMotion>();

            float startProgress = i / (float)count;
            float waterHeight = 0.08f;
            if (cfg.kind == CreationLevel4VehicleKind.Boat)
            {
                Renderer pondWater = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>();
                if (pondWater != null)
                    waterHeight = pondWater.bounds.max.y - 0.12f;
            }
            motion.Initialize(route, speed, startProgress, followTerrain ? _terrainCollider : null, waterHeight, airborne);
        }
    }

    private void SpawnInfrastructure(CreationLevel4Config cfg)
    {
        GameObject infra = Instantiate(cfg.infrastructurePrefab, _generatedRoot);
        infra.name = "Created Level 4 " + cfg.kind + " Infrastructure";
        infra.transform.localPosition = cfg.infrastructureLocalPosition;
        infra.transform.localRotation = Quaternion.Euler(cfg.infrastructureEulerAngles);

        if (cfg.kind != CreationLevel4VehicleKind.Boat && _terrainCollider != null && _terrainCollider.sharedMesh != null)
        {
            Vector3 wp = infra.transform.position;
            Bounds bounds = _terrainCollider.bounds;
            Ray ray = new Ray(new Vector3(wp.x, bounds.max.y + 50f, wp.z), Vector3.down);
            if (_terrainCollider.Raycast(ray, out RaycastHit hit, bounds.size.y + 100f))
            {
                wp.y = hit.point.y + 0.02f;
                infra.transform.position = wp;
            }
        }
    }

    public static float GetVehicleSpeed(CreationLevel4VehicleKind kind)
    {
        return kind == CreationLevel4VehicleKind.Plane ? 4.8f :
            kind == CreationLevel4VehicleKind.Train ? 2.4f :
            kind == CreationLevel4VehicleKind.Car ? 2.8f :
            kind == CreationLevel4VehicleKind.Truck ? 2.1f : 1.1f;
    }

    public static Vector3[] BuildRouteForKind(CreationLevel4VehicleKind kind)
    {
        switch (kind)
        {
            case CreationLevel4VehicleKind.Car:
                // Follow the perimeter road, staying south/east of the mountain and river.
                return new[]
                {
                    new Vector3(-30f, 0f, -13.5f), new Vector3(64f, 0f, -13.5f),
                    new Vector3(64f, 0f, 30f), new Vector3(43f, 0f, 30f),
                    new Vector3(43f, 0f, -13.5f)
                };
            case CreationLevel4VehicleKind.Truck:
                // The SE lane joins the same connected perimeter loop.
                return new[]
                {
                    new Vector3(12f, 0f, -9.5f), new Vector3(36f, 0f, -9.5f),
                    new Vector3(43f, 0f, -13.5f), new Vector3(64f, 0f, -13.5f),
                    new Vector3(64f, 0f, 30f), new Vector3(43f, 0f, 30f),
                    new Vector3(43f, 0f, -13.5f), new Vector3(12f, 0f, -13.5f)
                };
            case CreationLevel4VehicleKind.Train:
                // This loop follows the Level 4 railway track laid outside the mountain/riverside area.
                return new[]
                {
                    new Vector3(-30f, 0f, -22f), new Vector3(-30f, 0f, -13.5f),
                    new Vector3(43f, 0f, -13.5f), new Vector3(43f, 0f, 30f),
                    new Vector3(65f, 0f, 30f), new Vector3(65f, 0f, -22f)
                };
            case CreationLevel4VehicleKind.Boat:
                // Keep the full boat loop inside the relocated 10.4 x 8.4 m pond.
                return new[]
                {
                    new Vector3(22.8f, 0.08f, 16f), new Vector3(25.5f, 0.08f, 14.1f),
                    new Vector3(28.2f, 0.08f, 16f), new Vector3(25.5f, 0.08f, 17.9f)
                };
            case CreationLevel4VehicleKind.Plane:
                // Fly a clear loop east of the mountains and river.
                return new[]
                {
                    new Vector3(40f, 8f, -10f), new Vector3(68f, 8f, -10f),
                    new Vector3(68f, 10f, 34f), new Vector3(40f, 10f, 34f)
                };
            default:
                return new[] { Vector3.zero, Vector3.forward * 4f };
        }
    }

    private void RestoreLevel3Context()
    {
        if (level3ReferencePrefabs == null || level3ReferencePrefabs.Length == 0)
            return;

        if (!CreationLayerSaveStore.TryLoadLevel3(out CreationLevel3SaveState l3) || l3.placedKinds == null)
            return;

        Transform contextRoot = transform.Find("Restored Level 3 Context");
        if (contextRoot == null)
        {
            GameObject go = new GameObject("Restored Level 3 Context");
            contextRoot = go.transform;
            contextRoot.SetParent(transform, false);
        }

        Dictionary<int, CreationLevel3ElementPlacementState> savedElements = null;
        if (l3.elements != null && l3.elements.Count > 0)
        {
            savedElements = new Dictionary<int, CreationLevel3ElementPlacementState>();
            foreach (CreationLevel3ElementPlacementState elem in l3.elements)
            {
                if (elem != null && !savedElements.ContainsKey(elem.kind))
                    savedElements.Add(elem.kind, elem);
            }
        }

        HashSet<int> restoredKinds = new HashSet<int>();
        foreach (int idx in l3.placedKinds)
        {
            if (idx == (int)CreationLevel3ElementKind.Bridge)
                continue; // Keep its save record but do not restore the retired River Bridge.
            if (!restoredKinds.Add(idx))
                continue;
            if (idx < 0 || idx >= level3ReferencePrefabs.Length || level3ReferencePrefabs[idx] == null)
                continue;

            CreationLevel3ElementKind kind = (CreationLevel3ElementKind)idx;
            string restoredName = "Restored Level 3 " + kind;
            if (contextRoot.Find(restoredName) != null)
                continue;

            GameObject obj = Instantiate(level3ReferencePrefabs[idx], contextRoot);
            obj.name = restoredName;
            if (savedElements != null && savedElements.TryGetValue(idx, out CreationLevel3ElementPlacementState elemState))
            {
                obj.transform.localPosition = elemState.localPosition;
                obj.transform.localRotation = Quaternion.Euler(elemState.localEulerAngles);
                obj.transform.localScale = elemState.localScale == Vector3.zero ? Vector3.one : elemState.localScale;
            }
            else
            {
                obj.transform.localPosition = Vector3.zero;
                obj.transform.localRotation = Quaternion.identity;
                obj.transform.localScale = Vector3.one;
            }

            if (_terrainCollider != null && _terrainCollider.sharedMesh != null)
            {
                float yOffset = kind == CreationLevel3ElementKind.Road ? 0.05f : 0f;
                CreationLayerTerrainGrounding.GroundHierarchyToTerrain(obj.transform, _terrainCollider, yOffset);
            }
        }
    }

    private void RestoreSavedState()
    {
        if (!CreationLayerSaveStore.TryLoadLevel4(out CreationLevel4SaveState state))
            return;

        foreach (int rawKind in state.placedKinds)
        {
            CreationLevel4VehicleKind kind = (CreationLevel4VehicleKind)rawKind;
            if (_placedKinds.Contains(kind))
                continue;

            CreationLevel4Config cfg = FindConfig(kind);
            if (cfg == null || cfg.vehiclePrefab == null)
                continue;

            SpawnVehicles(cfg);
            _placedKinds.Add(kind);
            cfg.placementZone?.ConsumeZone();
        }
    }

    private void SaveState()
    {
        CreationLevel4SaveState state = new CreationLevel4SaveState();
        foreach (CreationLevel4VehicleKind kind in _placedKinds)
            state.placedKinds.Add((int)kind);
        CreationLayerSaveStore.SaveLevel4(state);
    }

    private void ReconcileTokens()
    {
        if (configs == null)
            return;

        foreach (CreationLevel4Config cfg in configs)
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
                Transform seedVisual = seedObj.transform.Find(cfg.kind + " Seed Visual");
                if (seedVisual != null)
                    seedVisual.localScale *= seedVisualScaleMultiplier;

                CreationObjectSeedToken token = seedObj.GetComponent<CreationObjectSeedToken>();
                if (token != null)
                {
                    token.ConfigureInstance((int)cfg.kind);
                    _liveTokens.Add(token);
                }
            }
        }
    }

    private CreationLevel4Config FindConfig(CreationLevel4VehicleKind kind)
    {
        if (configs == null) return null;
        foreach (CreationLevel4Config cfg in configs)
            if (cfg != null && cfg.kind == kind) return cfg;
        return null;
    }

    private bool IsComplete()
    {
        return configs != null && configs.Length > 0 && _placedKinds.Count >= configs.Length;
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
