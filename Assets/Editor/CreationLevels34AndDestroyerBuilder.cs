#if UNITY_EDITOR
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

public static class CreationLevels34AndDestroyerBuilder
{
    private const string TemplateScenePath = "Assets/Scenes/CreationLevel2.unity";
    private const string MenuScenePath = "Assets/god hand.unity";
    private const string GeneratedFolder = "Assets/GODHAND_Assets/CreationLevel3_4";
    private const string PrefabFolder = GeneratedFolder + "/Prefabs";
    private const string SeedFolder = GeneratedFolder + "/Seeds";
    private const string MaterialFolder = GeneratedFolder + "/Materials";

    [MenuItem("Tools/GOD HAND/Build Creation Levels 3-4 and Destroyer Mode")]
    public static void BuildAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before building scenes.");

        EnsureFolders();

        Material stone = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/IslandStone.mat", new Color(0.55f, 0.56f, 0.6f));
        Material wood = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/Bark.mat", new Color(0.45f, 0.28f, 0.16f));
        Material gold = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/Gold.mat", new Color(0.85f, 0.65f, 0.2f));
        Material crystal = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/BlueCrystal.mat", new Color(0.24f, 0.78f, 0.97f));
        Material water = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/Water.mat", new Color(0.14f, 0.56f, 0.85f));
        Material roofMat = GetOrCreateColorMat("RoofRed", new Color(0.72f, 0.24f, 0.18f));
        Material roadMat = GetOrCreateColorMat("RoadSlate", new Color(0.24f, 0.26f, 0.30f));
        Material carMat = GetOrCreateColorMat("CarAzure", new Color(0.18f, 0.55f, 0.88f));
        Material truckMat = GetOrCreateColorMat("TruckAmber", new Color(0.88f, 0.56f, 0.14f));
        Material trainMat = GetOrCreateColorMat("TrainCrimson", new Color(0.68f, 0.16f, 0.18f));
        Material planeMat = GetOrCreateColorMat("PlaneWhite", new Color(0.92f, 0.94f, 0.97f));
        Material buildingMat = GetOrCreateColorMat("TownWallCream", new Color(0.84f, 0.80f, 0.72f));
        Material fireMat = GetOrCreateColorMat("DestroyerFire", new Color(0.96f, 0.34f, 0.08f));
        Material laserRedMat = GetOrCreateColorMat("LaserRed", new Color(0.92f, 0.10f, 0.10f));

        // Level 3 prefabs & seeds (kept for Level 4 & Destroyer shared prefabs; Level 3 uses dedicated multi-district layout below)
        GameObject[] l3Models =
        {
            BuildHouseClusterPrefab(stone, roofMat, wood),
            BuildRoadNetworkPrefab(roadMat, gold),
            null, // Retain Bridge enum index for save compatibility; no bridge content is generated.
            BuildIndustryPrefab(stone, roofMat, wood, gold),
            BuildBuildingClusterPrefab(buildingMat, roofMat, crystal, stone)
        };
        GameObject[] l3Seeds = new GameObject[l3Models.Length];
        for (int i = 0; i < l3Models.Length; i++)
        {
            float scale = i == 1 || i == 2 ? 0.14f : 0.23f;
            if (l3Models[i] != null)
                l3Seeds[i] = BuildObjectSeedPrefab(((CreationLevel3ElementKind)i).ToString(), i, l3Models[i], scale);
        }

        BuildLevel3DistrictAssets(stone, roofMat, wood, roadMat, gold, crystal, buildingMat,
            out GameObject[] l3DistrictModels, out GameObject[] l3DistrictSeeds);

        // Level 4 vehicle & transport infrastructure prefabs & seeds
        GameObject[] l4Models =
        {
            BuildCarPrefab(carMat, roadMat, gold),
            BuildTruckPrefab(truckMat, stone, roadMat),
            BuildTrainPrefab(trainMat, gold, roadMat),
            BuildBoatPrefab(wood, planeMat),
            BuildPlanePrefab(planeMat, crystal, trainMat)
        };
        GameObject railwayInfra = BuildRailwayTrackStationPrefab(wood, stone, roofMat, roadMat);
        GameObject portInfra = BuildHarborPortPrefab(wood, stone, roofMat);
        GameObject airportInfra = BuildAirportRunwayPrefab(roadMat, planeMat, crystal);

        GameObject[] l4Seeds = new GameObject[l4Models.Length];
        for (int i = 0; i < l4Models.Length; i++)
        {
            float scale = (i == 2 || i == 4) ? 0.20f : 0.40f;
            l4Seeds[i] = BuildObjectSeedPrefab(((CreationLevel4VehicleKind)i).ToString(), i, l4Models[i], scale);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Build Scenes
        BuildCreationLevel3Scene(l3DistrictModels, l3DistrictSeeds, gold, stone, crystal);
        BuildCreationLevel4Scene(l4Models, l4Seeds, l3Models, railwayInfra, portInfra, airportInfra, gold, stone, crystal);

        GameObject[] destroyPrefabs = { l3Models[0], l3Models[4], l3Models[3], l4Models[0], l4Models[1] };
        GameObject roadNetwork = l3Models[1];
        BuildDestroyerScene(DestroyerPowerKind.Flood, "Assets/Scenes/DestroyerLevel1.unity", "DestroyerLevel2",
            destroyPrefabs, roadNetwork, water, stone, gold, wood, roadMat, fireMat, laserRedMat);
        BuildDestroyerScene(DestroyerPowerKind.Bomb, "Assets/Scenes/DestroyerLevel2.unity", "DestroyerLevel3",
            destroyPrefabs, roadNetwork, fireMat, stone, gold, wood, roadMat, fireMat, laserRedMat);
        BuildDestroyerScene(DestroyerPowerKind.Laser, "Assets/Scenes/DestroyerLevel3.unity", "DestroyerLevel4",
            destroyPrefabs, roadNetwork, laserRedMat, stone, gold, wood, roadMat, fireMat, laserRedMat);
        BuildDestroyerScene(DestroyerPowerKind.Meteorite, "Assets/Scenes/DestroyerLevel4.unity", string.Empty,
            destroyPrefabs, roadNetwork, fireMat, stone, gold, wood, roadMat, fireMat, laserRedMat);

        UpdateMenuSceneButtons();
        UpdateBuildSettings();
        AssetDatabase.SaveAssets();
        Debug.Log("GOD HAND Creation Levels 3-4 and Destroyer Mode Levels 1-4 built and registered.");
    }

    [MenuItem("Tools/GOD HAND/Rebuild Creation Level 3 Only")]
    public static void BuildCreationLevel3Only()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before building scenes.");

        EnsureFolders();

        Material stone = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/IslandStone.mat", new Color(0.55f, 0.56f, 0.6f));
        Material wood = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/Bark.mat", new Color(0.45f, 0.28f, 0.16f));
        Material gold = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/Gold.mat", new Color(0.85f, 0.65f, 0.2f));
        Material crystal = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/BlueCrystal.mat", new Color(0.24f, 0.78f, 0.97f));
        Material roofMat = GetOrCreateColorMat("RoofRed", new Color(0.72f, 0.24f, 0.18f));
        Material roadMat = GetOrCreateColorMat("RoadSlate", new Color(0.24f, 0.26f, 0.30f));
        Material buildingMat = GetOrCreateColorMat("TownWallCream", new Color(0.84f, 0.80f, 0.72f));

        BuildLevel3DistrictAssets(stone, roofMat, wood, roadMat, gold, crystal, buildingMat,
            out GameObject[] l3DistrictModels, out GameObject[] l3DistrictSeeds);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        BuildCreationLevel3Scene(l3DistrictModels, l3DistrictSeeds, gold, stone, crystal);
        UpdateBuildSettings();
        AssetDatabase.SaveAssets();
        Debug.Log("GOD HAND Creation Level 3 multi-district layout rebuilt cleanly.");
    }

    private static void BuildLevel3DistrictAssets(
        Material stone, Material roofMat, Material wood, Material roadMat, Material gold, Material crystal, Material buildingMat,
        out GameObject[] l3DistrictModels, out GameObject[] l3DistrictSeeds)
    {
        l3DistrictModels = new[]
        {
            BuildLevel3HouseDistrictPrefab(stone, roofMat, wood, buildingMat),
            BuildLevel3RoadNetworkPrefab(roadMat, gold),
            null, // Keep enum/save index stable while removing the River Bridge gameplay object.
            BuildLevel3IndustryDistrictPrefab(stone, roofMat, wood, gold),
            BuildLevel3BuildingDistrictPrefab(buildingMat, roofMat, crystal, stone)
        };

        l3DistrictSeeds = new GameObject[l3DistrictModels.Length];
        for (int i = 0; i < l3DistrictModels.Length; i++)
        {
            CreationLevel3ElementKind kind = (CreationLevel3ElementKind)i;
            if (l3DistrictModels[i] != null)
                l3DistrictSeeds[i] = BuildLevel3CenteredSeedPrefab("Level3_" + kind, i, kind,
                    stone, roofMat, wood, roadMat, gold, crystal, buildingMat);
        }
    }

    [MenuItem("Tools/GOD HAND/Rebuild Level 4 Railway Asset Only")]
    public static void RebuildLevel4RailwayAssetOnly()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before rebuilding Level 4 railway asset.");
        EnsureFolders();
        Material wood = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/Bark.mat", new Color(0.45f, 0.28f, 0.16f));
        Material stone = LoadMat("Assets/GOD_HAND/CreationLevel1/Materials/IslandStone.mat", new Color(0.55f, 0.56f, 0.6f));
        Material roof = GetOrCreateColorMat("RoofRed", new Color(0.72f, 0.24f, 0.18f));
        Material road = GetOrCreateColorMat("RoadSlate", new Color(0.24f, 0.26f, 0.30f));
        BuildRailwayTrackStationPrefab(wood, stone, roof, road);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("GOD HAND Level 4 railway loop asset rebuilt outside the mountain and river area.");
    }

    [MenuItem("Tools/GOD HAND/Build Quest 2 APK (Safe V2)")]
    public static void BuildQuest2ApkSafe()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before building APK.");

        string buildsDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds");
        Directory.CreateDirectory(buildsDir);
        string apkPath = Path.Combine(buildsDir, "GOD_HAND_Quest2_v2.apk");

        string[] scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled && File.Exists(s.path))
            .Select(s => s.path)
            .ToArray();

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = apkPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        });

        Debug.Log($"Quest 2 APK build finished: result={report.summary.result}, errors={report.summary.totalErrors}, size={report.summary.totalSize} bytes, path={apkPath}");
    }

    private static void BuildCreationLevel3Scene(GameObject[] models, GameObject[] seeds,
        Material gold, Material stone, Material crystal)
    {
        const string scenePath = "Assets/Scenes/CreationLevel3.unity";
        Scene scene = CopyTemplateScene(scenePath);
        try
        {
            GameObject worldRoot = StripLevel2Components(scene, "GOD HAND - Creation Level 3");
            GameObject hud = FindNamed(scene, "Creation Level 2 HUD");
            if (hud != null) hud.name = "Creation Level 3 HUD";

            TMP_Text status = CreateOrReuseStatusText(scene, hud, "Level 3 Status",
                "BUILD THE WORLD  •  PLACE HOUSE, BUILDING, ROAD & INDUSTRY SEEDS");
            Button menuBtn = FindNamed(scene, "Level 2 Return To Menu")?.GetComponent<Button>();
            LevelCompletionPopup popup = FindInScene<LevelCompletionPopup>(scene).FirstOrDefault();

            GameObject landscape = FindNamed(scene, "Open Creation Landscape");
            MeshCollider terrainCollider = FindNamed(scene, "Wide Rolling Green Terrain")?.GetComponent<MeshCollider>();
            if (landscape != null)
            {
                foreach (MeshFilter mf in landscape.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null)
                        continue;
                    string n = mf.gameObject.name;
                    if ((n.Contains("Peak") || n.Contains("Mountain")) && mf.gameObject.GetComponent<MeshCollider>() == null)
                    {
                        MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        EditorUtility.SetDirty(mf.gameObject);
                    }
                }
            }

            // Keep any carried-over Level 2 Pond clear of Level 3 roads & structures at (25.5, y, 16.0).
            GameObject pondRoot = FindNamed(scene, "Level 2 Pond • Fish Habitat");
            if (pondRoot != null)
            {
                Vector3 pondPos = new Vector3(25.5f, 0f, 16.0f);
                if (terrainCollider != null && terrainCollider.sharedMesh != null)
                {
                    Bounds tb = terrainCollider.bounds;
                    if (terrainCollider.Raycast(new Ray(new Vector3(pondPos.x, tb.max.y + 50f, pondPos.z), Vector3.down), out RaycastHit hit, tb.size.y + 100f))
                        pondPos.y = hit.point.y;
                }
                pondRoot.transform.position = pondPos;
                EditorUtility.SetDirty(pondRoot);
                GameObject pondBank = FindNamed(scene, "Pond Meadow Bank");
                if (pondBank != null)
                {
                    pondBank.transform.localScale = new Vector3(11.6f, 0.04f, 9.6f);
                    EditorUtility.SetDirty(pondBank);
                }
                GameObject pondWater = FindNamed(scene, "Pond Water Surface");
                if (pondWater != null)
                {
                    pondWater.transform.localPosition = new Vector3(0f, 0.14f, 0f);
                    pondWater.transform.localScale = new Vector3(10.4f, 0.24f, 8.4f);
                    EditorUtility.SetDirty(pondWater);
                }
            }

            CreationLevel3Config[] configs = new CreationLevel3Config[5];
            Vector3[] zonePositions =
            {
                new Vector3(-4.0f, 0.55f, 3.8f),
                new Vector3(-2.0f, 0.55f, 3.8f),
                new Vector3(0.0f, 0.55f, 3.8f),
                new Vector3(2.0f, 0.55f, 3.8f),
                new Vector3(4.0f, 0.55f, 3.8f)
            };
            Vector3[] spawnPositions =
            {
                Vector3.zero,
                Vector3.zero,
                new Vector3(15.18f, 0f, 36.70f),
                Vector3.zero,
                Vector3.zero
            };
            Vector3[] spawnEulers =
            {
                Vector3.zero,
                Vector3.zero,
                new Vector3(0f, -39.9f, 0f),
                Vector3.zero,
                Vector3.zero
            };
            Vector3[] seedPositions =
            {
                new Vector3(-2.8f, 0.85f, 0.6f),
                new Vector3(-1.4f, 0.85f, 0.6f),
                new Vector3(0.0f, 0.85f, 0.6f),
                new Vector3(1.4f, 0.85f, 0.6f),
                new Vector3(2.8f, 0.85f, 0.6f)
            };

            for (int i = 0; i < configs.Length; i++)
            {
                CreationLevel3ElementKind kind = (CreationLevel3ElementKind)i;
                if (kind == CreationLevel3ElementKind.Bridge || models[i] == null || seeds[i] == null)
                {
                    configs[i] = null;
                    continue;
                }
                CreationObjectPlacementSocket socket = CreatePlacementPlateZone(worldRoot.transform, kind + " Placement Zone", i, zonePositions[i], gold, stone, crystal);
                configs[i] = new CreationLevel3Config
                {
                    kind = kind,
                    seedPrefab = seeds[i],
                    elementPrefab = models[i],
                    placementZone = socket,
                    seedRackLocalPosition = seedPositions[i],
                    spawnLocalPosition = spawnPositions[i],
                    spawnEulerAngles = spawnEulers[i],
                    spawnScale = Vector3.one
                };
            }

            CreationLevel3Controller ctrl = worldRoot.AddComponent<CreationLevel3Controller>();
            ctrl.Configure(configs, status, menuBtn, popup, "CreationLevel4");
            EditorUtility.SetDirty(ctrl);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void BuildCreationLevel4Scene(GameObject[] models, GameObject[] seeds, GameObject[] level3Models,
        GameObject railwayInfra, GameObject portInfra, GameObject airportInfra,
        Material gold, Material stone, Material crystal)
    {
        const string scenePath = "Assets/Scenes/CreationLevel4.unity";
        Scene scene = CopyTemplateScene(scenePath);
        try
        {
            GameObject worldRoot = StripLevel2Components(scene, "GOD HAND - Creation Level 4");
            GameObject hud = FindNamed(scene, "Creation Level 2 HUD");
            if (hud != null) hud.name = "Creation Level 4 HUD";

            TMP_Text status = CreateOrReuseStatusText(scene, hud, "Level 4 Status",
                "BRING MOTION TO THE WORLD  •  PLACE CAR, TRUCK, TRAIN, PLANE & BOAT SEEDS");
            Button menuBtn = FindNamed(scene, "Level 2 Return To Menu")?.GetComponent<Button>();
            LevelCompletionPopup popup = FindInScene<LevelCompletionPopup>(scene).FirstOrDefault();

            // Preserve the same relocated pond and solid mountain boundaries in the Level 4 copy.
            GameObject landscape = FindNamed(scene, "Open Creation Landscape");
            foreach (MeshFilter mf in landscape != null ? landscape.GetComponentsInChildren<MeshFilter>(true) : Array.Empty<MeshFilter>())
            {
                if (mf != null && mf.sharedMesh != null &&
                    (mf.gameObject.name.Contains("Peak") || mf.gameObject.name.Contains("Mountain") ||
                     mf.gameObject.name.Contains("Rock") || mf.gameObject.name.Contains("Boulder")) &&
                    mf.gameObject.GetComponent<MeshCollider>() == null)
                {
                    MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    EditorUtility.SetDirty(mf.gameObject);
                }
            }
            GameObject terrainObject = FindNamed(scene, "Wide Rolling Green Terrain");
            MeshCollider terrainCollider = terrainObject != null ? terrainObject.GetComponent<MeshCollider>() : null;
            Vector3 pondPosition = new Vector3(25.5f, 0f, 16f);
            if (terrainCollider != null && terrainCollider.sharedMesh != null)
            {
                Bounds terrainBounds = terrainCollider.bounds;
                if (terrainCollider.Raycast(new Ray(new Vector3(pondPosition.x, terrainBounds.max.y + 50f, pondPosition.z), Vector3.down), out RaycastHit groundHit, terrainBounds.size.y + 100f))
                    pondPosition.y = groundHit.point.y;
            }
            GameObject pondRoot = FindNamed(scene, "Level 2 Pond • Fish Habitat");
            if (pondRoot != null)
            {
                pondRoot.transform.position = pondPosition;
                pondRoot.transform.rotation = Quaternion.identity;
                EditorUtility.SetDirty(pondRoot);
            }
            GameObject pondBank = FindNamed(scene, "Pond Meadow Bank");
            if (pondBank != null)
            {
                pondBank.transform.localPosition = new Vector3(0f, 0.015f, 0f);
                pondBank.transform.localScale = new Vector3(11.6f, 0.04f, 9.6f);
                EditorUtility.SetDirty(pondBank);
            }
            GameObject pondWater = FindNamed(scene, "Pond Water Surface");
            if (pondWater != null)
            {
                pondWater.transform.localPosition = new Vector3(0f, 0.14f, 0f);
                pondWater.transform.localScale = new Vector3(10.4f, 0.24f, 8.4f);
                Material waterMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/GODHAND_Assets/CreationLevel2/Generated/Materials/Level2_PondWater.mat");
                Renderer waterRenderer = pondWater.GetComponent<Renderer>();
                if (waterRenderer != null && waterMat != null) waterRenderer.sharedMaterial = waterMat;
                EditorUtility.SetDirty(pondWater);
            }

            CreationLevel4Config[] configs = new CreationLevel4Config[5];
            Vector3[] zonePositions =
            {
                new Vector3(-4.0f, 0.55f, 6.8f),
                new Vector3(-2.0f, 0.55f, 6.8f),
                new Vector3(0.0f, 0.55f, 6.8f),
                new Vector3(2.0f, 0.55f, 6.8f),
                new Vector3(4.0f, 0.55f, 6.8f)
            };
            Vector3[] seedPositions =
            {
                new Vector3(-2.8f, 0.85f, 1.2f),
                new Vector3(-1.4f, 0.85f, 1.2f),
                new Vector3(0.0f, 0.85f, 1.2f),
                new Vector3(1.4f, 0.85f, 1.2f),
                new Vector3(2.8f, 0.85f, 1.2f)
            };
            int[] counts = { 4, 3, 2, 3, 2 };
            GameObject[] infraPrefabs = { null, null, railwayInfra, portInfra, airportInfra };
            Vector3[] infraPositions =
            {
                Vector3.zero,
                Vector3.zero,
                Vector3.zero,
                new Vector3(31.0f, 0.06f, 16.0f),
                new Vector3(50.0f, 0.03f, 8.0f)
            };

            for (int i = 0; i < configs.Length; i++)
            {
                CreationLevel4VehicleKind kind = (CreationLevel4VehicleKind)i;
                CreationObjectPlacementSocket socket = CreatePlacementPlateZone(worldRoot.transform, kind + " Placement Zone", i, zonePositions[i], gold, stone, crystal);
                configs[i] = new CreationLevel4Config
                {
                    kind = kind,
                    seedPrefab = seeds[i],
                    vehiclePrefab = models[i],
                    infrastructurePrefab = infraPrefabs[i],
                    placementZone = socket,
                    spawnCount = counts[i],
                    seedRackLocalPosition = seedPositions[i],
                    spawnLocalPosition = Vector3.zero,
                    spawnScale = Vector3.one,
                    infrastructureLocalPosition = infraPositions[i],
                    infrastructureEulerAngles = Vector3.zero
                };
            }

            CreationLevel4Controller ctrl = worldRoot.AddComponent<CreationLevel4Controller>();
            ctrl.Configure(configs, level3Models, status, menuBtn, popup);
            EditorUtility.SetDirty(ctrl);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void BuildDestroyerScene(DestroyerPowerKind powerKind, string scenePath,
        string nextSceneName, GameObject[] targetPrefabs, GameObject roadNetworkPrefab, Material effectMat,
        Material stone, Material gold, Material wood, Material darkMetal, Material fireMat, Material laserRedMat)
    {
        Scene scene = CopyTemplateScene(scenePath);
        try
        {
            GameObject worldRoot = StripLevel2Components(scene, "GOD HAND - Destroyer " + powerKind);
            GameObject hud = FindNamed(scene, "Creation Level 2 HUD");
            if (hud != null) hud.name = "Destroyer " + powerKind + " HUD";

            TMP_Text status = CreateOrReuseStatusText(scene, hud, "Destroyer Status", "UNLEASH " + powerKind.ToString().ToUpperInvariant());
            Button menuBtn = FindNamed(scene, "Level 2 Return To Menu")?.GetComponent<Button>();
            LevelCompletionPopup popup = FindInScene<LevelCompletionPopup>(scene).FirstOrDefault();

            DestroyerLevelController ctrl = worldRoot.AddComponent<DestroyerLevelController>();
            ctrl.Configure(powerKind, 12, targetPrefabs, status, menuBtn, popup, nextSceneName, roadNetworkPrefab);

            // Spawn stylized low-poly grabbable Destroyer Power Tool in VR reach
            GameObject toolObj = new GameObject(powerKind + " Power Tool", typeof(SphereCollider), typeof(Rigidbody), typeof(XRGrabInteractable), typeof(DestroyerPowerTool));
            toolObj.transform.SetParent(worldRoot.transform, false);
            toolObj.transform.localPosition = powerKind == DestroyerPowerKind.Flood
                ? new Vector3(0f, 1.55f, -2.2f)
                : powerKind == DestroyerPowerKind.Laser
                    ? new Vector3(0.45f, 1.05f, -3.5f)
                    : new Vector3(0f, 1.05f, -3.5f);

            SphereCollider col = toolObj.GetComponent<SphereCollider>();
            col.radius = powerKind == DestroyerPowerKind.Flood ? 0.55f : 0.35f;

            Rigidbody rb = toolObj.GetComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            XRGrabInteractable grab = toolObj.GetComponent<XRGrabInteractable>();
            grab.throwOnDetach = powerKind == DestroyerPowerKind.Bomb;
            grab.useDynamicAttach = true;

            AttachDestroyerToolVisual(toolObj.transform, powerKind, effectMat, stone, gold, wood, darkMetal, fireMat, laserRedMat);

            DestroyerPowerTool tool = toolObj.GetComponent<DestroyerPowerTool>();
            tool.Configure(powerKind, ctrl, effectMat);

            EditorUtility.SetDirty(ctrl);
            EditorUtility.SetDirty(tool);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void AttachDestroyerToolVisual(Transform parent, DestroyerPowerKind powerKind,
        Material waterMat, Material stone, Material gold, Material wood, Material darkMetal, Material fireMat, Material laserRedMat)
    {
        if (powerKind == DestroyerPowerKind.Flood)
        {
            AddVisualPart(parent, PrimitiveType.Cylinder, "BucketBody", Vector3.zero, new Vector3(0.85f, 0.45f, 0.85f), wood);
            AddVisualPart(parent, PrimitiveType.Cylinder, "BucketRim", new Vector3(0f, 0.42f, 0f), new Vector3(0.94f, 0.06f, 0.94f), stone);
            AddVisualPart(parent, PrimitiveType.Cylinder, "BucketWater", new Vector3(0f, 0.32f, 0f), new Vector3(0.78f, 0.05f, 0.78f), waterMat);
            AddVisualPart(parent, PrimitiveType.Cube, "BucketHandleBar", new Vector3(0f, 0.68f, 0f), new Vector3(0.92f, 0.07f, 0.07f), gold);
            return;
        }

        if (powerKind == DestroyerPowerKind.Bomb)
        {
            AddVisualPart(parent, PrimitiveType.Sphere, "BombBody", Vector3.zero, Vector3.one * 0.5f, darkMetal);
            AddVisualPart(parent, PrimitiveType.Cylinder, "FuseCap", new Vector3(0f, 0.25f, 0f), new Vector3(0.16f, 0.08f, 0.16f), gold);
            AddVisualPart(parent, PrimitiveType.Cube, "FuseSpark", new Vector3(0f, 0.37f, 0f), Vector3.one * 0.12f, fireMat);
            return;
        }

        if (powerKind == DestroyerPowerKind.Laser)
        {
            GameObject body = AddVisualPart(parent, PrimitiveType.Cylinder, "LaserEmitter", Vector3.zero, new Vector3(0.14f, 0.42f, 0.14f), laserRedMat);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            AddVisualPart(parent, PrimitiveType.Cube, "LaserCore", new Vector3(0f, 0f, 0.22f), new Vector3(0.16f, 0.16f, 0.16f), gold);
            return;
        }

        AddVisualPart(parent, PrimitiveType.Sphere, "MeteorStone", Vector3.zero, new Vector3(0.54f, 0.48f, 0.54f), stone);
        AddVisualPart(parent, PrimitiveType.Cube, "MeteorCore", Vector3.zero, new Vector3(0.38f, 0.38f, 0.38f), fireMat).transform.localRotation = Quaternion.Euler(35f, 45f, 20f);
    }

    private static GameObject AddVisualPart(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject part = AddPart(parent, type, name, pos, scale, mat);
        Collider c = part.GetComponent<Collider>();
        if (c != null) UnityEngine.Object.DestroyImmediate(c);
        return part;
    }

    private static void UpdateMenuSceneButtons()
    {
        Scene menuScene = SceneManager.GetSceneByPath(MenuScenePath);
        bool opened = !menuScene.IsValid() || !menuScene.isLoaded;
        if (opened)
            menuScene = EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Additive);

        try
        {
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;

            // Ensure DestroyModeButton has a clean LockIcon badge too
            GameObject destroyModeBtn = FindNamed(menuScene, "DestroyModeButton");
            if (destroyModeBtn != null)
                EnsureLockBadge(destroyModeBtn.transform, font, new Vector2(0f, 0f), new Vector2(180f, 44f), "LOCKED");

            GameObject panel = FindNamed(menuScene, "DestroyLevelSelectionPanel");
            if (panel == null)
                throw new InvalidOperationException("DestroyLevelSelectionPanel not found in god hand.unity.");

            Image panelImg = panel.GetComponent<Image>();
            if (panelImg == null)
            {
                panelImg = panel.AddComponent<Image>();
                panelImg.color = new Color(0.03f, 0.07f, 0.14f, 0.72f);
            }

            for (int i = panel.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(panel.transform.GetChild(i).gameObject);

            string[] names = { "FLOOD", "BOMB", "LASER", "METEORITE" };
            string[] iconPaths =
            {
                "Assets/game icons/DestroyerMode/flood.png",
                "Assets/game icons/DestroyerMode/boom.png",
                "Assets/game icons/DestroyerMode/laser.png",
                "Assets/game icons/DestroyerMode/meteorids.png"
            };
            float[] xPositions = { -540f, -165f, 210f, 585f };

            for (int i = 0; i < 4; i++)
            {
                int level = i + 1;
                GameObject btnObj = new GameObject("DestroyLevel" + level + "Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                btnObj.transform.SetParent(panel.transform, false);
                RectTransform rect = btnObj.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(xPositions[i], -35f);
                rect.sizeDelta = new Vector2(300f, 260f);

                Image img = btnObj.GetComponent<Image>();
                Sprite icon = LoadSprite(iconPaths[i]);
                img.sprite = icon;
                img.preserveAspect = true;
                img.color = Color.white;

                Button btn = btnObj.GetComponent<Button>();
                btn.targetGraphic = img;

                if (font != null)
                {
                    GameObject labelObj = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                    labelObj.transform.SetParent(btnObj.transform, false);
                    RectTransform lr = labelObj.GetComponent<RectTransform>();
                    lr.anchorMin = new Vector2(0f, 0f);
                    lr.anchorMax = new Vector2(1f, 0.25f);
                    lr.offsetMin = Vector2.zero;
                    lr.offsetMax = Vector2.zero;
                    TextMeshProUGUI txt = labelObj.GetComponent<TextMeshProUGUI>();
                    txt.font = font;
                    txt.text = names[i];
                    txt.fontSize = 26f;
                    txt.fontStyle = FontStyles.Bold;
                    txt.alignment = TextAlignmentOptions.Center;
                    txt.color = new Color(0.98f, 0.85f, 0.55f, 1f);
                    txt.raycastTarget = false;

                    // Unlocked level number badge (top-left)
                    GameObject numObj = new GameObject("LevelNumber", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    numObj.transform.SetParent(btnObj.transform, false);
                    RectTransform nr = numObj.GetComponent<RectTransform>();
                    nr.anchorMin = nr.anchorMax = new Vector2(0f, 1f);
                    nr.pivot = new Vector2(0f, 1f);
                    nr.anchoredPosition = new Vector2(10f, -10f);
                    nr.sizeDelta = new Vector2(46f, 46f);
                    Image nImg = numObj.GetComponent<Image>();
                    nImg.color = new Color(0.10f, 0.16f, 0.28f, 0.88f);
                    nImg.raycastTarget = false;

                    GameObject numTxtObj = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                    numTxtObj.transform.SetParent(numObj.transform, false);
                    RectTransform ntr = numTxtObj.GetComponent<RectTransform>();
                    ntr.anchorMin = Vector2.zero;
                    ntr.anchorMax = Vector2.one;
                    ntr.offsetMin = Vector2.zero;
                    ntr.offsetMax = Vector2.zero;
                    TextMeshProUGUI nTxt = numTxtObj.GetComponent<TextMeshProUGUI>();
                    nTxt.font = font;
                    nTxt.text = level.ToString();
                    nTxt.fontSize = 28f;
                    nTxt.fontStyle = FontStyles.Bold;
                    nTxt.alignment = TextAlignmentOptions.Center;
                    nTxt.color = new Color(0.98f, 0.86f, 0.45f, 1f);
                    nTxt.raycastTarget = false;
                }

                // Locked state overlay icon badge
                EnsureLockBadge(btnObj.transform, font, Vector2.zero, new Vector2(160f, 52f), "LOCKED");
            }

            EditorUtility.SetDirty(panel);
            EditorSceneManager.MarkSceneDirty(menuScene);
            EditorSceneManager.SaveScene(menuScene, MenuScenePath);
        }
        finally
        {
            if (opened && menuScene.IsValid() && menuScene.isLoaded)
                EditorSceneManager.CloseScene(menuScene, true);
        }
    }

    private static void EnsureLockBadge(Transform parent, TMP_FontAsset font, Vector2 offset, Vector2 size, string label)
    {
        Transform existing = parent.Find("LockIcon");
        if (existing != null)
            return;

        GameObject lockObj = new GameObject("LockIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        lockObj.transform.SetParent(parent, false);
        RectTransform lr = lockObj.GetComponent<RectTransform>();
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.pivot = new Vector2(0.5f, 0.5f);
        lr.anchoredPosition = offset;
        lr.sizeDelta = size;
        Image bg = lockObj.GetComponent<Image>();
        bg.color = new Color(0.08f, 0.08f, 0.12f, 0.86f);
        bg.raycastTarget = false;

        if (font != null)
        {
            GameObject txtObj = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            txtObj.transform.SetParent(lockObj.transform, false);
            RectTransform tr = txtObj.GetComponent<RectTransform>();
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero;
            tr.offsetMax = Vector2.zero;
            TextMeshProUGUI txt = txtObj.GetComponent<TextMeshProUGUI>();
            txt.font = font;
            txt.text = label;
            txt.fontSize = 24f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = new Color(0.96f, 0.36f, 0.28f, 1f);
            txt.raycastTarget = false;
        }
    }

    private static void UpdateBuildSettings()
    {
        string[] orderedPaths =
        {
            "Assets/god hand.unity",
            "Assets/Scenes/SampleScene.unity",
            "Assets/Scenes/CreationLevel1.unity",
            "Assets/Scenes/CreationLevel2.unity",
            "Assets/Scenes/CreationLevel3.unity",
            "Assets/Scenes/CreationLevel4.unity",
            "Assets/Scenes/DestroyerLevel1.unity",
            "Assets/Scenes/DestroyerLevel2.unity",
            "Assets/Scenes/DestroyerLevel3.unity",
            "Assets/Scenes/DestroyerLevel4.unity"
        };

        EditorBuildSettings.scenes = orderedPaths
            .Where(File.Exists)
            .Select(p => new EditorBuildSettingsScene(p, true))
            .ToArray();
    }

    private static Scene CopyTemplateScene(string targetPath)
    {
        if (File.Exists(targetPath))
            AssetDatabase.DeleteAsset(targetPath);
        if (!AssetDatabase.CopyAsset(TemplateScenePath, targetPath))
            throw new IOException("Could not copy template scene to " + targetPath);
        return EditorSceneManager.OpenScene(targetPath, OpenSceneMode.Additive);
    }

    private static GameObject StripLevel2Components(Scene scene, string rootName)
    {
        foreach (CreationLevel2Controller c in FindInScene<CreationLevel2Controller>(scene).ToArray())
            UnityEngine.Object.DestroyImmediate(c);
        foreach (CreationLevel2Socket s in FindInScene<CreationLevel2Socket>(scene).ToArray())
            UnityEngine.Object.DestroyImmediate(s.gameObject);
        foreach (CreationLevel2Token t in FindInScene<CreationLevel2Token>(scene).ToArray())
            UnityEngine.Object.DestroyImmediate(t.gameObject);
        // The Level 2 template also contains legacy Level 3 placement sockets.
        // Remove these before constructing the fresh Level 3 layout to avoid duplicate zones.
        foreach (CreationObjectPlacementSocket s in FindInScene<CreationObjectPlacementSocket>(scene).ToArray())
            UnityEngine.Object.DestroyImmediate(s.gameObject);
        // The template can also contain stale zone GameObjects without a live socket component.
        // Level 3 is rebuilt from a clean template, so remove all old placement-zone roots by name.
        GameObject[] staleZones = FindInScene<Transform>(scene)
            .Where(t => t.parent != null && t.name.EndsWith(" Placement Zone", StringComparison.Ordinal))
            .Select(t => t.gameObject)
            .Distinct()
            .ToArray();
        foreach (GameObject staleZone in staleZones)
            UnityEngine.Object.DestroyImmediate(staleZone);

        GameObject root = FindInScene<CreationLevel1WorldBuilder>(scene).FirstOrDefault()?.gameObject
            ?? scene.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("GOD HAND"));
        if (root != null)
            root.name = rootName;
        return root;
    }

    private static TMP_Text CreateOrReuseStatusText(Scene scene, GameObject hud, string objName, string text)
    {
        TMP_Text existing = FindNamed(scene, "Level 2 Status")?.GetComponent<TMP_Text>();
        if (existing != null)
        {
            existing.gameObject.name = objName;
            existing.gameObject.SetActive(true);
            existing.text = text;
            return existing;
        }
        return null;
    }

    private static CreationObjectPlacementSocket CreatePlacementPlateZone(Transform parent, string zoneName,
        int categoryIndex, Vector3 localPos, Material gold, Material stone, Material crystal)
    {
        GameObject zone = new GameObject(zoneName, typeof(SphereCollider), typeof(CreationObjectPlacementSocket));
        zone.transform.SetParent(parent, false);
        zone.transform.localPosition = localPos;
        SphereCollider trigger = zone.GetComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 0.85f;
        CreationObjectPlacementSocket socket = zone.GetComponent<CreationObjectPlacementSocket>();
        socket.Configure(categoryIndex);

        GameObject plate = new GameObject("Physical Placement Plate");
        plate.transform.SetParent(zone.transform, false);
        plate.transform.localPosition = new Vector3(0f, -0.52f, 0f);
        BoxCollider bc = plate.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, 0.085f, 0f);
        bc.size = new Vector3(1.6f, 0.17f, 1.6f);

        CreateDisk(plate.transform, "Gold Rim", 0.08f, new Vector3(1.65f, 0.08f, 1.65f), gold);
        CreateDisk(plate.transform, "Stone Plate", 0.17f, new Vector3(1.42f, 0.035f, 1.42f), stone);
        CreateDisk(plate.transform, "Crystal Inset", 0.215f, new Vector3(1.1f, 0.02f, 1.1f), crystal);
        return socket;
    }

    private static GameObject BuildObjectSeedPrefab(string label, int categoryIndex, GameObject modelPrefab, float visualScale)
    {
        string path = SeedFolder + "/" + label + "Seed.prefab";
        GameObject root = new GameObject(label + " Seed", typeof(Rigidbody), typeof(SphereCollider), typeof(XRGrabInteractable), typeof(CreationObjectSeedToken));
        Rigidbody rb = root.GetComponent<Rigidbody>();
        rb.mass = 0.5f;
        rb.useGravity = false;
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        SphereCollider col = root.GetComponent<SphereCollider>();
        col.radius = 0.45f;
        col.center = new Vector3(0f, 0.2f, 0f);

        XRGrabInteractable grab = root.GetComponent<XRGrabInteractable>();
        grab.throwOnDetach = false;
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.interactionLayers = UnityEngine.XR.Interaction.Toolkit.InteractionLayerMask.GetMask("Default");
        if (!grab.colliders.Contains(col))
            grab.colliders.Add(col);

        GameObject visual = PrefabUtility.InstantiatePrefab(modelPrefab) as GameObject;
        if (visual != null)
        {
            visual.name = label + " Seed Visual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = Vector3.one * visualScale;
            foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(c);
        }

        root.GetComponent<CreationObjectSeedToken>().ConfigurePrefab(categoryIndex, visual);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildHouseClusterPrefab(Material wall, Material roof, Material wood)
    {
        GameObject root = new GameObject("VillageHouses");
        Vector3[] offsets = { Vector3.zero, new Vector3(2.4f, 0f, 1.2f), new Vector3(-2.2f, 0f, 1.8f), new Vector3(0.4f, 0f, 3.0f) };
        for (int i = 0; i < offsets.Length; i++)
        {
            GameObject house = new GameObject("House_" + (i + 1));
            house.transform.SetParent(root.transform, false);
            house.transform.localPosition = offsets[i];
            house.transform.localRotation = Quaternion.Euler(0f, i * 28f, 0f);
            AddPart(house.transform, PrimitiveType.Cube, "Walls", new Vector3(0f, 0.65f, 0f), new Vector3(1.4f, 1.3f, 1.3f), wall);
            AddPart(house.transform, PrimitiveType.Cube, "Door", new Vector3(0f, 0.4f, 0.66f), new Vector3(0.35f, 0.75f, 0.08f), wood);
            AddPart(house.transform, PrimitiveType.Cylinder, "Roof", new Vector3(0f, 1.55f, 0f), new Vector3(1.8f, 0.45f, 1.8f), roof);
        }
        return SavePrefab(root, PrefabFolder + "/VillageHouses.prefab");
    }

    private static GameObject BuildBuildingClusterPrefab(Material wall, Material roof, Material windowMat, Material stone)
    {
        GameObject root = new GameObject("TownBuildings");
        Vector3[] offsets = { Vector3.zero, new Vector3(2.6f, 0f, 0.6f), new Vector3(-2.6f, 0f, 0.9f) };
        float[] heights = { 3.2f, 2.5f, 2.8f };
        for (int i = 0; i < offsets.Length; i++)
        {
            GameObject bldg = new GameObject("Building_" + (i + 1));
            bldg.transform.SetParent(root.transform, false);
            bldg.transform.localPosition = offsets[i];
            float h = heights[i];
            AddPart(bldg.transform, PrimitiveType.Cube, "Base", new Vector3(0f, h * 0.5f, 0f), new Vector3(1.8f, h, 1.6f), i == 1 ? stone : wall);
            AddPart(bldg.transform, PrimitiveType.Cube, "RoofTrim", new Vector3(0f, h + 0.14f, 0f), new Vector3(1.95f, 0.28f, 1.75f), roof);
            AddPart(bldg.transform, PrimitiveType.Cube, "WindowsFront", new Vector3(0f, h * 0.55f, 0.82f), new Vector3(1.25f, h * 0.55f, 0.06f), windowMat);
        }
        return SavePrefab(root, PrefabFolder + "/TownBuildings.prefab");
    }

    private static GameObject BuildRoadNetworkPrefab(Material roadMat, Material trimMat)
    {
        GameObject root = new GameObject("RoadNetwork");
        AddPart(root.transform, PrimitiveType.Cube, "MainRoad", new Vector3(0f, 0.03f, 0f), new Vector3(9.5f, 0.06f, 1.6f), roadMat);
        AddPart(root.transform, PrimitiveType.Cube, "CrossRoad", new Vector3(1.5f, 0.035f, 2.5f), new Vector3(1.6f, 0.06f, 8.5f), roadMat);
        AddPart(root.transform, PrimitiveType.Cube, "RoadTrim", new Vector3(0f, 0.02f, 0.85f), new Vector3(9.5f, 0.04f, 0.14f), trimMat);
        return SavePrefab(root, PrefabFolder + "/RoadNetwork.prefab");
    }

    private static GameObject BuildIndustryPrefab(Material stone, Material roof, Material wood, Material gold)
    {
        GameObject root = new GameObject("WorkshopIndustry");
        AddPart(root.transform, PrimitiveType.Cube, "Hall", new Vector3(0f, 0.9f, 0f), new Vector3(2.8f, 1.8f, 2.2f), stone);
        AddPart(root.transform, PrimitiveType.Cube, "Roof", new Vector3(0f, 1.95f, 0f), new Vector3(3.0f, 0.3f, 2.4f), roof);
        AddPart(root.transform, PrimitiveType.Cylinder, "Chimney", new Vector3(0.95f, 2.2f, -0.55f), new Vector3(0.45f, 1.2f, 0.45f), stone);
        AddPart(root.transform, PrimitiveType.Cylinder, "Wheel", new Vector3(-1.55f, 0.85f, 0f), new Vector3(1.2f, 0.15f, 1.2f), wood).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        AddPart(root.transform, PrimitiveType.Cube, "Anvil", new Vector3(0f, 0.35f, 1.45f), new Vector3(0.55f, 0.6f, 0.4f), gold);
        return SavePrefab(root, PrefabFolder + "/WorkshopIndustry.prefab");
    }

    private static GameObject BuildLevel3CenteredSeedPrefab(string label, int categoryIndex, CreationLevel3ElementKind kind,
        Material stone, Material roofMat, Material wood, Material roadMat, Material gold, Material crystal, Material buildingMat)
    {
        string path = SeedFolder + "/" + label + "Seed.prefab";
        GameObject root = new GameObject(label + " Seed", typeof(Rigidbody), typeof(SphereCollider), typeof(XRGrabInteractable), typeof(CreationObjectSeedToken));
        Rigidbody rb = root.GetComponent<Rigidbody>();
        rb.mass = 0.5f;
        rb.useGravity = false;
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        SphereCollider col = root.GetComponent<SphereCollider>();
        col.radius = 0.50f;
        col.center = new Vector3(0f, 0.22f, 0f);
        col.isTrigger = false;

        XRGrabInteractable grab = root.GetComponent<XRGrabInteractable>();
        grab.throwOnDetach = false;
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.interactionLayers = UnityEngine.XR.Interaction.Toolkit.InteractionLayerMask.GetMask("Default");
        grab.colliders.Add(col);

        GameObject visual = new GameObject(label + " Seed Visual");
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        switch (kind)
        {
            case CreationLevel3ElementKind.House:
                AddPart(visual.transform, PrimitiveType.Cube, "Walls", new Vector3(0f, 0.14f, 0f), new Vector3(0.32f, 0.24f, 0.28f), buildingMat);
                AddPart(visual.transform, PrimitiveType.Cube, "Door", new Vector3(0f, 0.09f, 0.145f), new Vector3(0.08f, 0.14f, 0.03f), wood);
                AddPart(visual.transform, PrimitiveType.Cylinder, "Roof", new Vector3(0f, 0.30f, 0f), new Vector3(0.40f, 0.08f, 0.36f), roofMat);
                break;
            case CreationLevel3ElementKind.Road:
                AddPart(visual.transform, PrimitiveType.Cube, "RoadH", new Vector3(0f, 0.10f, 0f), new Vector3(0.46f, 0.06f, 0.18f), roadMat);
                AddPart(visual.transform, PrimitiveType.Cube, "RoadV", new Vector3(0f, 0.105f, 0f), new Vector3(0.18f, 0.06f, 0.46f), roadMat);
                AddPart(visual.transform, PrimitiveType.Cube, "Stripe", new Vector3(0f, 0.14f, 0f), new Vector3(0.36f, 0.02f, 0.04f), gold);
                break;

            case CreationLevel3ElementKind.Industry:
                AddPart(visual.transform, PrimitiveType.Cube, "Hall", new Vector3(0f, 0.13f, 0f), new Vector3(0.38f, 0.22f, 0.28f), stone);
                AddPart(visual.transform, PrimitiveType.Cube, "Roof", new Vector3(0f, 0.26f, 0f), new Vector3(0.40f, 0.05f, 0.30f), roofMat);
                AddPart(visual.transform, PrimitiveType.Cylinder, "StackA", new Vector3(0.11f, 0.32f, -0.06f), new Vector3(0.06f, 0.15f, 0.06f), stone);
                AddPart(visual.transform, PrimitiveType.Cylinder, "StackB", new Vector3(-0.10f, 0.29f, -0.06f), new Vector3(0.05f, 0.12f, 0.05f), stone);
                AddPart(visual.transform, PrimitiveType.Cube, "Trim", new Vector3(0f, 0.10f, 0.15f), new Vector3(0.14f, 0.10f, 0.04f), gold);
                break;
            case CreationLevel3ElementKind.Building:
                AddPart(visual.transform, PrimitiveType.Cube, "TowerMain", new Vector3(-0.06f, 0.22f, 0f), new Vector3(0.22f, 0.42f, 0.22f), buildingMat);
                AddPart(visual.transform, PrimitiveType.Cube, "TowerSide", new Vector3(0.10f, 0.15f, 0f), new Vector3(0.16f, 0.28f, 0.18f), stone);
                AddPart(visual.transform, PrimitiveType.Cube, "CrownMain", new Vector3(-0.06f, 0.45f, 0f), new Vector3(0.24f, 0.05f, 0.24f), roofMat);
                AddPart(visual.transform, PrimitiveType.Cube, "GlassFront", new Vector3(-0.06f, 0.23f, 0.115f), new Vector3(0.15f, 0.26f, 0.02f), crystal);
                break;
        }

        foreach (Collider c in visual.GetComponentsInChildren<Collider>(true))
            UnityEngine.Object.DestroyImmediate(c);

        root.GetComponent<CreationObjectSeedToken>().ConfigurePrefab(categoryIndex, visual);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildLevel3HouseDistrictPrefab(Material stone, Material roof, Material wood, Material wallCream)
    {
        GameObject root = new GameObject("Level3_VillageHouses");
        // Place every house footprint south of the mountain and river area with clearance from the main road.
        Vector3[] positions =
        {
            new Vector3(-27f, 0f, -23f), new Vector3(-18f, 0f, -23f),
            new Vector3(-9f, 0f, -23f), new Vector3(0f, 0f, -23f),
            new Vector3(9f, 0f, -23f), new Vector3(18f, 0f, -23f),
            new Vector3(27f, 0f, -23f), new Vector3(36f, 0f, -23f)
        };
        float[] yaws = { 90f, -90f, 0f, 0f, 0f, 0f, 90f, 90f };
        float[] scales = { 1.15f, 1.08f, 1.12f, 1.05f, 1.15f, 1.10f, 1.08f, 1.14f };

        for (int i = 0; i < positions.Length; i++)
        {
            GameObject house = new GameObject("House_" + (i + 1));
            house.transform.SetParent(root.transform, false);
            house.transform.localPosition = positions[i];
            house.transform.localRotation = Quaternion.Euler(0f, yaws[i], 0f);
            float s = scales[i];
            Material bodyMat = (i % 2 == 0) ? wallCream : stone;
            AddPart(house.transform, PrimitiveType.Cube, "Walls", new Vector3(0f, 1.35f * s, 0f), new Vector3(3.4f * s, 2.7f * s, 3.0f * s), bodyMat);
            AddPart(house.transform, PrimitiveType.Cube, "Door", new Vector3(0f, 0.85f * s, 1.52f * s), new Vector3(0.75f * s, 1.55f * s, 0.14f), wood);
            AddPart(house.transform, PrimitiveType.Cylinder, "Roof", new Vector3(0f, 3.15f * s, 0f), new Vector3(4.15f * s, 0.85f * s, 3.85f * s), roof);
            AddPart(house.transform, PrimitiveType.Cube, "Chimney", new Vector3(0.95f * s, 3.55f * s, -0.65f * s), new Vector3(0.45f * s, 1.25f * s, 0.45f * s), stone);
        }

        return SavePrefab(root, PrefabFolder + "/Level3/Level3_VillageHouses.prefab");
    }

    private static GameObject BuildLevel3BuildingDistrictPrefab(Material wall, Material roof, Material windowMat, Material stone)
    {
        GameObject root = new GameObject("Level3_TownBuildings");
        Vector3[] positions =
        {
            new Vector3(-16.0f, 0f, 51.0f),
            new Vector3(-16.0f, 0f, 62.5f),
            new Vector3(-3.0f, 0f, 52.0f),
            new Vector3(17.5f, 0f, 51.0f),
            new Vector3(17.5f, 0f, 60.5f),
            new Vector3(5.5f, 0f, 70.0f)
        };
        float[] heights = { 8.6f, 7.0f, 10.2f, 7.8f, 7.2f, 9.4f };
        float[] yaws = { 90f, 90f, 0f, -90f, -90f, 180f };

        for (int i = 0; i < positions.Length; i++)
        {
            GameObject bldg = new GameObject("Building_" + (i + 1));
            bldg.transform.SetParent(root.transform, false);
            bldg.transform.localPosition = positions[i];
            bldg.transform.localRotation = Quaternion.Euler(0f, yaws[i], 0f);
            float h = heights[i];
            Material shell = (i % 2 == 1) ? stone : wall;
            // A walkable floor and split front walls provide a 1.6 m wide, 2.6 m high entrance.
            AddPart(bldg.transform, PrimitiveType.Cube, "Interior Floor", new Vector3(0f, 0.08f, 0f), new Vector3(4.45f, 0.16f, 4.05f), shell);
            AddPart(bldg.transform, PrimitiveType.Cube, "Rear Wall", new Vector3(0f, h * 0.5f, -2.02f), new Vector3(4.6f, h, 0.16f), shell);
            AddPart(bldg.transform, PrimitiveType.Cube, "West Wall", new Vector3(-2.22f, h * 0.5f, 0f), new Vector3(0.16f, h, 4.2f), shell);
            AddPart(bldg.transform, PrimitiveType.Cube, "East Wall", new Vector3(2.22f, h * 0.5f, 0f), new Vector3(0.16f, h, 4.2f), shell);
            AddPart(bldg.transform, PrimitiveType.Cube, "Front Wall Left", new Vector3(-1.55f, h * 0.5f, 2.02f), new Vector3(1.5f, h, 0.16f), shell);
            AddPart(bldg.transform, PrimitiveType.Cube, "Front Wall Right", new Vector3(1.55f, h * 0.5f, 2.02f), new Vector3(1.5f, h, 0.16f), shell);
            AddPart(bldg.transform, PrimitiveType.Cube, "Entrance Lintel", new Vector3(0f, (h + 2.6f) * 0.5f, 2.02f), new Vector3(1.6f, h - 2.6f, 0.16f), shell);
            AddPart(bldg.transform, PrimitiveType.Cube, "RoofTrim", new Vector3(0f, h + 0.30f, 0f), new Vector3(5.05f, 0.60f, 4.65f), roof);
            AddPart(bldg.transform, PrimitiveType.Cube, "Front Window Left", new Vector3(-1.55f, h * 0.58f, 2.12f), new Vector3(0.52f, h * 0.34f, 0.035f), windowMat);
            AddPart(bldg.transform, PrimitiveType.Cube, "Front Window Right", new Vector3(1.55f, h * 0.58f, 2.12f), new Vector3(0.52f, h * 0.34f, 0.035f), windowMat);
            AddPart(bldg.transform, PrimitiveType.Cube, "Windows Back", new Vector3(0f, h * 0.58f, -2.12f), new Vector3(3.15f, h * 0.34f, 0.035f), windowMat);
        }

        return SavePrefab(root, PrefabFolder + "/Level3/Level3_TownBuildings.prefab");
    }

    private static GameObject BuildLevel3RoadNetworkPrefab(Material roadMat, Material trimMat)
    {
        GameObject root = new GameObject("Level3_RoadNetwork");
        int tileId = 1;

        // Connected routes stay south or east of the mountain and river footprints; none needs a bridge.
        tileId = AddTiledRoadStrip(root.transform, "SW_Ave", tileId, new Vector2(-32.0f, -23.0f), new Vector2(-32.0f, -13.5f), 2.6f, 10.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "GrandParkway", tileId, new Vector2(-32.0f, -13.5f), new Vector2(64.0f, -13.5f), 2.6f, 11.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "SE_Lane", tileId, new Vector2(11.0f, -9.5f), new Vector2(36.0f, -9.5f), 2.4f, 10.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "SE_Link", tileId, new Vector2(11.0f, -9.5f), new Vector2(11.0f, -13.5f), 2.4f, 5.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "EastResAve", tileId, new Vector2(43.0f, -13.5f), new Vector2(43.0f, 30.0f), 2.6f, 9.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "IndustryBoulevard", tileId, new Vector2(43.0f, 30.0f), new Vector2(64.0f, 30.0f), 2.8f, 10.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "EastBypass", tileId, new Vector2(64.0f, 30.0f), new Vector2(64.0f, -13.5f), 2.6f, 9.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "FactoryWestAccess", tileId, new Vector2(50.0f, 30.0f), new Vector2(50.0f, 21.2f), 2.4f, 8.0f, roadMat, trimMat);
        tileId = AddTiledRoadStrip(root.transform, "FactoryEastAccess", tileId, new Vector2(60.0f, 30.0f), new Vector2(60.0f, 21.2f), 2.4f, 8.0f, roadMat, trimMat);
        AddTiledRoadStrip(root.transform, "WorkshopAccess", tileId, new Vector2(55.0f, 30.0f), new Vector2(55.0f, 7.0f), 2.4f, 8.0f, roadMat, trimMat);

        return SavePrefab(root, PrefabFolder + "/Level3/Level3_RoadNetwork.prefab");
    }

    private static int AddTiledRoadStrip(Transform parent, string label, int startIndex, Vector2 start, Vector2 end,
        float width, float maxTileLength, Material roadMat, Material trimMat)
    {
        Vector2 delta = end - start;
        float totalLen = delta.magnitude;
        int tileCount = Mathf.Max(1, Mathf.CeilToInt(totalLen / maxTileLength));
        float stepLen = totalLen / tileCount;
        float yaw = Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg;

        for (int i = 0; i < tileCount; i++)
        {
            Vector2 mid = Vector2.Lerp(start, end, (i + 0.5f) / tileCount);
            GameObject tile = new GameObject($"RoadTile_{startIndex++:00}_{label}_{i + 1}");
            tile.transform.SetParent(parent, false);
            tile.transform.localPosition = new Vector3(mid.x, 0f, mid.y);
            tile.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

            AddPart(tile.transform, PrimitiveType.Cube, "Asphalt", new Vector3(0f, 0.04f, 0f), new Vector3(width, 0.22f, stepLen + 0.16f), roadMat);
            if (stepLen >= 3.0f)
            {
                AddPart(tile.transform, PrimitiveType.Cube, "CenterLine", new Vector3(0f, 0.16f, 0f), new Vector3(0.18f, 0.03f, stepLen * 0.65f), trimMat);
            }
        }

        return startIndex;
    }


    private static GameObject BuildLevel3IndustryDistrictPrefab(Material stone, Material roof, Material wood, Material gold)
    {
        GameObject root = new GameObject("Level3_WorkshopIndustry");
        Vector3[] positions =
        {
            new Vector3(50.0f, 0f, 18.0f),
            new Vector3(60.0f, 0f, 18.0f),
            new Vector3(55.0f, 0f, 2.0f)
        };
        float[] yaws = { 180f, 180f, 0f };

        for (int i = 0; i < positions.Length; i++)
        {
            GameObject factory = new GameObject("Factory_" + (i + 1));
            factory.transform.SetParent(root.transform, false);
            factory.transform.localPosition = positions[i];
            factory.transform.localRotation = Quaternion.Euler(0f, yaws[i], 0f);
            AddPart(factory.transform, PrimitiveType.Cube, "Hall", new Vector3(0f, 2.0f, 0f), new Vector3(6.2f, 4.0f, 4.6f), stone);
            AddPart(factory.transform, PrimitiveType.Cube, "Roof", new Vector3(0f, 4.25f, 0f), new Vector3(6.6f, 0.50f, 5.0f), roof);
            AddPart(factory.transform, PrimitiveType.Cylinder, "ChimneyA", new Vector3(1.8f, 5.2f, -1.1f), new Vector3(0.85f, 2.6f, 0.85f), stone);
            AddPart(factory.transform, PrimitiveType.Cylinder, "ChimneyB", new Vector3(-1.7f, 4.7f, -1.1f), new Vector3(0.75f, 2.1f, 0.75f), stone);
            AddPart(factory.transform, PrimitiveType.Cylinder, "Wheel", new Vector3(-3.3f, 1.9f, 0f), new Vector3(2.4f, 0.28f, 2.4f), wood).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            AddPart(factory.transform, PrimitiveType.Cube, "LoadingBay", new Vector3(0f, 0.9f, 2.7f), new Vector3(2.4f, 1.8f, 1.1f), gold);
        }

        return SavePrefab(root, PrefabFolder + "/Level3/Level3_WorkshopIndustry.prefab");
    }

    private static GameObject BuildCarPrefab(Material body, Material wheel, Material glass)
    {
        GameObject root = new GameObject("LowPolyCar");
        AddPart(root.transform, PrimitiveType.Cube, "Chassis", new Vector3(0f, 0.35f, 0f), new Vector3(0.9f, 0.4f, 1.7f), body);
        AddPart(root.transform, PrimitiveType.Cube, "Cabin", new Vector3(0f, 0.68f, -0.1f), new Vector3(0.75f, 0.34f, 0.95f), glass);
        AddWheels(root.transform, wheel, 0.48f, 0.55f, 0.22f);
        return SavePrefab(root, PrefabFolder + "/LowPolyCar.prefab");
    }

    private static GameObject BuildTruckPrefab(Material body, Material cargo, Material wheel)
    {
        GameObject root = new GameObject("LowPolyTruck");
        AddPart(root.transform, PrimitiveType.Cube, "Cab", new Vector3(0f, 0.55f, 0.75f), new Vector3(1.05f, 0.75f, 0.85f), body);
        AddPart(root.transform, PrimitiveType.Cube, "Trailer", new Vector3(0f, 0.75f, -0.55f), new Vector3(1.1f, 1.05f, 1.65f), cargo);
        AddWheels(root.transform, wheel, 0.56f, 0.82f, 0.28f);
        return SavePrefab(root, PrefabFolder + "/LowPolyTruck.prefab");
    }

    private static GameObject BuildTrainPrefab(Material body, Material trim, Material wheel)
    {
        GameObject root = new GameObject("LowPolyTrain");
        AddPart(root.transform, PrimitiveType.Cube, "Engine", new Vector3(0f, 0.75f, 0.85f), new Vector3(1.1f, 0.95f, 2.2f), body);
        AddPart(root.transform, PrimitiveType.Cylinder, "Stack", new Vector3(0f, 1.45f, 1.45f), new Vector3(0.28f, 0.45f, 0.28f), trim);
        AddPart(root.transform, PrimitiveType.Cube, "Carriage", new Vector3(0f, 0.65f, -1.75f), new Vector3(1.05f, 0.8f, 2.0f), trim);
        AddWheels(root.transform, wheel, 0.55f, 1.2f, 0.28f);
        return SavePrefab(root, PrefabFolder + "/LowPolyTrain.prefab");
    }

    private static GameObject BuildBoatPrefab(Material wood, Material sail)
    {
        GameObject root = new GameObject("LowPolyBoat");
        AddPart(root.transform, PrimitiveType.Cube, "Hull", new Vector3(0f, 0.18f, 0f), new Vector3(0.85f, 0.32f, 1.8f), wood);
        AddPart(root.transform, PrimitiveType.Cylinder, "Mast", new Vector3(0f, 0.95f, 0.1f), new Vector3(0.08f, 0.85f, 0.08f), wood);
        AddPart(root.transform, PrimitiveType.Cube, "Sail", new Vector3(0f, 1.05f, 0.1f), new Vector3(0.05f, 0.95f, 0.85f), sail);
        return SavePrefab(root, PrefabFolder + "/LowPolyBoat.prefab");
    }

    private static GameObject BuildPlanePrefab(Material body, Material cockpit, Material accent)
    {
        GameObject root = new GameObject("LowPolyPlane");
        AddPart(root.transform, PrimitiveType.Cube, "Fuselage", new Vector3(0f, 0.45f, 0f), new Vector3(0.55f, 0.5f, 2.4f), body);
        AddPart(root.transform, PrimitiveType.Cube, "Cockpit", new Vector3(0f, 0.72f, 0.5f), new Vector3(0.42f, 0.28f, 0.65f), cockpit);
        AddPart(root.transform, PrimitiveType.Cube, "MainWing", new Vector3(0f, 0.48f, 0.15f), new Vector3(2.8f, 0.09f, 0.65f), accent);
        AddPart(root.transform, PrimitiveType.Cube, "TailWing", new Vector3(0f, 0.52f, -0.98f), new Vector3(1.1f, 0.08f, 0.36f), accent);
        AddPart(root.transform, PrimitiveType.Cube, "TailFin", new Vector3(0f, 0.82f, -0.98f), new Vector3(0.08f, 0.62f, 0.36f), accent);
        return SavePrefab(root, PrefabFolder + "/LowPolyPlane.prefab");
    }

    private static GameObject BuildRailwayTrackStationPrefab(Material wood, Material stone, Material roofMat, Material railMat)
    {
        GameObject root = new GameObject("RailwayTrackAndStation");
        // Closed railway loop stays south/east of the mountain and river footprints.
        AddPart(root.transform, PrimitiveType.Cube, "TrackSouth", new Vector3(4f, 0.03f, -13.5f), new Vector3(78f, 0.06f, 0.9f), wood);
        AddPart(root.transform, PrimitiveType.Cube, "TrackWest", new Vector3(-35f, 0.03f, -22.25f), new Vector3(0.9f, 0.06f, 17.5f), railMat);
        AddPart(root.transform, PrimitiveType.Cube, "TrackEast", new Vector3(43f, 0.03f, 8.25f), new Vector3(0.9f, 0.06f, 43.5f), railMat);
        AddPart(root.transform, PrimitiveType.Cube, "TrackNorth", new Vector3(54f, 0.03f, 30f), new Vector3(22f, 0.06f, 0.9f), wood);
        AddPart(root.transform, PrimitiveType.Cube, "TrackFarEast", new Vector3(65f, 0.03f, -0.5f), new Vector3(0.9f, 0.06f, 61f), railMat);
        AddPart(root.transform, PrimitiveType.Cube, "TrackReturn", new Vector3(15f, 0.03f, -31f), new Vector3(100f, 0.06f, 0.9f), wood);
        // Station is beside the southern track, clear of the mountain and house footprints.
        AddPart(root.transform, PrimitiveType.Cube, "StationPlatform", new Vector3(-32f, 0.14f, -16.5f), new Vector3(4.2f, 0.28f, 1.4f), stone);
        AddPart(root.transform, PrimitiveType.Cube, "StationHall", new Vector3(-32f, 0.85f, -17.0f), new Vector3(2.8f, 1.2f, 1.1f), stone);
        AddPart(root.transform, PrimitiveType.Cube, "StationRoof", new Vector3(-32f, 1.58f, -17.0f), new Vector3(3.1f, 0.24f, 1.35f), roofMat);
        return SavePrefab(root, PrefabFolder + "/RailwayTrackAndStation.prefab");
    }

    private static GameObject BuildHarborPortPrefab(Material wood, Material stone, Material roofMat)
    {
        GameObject root = new GameObject("HarborPort");
        AddPart(root.transform, PrimitiveType.Cube, "PierDeck", new Vector3(0f, 0.12f, 0f), new Vector3(2.4f, 0.16f, 1.5f), wood);
        AddPart(root.transform, PrimitiveType.Cube, "PierHead", new Vector3(0.8f, 0.12f, 0f), new Vector3(0.8f, 0.16f, 2.8f), wood);
        AddPart(root.transform, PrimitiveType.Cube, "PortShed", new Vector3(-0.7f, 0.55f, 0.35f), new Vector3(1.1f, 0.9f, 1.0f), stone);
        AddPart(root.transform, PrimitiveType.Cube, "PortRoof", new Vector3(-0.7f, 1.08f, 0.35f), new Vector3(1.25f, 0.2f, 1.15f), roofMat);
        return SavePrefab(root, PrefabFolder + "/HarborPort.prefab");
    }

    private static GameObject BuildAirportRunwayPrefab(Material tarmac, Material stripeMat, Material towerGlass)
    {
        GameObject root = new GameObject("AirportAndRunway");
        AddPart(root.transform, PrimitiveType.Cube, "RunwayStrip", new Vector3(0f, 0.03f, 0f), new Vector3(9.5f, 0.06f, 2.6f), tarmac);
        for (int i = -3; i <= 3; i += 2)
            AddPart(root.transform, PrimitiveType.Cube, "RunwayStripe_" + i, new Vector3(i * 1.1f, 0.065f, 0f), new Vector3(0.95f, 0.02f, 0.22f), stripeMat);
        AddPart(root.transform, PrimitiveType.Cube, "TerminalBody", new Vector3(-2.5f, 0.65f, -2.2f), new Vector3(3.0f, 1.3f, 1.5f), stripeMat);
        AddPart(root.transform, PrimitiveType.Cube, "ControlTower", new Vector3(-0.6f, 1.45f, -2.2f), new Vector3(0.85f, 2.9f, 0.85f), tarmac);
        AddPart(root.transform, PrimitiveType.Cube, "ControlCab", new Vector3(-0.6f, 3.0f, -2.2f), new Vector3(1.15f, 0.55f, 1.15f), towerGlass);
        return SavePrefab(root, PrefabFolder + "/AirportAndRunway.prefab");
    }

    private static void AddWheels(Transform parent, Material mat, float x, float z, float size)
    {
        Vector3[] positions = { new Vector3(-x, size * 0.5f, z), new Vector3(x, size * 0.5f, z), new Vector3(-x, size * 0.5f, -z), new Vector3(x, size * 0.5f, -z) };
        for (int i = 0; i < positions.Length; i++)
        {
            GameObject w = AddPart(parent, PrimitiveType.Cylinder, "Wheel_" + i, positions[i], new Vector3(size, 0.1f, size), mat);
            w.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
    }

    private static GameObject AddPart(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        obj.transform.localScale = scale;
        Renderer r = obj.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return obj;
    }

    private static void CreateDisk(Transform parent, string name, float y, Vector3 scale, Material mat)
    {
        GameObject disk = AddPart(parent, PrimitiveType.Cylinder, name, new Vector3(0f, y, 0f), scale, mat);
        Collider col = disk.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.DestroyImmediate(col);
    }

    private static GameObject SavePrefab(GameObject root, string path)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    private static Material LoadMat(string path, Color fallback)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        return m != null ? m : GetOrCreateColorMat(Path.GetFileNameWithoutExtension(path), fallback);
    }

    private static Material GetOrCreateColorMat(string name, Color color)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = new Material(sh) { name = name, color = color };
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Sprite LoadSprite(string path)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null && (imp.textureType != TextureImporterType.Sprite || !imp.alphaIsTransparency))
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static void EnsureFolders()
    {
        EnsureFolder("Assets/GODHAND_Assets", "CreationLevel3_4");
        EnsureFolder(GeneratedFolder, "Prefabs");
        EnsureFolder(PrefabFolder, "Level3");
        EnsureFolder(GeneratedFolder, "Seeds");
        EnsureFolder(GeneratedFolder, "Materials");
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(parent, child);
    }

    private static T[] FindInScene<T>(Scene scene) where T : Component
    {
        return scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
    }

    private static GameObject FindNamed(Scene scene, string name)
    {
        foreach (GameObject r in scene.GetRootGameObjects())
        {
            Transform found = FindTransform(r.transform, name);
            if (found != null) return found.gameObject;
        }
        return null;
    }

    private static Transform FindTransform(Transform root, string target)
    {
        if (root.name == target) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform f = FindTransform(root.GetChild(i), target);
            if (f != null) return f;
        }
        return null;
    }
}
#endif
