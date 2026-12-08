#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
internal static class CreationLevel2GameplayUpgradeBuilder
{
    private const string ScenePath = "Assets/Scenes/CreationLevel2.unity";
    private const string RequestPath = "Library/GOD_HAND_LEVEL2_UPGRADE_REQUEST";
    private const string ResultPath = "Library/GOD_HAND_LEVEL2_UPGRADE_RESULT.txt";
    private static readonly string ProjectRoot = Directory.GetParent(Application.dataPath).FullName;
    private static bool _polling;
    private static bool _building;

    [MenuItem("Tools/GOD HAND/Upgrade Level 4 Pond and Mountain Colliders")]
    public static void UpgradeLevel4PondAndMountainColliders()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before upgrading CreationLevel4.");

        const string level4Path = "Assets/Scenes/CreationLevel4.unity";
        Scene scene = SceneManager.GetSceneByPath(level4Path);
        bool openedHere = !scene.IsValid() || !scene.isLoaded;
        if (openedHere)
            scene = EditorSceneManager.OpenScene(level4Path, OpenSceneMode.Additive);
        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            GameObject landscape = FindNamed(roots, "Open Creation Landscape");
            int collidersAdded = 0;
            if (landscape != null)
            {
                foreach (MeshFilter mf in landscape.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    string name = mf.gameObject.name;
                    if (!(name.Contains("Peak") || name.Contains("Mountain") || name.Contains("Rock") || name.Contains("Boulder"))) continue;
                    MeshCollider collider = mf.gameObject.GetComponent<MeshCollider>();
                    if (collider == null)
                    {
                        collider = mf.gameObject.AddComponent<MeshCollider>();
                        collider.sharedMesh = mf.sharedMesh;
                        EditorUtility.SetDirty(mf.gameObject);
                        collidersAdded++;
                    }
                }
            }

            GameObject terrainObject = FindNamed(roots, "Wide Rolling Green Terrain");
            MeshCollider terrain = terrainObject != null ? terrainObject.GetComponent<MeshCollider>() : null;
            Vector3 pondCenter = new Vector3(25.5f, 0f, 16f);
            if (terrain != null && terrain.sharedMesh != null)
            {
                Bounds bounds = terrain.bounds;
                if (terrain.Raycast(new Ray(new Vector3(pondCenter.x, bounds.max.y + 50f, pondCenter.z), Vector3.down), out RaycastHit hit, bounds.size.y + 100f))
                    pondCenter.y = hit.point.y;
            }

            GameObject pondRoot = FindNamed(roots, "Level 2 Pond • Fish Habitat");
            if (pondRoot != null)
            {
                pondRoot.transform.position = pondCenter;
                pondRoot.transform.rotation = Quaternion.identity;
                EditorUtility.SetDirty(pondRoot);
            }
            GameObject bank = FindNamed(roots, "Pond Meadow Bank");
            if (bank != null)
            {
                bank.transform.localPosition = new Vector3(0f, 0.015f, 0f);
                bank.transform.localScale = new Vector3(11.6f, 0.04f, 9.6f);
                EditorUtility.SetDirty(bank);
            }
            GameObject water = FindNamed(roots, "Pond Water Surface");
            if (water != null)
            {
                water.transform.localPosition = new Vector3(0f, 0.14f, 0f);
                water.transform.localScale = new Vector3(10.4f, 0.24f, 8.4f);
                Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/GODHAND_Assets/CreationLevel2/Generated/Materials/Level2_PondWater.mat");
                Renderer renderer = water.GetComponent<Renderer>();
                if (renderer != null && material != null) renderer.sharedMaterial = material;
                EditorUtility.SetDirty(water);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Unity could not save CreationLevel4.unity.");
            AssetDatabase.SaveAssets();
            Debug.Log($"GOD HAND Level 4 upgrade complete: added {collidersAdded} mountain colliders and relocated/enlarged pond to {pondCenter}.");
        }
        finally
        {
            if (openedHere && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, false);
        }
    }

    static CreationLevel2GameplayUpgradeBuilder()
    {
        if (_polling)
            return;
        EditorApplication.update += PollForRequest;
        _polling = true;
    }

    [MenuItem("Tools/GOD HAND/Build Creation Level 2 Plates and HUD")]
    private static void BuildFromMenu()
    {
        Build();
    }

    [MenuItem("Tools/GOD HAND/Upgrade Level 2 Pond, Mountain Colliders and Navigation")]
    public static void UpgradePondMountainsAndNavigation()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before upgrading CreationLevel2.");

        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool openedHere = !scene.IsValid() || !scene.isLoaded;
        if (openedHere)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            MeshCollider terrain = FindNamed(roots, "Wide Rolling Green Terrain")?.GetComponent<MeshCollider>();

            // 1. Add MeshColliders to all Distant Alpine Peak cones & rock obstacles so physics and navigation detect solid mountain geometry.
            int addedColliders = 0;
            GameObject landscape = FindNamed(roots, "Open Creation Landscape");
            if (landscape != null)
            {
                foreach (MeshFilter mf in landscape.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null)
                        continue;
                    string n = mf.gameObject.name;
                    if (n.Contains("Peak") || n.Contains("Mountain") || n.Contains("Rock") || n.Contains("Boulder"))
                    {
                        MeshCollider mc = mf.gameObject.GetComponent<MeshCollider>();
                        if (mc == null)
                        {
                            mc = mf.gameObject.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                            EditorUtility.SetDirty(mf.gameObject);
                            addedColliders++;
                        }
                    }
                }
            }

            // 2. Relocate and significantly enlarge the Pond in open, flat terrain at (25.5, y, 16.0) away from mountains, rivers, and trees.
            Vector3 pondCenter = new Vector3(25.5f, 0f, 16.0f);
            if (terrain != null && terrain.sharedMesh != null)
            {
                Bounds tb = terrain.bounds;
                if (terrain.Raycast(new Ray(new Vector3(pondCenter.x, tb.max.y + 50f, pondCenter.z), Vector3.down), out RaycastHit hit, tb.size.y + 100f))
                    pondCenter.y = hit.point.y;
            }

            GameObject pondRoot = FindNamed(roots, "Level 2 Pond • Fish Habitat");
            if (pondRoot != null)
            {
                pondRoot.transform.position = pondCenter;
                pondRoot.transform.rotation = Quaternion.identity;
                EditorUtility.SetDirty(pondRoot);
            }

            GameObject pondBank = FindNamed(roots, "Pond Meadow Bank");
            if (pondBank != null)
            {
                pondBank.transform.localPosition = new Vector3(0f, 0.015f, 0f);
                pondBank.transform.localScale = new Vector3(11.6f, 0.04f, 9.6f);
                EditorUtility.SetDirty(pondBank);
            }

            GameObject pondWater = FindNamed(roots, "Pond Water Surface");
            if (pondWater != null)
            {
                pondWater.transform.localPosition = new Vector3(0f, 0.14f, 0f);
                pondWater.transform.localScale = new Vector3(10.4f, 0.24f, 8.4f);
                Renderer wr = pondWater.GetComponent<Renderer>();
                Material translucentMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GODHAND_Assets/CreationLevel2/Generated/Materials/Level2_PondWater.mat");
                if (wr != null && translucentMat != null)
                    wr.sharedMaterial = translucentMat;
                EditorUtility.SetDirty(pondWater);
            }

            // 3. Update Fish spawn config in CreationLevel2Controller to match the relocated & enlarged pond.
            CreationLevel2Controller controller = roots
                .SelectMany(r => r.GetComponentsInChildren<CreationLevel2Controller>(true))
                .FirstOrDefault();
            if (controller != null)
            {
                FieldInfo configsField = typeof(CreationLevel2Controller).GetField("creatureConfigs", BindingFlags.Instance | BindingFlags.NonPublic);
                CreationLevel2CreatureConfig[] configs = configsField?.GetValue(controller) as CreationLevel2CreatureConfig[];
                if (configs != null)
                {
                    foreach (CreationLevel2CreatureConfig cfg in configs)
                    {
                        if (cfg != null && cfg.kind == CreationCreatureKind.Fish)
                        {
                            cfg.creatureSpawnLocalPosition = new Vector3(pondCenter.x, pondCenter.y + 0.14f, pondCenter.z);
                            cfg.creatureSpawnOffset = new Vector3(1.6f, 0f, 1.3f);
                            cfg.creatureScale = Vector3.one * 0.34f;
                        }
                    }
                }
                EditorUtility.SetDirty(controller);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Unity could not save CreationLevel2.unity.");
            AssetDatabase.SaveAssets();
            Debug.Log($"GOD HAND Level 2 upgrade complete: added {addedColliders} mountain colliders and relocated enlarged 10.4x8.4m pond to {pondCenter}.");
        }
        finally
        {
            if (openedHere && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, false);
        }
    }

    private static void PollForRequest()
    {
        string request = Path.Combine(ProjectRoot, RequestPath);
        if (_building || !File.Exists(request) || EditorApplication.isPlaying ||
            EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;

        try { File.Delete(request); } catch { }
        Build();
    }

    private static void Build()
    {
        if (_building)
            return;
        _building = true;
        Scene scene = default;
        bool opened = false;
        try
        {
            Directory.CreateDirectory(Path.Combine(ProjectRoot, "Library"));
            scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                opened = true;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            CreationLevel2Socket[] zones = roots
                .SelectMany(root => root.GetComponentsInChildren<CreationLevel2Socket>(true))
                .ToArray();
            if (zones.Length != 7)
                throw new InvalidOperationException("Expected seven Level 2 placement zones; found " + zones.Length + ".");

            Material gold = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/CreationLevel1/Materials/Gold.mat");
            Material stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/CreationLevel1/Materials/IslandStone.mat");
            Material crystal = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/CreationLevel1/Materials/BlueCrystal.mat");
            if (gold == null || stone == null || crystal == null)
                throw new FileNotFoundException("The Creation Level 1 gold, stone, or crystal plate materials are missing.");

            MeshCollider terrain = FindNamed(roots, "Wide Rolling Green Terrain")?.GetComponent<MeshCollider>();
            Renderer water = FindNamed(roots, "Pond Water Surface")?.GetComponent<Renderer>();
            foreach (CreationLevel2Socket zone in zones)
            {
                HideOldMarker(zone.transform, "Gold Placement Seal");
                HideOldMarker(zone.transform, "Blue Crystal Marker");
                Transform oldLabel = zone.transform.Find("Zone Label");
                if (oldLabel != null)
                    oldLabel.gameObject.SetActive(false);
                EnsurePlate(zone, terrain, water, gold, stone, crystal);
            }

            PrepareHud(roots);
            SetFixedTargetValues(roots);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Unity could not save CreationLevel2.unity.");
            AssetDatabase.SaveAssets();
            File.WriteAllText(Path.Combine(ProjectRoot, ResultPath),
                "RESULT: SUCCESS" + Environment.NewLine +
                "Scene: " + ScenePath + Environment.NewLine +
                "Physical plates: " + zones.Length + Environment.NewLine +
                "Population targets: Human 20; all other six categories 10." + Environment.NewLine +
                "HUD: central title, status, counters and +/- rows hidden; existing Return to Menu button preserved.");
            Debug.Log("GOD HAND Creation Level 2 plates and immersive HUD update completed.");
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(ProjectRoot, ResultPath), "RESULT: FAILED" + Environment.NewLine + exception);
            Debug.LogException(exception);
        }
        finally
        {
            if (opened && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, false);
            _building = false;
        }
    }

    private static GameObject FindNamed(GameObject[] roots, string objectName)
    {
        foreach (GameObject root in roots)
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform item in transforms)
                if (item.name == objectName)
                    return item.gameObject;
        }
        return null;
    }

    private static void HideOldMarker(Transform zone, string markerName)
    {
        Transform marker = zone.Find(markerName);
        if (marker != null)
            marker.gameObject.SetActive(false);
    }

    private static void EnsurePlate(CreationLevel2Socket zone, MeshCollider terrain,
        Renderer water, Material gold, Material stone, Material crystal)
    {
        Transform existing = zone.transform.Find("Physical Placement Plate");
        GameObject plate;
        if (existing != null)
        {
            plate = existing.gameObject;
        }
        else
        {
            plate = new GameObject("Physical Placement Plate");
            plate.transform.SetParent(zone.transform, true);
        }

        Vector3 worldPosition = zone.transform.position;
        if (zone.RequiredKind == CreationCreatureKind.Fish && water != null)
        {
            worldPosition.y = water.bounds.max.y + 0.015f;
        }
        else if (terrain != null && terrain.sharedMesh != null)
        {
            Bounds bounds = terrain.bounds;
            Ray ray = new Ray(new Vector3(worldPosition.x, bounds.max.y + 50f, worldPosition.z), Vector3.down);
            if (terrain.Raycast(ray, out RaycastHit hit, bounds.size.y + 100f))
                worldPosition.y = hit.point.y + 0.015f;
            else
                worldPosition.y -= 0.52f;
        }
        else
        {
            worldPosition.y -= 0.52f;
        }

        plate.transform.SetPositionAndRotation(worldPosition, Quaternion.identity);
        Vector3 parentScale = zone.transform.lossyScale;
        plate.transform.localScale = new Vector3(
            1f / Mathf.Max(0.001f, parentScale.x),
            1f / Mathf.Max(0.001f, parentScale.y),
            1f / Mathf.Max(0.001f, parentScale.z));

        BoxCollider plateCollider = plate.GetComponent<BoxCollider>();
        if (plateCollider == null)
            plateCollider = plate.AddComponent<BoxCollider>();
        plateCollider.center = new Vector3(0f, 0.085f, 0f);
        plateCollider.size = new Vector3(1.82f, 0.17f, 1.82f);
        plateCollider.isTrigger = false;

        if (plate.transform.childCount == 0)
        {
            CreateDisk(plate.transform, "Gold Ornate Rim", 0.08f, new Vector3(1.86f, 0.08f, 1.86f), gold);
            CreateDisk(plate.transform, "Carved Stone Plate", 0.17f, new Vector3(1.62f, 0.035f, 1.62f), stone);
            GameObject inset = CreateDisk(plate.transform, "Category Crystal Inset", 0.215f,
                new Vector3(1.34f, 0.02f, 1.34f), crystal);
            GameObject gem = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            gem.name = "Category Gemstone";
            gem.transform.SetParent(plate.transform, false);
            gem.transform.localPosition = new Vector3(0f, 0.30f, 0f);
            gem.transform.localScale = Vector3.one * 0.10f;
            RemoveCollider(gem);
            ConfigureRenderer(gem.GetComponent<Renderer>(), crystal);
            CreationLevel2PlacementGem categoryGem = gem.AddComponent<CreationLevel2PlacementGem>();
            categoryGem.Configure(zone.RequiredKind, gem.GetComponent<Renderer>());
        }

        SetLayerRecursively(plate, 2); // Ignore Raycast, while physical collision remains enabled.
        EditorUtility.SetDirty(plate);
    }

    private static GameObject CreateDisk(Transform parent, string name, float y, Vector3 scale, Material material)
    {
        GameObject disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disk.name = name;
        disk.transform.SetParent(parent, false);
        disk.transform.localPosition = new Vector3(0f, y, 0f);
        disk.transform.localScale = scale;
        RemoveCollider(disk);
        ConfigureRenderer(disk.GetComponent<Renderer>(), material);
        return disk;
    }

    private static void RemoveCollider(GameObject item)
    {
        Collider collider = item.GetComponent<Collider>();
        if (collider != null)
            UnityEngine.Object.DestroyImmediate(collider);
    }

    private static void ConfigureRenderer(Renderer renderer, Material material)
    {
        if (renderer == null)
            return;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static void SetLayerRecursively(GameObject item, int layer)
    {
        item.layer = layer;
        foreach (Transform child in item.transform)
            SetLayerRecursively(child.gameObject, layer);
    }

    private static void PrepareHud(GameObject[] roots)
    {
        GameObject hud = FindNamed(roots, "Creation Level 2 HUD");
        if (hud == null)
            throw new InvalidOperationException("Creation Level 2 HUD was not found.");
        Image panel = hud.GetComponent<Image>();
        if (panel != null)
            panel.enabled = false;
        Shadow shadow = hud.GetComponent<Shadow>();
        if (shadow != null)
            shadow.enabled = false;

        foreach (Transform child in hud.transform)
        {
            string objectName = child.name;
            if (objectName == "Level 2 Title" || objectName == "Level 2 Status" ||
                objectName.StartsWith("Creature Count", StringComparison.Ordinal) ||
                objectName.StartsWith("Increase ", StringComparison.Ordinal) ||
                objectName.StartsWith("Decrease ", StringComparison.Ordinal))
                child.gameObject.SetActive(false);
        }
    }

    private static void SetFixedTargetValues(GameObject[] roots)
    {
        CreationLevel2Controller controller = roots
            .SelectMany(root => root.GetComponentsInChildren<CreationLevel2Controller>(true))
            .FirstOrDefault();
        if (controller == null)
            throw new InvalidOperationException("CreationLevel2Controller was not found.");

        FieldInfo configsField = typeof(CreationLevel2Controller).GetField("creatureConfigs", BindingFlags.Instance | BindingFlags.NonPublic);
        CreationLevel2CreatureConfig[] configs = configsField?.GetValue(controller) as CreationLevel2CreatureConfig[];
        if (configs == null || configs.Length != 7)
            throw new InvalidOperationException("The controller does not contain the expected seven category configurations.");
        foreach (CreationLevel2CreatureConfig config in configs)
            if (config != null)
                config.initialTargetCount = config.kind == CreationCreatureKind.Human ? 20 : 10;
        EditorUtility.SetDirty(controller);
    }
}
#endif