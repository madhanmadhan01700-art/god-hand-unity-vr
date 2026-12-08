#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[InitializeOnLoad]
public static class GodHandCreationLandscapeEnhancer
{
    private const string ScenePath = "Assets/Scenes/CreationLevel1.unity";
    private const string RequestPath = "Library/GOD_HAND_CREATION_LANDSCAPE_REQUEST";

    static GodHandCreationLandscapeEnhancer()
    {
        EditorApplication.update += ProcessRequest;
    }

    [MenuItem("Tools/GOD HAND/Enhance Creation Level 1 Landscape")]
    private static void ApplyFromMenu()
    {
        RebuildEnvironment();
    }

    [MenuItem("Tools/GOD HAND/Configure Creation Level 1 World Builder")]
    private static void ConfigureCreationWorldBuilder()
    {
        Scene previousActive = SceneManager.GetActiveScene();
        bool openedScene = false;
        try
        {
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                openedScene = true;
            }

            if (scene.isDirty)
            {
                string backupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "ChatGPT", "god hand", "backups", "GOD_HAND_2026-11-26", "seed_world_generation");
                Directory.CreateDirectory(backupFolder);
                string liveBackupPath = Path.Combine(backupFolder, "CreationLevel1_live_before_world_builder_install.unity");
                if (!File.Exists(liveBackupPath) && !EditorSceneManager.SaveScene(scene, liveBackupPath, true))
                    throw new InvalidOperationException("The unsaved CreationLevel1 scene could not be backed up; world builder setup stopped.");
            }

            SceneManager.SetActiveScene(scene);
            GameObject world = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "GOD HAND - Creation Level 1");
            CreationLevel1Controller controller = world != null
                ? world.GetComponentInChildren<CreationLevel1Controller>(true)
                : null;
            CreationLevel1Token[] tokens = world != null
                ? world.GetComponentsInChildren<CreationLevel1Token>(true)
                : Array.Empty<CreationLevel1Token>();
            CreationLevel1Socket[] sockets = world != null
                ? world.GetComponentsInChildren<CreationLevel1Socket>(true)
                : Array.Empty<CreationLevel1Socket>();

            Mesh cone = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/CreationLevel1/Meshes/UnitLowPolyCone.asset");
            Material mountain = LoadMaterial("Mountain");
            Material snow = LoadMaterial("Snow");
            Material water = LoadMaterial("Water");
            Material bark = LoadMaterial("Bark");
            Material pine = LoadMaterial("Pine");
            Material pineLight = LoadMaterial("PineLight");
            bool tokenComponentsValid = tokens.Length == 3 && tokens.All(token => token != null &&
                token.GetComponent<Rigidbody>() != null && token.GetComponent<Collider>() != null &&
                token.GetComponent<XRGrabInteractable>() != null);
            bool socketKindsValid = sockets.Length == 3 && sockets.Select(socket => socket.RequiredPiece).Distinct().Count() == 3;
            if (world == null || controller == null || !tokenComponentsValid || !socketKindsValid || cone == null)
                throw new InvalidOperationException("The existing CreationLevel1 hierarchy, grab tokens, matching sockets, or low-poly assets failed validation; no builder was installed.");

            CreationLevel1WorldBuilder builder = world.GetComponent<CreationLevel1WorldBuilder>();
            if (builder == null)
                builder = Undo.AddComponent<CreationLevel1WorldBuilder>(world);
            Undo.RecordObject(builder, "Configure Creation Level 1 World Builder");
            builder.ConfigureAssets(cone, mountain, snow, water, bark, pine, pineLight);
            EditorUtility.SetDirty(builder);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Unity could not save the Creation Level 1 world builder component.");

            Debug.Log("Creation Level 1 world builder configured with the existing low-poly cone and GOD HAND mountain, snow, water, bark, and pine materials. Three seed tokens and three unique matching sockets were verified.", builder);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            try
            {
                if (previousActive.IsValid() && previousActive.isLoaded)
                    SceneManager.SetActiveScene(previousActive);
                if (openedScene)
                {
                    Scene loaded = SceneManager.GetSceneByPath(ScenePath);
                    if (loaded.IsValid() && loaded.isLoaded)
                        EditorSceneManager.CloseScene(loaded, true);
                }
            }
            catch { }
        }
    }

    [MenuItem("Tools/GOD HAND/Validate Creation Level 1 World Generation")]
    private static void ValidateCreationWorldGeneration()
    {
        Scene preview = default;
        try
        {
            Mesh cone = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/CreationLevel1/Meshes/UnitLowPolyCone.asset");
            if (cone == null)
                throw new InvalidOperationException("The existing low-poly cone mesh is missing.");

            preview = EditorSceneManager.NewPreviewScene();
            GameObject world = new GameObject("Temporary Creation World Generation Validation");
            SceneManager.MoveGameObjectToScene(world, preview);
            CreationLevel1WorldBuilder builder = world.AddComponent<CreationLevel1WorldBuilder>();
            builder.ConfigureAssets(cone, LoadMaterial("Mountain"), LoadMaterial("Snow"), LoadMaterial("Water"),
                LoadMaterial("Bark"), LoadMaterial("Pine"), LoadMaterial("PineLight"));

            CreationPieceKind[] pieces = { CreationPieceKind.Mountain, CreationPieceKind.Water, CreationPieceKind.Forest };
            Transform[] anchors = new Transform[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
            {
                GameObject anchor = new GameObject(pieces[i] + " Validation Socket");
                SceneManager.MoveGameObjectToScene(anchor, preview);
                anchor.transform.position = new Vector3((i - 1) * 5.2f, 0.05f, 3f);
                anchors[i] = anchor.transform;
                if (!builder.GeneratePlacedElement(pieces[i], anchors[i]) ||
                    !builder.GeneratePlacedElement(pieces[i], anchors[i]))
                    throw new InvalidOperationException("Could not generate or safely re-request the " + pieces[i] + " world element.");
            }

            Transform generated = world.transform.Find("Generated Creation Elements");
            if (generated == null || generated.childCount != 3)
                throw new InvalidOperationException("Duplicate prevention failed; expected exactly three generated world elements.");

            string json = builder.CaptureWorldStateJson();
            CreationLevel1WorldState data = JsonUtility.FromJson<CreationLevel1WorldState>(json);
            if (data == null || data.elements == null || data.elements.Count != 3)
                throw new InvalidOperationException("Generated world state did not serialize three placed elements.");

            int totalVertices = 0;
            foreach (Transform element in generated)
            {
                MeshFilter[] filters = element.GetComponentsInChildren<MeshFilter>(true);
                MeshRenderer[] renderers = element.GetComponentsInChildren<MeshRenderer>(true);
                if (filters.Length == 0 || renderers.Length == 0 || filters.Any(filter => filter.sharedMesh == null))
                    throw new InvalidOperationException("Generated element " + element.name + " has a missing mesh or renderer.");
                foreach (MeshFilter filter in filters)
                    totalVertices += filter.sharedMesh.vertexCount;
            }

            if (!builder.RestoreWorldStateJson(json))
                throw new InvalidOperationException("The captured world state could not be reconstructed.");
            generated = world.transform.Find("Generated Creation Elements");
            if (generated == null || generated.childCount != 3)
                throw new InvalidOperationException("World-state restoration did not reconstruct exactly three generated elements.");

            Debug.Log("Creation Level 1 generation validation passed: mountain, winding water, and clustered forest each generated once; JSON state captured/restored; generated mesh vertex count=" + totalVertices + ".");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            if (preview.IsValid() && preview.isLoaded)
                EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static void ProcessRequest()
    {
        if (!File.Exists(RequestPath) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying)
            return;

        try { File.Delete(RequestPath); } catch { }
        EditorApplication.delayCall += RebuildEnvironment;
    }

    public static void RebuildEnvironment()
    {
        var report = new StringBuilder();
        Scene previousActive = SceneManager.GetActiveScene();
        bool openedScene = false;
        try
        {
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                openedScene = true;
            }
            if (scene.isDirty)
            {
                string backupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "ChatGPT", "god hand", "backups", "GOD_HAND_2026-11-26", "creation_environment_rebuild");
                Directory.CreateDirectory(backupFolder);
                string liveBackupPath = Path.Combine(backupFolder, "CreationLevel1_live_editor_state.unity");
                if (!File.Exists(liveBackupPath))
                {
                    if (!EditorSceneManager.SaveScene(scene, liveBackupPath, true))
                        throw new InvalidOperationException("CreationLevel1 has unsaved Editor changes and its live-state backup could not be created; rebuild stopped.");
                    report.AppendLine("Saved the unsaved in-memory CreationLevel1 scene to " + liveBackupPath + " before replacing environment objects.");
                }
                else report.AppendLine("Retained the existing pre-rebuild live-state backup at " + liveBackupPath + ".");
            }

            SceneManager.SetActiveScene(scene);
            GameObject world = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "GOD HAND - Creation Level 1");
            if (world == null) throw new InvalidOperationException("Could not find the existing Creation Level 1 world root.");

            GameObject xrOrigin = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "XR Origin (XR Rig)");
            MonoBehaviour interactionManager = scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<MonoBehaviour>(true))
                .FirstOrDefault(component => component != null && component.GetType().Name == "XRInteractionManager");
            CreationLevel1Controller controller = world.GetComponentInChildren<CreationLevel1Controller>(true);
            CreationLevel1Token[] originalTokens = world.GetComponentsInChildren<CreationLevel1Token>(true);
            CreationLevel1Socket[] originalSockets = world.GetComponentsInChildren<CreationLevel1Socket>(true);
            Button returnButton = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Button>(true))
                .FirstOrDefault(button => button.name == "Return To Menu Button");
            if (xrOrigin == null || interactionManager == null || controller == null || originalTokens.Length != 3 ||
                originalSockets.Length != 3 || returnButton == null)
                throw new InvalidOperationException("Required XR, token, socket, controller, or return-to-menu objects are missing; environment rebuild was stopped.");

            // The old altar is separate from the tokens and matching shrines. Verify
            // it is only a static mesh before removing its visuals from the meadow.
            RemoveLegacyAltarVisual(world.transform, "Creation Seed Altar", report);
            RemoveLegacyAltarVisual(world.transform, "Altar gilded lip", report);

            // These two named roots contain only the old island/vista visuals. Tokens,
            // shrines, objective controller, HUD, XR rig, and return button are outside them.
            DestroyNamedChild(world.transform, "Alpine Creation Island");
            DestroyNamedChild(world.transform, "Celestial Alpine Vista");
            DestroyNamedChild(world.transform, "Open Creation Landscape");

            Transform landscape = CreateOpenLandscape(world.transform, report);
            Camera playerCamera = xrOrigin.GetComponentInChildren<Camera>(true);
            if (playerCamera == null)
                throw new InvalidOperationException("The existing XR Origin has no camera; the landscape toolbar cannot be positioned safely.");
            CreateCreationToolbar(playerCamera, report);

            ConfigureSceneLighting(report);
            ValidateScene(scene, report);
            if (controller == null || originalTokens.Any(token => token == null) || originalSockets.Any(socket => socket == null) ||
                returnButton == null || xrOrigin == null || interactionManager == null || landscape == null)
                throw new InvalidOperationException("A required gameplay or XR object changed during the environment rebuild.");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Unity could not save CreationLevel1.");
            AssetDatabase.SaveAssets();
            report.AppendLine("RESULT: SUCCESS");
        }
        catch (Exception ex)
        {
            report.AppendLine("RESULT: FAILED");
            report.AppendLine(ex.ToString());
            Debug.LogException(ex);
        }
        finally
        {
            try
            {
                if (previousActive.IsValid() && previousActive.isLoaded)
                    SceneManager.SetActiveScene(previousActive);
                if (openedScene)
                {
                    Scene loaded = SceneManager.GetSceneByPath(ScenePath);
                    if (loaded.IsValid() && loaded.isLoaded) EditorSceneManager.CloseScene(loaded, true);
                }
            }
            catch { }
            Debug.Log(report.ToString());
        }
    }

    private static Transform CreateOpenLandscape(Transform world, StringBuilder report)
    {
        const string terrainPath = "Assets/GOD_HAND/CreationLevel1/Meshes/OpenCreationTerrain.asset";
        const string riverPath = "Assets/GOD_HAND/CreationLevel1/Meshes/OpenCreationRiver.asset";
        Mesh cone = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/CreationLevel1/Meshes/UnitLowPolyCone.asset");
        if (cone == null)
            throw new InvalidOperationException("The existing low-poly cone mesh is missing.");

        Transform landscape = new GameObject("Open Creation Landscape").transform;
        landscape.SetParent(world, false);

        Mesh terrainMesh = BuildTerrainMesh(terrainPath);
        GameObject terrain = new GameObject("Wide Rolling Green Terrain", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
        terrain.transform.SetParent(landscape, false);
        terrain.transform.localPosition = new Vector3(0f, 0f, 35f);
        terrain.GetComponent<MeshFilter>().sharedMesh = terrainMesh;
        terrain.GetComponent<MeshRenderer>().sharedMaterial = LoadOrCreateMeadowMaterial();
        terrain.GetComponent<MeshCollider>().sharedMesh = terrainMesh;
        ConfigureRenderer(terrain.GetComponent<MeshRenderer>(), true);
        SetBatched(terrain);

        Mesh riverMesh = BuildRiverMesh(riverPath);
        GameObject river = new GameObject("Winding River Through the Meadow", typeof(MeshFilter), typeof(MeshRenderer));
        river.transform.SetParent(landscape, false);
        river.GetComponent<MeshFilter>().sharedMesh = riverMesh;
        river.GetComponent<MeshRenderer>().sharedMaterial = LoadMaterial("Water");
        ConfigureRenderer(river.GetComponent<MeshRenderer>(), true);
        SetBatched(river);

        BuildLeftMountainRange(landscape, cone);
        BuildForestAreas(landscape, cone);
        report.AppendLine("Built a 150 by 140 metre low-relief meadow, a winding central river, varied left-side low-poly mountain groups, distant peaks, and 60 clustered forest pines.");
        return landscape;
    }

    private static void RemoveLegacyAltarVisual(Transform parent, string objectName, StringBuilder report)
    {
        Transform target = parent.Find(objectName);
        if (target == null) return;

        Component[] components = target.GetComponents<Component>();
        bool visualOnly = target.childCount == 0 && components.All(component =>
            component is Transform || component is MeshFilter || component is MeshRenderer);
        if (!visualOnly || target.GetComponent<MeshRenderer>() == null || target.GetComponent<Collider>() != null ||
            target.GetComponent<MonoBehaviour>() != null)
            throw new InvalidOperationException("Refusing to remove " + objectName + ": it has non-visual components or children.");

        UnityEngine.Object.DestroyImmediate(target.gameObject);
        report.AppendLine("Removed static mesh-only legacy altar visual: " + objectName + ".");
    }

    private static void DestroyNamedChild(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child != null)
            UnityEngine.Object.DestroyImmediate(child.gameObject);
    }

    private static Mesh BuildTerrainMesh(string assetPath)
    {
        const int columns = 61;
        const int rows = 57;
        const float width = 150f;
        const float depth = 140f;
        Vector3[] vertices = new Vector3[columns * rows];
        int[] triangles = new int[(columns - 1) * (rows - 1) * 6];

        for (int z = 0; z < rows; z++)
        {
            float localZ = -depth * 0.5f + depth * z / (rows - 1f);
            float worldZ = localZ + 35f;
            for (int x = 0; x < columns; x++)
            {
                float worldX = -width * 0.5f + width * x / (columns - 1f);
                vertices[z * columns + x] = new Vector3(worldX, SampleTerrainHeight(worldX, worldZ), localZ);
            }
        }

        int triangle = 0;
        for (int z = 0; z < rows - 1; z++)
        {
            for (int x = 0; x < columns - 1; x++)
            {
                int a = z * columns + x;
                int b = a + 1;
                int c = a + columns;
                int d = c + 1;
                triangles[triangle++] = a;
                triangles[triangle++] = c;
                triangles[triangle++] = b;
                triangles[triangle++] = b;
                triangles[triangle++] = c;
                triangles[triangle++] = d;
            }
        }

        Mesh mesh = LoadOrCreateMesh(assetPath, "Open Creation Terrain");
        mesh.Clear();
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Mesh BuildRiverMesh(string assetPath)
    {
        const int segments = 144;
        Vector2[] route =
        {
            new Vector2(0f, -30f), new Vector2(-12f, -17f), new Vector2(-24f, -3f),
            new Vector2(-26f, 10f), new Vector2(-12f, 22f), new Vector2(13f, 35f),
            new Vector2(25f, 49f), new Vector2(28f, 63f), new Vector2(14f, 77f),
            new Vector2(-12f, 91f), new Vector2(-20f, 105f)
        };
        Vector3[] vertices = new Vector3[(segments + 1) * 2];
        int[] triangles = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector2 point = SampleCatmullRom(route, t);
            float z = point.y;
            float centerX = point.x;
            float halfWidth = 3.1f + 0.55f * Mathf.Sin(t * Mathf.PI * 4f) + 0.2f * Mathf.Sin(t * Mathf.PI * 9f);
            float leftX = centerX - halfWidth;
            float rightX = centerX + halfWidth;
            vertices[i * 2] = new Vector3(leftX, SampleTerrainHeight(leftX, z) + 0.045f, z);
            vertices[i * 2 + 1] = new Vector3(rightX, SampleTerrainHeight(rightX, z) + 0.045f, z);

            if (i < segments)
            {
                int a = i * 2;
                int b = a + 1;
                int c = a + 2;
                int d = a + 3;
                int offset = i * 6;
                triangles[offset] = a;
                triangles[offset + 1] = c;
                triangles[offset + 2] = b;
                triangles[offset + 3] = b;
                triangles[offset + 4] = c;
                triangles[offset + 5] = d;
            }
        }

        Mesh mesh = LoadOrCreateMesh(assetPath, "Open Creation River");
        mesh.Clear();
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Vector2 SampleCatmullRom(Vector2[] points, float t)
    {
        float scaled = Mathf.Clamp01(t) * (points.Length - 1);
        int segment = Mathf.Min(Mathf.FloorToInt(scaled), points.Length - 2);
        float u = scaled - segment;
        Vector2 p0 = points[Mathf.Max(0, segment - 1)];
        Vector2 p1 = points[segment];
        Vector2 p2 = points[segment + 1];
        Vector2 p3 = points[Mathf.Min(points.Length - 1, segment + 2)];
        return 0.5f * ((2f * p1) + (-p0 + p2) * u +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * (u * u) +
            (-p0 + 3f * p1 - 3f * p2 + p3) * (u * u * u));
    }

    private static Mesh LoadOrCreateMesh(string assetPath, string meshName)
    {
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (mesh != null)
            return mesh;

        mesh = new Mesh { name = meshName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt16 };
        AssetDatabase.CreateAsset(mesh, assetPath);
        return mesh;
    }

    private static float SampleTerrainHeight(float x, float z)
    {
        float broad = (Mathf.PerlinNoise((x + 220f) * 0.026f, (z + 410f) * 0.026f) - 0.5f) * 2f;
        float detail = (Mathf.PerlinNoise((x + 80f) * 0.071f, (z + 150f) * 0.071f) - 0.5f) * 2f;
        float edgeDistance = Mathf.Max(Mathf.Abs(x) - 16f, Mathf.Abs(z - 6f) - 25f);
        float relief = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeDistance / 32f));
        return (broad * 1.25f + detail * 0.28f) * relief;
    }

    private static void BuildLeftMountainRange(Transform parent, Mesh cone)
    {
        Material mountain = LoadMaterial("Mountain");
        Material snow = LoadMaterial("Snow");
        // Overlapping, differently proportioned low-poly masses break up the
        // repeated cone silhouette while keeping the central creation clearing open.
        AddPeak(parent, cone, mountain, snow, new Vector3(-52f, SampleTerrainHeight(-52f, 43f), 43f), new Vector3(39f, 34f, 31f), new Vector3(0f, 0f, -3.5f));
        AddPeak(parent, cone, mountain, snow, new Vector3(-76f, SampleTerrainHeight(-76f, 37f), 37f), new Vector3(29f, 23f, 25f), new Vector3(1f, -9f, 5f));
        AddPeak(parent, cone, mountain, snow, new Vector3(-37f, SampleTerrainHeight(-37f, 49f), 49f), new Vector3(27f, 25f, 26f), new Vector3(-2f, 12f, -4f));
        AddPeak(parent, cone, mountain, snow, new Vector3(-64f, SampleTerrainHeight(-64f, 65f), 65f), new Vector3(33f, 28f, 28f), new Vector3(2f, 6f, 3f));
        AddPeak(parent, cone, mountain, snow, new Vector3(-39f, SampleTerrainHeight(-39f, 72f), 72f), new Vector3(25f, 21f, 24f), new Vector3(-1f, -14f, -5f));
        AddPeak(parent, cone, mountain, snow, new Vector3(-79f, SampleTerrainHeight(-79f, 80f), 80f), new Vector3(27f, 22f, 25f), new Vector3(2f, 11f, 4f));

        Vector3[] distantPositions =
        {
            new Vector3(-72f, 0f, 101f), new Vector3(-52f, 0f, 108f), new Vector3(-31f, 0f, 101f),
            new Vector3(-12f, 0f, 107f), new Vector3(10f, 0f, 103f)
        };
        Vector3[] distantScales =
        {
            new Vector3(28f, 18f, 24f), new Vector3(33f, 22f, 28f), new Vector3(25f, 17f, 23f),
            new Vector3(31f, 20f, 25f), new Vector3(29f, 18f, 24f)
        };
        for (int i = 0; i < distantPositions.Length; i++)
        {
            Vector3 position = distantPositions[i];
            position.y = SampleTerrainHeight(position.x, position.z);
            AddPeak(parent, cone, mountain, snow, position, distantScales[i]);
        }
    }

    private static void BuildForestAreas(Transform parent, Mesh cone)
    {
        Material bark = LoadMaterial("Bark");
        Material pine = LoadMaterial("Pine");
        Material pineLight = LoadMaterial("PineLight");

        // Deterministic natural groves frame the river while leaving a broad
        // meadow and seed-placement area clear around the player.
        Vector2[] groveCenters =
        {
            new Vector2(-38f, -16f), new Vector2(-54f, 7f), new Vector2(-39f, 35f),
            new Vector2(-57f, 59f), new Vector2(-39f, 83f), new Vector2(-59f, 100f),
            new Vector2(39f, 33f), new Vector2(56f, 55f), new Vector2(40f, 78f), new Vector2(58f, 98f)
        };
        UnityEngine.Random.State previousRandomState = UnityEngine.Random.state;
        UnityEngine.Random.InitState(43107);
        try
        {
            int treeNumber = 0;
            for (int groveIndex = 0; groveIndex < groveCenters.Length; groveIndex++)
            {
                Vector2 center = groveCenters[groveIndex];
                int placed = 0;
                int attempts = 0;
                while (placed < 6 && attempts++ < 80)
                {
                    float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                    float radius = Mathf.Sqrt(UnityEngine.Random.Range(0.08f, 1f));
                    float x = center.x + Mathf.Cos(angle) * radius * UnityEngine.Random.Range(5f, 11f);
                    float z = center.y + Mathf.Sin(angle) * radius * UnityEngine.Random.Range(5f, 10f);
                    if (Mathf.Abs(x) < 22f || Mathf.Abs(x - RiverCenterX(z)) < 10f)
                        continue;

                    float treeScale = UnityEngine.Random.Range(0.78f, 1.28f);
                    Vector3 position = new Vector3(x, SampleTerrainHeight(x, z), z);
                    AddPine(parent, cone, LoadMaterial("Grass"), bark, pine, pineLight,
                        "Meadow Grove Pine " + (++treeNumber), position, treeScale);
                    Transform tree = parent.Find("Meadow Grove Pine " + treeNumber);
                    if (tree != null) tree.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                    placed++;
                }
            }
        }
        finally
        {
            UnityEngine.Random.state = previousRandomState;
        }
    }

    private static float RiverCenterX(float z)
    {
        Vector2[] route =
        {
            new Vector2(0f, -30f), new Vector2(-12f, -17f), new Vector2(-24f, -3f),
            new Vector2(-26f, 10f), new Vector2(-12f, 22f), new Vector2(13f, 35f),
            new Vector2(25f, 49f), new Vector2(28f, 63f), new Vector2(14f, 77f),
            new Vector2(-12f, 91f), new Vector2(-20f, 105f)
        };
        float t = Mathf.InverseLerp(-30f, 105f, z);
        return SampleCatmullRom(route, t).x;
    }

    private static void CreateCreationToolbar(Camera camera, StringBuilder report)
    {
        Transform oldToolbar = camera.transform.Find("Creation Mode Toolbar");
        if (oldToolbar != null)
            UnityEngine.Object.DestroyImmediate(oldToolbar.gameObject);

        TMP_FontAsset font = camera.GetComponentsInChildren<TMP_Text>(true)
            .Select(text => text.font).FirstOrDefault(candidate => candidate != null);
        if (font == null)
            font = TMP_Settings.defaultFontAsset;
        if (font == null)
            throw new InvalidOperationException("No existing TMP font asset was found for the creation toolbar.");

        GameObject canvasObject = new GameObject("Creation Mode Toolbar", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(camera.transform, false);
        // Keep the panel on the right side without clipping in narrower per-eye views.
        canvasObject.transform.localPosition = new Vector3(0.34f, 0.02f, 1.5f);
        canvasObject.transform.localRotation = Quaternion.identity;
        canvasObject.transform.localScale = Vector3.one * 0.001f;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(400f, 600f);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        canvas.sortingOrder = 4;
        canvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

        Image panel = CreateToolbarImage("Translucent Celestial Panel", canvasObject.transform,
            new Vector2(400f, 600f), Vector2.zero, new Color(0.045f, 0.13f, 0.24f, 0.72f));
        panel.raycastTarget = false;
        CreateToolbarImage("Gold Top Border", panel.transform, new Vector2(360f, 4f), new Vector2(0f, 278f),
            new Color(0.87f, 0.69f, 0.34f, 0.92f));
        CreateToolbarText("Toolbar Title", panel.transform, font, "DIVINE CREATION", 28f,
            new Vector2(0f, 220f), new Vector2(360f, 54f), new Color(0.98f, 0.88f, 0.61f, 1f), FontStyles.Bold);
        CreateToolbarText("Toolbar Subtitle", panel.transform, font, "SEEDS IN YOUR HAND", 17f,
            new Vector2(0f, 176f), new Vector2(360f, 40f), new Color(0.76f, 0.88f, 0.98f, 0.95f), FontStyles.Normal);

        string[] labels = { "MOUNTAIN", "WATER", "FOREST" };
        Color[] gemColors =
        {
            new Color(0.82f, 0.87f, 0.93f, 1f),
            new Color(0.31f, 0.82f, 0.98f, 1f),
            new Color(0.44f, 0.88f, 0.60f, 1f)
        };
        float[] rowY = { 90f, -15f, -120f };
        for (int i = 0; i < labels.Length; i++)
        {
            Image row = CreateToolbarImage("Seed Reference " + labels[i], panel.transform,
                new Vector2(340f, 76f), new Vector2(0f, rowY[i]), new Color(0.14f, 0.28f, 0.42f, 0.58f));
            row.raycastTarget = false;
            Image gem = CreateToolbarImage(labels[i] + " Gem", row.transform,
                new Vector2(22f, 22f), new Vector2(-120f, 0f), gemColors[i]);
            gem.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            CreateToolbarText(labels[i] + " Label", row.transform, font, labels[i], 24f,
                new Vector2(42f, 0f), new Vector2(210f, 58f), Color.white, FontStyles.Bold);
        }

        CreateToolbarText("Toolbar Hint", panel.transform, font, "GRAB A SEED TO PLACE IT", 16f,
            new Vector2(0f, -238f), new Vector2(360f, 48f), new Color(0.80f, 0.91f, 0.98f, 0.96f), FontStyles.Normal);
        CreateToolbarImage("Gold Bottom Border", panel.transform, new Vector2(360f, 4f), new Vector2(0f, -279f),
            new Color(0.87f, 0.69f, 0.34f, 0.92f));

        foreach (Graphic graphic in canvasObject.GetComponentsInChildren<Graphic>(true))
            graphic.raycastTarget = false;
        report.AppendLine("Added a right-side translucent world-space Creation toolbar as non-interactive seed guidance; seed interaction remains on the existing XR-grabbable tokens.");
    }

    private static Image CreateToolbarImage(string name, Transform parent, Vector2 size, Vector2 position, Color color)
    {
        GameObject element = new GameObject(name, typeof(RectTransform), typeof(Image));
        element.transform.SetParent(parent, false);
        RectTransform rect = element.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        Image image = element.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text CreateToolbarText(string name, Transform parent, TMP_FontAsset font, string value,
        float size, Vector2 position, Vector2 rectSize, Color color, FontStyles style)
    {
        GameObject element = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        element.transform.SetParent(parent, false);
        RectTransform rect = element.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = rectSize;
        rect.anchoredPosition = position;
        TMP_Text text = element.GetComponent<TMP_Text>();
        text.font = font;
        text.text = value;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        return text;
    }

    private static void BuildVista(Transform root, StringBuilder report)
    {
        Mesh cone = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/GOD_HAND/CreationLevel1/Meshes/UnitLowPolyCone.asset");
        if (cone == null) throw new InvalidOperationException("The existing low-poly cone mesh is missing.");
        Material mountain = LoadMaterial("Mountain");
        Material snow = LoadMaterial("Snow");
        Material grass = LoadMaterial("Grass");
        Material stone = LoadMaterial("IslandStone");
        Material pine = LoadMaterial("Pine");
        Material pineLight = LoadMaterial("PineLight");
        Material bark = LoadMaterial("Bark");
        Material water = LoadMaterial("Water");
        Material waterGlint = LoadMaterial("WaterGlint");

        // Layered alpine peaks extend the existing central landmark into a distant range.
        AddPeak(root, cone, mountain, snow, new Vector3(-11f, -0.1f, 15f), new Vector3(6.5f, 10.5f, 5.2f));
        AddPeak(root, cone, mountain, snow, new Vector3(0f, 0.7f, 19f), new Vector3(8.2f, 14f, 6.1f));
        AddPeak(root, cone, mountain, snow, new Vector3(11f, -0.1f, 16f), new Vector3(7f, 11f, 5.4f));
        AddPeak(root, cone, mountain, snow, new Vector3(-19f, -0.6f, 24f), new Vector3(6.8f, 9f, 5f));
        AddPeak(root, cone, mountain, snow, new Vector3(19f, -0.6f, 25f), new Vector3(7.5f, 10f, 5.4f));

        // Add a few additional pines along the rear rim, leaving the altar clearing and river open.
        Vector3[] grovePositions =
        {
            new Vector3(-10.1f, 0f, 0.8f), new Vector3(-8.5f, 0f, 9.4f), new Vector3(-5.2f, 0f, 10.8f),
            new Vector3(10.1f, 0f, 0.8f), new Vector3(8.5f, 0f, 9.4f), new Vector3(5.2f, 0f, 10.8f)
        };
        for (int i = 0; i < grovePositions.Length; i++)
            AddPine(root, cone, grass, bark, pine, pineLight, "Rear Grove Pine " + (i + 1), grovePositions[i], 0.78f + (i % 3) * 0.11f);

        // Small, low-poly floating islands echo the game''s celestial opening artwork.
        AddFloatingIsland(root, cone, grass, stone, new Vector3(-13f, 7.2f, 15.5f), new Vector3(5.2f, 3.8f, 4f));
        AddFloatingIsland(root, cone, grass, stone, new Vector3(14f, 8.6f, 19f), new Vector3(4.7f, 3.4f, 3.6f));
        AddFloatingIsland(root, cone, grass, stone, new Vector3(0f, 14.5f, 27f), new Vector3(5.6f, 4.1f, 4.3f));

        // Soft cloud puffs add near-field depth on top of the reused cloud skybox.
        AddCloudBank(root, snow, new Vector3(-17f, 6.8f, 14f), 1f);
        AddCloudBank(root, snow, new Vector3(17f, 7.4f, 17f), 1.05f);
        AddCloudBank(root, snow, new Vector3(-8f, 10.5f, 24f), 0.9f);
        AddCloudBank(root, snow, new Vector3(9f, 11.2f, 26f), 0.95f);

        // A shallow widening in the existing stream makes the watercourse read as a small alpine pool.
        GameObject pool = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        pool.name = "Alpine River Pool";
        pool.transform.SetParent(root, false);
        pool.transform.localPosition = new Vector3(-1.6f, 0.045f, 5.4f);
        pool.transform.localScale = new Vector3(4.6f, 0.07f, 2.7f);
        pool.GetComponent<Renderer>().sharedMaterial = water;
        UnityEngine.Object.DestroyImmediate(pool.GetComponent<Collider>());
        ConfigureRenderer(pool.GetComponent<Renderer>(), false);

        GameObject glimmer = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        glimmer.name = "Pool Light Reflection";
        glimmer.transform.SetParent(root, false);
        glimmer.transform.localPosition = new Vector3(-1.9f, 0.085f, 5.1f);
        glimmer.transform.localRotation = Quaternion.Euler(0f, -18f, 0f);
        glimmer.transform.localScale = new Vector3(2.2f, 0.012f, 0.18f);
        glimmer.GetComponent<Renderer>().sharedMaterial = waterGlint;
        UnityEngine.Object.DestroyImmediate(glimmer.GetComponent<Collider>());
        ConfigureRenderer(glimmer.GetComponent<Renderer>(), false);

        report.AppendLine("Added 5 distant low-poly alpine peaks, 6 rear grove pines, 3 floating stone-and-grass islets, 4 small cloud banks, and a shallow widened river pool.");
        report.AppendLine("All new landscape objects use reused meshes/materials; no new textures, packages, or gameplay scripts were added.");
    }

    private static void TuckCentralBackdropPeak(Transform root, StringBuilder report)
    {
        Transform centerPeak = root.Cast<Transform>().FirstOrDefault(t => t.name == "Distant Alpine Peak" && Mathf.Abs(t.localPosition.x) < 0.01f && Mathf.Abs(t.localPosition.z - 19f) < 0.01f);
        Transform centerSnow = root.Cast<Transform>().FirstOrDefault(t => t.name == "Snow-capped Summit" && Mathf.Abs(t.localPosition.x) < 0.01f && Mathf.Abs(t.localPosition.z - 19f) < 0.01f);
        if (centerPeak == null || centerSnow == null)
            throw new InvalidOperationException("Could not locate the central backdrop peak for safe adjustment.");

        centerPeak.localPosition = new Vector3(0f, 0.7f, 29f);
        centerPeak.localScale = new Vector3(7.4f, 9.2f, 5.6f);
        centerSnow.localPosition = new Vector3(0f, 5.95f, 29f);
        centerSnow.localScale = new Vector3(4.07f, 3.86f, 3.08f);
        report.AppendLine("Moved and reduced the central rear peak so the existing central mountain remains the foreground focal point.");
    }
    private static void ConfigureSceneLighting(StringBuilder report)
    {
        Material cloudSky = AssetDatabase.LoadAssetAtPath<Material>("Assets/SkySeries Freebie/DayInTheClouds.mat");
        if (cloudSky == null) throw new InvalidOperationException("The existing DayInTheClouds skybox was not found.");
        RenderSettings.skybox = cloudSky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.60f, 0.76f, 0.96f);
        RenderSettings.ambientEquatorColor = new Color(0.58f, 0.70f, 0.82f);
        RenderSettings.ambientGroundColor = new Color(0.34f, 0.42f, 0.50f);
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.66f, 0.80f, 0.94f);
        RenderSettings.fogStartDistance = 75f;
        RenderSettings.fogEndDistance = 165f;

        Light sun = UnityEngine.Object.FindObjectsOfType<Light>(true)
            .FirstOrDefault(light => light.gameObject.scene == SceneManager.GetActiveScene() && light.type == LightType.Directional);
        if (sun != null)
        {
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.15f;
        }
        report.AppendLine("Reused the project''s DayInTheClouds skybox with soft blue ambient fill and distant atmospheric fog.");
    }

    private static GameObject AddPeak(Transform parent, Mesh cone, Material mountain, Material snow, Vector3 position, Vector3 scale)
    {
        return AddPeak(parent, cone, mountain, snow, position, scale, Vector3.zero);
    }

    private static GameObject AddPeak(Transform parent, Mesh cone, Material mountain, Material snow, Vector3 position, Vector3 scale, Vector3 rotation)
    {
        GameObject peak = AddMeshObject(parent, "Distant Alpine Peak", cone, mountain, position, scale, true);
        peak.transform.localRotation = Quaternion.Euler(rotation);
        AddMeshObject(peak.transform, "Snow-capped Summit", cone, snow,
            new Vector3(0f, 0.57f, 0f), new Vector3(0.55f, 0.42f, 0.55f), true);
        return peak;
    }

    private static void AddPine(Transform parent, Mesh cone, Material grass, Material bark, Material pine, Material pineLight, string name, Vector3 position, float scale)
    {
        GameObject tree = new GameObject(name);
        tree.transform.SetParent(parent, false);
        tree.transform.localPosition = position;
        tree.transform.localScale = Vector3.one * scale;
        SetBatched(tree);
        AddPrimitive(tree.transform, "Pine Trunk", PrimitiveType.Cylinder, bark,
            new Vector3(0f, 0.72f, 0f), new Vector3(0.28f, 0.72f, 0.28f), false);
        AddMeshObject(tree.transform, "Lower Crown", cone, pine,
            new Vector3(0f, 0.72f, 0f), new Vector3(2.0f, 2.0f, 2.0f), true);
        AddMeshObject(tree.transform, "Upper Crown", cone, pineLight,
            new Vector3(0f, 1.85f, 0f), new Vector3(1.35f, 1.9f, 1.35f), true);
    }

    private static void AddFloatingIsland(Transform parent, Mesh cone, Material grass, Material stone, Vector3 position, Vector3 size)
    {
        GameObject island = new GameObject("Floating Alpine Islet");
        island.transform.SetParent(parent, false);
        island.transform.localPosition = position;
        SetBatched(island);
        AddPrimitive(island.transform, "Grass Crown", PrimitiveType.Cylinder, grass,
            new Vector3(0f, 0f, 0f), new Vector3(size.x, 0.28f, size.z), false);
        GameObject underside = AddMeshObject(island.transform, "Tapered Stone Underside", cone, stone,
            new Vector3(0f, -0.12f, 0f), new Vector3(size.x * 0.94f, size.y, size.z * 0.94f), false);
        underside.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
    }

    private static void AddCloudBank(Transform parent, Material cloud, Vector3 center, float scale)
    {
        Vector3[] offsets =
        {
            new Vector3(-1.45f, 0f, 0f), new Vector3(0f, 0.32f, 0f),
            new Vector3(1.30f, 0.05f, 0.12f)
        };
        Vector3[] sizes =
        {
            new Vector3(2.5f, 1.0f, 1.55f), new Vector3(2.8f, 1.35f, 1.8f),
            new Vector3(2.35f, 0.9f, 1.5f)
        };
        for (int i = 0; i < offsets.Length; i++)
            AddPrimitive(parent, "Soft Cloud Puff", PrimitiveType.Sphere, cloud, center + offsets[i] * scale, sizes[i] * scale, false);
    }

    private static GameObject AddMeshObject(Transform parent, string name, Mesh mesh, Material material, Vector3 position, Vector3 scale, bool noShadows)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        ConfigureRenderer(renderer, noShadows);
        SetBatched(go);
        return go;
    }

    private static GameObject AddPrimitive(Transform parent, string name, PrimitiveType type, Material material, Vector3 position, Vector3 scale, bool castShadows)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        Collider collider = go.GetComponent<Collider>();
        if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
        go.GetComponent<Renderer>().sharedMaterial = material;
        ConfigureRenderer(go.GetComponent<Renderer>(), !castShadows);
        SetBatched(go);
        return go;
    }

    private static void ConfigureRenderer(Renderer renderer, bool noShadows)
    {
        renderer.receiveShadows = !noShadows;
        if (noShadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    private static void SetBatched(GameObject go)
    {
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    private static Material LoadMaterial(string name)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/GOD_HAND/CreationLevel1/Materials/" + name + ".mat");
        if (material == null) throw new InvalidOperationException("Missing existing landscape material: " + name);
        return material;
    }

    private static Material LoadOrCreateMeadowMaterial()
    {
        const string materialPath = "Assets/GOD_HAND/CreationLevel1/Materials/CreationMeadow.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(LoadMaterial("Grass")) { name = "CreationMeadow", enableInstancing = true };
            AssetDatabase.CreateAsset(material, materialPath);
        }

        Color meadowGreen = new Color(0.34f, 0.64f, 0.30f, 1f);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", meadowGreen);
        if (material.HasProperty("_Color")) material.SetColor("_Color", meadowGreen);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void ValidateScene(Scene scene, StringBuilder report)
    {
        GameObject[] all = scene.GetRootGameObjects();
        GameObject world = all.SelectMany(go => go.GetComponentsInChildren<Transform>(true))
            .FirstOrDefault(item => item.name == "GOD HAND - Creation Level 1")?.gameObject;
        Transform landscape = world != null ? world.transform.Find("Open Creation Landscape") : null;
        GameObject terrain = landscape != null ? landscape.Find("Wide Rolling Green Terrain")?.gameObject : null;
        GameObject river = landscape != null ? landscape.Find("Winding River Through the Meadow")?.gameObject : null;
        GameObject xrOrigin = all.FirstOrDefault(go => go.name == "XR Origin (XR Rig)");
        Camera camera = xrOrigin != null ? xrOrigin.GetComponentInChildren<Camera>(true) : null;
        Transform toolbar = camera != null ? camera.transform.Find("Creation Mode Toolbar") : null;
        if (terrain == null || terrain.GetComponent<MeshCollider>() == null || terrain.GetComponent<MeshFilter>().sharedMesh == null ||
            river == null || river.GetComponent<MeshFilter>().sharedMesh == null || toolbar == null)
            throw new InvalidOperationException("Environment validation failed: open terrain/collider, winding river, or camera toolbar is missing.");

        if (world.transform.Find("Alpine Creation Island") != null || world.transform.Find("Celestial Alpine Vista") != null)
            throw new InvalidOperationException("Environment validation failed: the replaced floating island or old vista is still present.");
        if (world.transform.Find("Creation Seed Altar") != null || world.transform.Find("Altar gilded lip") != null)
            throw new InvalidOperationException("Environment validation failed: the central floating altar visuals remain.");
        if (landscape.Cast<Transform>().Any(item => item.name.Contains("Floating Alpine Islet")))
            throw new InvalidOperationException("Environment validation failed: an old floating circular island remains in the landscape.");

        CreationLevel1Token[] tokens = all.SelectMany(go => go.GetComponentsInChildren<CreationLevel1Token>(true)).ToArray();
        CreationLevel1Socket[] sockets = all.SelectMany(go => go.GetComponentsInChildren<CreationLevel1Socket>(true)).ToArray();
        XRGrabInteractable[] grabs = all.SelectMany(go => go.GetComponentsInChildren<XRGrabInteractable>(true)).ToArray();
        int missingScripts = all.SelectMany(go => go.GetComponentsInChildren<MonoBehaviour>(true)).Count(component => component == null);
        int unresolvedColliders = tokens.Count(token => token.GetComponent<Collider>() == null || token.GetComponent<Rigidbody>() == null || token.GetComponent<XRGrabInteractable>() == null);
        if (tokens.Length != 3 || sockets.Length != 3 || grabs.Length != 3 || unresolvedColliders != 0)
            throw new InvalidOperationException("Interaction validation failed: tokens=" + tokens.Length + ", sockets=" + sockets.Length + ", grab interactables=" + grabs.Length + ", invalid token collider/rigidbody/grab links=" + unresolvedColliders + ".");

        int managers = all.SelectMany(go => go.GetComponentsInChildren<MonoBehaviour>(true))
            .Count(component => component != null && component.GetType().Name == "XRInteractionManager");
        int nearFar = all.SelectMany(go => go.GetComponentsInChildren<MonoBehaviour>(true))
            .Count(component => component != null && component.GetType().Name == "NearFarInteractor");
        report.AppendLine("Validation: 3 creation tokens, 3 matching sockets, 3 XR grab interactables; existing scene XR manager=" + managers + "; Near/Far interactors=" + nearFar + "; missing MonoBehaviour references=" + missingScripts + ".");
        int trees = landscape.Cast<Transform>().Count(item => item.name.StartsWith("Meadow Grove Pine "));
        report.AppendLine("Environment validation: open terrain vertices=" + terrain.GetComponent<MeshFilter>().sharedMesh.vertexCount + "; terrain collider=present; winding river vertices=" + river.GetComponent<MeshFilter>().sharedMesh.vertexCount + "; clustered trees=" + trees + "; right-side toolbar=present; old island and altar visuals=removed.");
        if (missingScripts > 0) report.AppendLine("Existing missing script references were observed and left untouched.");
    }
}
#endif



