using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class DestroyerLevel2CreatureAsset
{
    public CreationCreatureKind kind;
    public GameObject creaturePrefab;
    public Vector3 habitatLocalPosition;
}

[Serializable]
public sealed class DestroyerLevel3StructureAsset
{
    public CreationLevel3ElementKind kind;
    public GameObject elementPrefab;
}

[Serializable]
public sealed class DestroyerLevel4TransportAsset
{
    public CreationLevel4VehicleKind kind;
    public GameObject vehiclePrefab;
    public GameObject infrastructurePrefab;
    public int spawnCount = 3;
    public Vector3 infrastructureLocalPosition;
    public Vector3 infrastructureEulerAngles;
    public Vector3 spawnScale = Vector3.one;
}

/// <summary>
/// Strictly read-only Creator Levels 2-4 continuity loader for Destroyer Mode.
/// Never modifies Creator saves, never activates retired Bridge/Boat gameplay,
/// and restores saved structures, vehicles, infrastructure, and living creatures cleanly.
/// </summary>
public sealed class DestroyerCreatorWorldLoader : MonoBehaviour
{
    private const int HumanPopulationCap = 20;
    private const int AnimalPopulationCap = 10;

    [Header("Read-Only Creator Prefab Bindings")]
    [SerializeField] private DestroyerLevel2CreatureAsset[] level2Creatures;
    [SerializeField] private DestroyerLevel3StructureAsset[] level3Structures;
    [SerializeField] private DestroyerLevel4TransportAsset[] level4Transport;
    [SerializeField, Min(1f)] private float level4VehicleScaleMultiplier = 2f;

    public sealed class ContinuityRestoreResult
    {
        public readonly List<GameObject> destructibleTargets = new List<GameObject>();
        public readonly HashSet<GameObject> airborneTargets = new HashSet<GameObject>();
        public readonly List<DestroyerCreatureReaction> creatureReactions = new List<DestroyerCreatureReaction>();
        public readonly List<DestroyerCivilianEmergencyAI> civilians = new List<DestroyerCivilianEmergencyAI>();
        public int restoredLevel2Humans;
        public int restoredLevel2Animals;
        public int restoredLevel2Creatures;
        public int restoredLevel3Elements;
        public int restoredLevel4Vehicles;
        public int restoredLevel4Infrastructure;

        public bool HasAnyRestoredTargets => destructibleTargets.Count > 0;
        public bool HasRestoredCivilization =>
            restoredLevel3Elements > 0 || restoredLevel4Vehicles > 0 || restoredLevel4Infrastructure > 0;
    }

    public bool HasConfiguredPrefabs =>
        (level3Structures != null && level3Structures.Length > 0) ||
        (level4Transport != null && level4Transport.Length > 0) ||
        (level2Creatures != null && level2Creatures.Length > 0);

    public void Configure(
        DestroyerLevel2CreatureAsset[] creatureAssets,
        DestroyerLevel3StructureAsset[] level3Assets,
        DestroyerLevel4TransportAsset[] level4Assets,
        float vehicleScaleMultiplier = 2f)
    {
        level2Creatures = creatureAssets;
        level3Structures = level3Assets;
        level4Transport = level4Assets;
        level4VehicleScaleMultiplier = Mathf.Max(1f, vehicleScaleMultiplier);
    }

    /// <summary>
    /// Reconstructs saved Creator Levels 2-4 entities into the Destroyer scene using read-only TryLoad calls.
    /// Level 1 terrain, mountain, river, and forest remain handled by CreationLevel1WorldBuilder.
    /// </summary>
    public ContinuityRestoreResult RestoreReadOnly(Transform worldParent, DestroyerLevelController destroyerController = null)
    {
        ContinuityRestoreResult result = new ContinuityRestoreResult();
        Transform root = worldParent != null ? worldParent : transform;

        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider terrainCollider = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        Renderer pondWater = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>();

        // Restore static/grounded structures and transport infrastructure first so Level 2
        // NavMesh and obstacle caches include every restored building and station.
        RestoreLevel3ReadOnly(root, terrainCollider, result);
        RestoreLevel4ReadOnly(root, terrainCollider, result);
        RestoreLevel2ReadOnly(root, terrainCollider, pondWater, destroyerController, result);

        return result;
    }

    private void RestoreLevel3ReadOnly(Transform worldParent, MeshCollider terrainCollider, ContinuityRestoreResult result)
    {
        if (level3Structures == null || level3Structures.Length == 0)
            return;

        if (!CreationLayerSaveStore.TryLoadLevel3(out CreationLevel3SaveState l3) ||
            l3.placedKinds == null || l3.placedKinds.Count == 0)
        {
            return;
        }

        Transform l3Root = EnsureChildRoot(worldParent, "Restored Level 3 Elements");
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
        foreach (int rawKind in l3.placedKinds)
        {
            if (rawKind == (int)CreationLevel3ElementKind.Bridge)
                continue; // Retired Bridge remains preserved by enum/ID only.
            if (!Enum.IsDefined(typeof(CreationLevel3ElementKind), rawKind) || !restoredKinds.Add(rawKind))
                continue;

            CreationLevel3ElementKind kind = (CreationLevel3ElementKind)rawKind;
            DestroyerLevel3StructureAsset asset = FindLevel3Asset(kind);
            if (asset == null || asset.elementPrefab == null)
                continue;

            string objName = "Restored Level 3 " + kind;
            if (l3Root.Find(objName) != null)
                continue;

            GameObject obj = Instantiate(asset.elementPrefab, l3Root);
            obj.name = objName;
            if (savedElements != null && savedElements.TryGetValue(rawKind, out CreationLevel3ElementPlacementState elemState))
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

            if (terrainCollider != null && terrainCollider.sharedMesh != null)
            {
                float yOffset = kind == CreationLevel3ElementKind.Road ? 0.05f : 0f;
                CreationLayerTerrainGrounding.GroundHierarchyToTerrain(obj.transform, terrainCollider, yOffset);
            }

            result.restoredLevel3Elements++;
            if (kind == CreationLevel3ElementKind.Road)
                continue; // Preserve roads as terrain infrastructure without collapsing the entire city grid at once.

            CollectStructuralTargets(obj.transform, result.destructibleTargets);
        }
    }

    private void RestoreLevel4ReadOnly(Transform worldParent, MeshCollider terrainCollider, ContinuityRestoreResult result)
    {
        if (level4Transport == null || level4Transport.Length == 0)
            return;

        if (!CreationLayerSaveStore.TryLoadLevel4(out CreationLevel4SaveState l4) ||
            l4.placedKinds == null || l4.placedKinds.Count == 0)
        {
            return;
        }

        Transform l4Root = EnsureChildRoot(worldParent, "Restored Level 4 Vehicles");
        HashSet<int> restoredKinds = new HashSet<int>();
        foreach (int rawKind in l4.placedKinds)
        {
            if (rawKind == (int)CreationLevel4VehicleKind.Boat)
                continue; // Retired Boat remains preserved by enum and historical save ID only.
            if (!Enum.IsDefined(typeof(CreationLevel4VehicleKind), rawKind) || !restoredKinds.Add(rawKind))
                continue;

            CreationLevel4VehicleKind kind = (CreationLevel4VehicleKind)rawKind;
            DestroyerLevel4TransportAsset cfg = FindLevel4Asset(kind);
            if (cfg == null || cfg.vehiclePrefab == null)
                continue;

            if (cfg.infrastructurePrefab != null)
            {
                string infraName = "Restored Level 4 " + kind + " Infrastructure";
                if (l4Root.Find(infraName) == null)
                {
                    GameObject infra = Instantiate(cfg.infrastructurePrefab, l4Root);
                    infra.name = infraName;
                    infra.transform.localPosition = cfg.infrastructureLocalPosition;
                    infra.transform.localRotation = Quaternion.Euler(cfg.infrastructureEulerAngles);
                    GroundInfrastructureToTerrain(infra.transform, terrainCollider);
                    result.restoredLevel4Infrastructure++;
                    RegisterLevel4InfrastructureTargets(kind, infra.transform, result.destructibleTargets);
                }
            }

            int count = Mathf.Max(1, cfg.spawnCount);
            Vector3[] route = CreationLevel4Controller.BuildRouteForKind(kind);
            float speed = CreationLevel4Controller.GetVehicleSpeed(kind);
            bool airborne = kind == CreationLevel4VehicleKind.Plane;
            Vector3 baseScale = cfg.spawnScale == Vector3.zero ? Vector3.one : cfg.spawnScale;

            for (int i = 0; i < count; i++)
            {
                string vehicleName = "Restored Level 4 " + kind + " " + (i + 1);
                if (l4Root.Find(vehicleName) != null)
                    continue;

                GameObject vehicle = Instantiate(cfg.vehiclePrefab, l4Root);
                vehicle.name = vehicleName;
                vehicle.transform.localScale = baseScale * level4VehicleScaleMultiplier;

                CreationLevel4VehicleMotion motion = vehicle.GetComponent<CreationLevel4VehicleMotion>();
                if (motion == null)
                    motion = vehicle.AddComponent<CreationLevel4VehicleMotion>();

                motion.Initialize(route, speed, i / (float)count, terrainCollider, 0.08f, airborne);
                result.restoredLevel4Vehicles++;
                result.destructibleTargets.Add(vehicle);
                if (airborne)
                    result.airborneTargets.Add(vehicle);
            }
        }
    }

    private void RestoreLevel2ReadOnly(Transform worldParent, MeshCollider terrainCollider, Renderer pondSurface,
        DestroyerLevelController destroyerController, ContinuityRestoreResult result)
    {
        if (level2Creatures == null || level2Creatures.Length == 0)
            return;

        if (!GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, 2) ||
            !CreationLevel2WorldSaveStore.TryLoad(out CreationLevel2WorldState savedState) ||
            savedState.placedKinds == null || savedState.placedKinds.Count == 0 ||
            savedState.creatures == null || savedState.creatures.Count == 0)
        {
            return;
        }

        HashSet<CreationCreatureKind> provenKinds = new HashSet<CreationCreatureKind>();
        foreach (int rawKind in savedState.placedKinds)
        {
            if (Enum.IsDefined(typeof(CreationCreatureKind), rawKind))
                provenKinds.Add((CreationCreatureKind)rawKind);
        }

        if (provenKinds.Count == 0)
            return;

        Transform creaturesRoot = EnsureChildRoot(worldParent, "Restored Level 2 Creatures");
        HashSet<string> restoredIds = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<CreationCreatureKind, int> countsByKind = new Dictionary<CreationCreatureKind, int>();
        int civilianIndex = 0;

        foreach (CreationLevel2CreatureState savedCreature in savedState.creatures)
        {
            if (savedCreature == null || !provenKinds.Contains(savedCreature.kind))
                continue;

            DestroyerLevel2CreatureAsset config = FindLevel2Asset(savedCreature.kind);
            if (config == null || config.creaturePrefab == null)
                continue;

            string expectedSeedPrefix = savedCreature.kind.ToString().ToLowerInvariant() + "-seed-";
            string expectedObjectPrefix = "god-hand.creation-level-2." + savedCreature.kind.ToString().ToLowerInvariant() + ".";
            if (string.IsNullOrWhiteSpace(savedCreature.objectId) ||
                !savedCreature.objectId.StartsWith(expectedObjectPrefix, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(savedCreature.sourceSeedId) ||
                !savedCreature.sourceSeedId.StartsWith(expectedSeedPrefix, StringComparison.Ordinal) ||
                !restoredIds.Add(savedCreature.objectId))
            {
                continue;
            }

            countsByKind.TryGetValue(savedCreature.kind, out int existingCount);
            int cap = savedCreature.kind == CreationCreatureKind.Human ? HumanPopulationCap : AnimalPopulationCap;
            if (existingCount >= cap)
                continue;

            countsByKind[savedCreature.kind] = existingCount + 1;

            GameObject creatureObj = Instantiate(config.creaturePrefab, creaturesRoot);
            creatureObj.name = "Restored " + savedCreature.kind + " " + (existingCount + 1);
            creatureObj.transform.localPosition = savedCreature.localPosition;
            creatureObj.transform.localRotation = savedCreature.localRotation;
            creatureObj.transform.localScale = savedCreature.localScale == Vector3.zero
                ? config.creaturePrefab.transform.localScale
                : savedCreature.localScale;

            CreationLevel2CreatureLife life = creatureObj.GetComponent<CreationLevel2CreatureLife>();
            if (life == null)
                life = creatureObj.AddComponent<CreationLevel2CreatureLife>();

            if (savedCreature.kind == CreationCreatureKind.Human)
            {
                life.InitializeHumanVisualAndNavMeshOnly(terrainCollider, pondSurface);
                DestroyerCivilianEmergencyAI civilianAi = creatureObj.GetComponent<DestroyerCivilianEmergencyAI>();
                if (civilianAi == null)
                    civilianAi = creatureObj.AddComponent<DestroyerCivilianEmergencyAI>();
                civilianAi.Initialize(destroyerController, life, terrainCollider, civilianIndex++);
                result.civilians.Add(civilianAi);
                result.restoredLevel2Humans++;
            }
            else
            {
                Vector3 habitatCenter = creaturesRoot.TransformPoint(config.habitatLocalPosition);
                life.InitializeForReadOnlyContinuity(savedCreature.kind, terrainCollider, pondSurface, habitatCenter);

                DestroyerCreatureReaction reaction = creatureObj.GetComponent<DestroyerCreatureReaction>();
                if (reaction == null)
                    reaction = creatureObj.AddComponent<DestroyerCreatureReaction>();
                reaction.Initialize(life, savedCreature.kind);

                result.creatureReactions.Add(reaction);
                result.restoredLevel2Animals++;
            }

            result.restoredLevel2Creatures++;
        }
    }

    private static void CollectStructuralTargets(Transform structureRoot, List<GameObject> targets)
    {
        if (structureRoot == null)
            return;

        if (structureRoot.childCount == 0)
        {
            targets.Add(structureRoot.gameObject);
            return;
        }

        int added = 0;
        for (int i = 0; i < structureRoot.childCount; i++)
        {
            Transform child = structureRoot.GetChild(i);
            if (child != null && child.GetComponentInChildren<Renderer>(true) != null)
            {
                targets.Add(child.gameObject);
                added++;
            }
        }

        if (added == 0)
            targets.Add(structureRoot.gameObject);
    }

    private static void RegisterLevel4InfrastructureTargets(CreationLevel4VehicleKind kind, Transform infraRoot,
        List<GameObject> targets)
    {
        if (infraRoot == null)
            return;

        if (kind == CreationLevel4VehicleKind.Train)
        {
            Transform station = GroupSiblingParts(infraRoot, "Restored Train Station",
                "StationHall", "StationRoof", "StationPlatform");
            if (station != null)
                targets.Add(station.gameObject);
        }
        else if (kind == CreationLevel4VehicleKind.Plane)
        {
            Transform terminal = infraRoot.Find("TerminalBody");
            if (terminal != null)
                targets.Add(terminal.gameObject);

            Transform tower = GroupSiblingParts(infraRoot, "Restored Airport Tower",
                "ControlTower", "ControlCab");
            if (tower != null)
                targets.Add(tower.gameObject);
        }
    }

    private static Transform GroupSiblingParts(Transform parent, string groupName, string anchorName, params string[] extraNames)
    {
        Transform anchor = parent.Find(anchorName);
        if (anchor == null)
            return null;

        GameObject group = new GameObject(groupName);
        group.transform.SetParent(parent, false);
        group.transform.position = anchor.position;
        group.transform.rotation = anchor.rotation;
        anchor.SetParent(group.transform, true);

        for (int i = 0; i < extraNames.Length; i++)
        {
            Transform extra = parent.Find(extraNames[i]);
            if (extra != null)
                extra.SetParent(group.transform, true);
        }

        return group.transform;
    }

    private static void GroundInfrastructureToTerrain(Transform infraTransform, MeshCollider terrainCollider)
    {
        if (infraTransform == null || terrainCollider == null || terrainCollider.sharedMesh == null)
            return;

        Vector3 wp = infraTransform.position;
        Bounds bounds = terrainCollider.bounds;
        Ray ray = new Ray(new Vector3(wp.x, bounds.max.y + 50f, wp.z), Vector3.down);
        if (terrainCollider.Raycast(ray, out RaycastHit hit, bounds.size.y + 100f))
        {
            wp.y = hit.point.y + 0.02f;
            infraTransform.position = wp;
        }
    }

    private static Transform EnsureChildRoot(Transform parent, string childName)
    {
        Transform found = parent.Find(childName);
        if (found != null)
            return found;

        GameObject go = new GameObject(childName);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private DestroyerLevel2CreatureAsset FindLevel2Asset(CreationCreatureKind kind)
    {
        if (level2Creatures == null) return null;
        for (int i = 0; i < level2Creatures.Length; i++)
            if (level2Creatures[i] != null && level2Creatures[i].kind == kind)
                return level2Creatures[i];
        return null;
    }

    private DestroyerLevel3StructureAsset FindLevel3Asset(CreationLevel3ElementKind kind)
    {
        if (level3Structures == null) return null;
        for (int i = 0; i < level3Structures.Length; i++)
            if (level3Structures[i] != null && level3Structures[i].kind == kind)
                return level3Structures[i];
        return null;
    }

    private DestroyerLevel4TransportAsset FindLevel4Asset(CreationLevel4VehicleKind kind)
    {
        if (level4Transport == null) return null;
        for (int i = 0; i < level4Transport.Length; i++)
            if (level4Transport[i] != null && level4Transport[i].kind == kind)
                return level4Transport[i];
        return null;
    }
}
