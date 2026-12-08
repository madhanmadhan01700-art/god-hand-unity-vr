using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class CreationLevel2SceneBuilder
{
    private const string SourceScenePath = "Assets/Scenes/CreationLevel1.unity";
    private const string Level2ScenePath = "Assets/Scenes/CreationLevel2.unity";
    private const string GeneratedRoot = "Assets/GODHAND_Assets/CreationLevel2/Generated";
    private const string ModelFolder = GeneratedRoot + "/CreatureModels";
    private const string SeedFolder = GeneratedRoot + "/Seeds";
    private const string MaterialFolder = GeneratedRoot + "/Materials";
    private static readonly Color DeepBlue = new Color(0.035f, 0.10f, 0.20f, 0.94f);
    private static readonly Color Gold = new Color(0.78f, 0.55f, 0.20f, 1f);
    private static readonly Color CrystalBlue = new Color(0.24f, 0.78f, 0.97f, 1f);

    private sealed class AssetDefinition
    {
        public CreationCreatureKind kind;
        public string modelPath;
        public string texturePath;
        public string ormPath;
        public string emissionPath;
        public int target;
        public float seedScale;
        public Vector3 seedPosition;
        public Vector3 creaturePosition;
        public Vector3 creatureOffset;
        public Vector3 creatureScale;
        public Vector3 creatureEuler;
        public Vector3 zonePosition;
        public float zoneRadius;
        public string zoneLabel;
    }

    private sealed class HudReferences
    {
        public GameObject root;
        public TMP_Text status;
        public TMP_Text[] counts;
        public Button[] decrease;
        public Button[] increase;
        public Button menu;
    }

    [MenuItem("Tools/GOD HAND/Build Creation Level 2 Scene")]
    public static void BuildCreationLevel2()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before building Creation Level 2.");
        if (!File.Exists(SourceScenePath))
            throw new FileNotFoundException("Creation Level 1 scene not found.", SourceScenePath);
        if (File.Exists(Level2ScenePath))
            throw new IOException("CreationLevel2.unity already exists. The builder will not overwrite it.");

        SceneSetup[] currentSetup = EditorSceneManager.GetSceneManagerSetup();
        foreach (Scene scene in GetLoadedScenes())
        {
            if (scene.isDirty)
                throw new InvalidOperationException("A scene has unsaved changes. Save or discard those changes before building Level 2.");
        }

        EnsureFolders();
        AssetDefinition[] definitions = CreateDefinitions();
        ValidateAssets(definitions);
        GameObject[] creatureModels = new GameObject[definitions.Length];
        GameObject[] seedPrefabs = new GameObject[definitions.Length];
        for (int i = 0; i < definitions.Length; i++)
        {
            creatureModels[i] = CreateCreatureModelPrefab(definitions[i]);
            seedPrefabs[i] = CreateSeedPrefab(definitions[i], creatureModels[i]);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (!AssetDatabase.CopyAsset(SourceScenePath, Level2ScenePath))
            throw new IOException("Could not create CreationLevel2.unity from the Level 1 scene copy.");

        Scene level2Scene = EditorSceneManager.OpenScene(Level2ScenePath, OpenSceneMode.Additive);
        EditorSceneManager.SetActiveScene(level2Scene);
        try
        {
            BuildSceneContents(level2Scene, definitions, creatureModels, seedPrefabs);
            EditorSceneManager.MarkSceneDirty(level2Scene);
            if (!EditorSceneManager.SaveScene(level2Scene, Level2ScenePath))
                throw new IOException("Could not save CreationLevel2.unity.");

            AddLevel2ToBuildSettings();
            AssetDatabase.SaveAssets();

            foreach (Scene loaded in GetLoadedScenes().ToArray())
            {
                if (loaded != level2Scene && loaded.isLoaded)
                    EditorSceneManager.CloseScene(loaded, false);
            }
            EditorSceneManager.SetActiveScene(level2Scene);
            Debug.Log("Creation Level 2 scene, model prefabs, and seed prefabs were generated.", level2Scene.GetRootGameObjects().FirstOrDefault());
        }
        catch
        {
            if (level2Scene.IsValid() && level2Scene.isLoaded)
                EditorSceneManager.CloseScene(level2Scene, false);
            EditorSceneManager.RestoreSceneManagerSetup(currentSetup);
            throw;
        }
    }

    [MenuItem("Tools/GOD HAND/Repair Creation Level 2 HUD and Popup")]
    public static void RepairCreationLevel2HudAndPopup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before repairing the Creation Level 2 HUD.");

        Scene scene = SceneManager.GetSceneByPath(Level2ScenePath);
        bool openedHere = !scene.IsValid() || !scene.isLoaded;
        if (openedHere)
            scene = EditorSceneManager.OpenScene(Level2ScenePath, OpenSceneMode.Additive);

        GameObject hud = FindNamedObject(scene, "Creation Level 2 HUD");
        GameObject hudCanvas = FindNamedObject(scene, "Creation Level 1 HUD");
        LevelCompletionPopup popup = FindInScene<LevelCompletionPopup>(scene).FirstOrDefault();
        if (hud == null || hudCanvas == null || popup == null)
        {
            if (openedHere) EditorSceneManager.CloseScene(scene, false);
            throw new InvalidOperationException("Level 2 HUD, original world-space canvas, or completion popup is missing.");
        }

        hudCanvas.SetActive(true);
        SetNamedObjectActive(scene, "Celestial HUD Panel", false);
        SetNamedObjectActive(scene, "Creation Level 1 Objective", false);
        SetNamedObjectActive(scene, "Translucent Celestial Panel", false);
        hud.SetActive(true);
        EditorUtility.SetDirty(hudCanvas);
        EditorUtility.SetDirty(hud);
        EditorUtility.SetDirty(popup);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, Level2ScenePath))
            throw new IOException("Could not save the repaired CreationLevel2 scene.");
        if (openedHere)
        {
            EditorSceneManager.SetActiveScene(scene);
            foreach (Scene loaded in GetLoadedScenes().Where(loaded => loaded != scene).ToArray())
                EditorSceneManager.CloseScene(loaded, false);
        }

        Debug.Log("Creation Level 2 HUD and existing completion popup canvas are enabled; Level 1-only panels remain hidden.", hud);
    }

    private static void BuildSceneContents(Scene scene, AssetDefinition[] definitions,
        GameObject[] creatureModels, GameObject[] seedPrefabs)
    {
        CreationLevel1WorldBuilder sharedWorldBuilder = FindInScene<CreationLevel1WorldBuilder>(scene).FirstOrDefault();
        if (sharedWorldBuilder == null || !sharedWorldBuilder.IsConfigured)
            throw new InvalidOperationException("The copied scene does not contain the configured Level 1 world builder.");

        GameObject worldRoot = sharedWorldBuilder.gameObject;
        worldRoot.name = "GOD HAND - Creation Level 2";

        foreach (CreationLevel1Controller oldController in FindInScene<CreationLevel1Controller>(scene).ToArray())
            UnityEngine.Object.DestroyImmediate(oldController);
        foreach (CreationLevel1Token oldToken in FindInScene<CreationLevel1Token>(scene).ToArray())
            UnityEngine.Object.DestroyImmediate(oldToken.gameObject);
        foreach (CreationLevel1Socket oldSocket in FindInScene<CreationLevel1Socket>(scene).ToArray())
            UnityEngine.Object.DestroyImmediate(oldSocket.gameObject);

        // Keep the original world-space canvas alive so its existing completion popup
        // and tracked-device raycaster remain available to Level 2.
        SetNamedObjectActive(scene, "Creation Level 1 HUD", true);
        SetNamedObjectActive(scene, "Celestial HUD Panel", false);
        SetNamedObjectActive(scene, "Translucent Celestial Panel", false);

        GameObject pond = CreatePond(sharedWorldBuilder);
        Canvas canvas = FindInScene<Canvas>(scene).FirstOrDefault();
        if (canvas == null)
            throw new InvalidOperationException("The copied scene has no Canvas for the Level 2 objective HUD.");

        HudReferences hud = CreateHud(canvas);
        LevelCompletionPopup popup = FindInScene<LevelCompletionPopup>(scene).FirstOrDefault();
        if (popup == null)
            throw new InvalidOperationException("The copied scene has no existing GOD HAND completion popup.");

        CreationLevel2Controller controller = worldRoot.GetComponent<CreationLevel2Controller>();
        if (controller == null) controller = worldRoot.AddComponent<CreationLevel2Controller>();

        CreationLevel2CreatureConfig[] configs = new CreationLevel2CreatureConfig[definitions.Length];
        for (int i = 0; i < definitions.Length; i++)
        {
            AssetDefinition def = definitions[i];
            CreationLevel2Socket zone = CreatePlacementZone(worldRoot.transform, def, controller, pond);
            configs[i] = new CreationLevel2CreatureConfig
            {
                kind = def.kind,
                seedPrefab = seedPrefabs[i],
                creaturePrefab = creatureModels[i],
                placementZone = zone,
                initialTargetCount = def.target,
                seedRackLocalPosition = def.seedPosition,
                creatureSpawnLocalPosition = def.creaturePosition,
                creatureSpawnOffset = def.creatureOffset,
                creatureScale = def.creatureScale,
                creatureEulerAngles = def.creatureEuler
            };
        }

        controller.Configure(configs, hud.status, hud.counts, hud.decrease, hud.increase,
            hud.menu, popup, "CreationLevel3");
        AddHudToCompletionPopup(popup, hud.root);
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(popup);
        EditorUtility.SetDirty(sharedWorldBuilder);
    }

    private static AssetDefinition[] CreateDefinitions()
    {
        return new[]
        {
            new AssetDefinition
            {
                kind = CreationCreatureKind.Human,
                modelPath = "Assets/GODHAND_Assets/CreationLevel2/Blocky-Characters-FREE-Sample-8-CC0-v1.4.3/Blocky-Characters-FREE-Sample-8/Unity/blocky_03_knight.fbx",
                texturePath = "Assets/GODHAND_Assets/CreationLevel2/Blocky-Characters-FREE-Sample-8-CC0-v1.4.3/Blocky-Characters-FREE-Sample-8/Unity/blocky_palette.png",
                emissionPath = "Assets/GODHAND_Assets/CreationLevel2/Blocky-Characters-FREE-Sample-8-CC0-v1.4.3/Blocky-Characters-FREE-Sample-8/Unity/blocky_palette_emissive.png",
                target = 2, seedScale = 0.36f, seedPosition = new Vector3(-3.0f, 0.85f, 1.2f),
                creaturePosition = new Vector3(-1.2f, 0f, 8.2f), creatureOffset = new Vector3(1.2f, 0f, 0f),
                creatureScale = Vector3.one * 0.84f, zonePosition = new Vector3(-6.3f, 0.55f, 5.6f),
                zoneRadius = 0.85f, zoneLabel = "HUMAN SETTLEMENT"
            },
            new AssetDefinition
            {
                kind = CreationCreatureKind.Dog,
                modelPath = "Assets/GODHAND_Assets/CreationLevel2/LowPolyDog-By-Samuel-Gjekic/unrigged/lowpoly_dog/fbx/lowpoly_dog_by_samuel_gjekic.fbx",
                texturePath = "Assets/GODHAND_Assets/CreationLevel2/LowPolyDog-By-Samuel-Gjekic/unrigged/lowpoly_dog/fbx/lowpoly_dog_by_samuel_gjekic.png",
                target = 1, seedScale = 0.58f, seedPosition = new Vector3(-2.0f, 0.85f, 1.2f),
                creaturePosition = new Vector3(1.8f, 0f, 8.3f), creatureOffset = new Vector3(0.8f, 0f, 0f),
                creatureScale = Vector3.one * 0.56f, zonePosition = new Vector3(-4.2f, 0.55f, 5.6f),
                zoneRadius = 0.85f, zoneLabel = "DOGS • NEAR SETTLEMENT"
            },
            new AssetDefinition
            {
                kind = CreationCreatureKind.Cat,
                modelPath = "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/FBX/animal_cat.fbx",
                texturePath = "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/Textures/animal_cat_albedo.png",
                ormPath = "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/Textures/animal_cat_orm.png",
                target = 1, seedScale = 0.58f, seedPosition = new Vector3(-1.0f, 0.85f, 1.2f),
                creaturePosition = new Vector3(3.7f, 0f, 8.3f), creatureOffset = new Vector3(0.8f, 0f, 0f),
                creatureScale = Vector3.one * 0.52f, zonePosition = new Vector3(-2.1f, 0.55f, 5.6f),
                zoneRadius = 0.85f, zoneLabel = "CATS • NEAR SETTLEMENT"
            },
            new AssetDefinition
            {
                kind = CreationCreatureKind.Cow,
                modelPath = "Assets/GODHAND_Assets/CreationLevel2/Low_Poly_Farm_Animals_v1.0/Low_Poly_Farm_Animals_v1.0/FBX/cow.fbx",
                target = 1, seedScale = 0.38f, seedPosition = new Vector3(0f, 0.85f, 1.2f),
                creaturePosition = new Vector3(-7.0f, 0f, 16.8f), creatureOffset = new Vector3(1.5f, 0f, 0f),
                creatureScale = Vector3.one * 0.55f, zonePosition = new Vector3(0.0f, 0.55f, 5.6f),
                zoneRadius = 0.85f, zoneLabel = "COWS • GRASSLAND"
            },
            new AssetDefinition
            {
                kind = CreationCreatureKind.Goat,
                modelPath = "Assets/GODHAND_Assets/CreationLevel2/Low_Poly_Farm_Animals_v1.0/Low_Poly_Farm_Animals_v1.0/FBX/goat.fbx",
                target = 1, seedScale = 0.46f, seedPosition = new Vector3(1.0f, 0.85f, 1.2f),
                creaturePosition = new Vector3(-4.8f, 0f, 20.2f), creatureOffset = new Vector3(1.2f, 0f, 0f),
                creatureScale = Vector3.one * 0.65f, zonePosition = new Vector3(2.1f, 0.55f, 5.6f),
                zoneRadius = 0.85f, zoneLabel = "GOATS • GRASSLAND"
            },
            new AssetDefinition
            {
                kind = CreationCreatureKind.Bird,
                modelPath = "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/FBX/animal_owl.fbx",
                texturePath = "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/Textures/animal_owl_albedo.png",
                ormPath = "Assets/GODHAND_Assets/CreationLevel2/Cute-Pets-Wildlife-FREE-Sample-CC0/Textures/animal_owl_orm.png",
                target = 1, seedScale = 0.5f, seedPosition = new Vector3(2.0f, 0.85f, 1.2f),
                creaturePosition = new Vector3(-7.5f, 1.0f, 5.0f), creatureOffset = new Vector3(0.8f, 0f, 0f),
                creatureScale = Vector3.one * 0.58f, zonePosition = new Vector3(4.2f, 0.55f, 5.6f),
                zoneRadius = 0.85f, zoneLabel = "BIRDS • FOREST EDGE"
            },
            new AssetDefinition
            {
                kind = CreationCreatureKind.Fish,
                modelPath = "Assets/GODHAND_Assets/CreationLevel2/Free-Fish-Sampler/Free Fish Sampler/Models/Fish_Goldfish.fbx",
                texturePath = "Assets/GODHAND_Assets/CreationLevel2/Free-Fish-Sampler/Free Fish Sampler/Textures/Tex_Goldfish.png",
                target = 2, seedScale = 0.48f, seedPosition = new Vector3(3.0f, 0.85f, 1.2f),
                creaturePosition = new Vector3(6.0f, 0.14f, 18.0f), creatureOffset = new Vector3(0.75f, 0f, 0.9f),
                creatureScale = Vector3.one * 0.28f, creatureEuler = new Vector3(0f, 180f, 0f),
                zonePosition = new Vector3(6.3f, 0.55f, 5.6f), zoneRadius = 0.85f, zoneLabel = "FISH • POND"
            }
        };
    }

    private static void ValidateAssets(AssetDefinition[] definitions)
    {
        List<string> missing = new List<string>();
        foreach (AssetDefinition definition in definitions)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(definition.modelPath) == null)
                missing.Add(definition.kind + " model " + definition.modelPath);
            if (!string.IsNullOrEmpty(definition.texturePath) && AssetDatabase.LoadAssetAtPath<Texture2D>(definition.texturePath) == null)
                missing.Add(definition.kind + " texture " + definition.texturePath);
            if (!string.IsNullOrEmpty(definition.ormPath) && AssetDatabase.LoadAssetAtPath<Texture2D>(definition.ormPath) == null)
                missing.Add(definition.kind + " material map " + definition.ormPath);
            if (!string.IsNullOrEmpty(definition.emissionPath) && AssetDatabase.LoadAssetAtPath<Texture2D>(definition.emissionPath) == null)
                missing.Add(definition.kind + " emissive map " + definition.emissionPath);
        }
        if (missing.Count > 0)
            throw new FileNotFoundException("Level 2 asset references are missing:\n" + string.Join("\n", missing));
    }

    private static GameObject CreateCreatureModelPrefab(AssetDefinition definition)
    {
        string path = ModelFolder + "/" + definition.kind + "Creature.prefab";
        if (File.Exists(path))
            throw new IOException("Generated model prefab already exists: " + path);

        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(definition.modelPath);
        GameObject root = new GameObject(definition.kind + " Creature Model");
        GameObject imported = PrefabUtility.InstantiatePrefab(source) as GameObject;
        if (imported == null)
        {
            UnityEngine.Object.DestroyImmediate(root);
            throw new InvalidOperationException("Could not instantiate imported model " + definition.modelPath);
        }

        imported.name = source.name;
        imported.transform.SetParent(root.transform, false);
        if (PrefabUtility.IsPartOfPrefabInstance(imported))
            PrefabUtility.UnpackPrefabInstance(imported, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        Texture2D baseTexture = string.IsNullOrEmpty(definition.texturePath)
            ? null
            : AssetDatabase.LoadAssetAtPath<Texture2D>(definition.texturePath);
        Texture2D emissionTexture = string.IsNullOrEmpty(definition.emissionPath)
            ? null
            : AssetDatabase.LoadAssetAtPath<Texture2D>(definition.emissionPath);
        if (baseTexture != null)
            AssignGeneratedMaterials(imported, definition.kind, definition.modelPath, baseTexture, emissionTexture);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        if (prefab == null)
            throw new IOException("Could not save creature model prefab: " + path);
        return prefab;
    }

    private static void AssignGeneratedMaterials(GameObject model, CreationCreatureKind kind, string modelPath,
        Texture2D baseTexture, Texture2D emissionTexture)
    {
        Material[] importedMaterials = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>().ToArray();
        Dictionary<Material, Material> clones = new Dictionary<Material, Material>();
        Material fallbackMaterial = null;
        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material original = materials[i];
                if (original == null && importedMaterials.Length > 0)
                    original = importedMaterials[Mathf.Min(i, importedMaterials.Length - 1)];
                if (original == null)
                {
                    if (fallbackMaterial == null)
                        fallbackMaterial = CreateFallbackMaterial(kind, baseTexture);
                    original = fallbackMaterial;
                }

                if (!clones.TryGetValue(original, out Material copy))
                {
                    string path = MaterialFolder + "/" + kind + "_" + Sanitize(original.name) + ".mat";
                    if (File.Exists(path))
                        throw new IOException("Generated material already exists: " + path);
                    copy = new Material(original);
                    copy.name = kind + " " + original.name;
                    copy.mainTexture = baseTexture;
                    if (emissionTexture != null && copy.HasProperty("_EmissionMap"))
                    {
                        copy.SetTexture("_EmissionMap", emissionTexture);
                        copy.EnableKeyword("_EMISSION");
                    }
                    AssetDatabase.CreateAsset(copy, path);
                    clones.Add(original, copy);
                }
                materials[i] = copy;
            }
            renderer.sharedMaterials = materials;
            EditorUtility.SetDirty(renderer);
        }
    }

    private static Material CreateFallbackMaterial(CreationCreatureKind kind, Texture2D texture)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (shader == null)
            throw new InvalidOperationException("No compatible Lit shader is available for the imported creature materials.");
        string path = MaterialFolder + "/" + kind + "_ImportedTexture.mat";
        if (File.Exists(path))
            throw new IOException("Generated material already exists: " + path);
        Material fallback = new Material(shader) { name = kind + " Imported Texture" };
        fallback.mainTexture = texture;
        AssetDatabase.CreateAsset(fallback, path);
        return fallback;
    }

    private static GameObject CreateSeedPrefab(AssetDefinition definition, GameObject modelPrefab)
    {
        string path = SeedFolder + "/" + definition.kind + "CreationSeed.prefab";
        if (File.Exists(path))
            throw new IOException("Generated seed prefab already exists: " + path);

        GameObject root = new GameObject(definition.kind + " Creation Seed",
            typeof(Rigidbody), typeof(SphereCollider), typeof(XRGrabInteractable), typeof(CreationLevel2Token));
        Rigidbody body = root.GetComponent<Rigidbody>();
        body.mass = 0.55f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        SphereCollider collider = root.GetComponent<SphereCollider>();
        collider.radius = 0.42f;
        XRGrabInteractable grab = root.GetComponent<XRGrabInteractable>();
        grab.throwOnDetach = false;

        GameObject visual = PrefabUtility.InstantiatePrefab(modelPrefab) as GameObject;
        if (visual == null)
        {
            UnityEngine.Object.DestroyImmediate(root);
            throw new InvalidOperationException("Could not instantiate the model for " + definition.kind + " seed.");
        }
        visual.name = definition.kind + " Seed Model";
        visual.transform.SetParent(root.transform, false);
        visual.transform.localScale = Vector3.one * definition.seedScale;
        root.GetComponent<CreationLevel2Token>().ConfigurePrefab(definition.kind, visual);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        if (prefab == null)
            throw new IOException("Could not save seed prefab: " + path);
        return prefab;
    }

    private static void EnsureFolders()
    {
        EnsureAssetFolder("Assets/GODHAND_Assets/CreationLevel2", "Generated");
        EnsureAssetFolder(GeneratedRoot, "CreatureModels");
        EnsureAssetFolder(GeneratedRoot, "Seeds");
        EnsureAssetFolder(GeneratedRoot, "Materials");
    }

    private static void EnsureAssetFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(parent, child);
    }

    private static GameObject CreatePond(CreationLevel1WorldBuilder worldBuilder)
    {
        SerializedObject serialized = new SerializedObject(worldBuilder);
        Material water = GetOrCreateTranslucentPondWaterMaterial();
        Material bank = serialized.FindProperty("pineLightMaterial").objectReferenceValue as Material;
        GameObject pondRoot = new GameObject("Level 2 Pond • Fish Habitat");
        pondRoot.transform.SetParent(worldBuilder.transform, false);
        pondRoot.transform.localPosition = new Vector3(6f, 0f, 18f);

        GameObject shore = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shore.name = "Pond Meadow Bank";
        shore.transform.SetParent(pondRoot.transform, false);
        shore.transform.localPosition = new Vector3(0f, 0.015f, 0f);
        shore.transform.localScale = new Vector3(3.75f, 0.035f, 4.75f);
        ApplyMaterial(shore, bank);
        RemoveCollider(shore);

        GameObject waterSurface = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        waterSurface.name = "Pond Water Surface";
        waterSurface.transform.SetParent(pondRoot.transform, false);
        waterSurface.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        waterSurface.transform.localScale = new Vector3(3.2f, 0.13f, 4.2f);
        ApplyMaterial(waterSurface, water);
        RemoveCollider(waterSurface);

        return pondRoot;
    }

    private static CreationLevel2Socket CreatePlacementZone(Transform parent, AssetDefinition definition,
        CreationLevel2Controller controller, GameObject pond)
    {
        GameObject zoneObject = new GameObject(definition.kind + " Placement Zone", typeof(SphereCollider), typeof(CreationLevel2Socket));
        zoneObject.transform.SetParent(parent, false);
        zoneObject.transform.localPosition = definition.zonePosition;
        SphereCollider trigger = zoneObject.GetComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = definition.zoneRadius;
        CreationLevel2Socket socket = zoneObject.GetComponent<CreationLevel2Socket>();
        socket.Configure(definition.kind, controller);

        GameObject plinth = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        plinth.name = "Gold Placement Seal";
        plinth.transform.SetParent(zoneObject.transform, false);
        plinth.transform.localPosition = new Vector3(0f, -0.43f, 0f);
        plinth.transform.localScale = new Vector3(1.35f, 0.05f, 1.35f);
        RemoveCollider(plinth);
        ApplyMaterial(plinth, GetZoneMaterial("Level2_ZoneGold", Gold));
        GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        crystal.name = "Blue Crystal Marker";
        crystal.transform.SetParent(zoneObject.transform, false);
        crystal.transform.localPosition = new Vector3(0f, -0.27f, 0f);
        crystal.transform.localScale = Vector3.one * 0.16f;
        RemoveCollider(crystal);
        ApplyMaterial(crystal, GetZoneMaterial("Level2_ZoneCrystal", CrystalBlue));

        CreateWorldLabel(zoneObject.transform, definition.zoneLabel);
        return socket;
    }

    [MenuItem("Tools/GOD HAND/Align Level 2 Zones Row and Fix Pond Visibility")]
    public static void ApplyZoneRowAndPondVisibilityUpdate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before updating CreationLevel2.");

        Scene scene = SceneManager.GetSceneByPath(Level2ScenePath);
        bool openedHere = !scene.IsValid() || !scene.isLoaded;
        if (openedHere)
            scene = EditorSceneManager.OpenScene(Level2ScenePath, OpenSceneMode.Additive);

        try
        {
            GameObject worldRoot = FindNamedObject(scene, "GOD HAND - Creation Level 2");
            if (worldRoot == null)
                throw new InvalidOperationException("GOD HAND - Creation Level 2 root not found.");

            // Align all 7 placement zones in one clean, straight horizontal row (matching seed order -6.30 to +6.30 at Z=5.60).
            CreationLevel2Socket[] sockets = FindInScene<CreationLevel2Socket>(scene);
            GameObject templatePlate = null;
            foreach (CreationLevel2Socket s in sockets)
            {
                Transform pt = s.transform.Find("Physical Placement Plate");
                if (pt != null && pt.GetComponentInChildren<Renderer>(true) != null)
                {
                    templatePlate = pt.gameObject;
                    break;
                }
            }

            CreationCreatureKind[] order =
            {
                CreationCreatureKind.Human, CreationCreatureKind.Dog, CreationCreatureKind.Cat,
                CreationCreatureKind.Cow, CreationCreatureKind.Goat, CreationCreatureKind.Bird,
                CreationCreatureKind.Fish
            };

            for (int i = 0; i < order.Length; i++)
            {
                CreationCreatureKind kind = order[i];
                CreationLevel2Socket socket = sockets.FirstOrDefault(s => s != null && s.RequiredKind == kind);
                if (socket == null) continue;

                Vector3 rowPos = new Vector3(-6.30f + i * 2.10f, 0.55f, 5.60f);
                socket.transform.SetParent(worldRoot.transform, false);
                socket.transform.localPosition = rowPos;
                socket.transform.localRotation = Quaternion.identity;
                SphereCollider trig = socket.GetComponent<SphereCollider>();
                if (trig != null) trig.radius = 0.85f;

                Transform existingPlate = socket.transform.Find("Physical Placement Plate");
                if (existingPlate == null && templatePlate != null)
                {
                    GameObject clonedPlate = UnityEngine.Object.Instantiate(templatePlate, socket.transform, false);
                    clonedPlate.name = "Physical Placement Plate";
                    clonedPlate.transform.localPosition = new Vector3(0f, -0.52f, 0f);
                    clonedPlate.transform.localRotation = Quaternion.identity;
                }
                else if (existingPlate != null && existingPlate.GetComponentInChildren<Renderer>(true) == null && templatePlate != null)
                {
                    UnityEngine.Object.DestroyImmediate(existingPlate.gameObject);
                    GameObject clonedPlate = UnityEngine.Object.Instantiate(templatePlate, socket.transform, false);
                    clonedPlate.name = "Physical Placement Plate";
                    clonedPlate.transform.localPosition = new Vector3(0f, -0.52f, 0f);
                    clonedPlate.transform.localRotation = Quaternion.identity;
                }
                EditorUtility.SetDirty(socket);
            }

            // Make Pond Water Surface translucent and deep enough (0.03..0.29m) so placed Fish remain clearly visible inside water.
            GameObject pondWater = FindNamedObject(scene, "Pond Water Surface");
            if (pondWater != null)
            {
                pondWater.transform.localPosition = new Vector3(0f, 0.16f, 0f);
                pondWater.transform.localScale = new Vector3(3.2f, 0.13f, 4.2f);
                Material pondMat = GetOrCreateTranslucentPondWaterMaterial();
                Renderer r = pondWater.GetComponent<Renderer>();
                if (r != null && pondMat != null)
                {
                    r.sharedMaterial = pondMat;
                    EditorUtility.SetDirty(r);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, Level2ScenePath))
                throw new IOException("Failed to save CreationLevel2.unity.");

            Debug.Log("Aligned all 7 Level 2 placement zones in a straight horizontal row and configured translucent pond water.");
        }
        finally
        {
            if (openedHere && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, false);
        }
    }

    private static Material GetOrCreateTranslucentPondWaterMaterial()
    {
        EnsureFolders();
        string path = MaterialFolder + "/Level2_PondWater.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (mat == null)
        {
            mat = new Material(shader) { name = "Level2_PondWater" };
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.color = new Color(0.14f, 0.68f, 0.88f, 0.42f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.14f, 0.68f, 0.88f, 0.42f));
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static HudReferences CreateHud(Canvas canvas)
    {
        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            font = FindInScene<TMP_Text>(canvas.gameObject.scene).Select(text => text.font).FirstOrDefault(candidate => candidate != null);
        }
        if (font == null)
            throw new InvalidOperationException("Could not find a TextMeshPro font asset for the Level 2 HUD.");

        GameObject panel = new GameObject("Creation Level 2 HUD", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Outline));
        panel.transform.SetParent(canvas.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(1f, 0.5f);
        panelRect.pivot = new Vector2(1f, 0.5f);
        panelRect.sizeDelta = new Vector2(430f, 650f);
        panelRect.anchoredPosition = new Vector2(-28f, 0f);
        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = DeepBlue;
        panelImage.raycastTarget = false;
        Outline outline = panel.GetComponent<Outline>();
        outline.effectColor = Gold;
        outline.effectDistance = new Vector2(2f, 2f);

        CreateUiText(panel.transform, font, "Level 2 Title", "BRING LIFE TO THE WORLD", new Vector2(16f, -16f), new Vector2(398f, 62f), 23f, TextAlignmentOptions.Center, Color.white);
        TMP_Text status = CreateUiText(panel.transform, font, "Level 2 Status", "Place each creature seed in its matching zone.", new Vector2(18f, -562f), new Vector2(394f, 32f), 14f, TextAlignmentOptions.Center, new Color(0.74f, 0.89f, 1f));

        TMP_Text[] counts = new TMP_Text[7];
        Button[] decreases = new Button[7];
        Button[] increases = new Button[7];
        for (int i = 0; i < 7; i++)
        {
            float y = -95f - i * 58f;
            counts[i] = CreateUiText(panel.transform, font, "Creature Count " + i,
                ((CreationCreatureKind)i).ToString().ToUpperInvariant() + "  0/1",
                new Vector2(18f, y), new Vector2(270f, 48f), 19f, TextAlignmentOptions.Left, Color.white);
            decreases[i] = CreateUiButton(panel.transform, font, "Decrease " + ((CreationCreatureKind)i), "−", new Vector2(304f, y + 3f));
            increases[i] = CreateUiButton(panel.transform, font, "Increase " + ((CreationCreatureKind)i), "+", new Vector2(358f, y + 3f));
        }

        Button menu = CreateUiButton(panel.transform, font, "Level 2 Return To Menu", "MENU", new Vector2(128f, -604f), new Vector2(174f, 42f));
        return new HudReferences { root = panel, status = status, counts = counts, decrease = decreases, increase = increases, menu = menu };
    }

    private static TMP_Text CreateUiText(Transform parent, TMP_FontAsset font, string name, string content,
        Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions alignment, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = content;
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateUiButton(Transform parent, TMP_FontAsset font, string name, string label,
        Vector2 position, Vector2 size = default)
    {
        if (size == default) size = new Vector2(44f, 42f);
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.12f, 0.25f, 0.39f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.74f, 0.93f, 1f);
        colors.pressedColor = new Color(0.37f, 0.73f, 0.91f);
        colors.selectedColor = new Color(0.74f, 0.93f, 1f);
        colors.fadeDuration = 0.12f;
        button.colors = colors;
        CreateUiText(buttonObject.transform, font, "Label", label, Vector2.zero, size, 17f, TextAlignmentOptions.Center, Gold);
        return button;
    }

    private static void AddHudToCompletionPopup(LevelCompletionPopup popup, GameObject hud)
    {
        SerializedObject serialized = new SerializedObject(popup);
        SerializedProperty roots = serialized.FindProperty("gameplayHudRoots");
        List<GameObject> objects = new List<GameObject>();
        for (int i = 0; i < roots.arraySize; i++)
        {
            GameObject existing = roots.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
            if (existing != null && !objects.Contains(existing)) objects.Add(existing);
        }
        if (!objects.Contains(hud)) objects.Add(hud);
        roots.arraySize = objects.Count;
        for (int i = 0; i < objects.Count; i++)
            roots.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AddLevel2ToBuildSettings()
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(scene => scene.path == Level2ScenePath))
            scenes.Add(new EditorBuildSettingsScene(Level2ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static List<Scene> GetLoadedScenes()
    {
        List<Scene> result = new List<Scene>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.IsValid() && scene.isLoaded) result.Add(scene);
        }
        return result;
    }

    private static T[] FindInScene<T>(Scene scene) where T : Component
    {
        List<T> found = new List<T>();
        foreach (GameObject root in scene.GetRootGameObjects())
            found.AddRange(root.GetComponentsInChildren<T>(true));
        return found.ToArray();
    }

    private static GameObject FindNamedObject(Scene scene, string objectName)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform found = FindTransform(root.transform, objectName);
            if (found != null) return found.gameObject;
        }
        return null;
    }

    private static Transform FindTransform(Transform root, string target)
    {
        if (root.name == target) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindTransform(root.GetChild(i), target);
            if (found != null) return found;
        }
        return null;
    }

    private static void SetNamedObjectActive(Scene scene, string objectName, bool active)
    {
        GameObject found = FindNamedObject(scene, objectName);
        if (found != null) found.SetActive(active);
    }

    private static void CreateWorldLabel(Transform parent, string label)
    {
        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null) return;
        GameObject labelObject = new GameObject("Zone Label", typeof(RectTransform), typeof(TextMeshPro));
        labelObject.transform.SetParent(parent, false);
        labelObject.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        labelObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        labelObject.transform.localScale = Vector3.one * 0.2f;
        TextMeshPro text = labelObject.GetComponent<TextMeshPro>();
        text.font = font;
        text.text = label;
        text.fontSize = 3f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
    }

    private static void ApplyMaterial(GameObject target, Material material)
    {
        Renderer renderer = target.GetComponent<Renderer>();
        if (renderer != null && material != null) renderer.sharedMaterial = material;
    }

    private static Material GetZoneMaterial(string assetName, Color color)
    {
        string path = MaterialFolder + "/" + assetName + ".mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (shader == null) throw new InvalidOperationException("No compatible shader is available for Level 2 placement markers.");
        Material material = new Material(shader) { name = assetName, color = color };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static void RemoveCollider(GameObject target)
    {
        Collider collider = target.GetComponent<Collider>();
        if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
    }

    private static string Sanitize(string value)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
            value = value.Replace(invalid, '_');
        return value.Replace(' ', '_');
    }
}
