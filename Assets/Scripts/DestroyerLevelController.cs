using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum DestroyerPowerKind
{
    Flood = 1,
    Bomb = 2,
    Laser = 3,
    Meteorite = 4
}

public enum DestroyerHazardKind
{
    Flood = 0,
    BombThreat = 1,
    Explosion = 2,
    LaserBeam = 3,
    MeteoriteWarning = 4,
    MeteoriteImpact = 5,
    DestroyedRubble = 6
}

public struct DestroyerHazardZone
{
    public DestroyerHazardKind kind;
    public Vector3 origin;
    public Vector3 endPoint;
    public float radius;
    public float expiresAt;

    public bool IsActive => Time.time < expiresAt;
}

/// <summary>
/// Manages each Destroyer Mode level (1: Flood, 2: Bomb, 3: Laser, 4: Meteorite).
/// Populates destructible targets from the created world and tracks destruction completion.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class DestroyerLevelController : MonoBehaviour
{
    [SerializeField] private DestroyerPowerKind powerKind = DestroyerPowerKind.Flood;
    [SerializeField] private int targetQuota = 12;
    [SerializeField] private DestroyerCreatorWorldLoader worldLoader;
    [SerializeField] private GameObject[] targetPrefabs;
    [SerializeField] private GameObject roadNetworkPrefab;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button returnToMenuButton;
    [SerializeField] private LevelCompletionPopup completionPopup;
    [SerializeField] private string nextLevelSceneName = "DestroyerLevel2";

    private readonly List<DestroyerTarget> _targets = new List<DestroyerTarget>();
    private readonly List<DestroyerCreatureReaction> _creatureReactions = new List<DestroyerCreatureReaction>();
    private readonly List<DestroyerCivilianEmergencyAI> _civilians = new List<DestroyerCivilianEmergencyAI>();
    private readonly List<DestroyerHazardZone> _activeHazards = new List<DestroyerHazardZone>(32);
    private int _destroyedCount;
    private bool _completed;
    private bool _lockedOut;
    private float _nextHazardPruneTime;

    public DestroyerPowerKind PowerKind => powerKind;
    public int DestroyedCount => _destroyedCount;
    public int TargetQuota => targetQuota;
    public bool IsCompleted => _completed;
    public IReadOnlyList<DestroyerTarget> Targets => _targets;
    public IReadOnlyList<DestroyerCivilianEmergencyAI> Civilians => _civilians;
    public IReadOnlyList<DestroyerHazardZone> ActiveHazards => _activeHazards;
    public bool HasActiveFlood { get; private set; }
    public float ActiveFloodWaterY { get; private set; }
    public int RestoredCreatureCount { get; private set; }
    public int RestoredHumanCount { get; private set; }
    public int RestoredAnimalCount { get; private set; }
    public int RestoredLevel3ElementCount { get; private set; }
    public int RestoredLevel4VehicleCount { get; private set; }
    public int RestoredLevel4InfrastructureCount { get; private set; }
    public bool UsedFallbackHardcodedTargets { get; private set; }

    public void Configure(DestroyerPowerKind kind, int quota, GameObject[] prefabs,
        TMP_Text status, Button menuButton, LevelCompletionPopup popup, string nextScene, GameObject roadPrefab = null)
    {
        powerKind = kind;
        targetQuota = quota;
        targetPrefabs = prefabs;
        roadNetworkPrefab = roadPrefab;
        statusText = status;
        returnToMenuButton = menuButton;
        completionPopup = popup;
        nextLevelSceneName = nextScene;
    }

    private void Awake()
    {
        if (!GameProgressManager.TryGuardLockedSceneAccess(GodHandGameMode.Destroyer, (int)powerKind))
        {
            _lockedOut = true;
            return;
        }

        if (returnToMenuButton != null)
            returnToMenuButton.onClick.AddListener(ReturnToMenu);
    }

    private void Start()
    {
        if (_lockedOut)
            return;

        PopulateTargets();
        int reachableTargets = CountReachableTargets();
        targetQuota = Mathf.Clamp(targetQuota, 1, Mathf.Max(1, reachableTargets));
        UpdateStatusText();
    }

    private void OnDestroy()
    {
        if (returnToMenuButton != null)
            returnToMenuButton.onClick.RemoveListener(ReturnToMenu);
    }

    public void NotifyTargetDestroyed(DestroyerTarget target)
    {
        if (target == null)
            return;

        RegisterHazard(DestroyerHazardKind.DestroyedRubble, target.transform.position, 2.8f, 120f, default, false);
        if (_completed)
            return;

        _destroyedCount++;
        UpdateStatusText();

        if (_destroyedCount >= targetQuota)
            CompleteLevel();
    }

    public void RegisterHazard(DestroyerHazardKind kind, Vector3 origin, float radius, float duration,
        Vector3 endPoint = default, bool notifyImmediate = true)
    {
        float expiresAt = Time.time + Mathf.Max(0.1f, duration);

        // Reuse existing LaserBeam slot instead of allocating/appending every frame while aiming.
        if (kind == DestroyerHazardKind.LaserBeam)
        {
            for (int i = 0; i < _activeHazards.Count; i++)
            {
                if (_activeHazards[i].kind == DestroyerHazardKind.LaserBeam)
                {
                    _activeHazards[i] = new DestroyerHazardZone
                    {
                        kind = kind,
                        origin = origin,
                        endPoint = endPoint,
                        radius = radius,
                        expiresAt = expiresAt
                    };
                    if (notifyImmediate)
                        NotifyCiviliansHazard(kind, origin, radius, endPoint);
                    return;
                }
            }
        }

        PruneExpiredHazardsIfNeeded(false);
        if (_activeHazards.Count >= 32)
            _activeHazards.RemoveAt(0);

        _activeHazards.Add(new DestroyerHazardZone
        {
            kind = kind,
            origin = origin,
            endPoint = endPoint,
            radius = radius,
            expiresAt = expiresAt
        });

        if (notifyImmediate)
            NotifyCiviliansHazard(kind, origin, radius, endPoint);
    }

    public void DestroyTargetsInRadius(Vector3 center, float radius, float force)
    {
        float radiusSq = radius * radius;
        for (int i = 0; i < _targets.Count; i++)
        {
            DestroyerTarget target = _targets[i];
            if (target == null || target.IsDestroyed)
                continue;

            Vector3 delta = target.transform.position - center;
            if (delta.sqrMagnitude <= radiusSq)
                target.DestroyWithImpact(center, force);
        }

        DestroyerHazardKind impactKind = powerKind == DestroyerPowerKind.Meteorite
            ? DestroyerHazardKind.MeteoriteImpact
            : DestroyerHazardKind.Explosion;
        RegisterHazard(impactKind, center, radius + 3.0f, 3.8f);
        NotifyDisasterImpact(center, radius + 6f);
    }

    public void ApplyFloodLevel(float waterY)
    {
        HasActiveFlood = true;
        ActiveFloodWaterY = waterY;
        PruneExpiredHazardsIfNeeded(true);

        for (int i = 0; i < _targets.Count; i++)
        {
            DestroyerTarget target = _targets[i];
            if (target != null && !target.IsDestroyed)
                target.TryFloodSubmerge(waterY);
        }

        Vector3 floodOrigin = new Vector3(0f, waterY, 15f);
        for (int i = 0; i < _creatureReactions.Count; i++)
        {
            DestroyerCreatureReaction reaction = _creatureReactions[i];
            if (reaction != null)
                reaction.ReactToFloodLevel(waterY, floodOrigin);
        }
    }

    public void NotifyDisasterImpact(Vector3 origin, float triggerRadius)
    {
        for (int i = 0; i < _creatureReactions.Count; i++)
        {
            DestroyerCreatureReaction reaction = _creatureReactions[i];
            if (reaction != null)
                reaction.ReactToImpact(origin, triggerRadius);
        }
    }

    private void NotifyCiviliansHazard(DestroyerHazardKind kind, Vector3 origin, float radius, Vector3 endPoint)
    {
        for (int i = 0; i < _civilians.Count; i++)
        {
            DestroyerCivilianEmergencyAI civ = _civilians[i];
            if (civ != null)
                civ.NotifyHazardEvent(kind, origin, radius, endPoint);
        }
    }

    private void PruneExpiredHazardsIfNeeded(bool throttled)
    {
        if (throttled && Time.time < _nextHazardPruneTime)
            return;
        _nextHazardPruneTime = Time.time + 0.5f;

        for (int i = _activeHazards.Count - 1; i >= 0; i--)
        {
            if (!_activeHazards[i].IsActive)
                _activeHazards.RemoveAt(i);
        }
    }

    private void PopulateTargets()
    {
        _targets.Clear();
        _creatureReactions.Clear();
        _civilians.Clear();
        _activeHazards.Clear();
        HasActiveFlood = false;
        ActiveFloodWaterY = -10f;
        RestoredCreatureCount = 0;
        RestoredHumanCount = 0;
        RestoredAnimalCount = 0;
        RestoredLevel3ElementCount = 0;
        RestoredLevel4VehicleCount = 0;
        RestoredLevel4InfrastructureCount = 0;
        UsedFallbackHardcodedTargets = false;

        if (worldLoader == null)
            worldLoader = GetComponent<DestroyerCreatorWorldLoader>();

        bool restoredAnyCivilization = false;
        if (worldLoader != null && worldLoader.HasConfiguredPrefabs)
        {
            DestroyerCreatorWorldLoader.ContinuityRestoreResult restored = worldLoader.RestoreReadOnly(transform, this);
            RestoredHumanCount = restored.restoredLevel2Humans;
            RestoredAnimalCount = restored.restoredLevel2Animals;
            RestoredCreatureCount = restored.restoredLevel2Creatures;
            RestoredLevel3ElementCount = restored.restoredLevel3Elements;
            RestoredLevel4VehicleCount = restored.restoredLevel4Vehicles;
            RestoredLevel4InfrastructureCount = restored.restoredLevel4Infrastructure;
            _creatureReactions.AddRange(restored.creatureReactions);
            _civilians.AddRange(restored.civilians);
            restoredAnyCivilization = restored.HasRestoredCivilization;

            for (int i = 0; i < restored.destructibleTargets.Count; i++)
            {
                GameObject targetGo = restored.destructibleTargets[i];
                bool canFlood = !restored.airborneTargets.Contains(targetGo);
                RegisterTarget(targetGo, canFlood);
            }
        }

        if (!restoredAnyCivilization)
            PopulateFallbackHardcodedTargets();

        // Also register nearby Meadow Grove Pines as destructible natural targets
        GameObject landscape = GameObject.Find("Open Creation Landscape");
        if (landscape != null)
        {
            int addedPines = 0;
            foreach (Transform child in landscape.transform)
            {
                if (!child.name.StartsWith("Meadow Grove Pine "))
                    continue;
                if (child.position.z < 2f || child.position.z > 26f || Mathf.Abs(child.position.x) > 14f)
                    continue;
                RegisterTarget(child.gameObject, true);
                addedPines++;
                if (addedPines >= 10)
                    break;
            }
        }
    }

    private void PopulateFallbackHardcodedTargets()
    {
        UsedFallbackHardcodedTargets = true;
        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider terrain = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;

        Transform targetsRoot = transform.Find("Destroyable Targets");
        if (targetsRoot == null)
        {
            GameObject rootObj = new GameObject("Destroyable Targets");
            targetsRoot = rootObj.transform;
            targetsRoot.SetParent(transform, false);
        }

        if (targetPrefabs != null && targetPrefabs.Length > 0)
        {
            Vector3[] placements =
            {
                new Vector3(-3.8f, 0f, 7.2f), new Vector3(-1.4f, 0f, 8.8f), new Vector3(1.8f, 0f, 7.8f),
                new Vector3(4.0f, 0f, 10.4f), new Vector3(-5.8f, 0f, 12.2f), new Vector3(-2.4f, 0f, 13.6f),
                new Vector3(1.4f, 0f, 14.2f), new Vector3(-6.4f, 0f, 17.0f), new Vector3(-3.0f, 0f, 18.2f),
                new Vector3(1.0f, 0f, 19.6f), new Vector3(-8.2f, 0f, 6.2f), new Vector3(5.6f, 0f, 7.0f),
                new Vector3(-5.2f, 0f, 9.2f), new Vector3(3.4f, 0f, 16.2f)
            };

            for (int i = 0; i < placements.Length; i++)
            {
                GameObject prefab = targetPrefabs[i % targetPrefabs.Length];
                if (prefab == null) continue;

                GameObject instance = Instantiate(prefab, targetsRoot);
                instance.name = "DestroyTarget_" + (i + 1) + "_" + prefab.name;
                Vector3 pos = placements[i];
                if (terrain != null && terrain.sharedMesh != null)
                {
                    Bounds b = terrain.bounds;
                    if (terrain.Raycast(new Ray(new Vector3(pos.x, b.max.y + 50f, pos.z), Vector3.down), out RaycastHit hit, b.size.y + 100f))
                        pos.y = hit.point.y;
                }
                instance.transform.position = pos;
                instance.transform.rotation = Quaternion.Euler(0f, (i * 47f) % 360f, 0f);
                RegisterTarget(instance, true);
            }
        }

        if (roadNetworkPrefab != null)
        {
            GameObject roadObj = Instantiate(roadNetworkPrefab, targetsRoot);
            roadObj.name = "DestroyTarget_RoadNetwork";
            Vector3 roadPos = new Vector3(0f, 0.04f, 10f);
            if (terrain != null && terrain.sharedMesh != null)
            {
                Bounds b = terrain.bounds;
                if (terrain.Raycast(new Ray(new Vector3(roadPos.x, b.max.y + 50f, roadPos.z), Vector3.down), out RaycastHit hit, b.size.y + 100f))
                    roadPos.y = hit.point.y + 0.02f;
            }
            roadObj.transform.position = roadPos;
            roadObj.transform.rotation = Quaternion.identity;
            RegisterTarget(roadObj, true);
        }
    }

    private int CountReachableTargets()
    {
        if (powerKind != DestroyerPowerKind.Flood)
            return _targets.Count;

        int reachable = 0;
        for (int i = 0; i < _targets.Count; i++)
        {
            DestroyerTarget target = _targets[i];
            if (target != null && target.CanFloodSubmerge)
                reachable++;
        }
        return reachable;
    }

    private void RegisterTarget(GameObject go, bool allowFloodSubmerge = true)
    {
        if (go == null) return;
        DestroyerTarget target = go.GetComponent<DestroyerTarget>();
        if (target == null)
            target = go.AddComponent<DestroyerTarget>();
        target.Initialize(this, allowFloodSubmerge);
        if (!_targets.Contains(target))
            _targets.Add(target);
    }

    private void CompleteLevel()
    {
        if (_completed)
            return;

        _completed = true;
        int levelNum = (int)powerKind;
        GameProgressManager.CompleteLevel(GodHandGameMode.Destroyer, levelNum);
        UpdateStatusText();

        if (completionPopup != null)
            completionPopup.ShowCompleted(GodHandGameMode.Destroyer, levelNum, nextLevelSceneName);
    }

    private void UpdateStatusText()
    {
        if (statusText == null) return;
        if (_completed)
        {
            statusText.text = $"{powerKind.ToString().ToUpperInvariant()} COMPLETE  •  {_destroyedCount}/{targetQuota} DESTROYED";
        }
        else
        {
            string instruction = powerKind switch
            {
                DestroyerPowerKind.Flood => "GRAB & TILT WATER BUCKET OVER THE TOWN TO FLOOD IT",
                DestroyerPowerKind.Bomb => "GRAB & THROW OR TRIGGER-LAUNCH BOMBS AT STRUCTURES",
                DestroyerPowerKind.Laser => "AIM VR CONTROLLER & HOLD TRIGGER FOR RED LASER",
                DestroyerPowerKind.Meteorite => "GRAB METEORITE STONE & TRIGGER OVER TOWN",
                _ => "UNLEASH DESTRUCTION"
            };
            statusText.text = $"{instruction}  •  {_destroyedCount}/{targetQuota}";
        }
    }

    private void ReturnToMenu() => GodHandMenuFlow.ReturnToModeSelection();
}
