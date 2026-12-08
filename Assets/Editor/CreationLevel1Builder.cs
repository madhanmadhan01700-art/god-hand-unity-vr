#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>Builds a separate Quest-friendly Creation Level 1 scene from the existing XRI starter scene.</summary>
[InitializeOnLoad]
internal static class CreationLevel1Builder
{
    private const string RequestPath = "Library/GOD_HAND_LEVEL1_BUILD_REQUEST";
    private const string ResultPath = "Library/GOD_HAND_LEVEL1_BUILD_RESULT.txt";
    private const string BaseScenePath = "Assets/Scenes/BasicScene.unity";
    private const string NewScenePath = "Assets/Scenes/CreationLevel1.unity";
    private const string AssetRoot = "Assets/GOD_HAND/CreationLevel1";
    private static bool _building;
    private static bool _polling;

    static CreationLevel1Builder()
    {
        if (!_polling)
        {
            EditorApplication.update += PollForBuildRequest;
            _polling = true;
        }
    }

    [MenuItem("Tools/GOD HAND/Build Creation Level 1")]
    private static void BuildFromMenu()
    {
        Build();
    }

    private static void PollForBuildRequest()
    {
        if (_building || !File.Exists(RequestPath))
        {
            return;
        }

        if (EditorApplication.isPlaying)
        {
            EditorApplication.isPlaying = false;
            return;
        }

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            return;
        }

        try { File.Delete(RequestPath); } catch { }
        Build();
    }

    private static void Build()
    {
        if (_building)
        {
            return;
        }

        _building = true;
        var report = new StringBuilder();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            Directory.CreateDirectory(AssetRoot + "/Materials");
            Directory.CreateDirectory(AssetRoot + "/Meshes");
            Directory.CreateDirectory(AssetRoot + "/Prefabs");

            report.AppendLine("GOD HAND Creation Level 1 build");
            report.AppendLine("Unity " + Application.unityVersion);
            report.AppendLine("Base scene: " + BaseScenePath);
            report.AppendLine("Target scene: " + NewScenePath);
            report.AppendLine(InspectModel("Assets/Environment/land/Alpine.fbx"));
            report.AppendLine(InspectModel("Assets/Environment/Mountains/mountain_-_alpine_style.prefab"));
            report.AppendLine("--- Build content ---");

            EnsureMaterials(report);
            Scene previousActiveScene = SceneManager.GetActiveScene();
            Scene baseScene = EditorSceneManager.OpenScene(BaseScenePath, OpenSceneMode.Additive);
            if (!EditorSceneManager.SaveScene(baseScene, NewScenePath, true))
            {
                throw new InvalidOperationException("Could not save a copy of BasicScene as CreationLevel1.");
            }
            EditorSceneManager.CloseScene(baseScene, false);

            Scene scene = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            BuildScene(scene, report);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException("Unity failed to save CreationLevel1.unity.");
            }

            EnsureBuildSettings(report);
            SceneManager.SetActiveScene(previousActiveScene);
            EditorSceneManager.CloseScene(scene, false);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            report.AppendLine("RESULT: SUCCESS");
            File.WriteAllText(ResultPath, report.ToString());
            Debug.Log(report.ToString());
        }
        catch (Exception exception)
        {
            report.AppendLine("RESULT: FAILED");
            report.AppendLine(exception.ToString());
            File.WriteAllText(ResultPath, report.ToString());
            Debug.LogException(exception);
        }
        finally
        {
            _building = false;
        }
    }

    private static string InspectModel(string path)
    {
        UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
        if (asset == null)
        {
            return "MODEL INSPECTION " + path + ": not imported/found.";
        }

        GameObject root = asset as GameObject;
        var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToArray();
        int vertices = root != null ? CountVertices(root) : meshes.Sum(mesh => mesh.vertexCount);
        int renderers = 0;
        var names = new List<string>();
        if (root != null)
        {
            var renderComponents = root.GetComponentsInChildren<Renderer>(true);
            renderers = renderComponents.Length;
            names.AddRange(root.GetComponentsInChildren<Transform>(true).Select(item => item.name));
        }

        long bytes = File.Exists(path) ? new FileInfo(path).Length : 0;
        string featureNames = string.Join(", ", names.Where(name =>
            name.IndexOf("tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("forest", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("river", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("lake", StringComparison.OrdinalIgnoreCase) >= 0).Distinct().Take(24));
        return "MODEL INSPECTION " + path + ": source=" + (bytes / (1024f * 1024f)).ToString("F1") +
               " MiB; imported mesh assets=" + meshes.Length + "; vertices=" + vertices +
               "; renderers=" + renderers + "; child names=" + string.Join(" | ", names.Take(24)) +
               "; water/forest matches=" + (string.IsNullOrEmpty(featureNames) ? "none" : featureNames);
    }

    private static void EnsureMaterials(StringBuilder report)
    {
        CreateMaterial("Grass", new Color(0.22f, 0.38f, 0.26f), 0.02f, 0.78f);
        CreateMaterial("IslandStone", new Color(0.20f, 0.24f, 0.29f), 0.25f, 0.56f);
        CreateMaterial("Mountain", new Color(0.40f, 0.49f, 0.59f), 0.12f, 0.50f);
        CreateMaterial("Snow", new Color(0.84f, 0.90f, 0.96f), 0.02f, 0.25f);
        CreateMaterial("Pine", new Color(0.10f, 0.27f, 0.21f), 0f, 0.75f);
        CreateMaterial("PineLight", new Color(0.18f, 0.40f, 0.30f), 0f, 0.70f);
        CreateMaterial("Bark", new Color(0.28f, 0.18f, 0.13f), 0f, 0.80f);
        CreateMaterial("Water", new Color(0.12f, 0.66f, 0.82f), 0.35f, 0.16f, new Color(0.03f, 0.24f, 0.36f));
        CreateMaterial("WaterGlint", new Color(0.60f, 0.91f, 0.98f), 0.02f, 0.20f, new Color(0.20f, 0.65f, 0.80f));
        CreateMaterial("Gold", new Color(0.83f, 0.62f, 0.23f), 0.72f, 0.26f);
        CreateMaterial("BlueCrystal", new Color(0.18f, 0.71f, 0.93f), 0.28f, 0.16f, new Color(0.04f, 0.35f, 0.63f));
        CreateMaterial("ForestCrystal", new Color(0.28f, 0.76f, 0.52f), 0.18f, 0.18f, new Color(0.03f, 0.29f, 0.13f));
        CreateMaterial("StoneCrystal", new Color(0.75f, 0.78f, 0.83f), 0.35f, 0.25f, new Color(0.16f, 0.21f, 0.26f));
        CreateMaterial("UIBlue", new Color(0.055f, 0.12f, 0.22f), 0.0f, 0.4f);
        CreateMaterial("UIWhite", Color.white, 0.0f, 0.5f);

        report.AppendLine("Generated project-owned low-poly materials under " + AssetRoot + "/Materials.");
    }

    private static Material CreateMaterial(string name, Color color, float metallic, float smoothness, Color? emission = null)
    {
        string path = AssetRoot + "/Materials/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = name, enableInstancing = true };
            AssetDatabase.CreateAsset(material, path);
        }

        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (emission.HasValue && material.HasProperty("_EmissionColor"))
        {
            material.SetColor("_EmissionColor", emission.Value);
            material.EnableKeyword("_EMISSION");
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>(AssetRoot + "/Materials/" + name + ".mat");

    private static void BuildScene(Scene scene, StringBuilder report)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Plane")
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        GameObject xrOrigin = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "XR Origin (XR Rig)");
        GameObject interactionManager = scene.GetRootGameObjects().FirstOrDefault(root =>
            root.GetComponentsInChildren<MonoBehaviour>(true).Any(component => component != null && component.GetType().Name == "XRInteractionManager"));
        if (xrOrigin == null || interactionManager == null)
        {
            throw new InvalidOperationException("BasicScene did not contain its XR Origin and XR Interaction Manager.");
        }
        xrOrigin.transform.position = new Vector3(0f, 0f, -8f);

        GameObject world = new GameObject("GOD HAND - Creation Level 1");
        SceneManager.MoveGameObjectToScene(world, scene);
        GameObject terrain = Child(world.transform, "Alpine Creation Island");
        MakeCylinder(terrain.transform, "Island grass shelf", new Vector3(0f, -0.42f, 0f), new Vector3(24f, 0.42f, 24f), Mat("Grass"), true);
        MakeSphere(terrain.transform, "Floating stone underside", new Vector3(0f, -2.8f, 0f), new Vector3(19f, 4.2f, 19f), Mat("IslandStone"), false);

        Mesh unitCone = CreateConeMeshAsset("UnitLowPolyCone", 12);
        Mesh riverMesh = CreateRiverMeshAsset("AlpineRiverMesh");
        CreateAlpineLandmark(terrain.transform, unitCone, report);
        CreateRiver(terrain.transform, riverMesh);
        CreateForest(terrain.transform, unitCone);
        CreateShrinesAndTokens(world.transform, unitCone);

        GameObject objective = new GameObject("Creation Level 1 Objective");
        objective.transform.SetParent(world.transform, false);
        CreationLevel1Controller controller = objective.AddComponent<CreationLevel1Controller>();
        List<CreationLevel1Socket> sockets = new List<CreationLevel1Socket>();
        CreationPieceKind[] kinds = { CreationPieceKind.Mountain, CreationPieceKind.Water, CreationPieceKind.Forest };
        Vector3[] socketPositions = { new Vector3(-5.2f, 0.05f, 2.8f), new Vector3(0f, 0.05f, 4.5f), new Vector3(5.2f, 0.05f, 2.8f) };
        for (int i = 0; i < kinds.Length; i++)
        {
            GameObject socketObject = new GameObject(kinds[i] + " Creation Shrine");
            socketObject.transform.SetParent(world.transform, false);
            socketObject.transform.position = socketPositions[i];
            MakeCylinder(socketObject.transform, "Gold shrine ring", Vector3.zero, new Vector3(1.35f, 0.10f, 1.35f), Mat("Gold"), false);
            MakeCylinder(socketObject.transform, "Sapphire inset", new Vector3(0f, 0.08f, 0f), new Vector3(1.05f, 0.04f, 1.05f), Mat("BlueCrystal"), false);
            SphereCollider trigger = socketObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.92f;
            CreationLevel1Socket socket = socketObject.AddComponent<CreationLevel1Socket>();
            SetSerializedEnum(socket, "requiredPiece", (int)kinds[i]);
            sockets.Add(socket);
        }

        TMP_FontAsset font = FindDefaultFont();
        TMP_Text status = CreateStatusUI(xrOrigin.transform, controller, font);
        Button returnButton = status.transform.parent.GetComponentInChildren<Button>(true);
        SerializedObject serializedController = new SerializedObject(controller);
        SerializedProperty socketArray = serializedController.FindProperty("sockets");
        socketArray.arraySize = sockets.Count;
        for (int i = 0; i < sockets.Count; i++) socketArray.GetArrayElementAtIndex(i).objectReferenceValue = sockets[i];
        serializedController.FindProperty("statusText").objectReferenceValue = status;
        serializedController.FindProperty("returnToMenuButton").objectReferenceValue = returnButton;
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        AddEditorOnlyDeviceSimulator(scene);

        int grabs = Resources.FindObjectsOfTypeAll<XRGrabInteractable>().Count(item => item != null && item.gameObject.scene == scene);
        int nearFar = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
            .Count(component => component != null && component.GetType().Name == "NearFarInteractor");
        int socketsCount = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CreationLevel1Socket>(true)).Count();
        if (grabs != 3 || socketsCount != 3 || nearFar == 0)
        {
            throw new InvalidOperationException("Scene validation failed: grab interactables=" + grabs + ", sockets=" + socketsCount + ", NearFarInteractors=" + nearFar + ".");
        }

        report.AppendLine("Reused BasicScene XR Origin and XRI interaction manager; Quest XR settings were left unchanged.");
        report.AppendLine("XR Near/Far interactors: " + nearFar + "; XRGrabInteractable creation pieces: " + grabs + "; matching placement sockets: " + socketsCount + ".");
        report.AppendLine("Generated a low-poly alpine island, winding watercourse, pine forest, 3 themed creation tokens and a world-space return button.");
        report.AppendLine("Play mode completion calls GameProgressManager.CompleteLevel(Creation, 1).");
    }

    private static void CreateAlpineLandmark(Transform parent, Mesh cone, StringBuilder report)
    {
        const string alpinePath = "Assets/Environment/Mountains/mountain_-_alpine_style.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(alpinePath);
        int vertices = prefab != null ? CountVertices(prefab) : 0;
        long bytes = DependencyBytes(alpinePath);
        if (prefab != null && vertices > 0 && vertices <= 300000 && bytes <= 25L * 1024L * 1024L)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "Existing Alpine Style Mountain Landmark";
            instance.transform.SetParent(parent, false);
            Bounds bounds = CombinedBounds(instance);
            float extent = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (extent > 0.001f) instance.transform.localScale *= 9f / extent;
            bounds = CombinedBounds(instance);
            instance.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, 9f - bounds.center.z);
            report.AppendLine("Used existing alpine style mountain prefab; source=" + (bytes / 1048576f).ToString("F1") + " MiB; vertices=" + vertices + ".");
        }
        else
        {
            report.AppendLine("Skipped alpine mountain prefab due to missing import or Quest size/mesh budget; generated low-poly landmarks instead (source=" +
                (bytes / 1048576f).ToString("F1") + " MiB; vertices=" + vertices + ").");
            MakeCone(parent, "North alpine peak", new Vector3(0f, 0f, 8.8f), new Vector3(7.8f, 10f, 5.0f), cone, Mat("Mountain"));
            MakeCone(parent, "Snow crown", new Vector3(0f, 5.5f, 8.8f), new Vector3(4.2f, 4.6f, 2.7f), cone, Mat("Snow"));
            MakeCone(parent, "Western alpine peak", new Vector3(-6.5f, 0f, 9f), new Vector3(4.8f, 7f, 4.0f), cone, Mat("Mountain"));
            MakeCone(parent, "Eastern alpine peak", new Vector3(6.5f, 0f, 10f), new Vector3(5.0f, 7.8f, 4.2f), cone, Mat("Mountain"));
        }

        // The imported Alpine FBX is deliberately not included in the Quest scene unless its import is small enough.
        string fbxPath = "Assets/Environment/land/Alpine.fbx";
        long fbxBytes = File.Exists(fbxPath) ? new FileInfo(fbxPath).Length : 0;
        GameObject fbxRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        int fbxVertices = fbxRoot != null ? CountVertices(fbxRoot) : AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Mesh>().Sum(mesh => mesh.vertexCount);
        int childCount = fbxRoot != null ? fbxRoot.GetComponentsInChildren<Transform>(true).Length : 0;
        bool hasWaterOrTrees = fbxRoot != null && fbxRoot.GetComponentsInChildren<Transform>(true).Any(item =>
            item.name.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0 ||
            item.name.IndexOf("river", StringComparison.OrdinalIgnoreCase) >= 0 ||
            item.name.IndexOf("tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
            item.name.IndexOf("forest", StringComparison.OrdinalIgnoreCase) >= 0);
        if (fbxRoot != null && fbxBytes <= 30L * 1024L * 1024L && fbxVertices <= 250000)
        {
            GameObject alpineInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxRoot);
            alpineInstance.name = "Existing Alpine Environment Mesh";
            alpineInstance.transform.SetParent(parent, false);
            Bounds bounds = CombinedBounds(alpineInstance);
            float extent = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (extent > 0.001f) alpineInstance.transform.localScale *= 18f / extent;
            bounds = CombinedBounds(alpineInstance);
            alpineInstance.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, 8f - bounds.center.z);
            report.AppendLine("Included imported Alpine FBX; vertices=" + fbxVertices + "; named water/forest parts=" + hasWaterOrTrees + ".");
        }
        else
        {
            report.AppendLine("Inspected imported Alpine FBX: source=" + (fbxBytes / 1048576f).ToString("F1") + " MiB; vertices=" + fbxVertices +
                              "; hierarchy transforms=" + childCount + "; named water/forest parts=" + hasWaterOrTrees +
                              ". Not included in Quest build due to asset size/mesh threshold; low-poly island/water/forest created instead.");
        }
    }

    private static void CreateRiver(Transform parent, Mesh mesh)
    {
        GameObject river = new GameObject("Fantasy Alpine River");
        river.transform.SetParent(parent, false);
        river.transform.localPosition = new Vector3(0f, 0.075f, 0f);
        river.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = river.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = Mat("Water");
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        GameObject glint = new GameObject("River glimmer");
        glint.transform.SetParent(river.transform, false);
        MeshFilter glintFilter = glint.AddComponent<MeshFilter>();
        glintFilter.sharedMesh = mesh;
        glint.transform.localScale = new Vector3(0.22f, 1f, 0.96f);
        glint.transform.localPosition = new Vector3(-0.02f, 0.012f, 0f);
        MeshRenderer glintRenderer = glint.AddComponent<MeshRenderer>();
        glintRenderer.sharedMaterial = Mat("WaterGlint");
        glintRenderer.shadowCastingMode = ShadowCastingMode.Off;
        glintRenderer.receiveShadows = false;
    }

    private static Mesh CreateRiverMeshAsset(string name)
    {
        string path = AssetRoot + "/Meshes/" + name + ".asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;

        const int segments = 30;
        var vertices = new Vector3[(segments + 1) * 2];
        var triangles = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float z = Mathf.Lerp(-3.8f, 8.3f, t);
            float x = 2.3f * Mathf.Sin(t * Mathf.PI * 2.4f) + 0.9f * Mathf.Sin(t * Mathf.PI * 5.1f);
            float width = 0.84f + 0.18f * Mathf.Sin(t * Mathf.PI * 5f);
            vertices[i * 2] = new Vector3(x - width, 0f, z);
            vertices[i * 2 + 1] = new Vector3(x + width, 0f, z);
            if (i < segments)
            {
                int v = i * 2;
                int tIndex = i * 6;
                triangles[tIndex] = v;
                triangles[tIndex + 1] = v + 2;
                triangles[tIndex + 2] = v + 1;
                triangles[tIndex + 3] = v + 1;
                triangles[tIndex + 4] = v + 2;
                triangles[tIndex + 5] = v + 3;
            }
        }

        var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16, vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static Mesh CreateConeMeshAsset(string name, int sides)
    {
        string path = AssetRoot + "/Meshes/" + name + ".asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;

        var vertices = new Vector3[sides + 2];
        vertices[0] = new Vector3(0f, 1f, 0f);
        vertices[1] = Vector3.zero;
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.PI * 2f / sides;
            vertices[i + 2] = new Vector3(Mathf.Cos(angle) * 0.5f, 0f, Mathf.Sin(angle) * 0.5f);
        }
        var triangles = new int[sides * 6];
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            int index = i * 6;
            triangles[index] = 0;
            triangles[index + 1] = i + 2;
            triangles[index + 2] = next + 2;
            triangles[index + 3] = 1;
            triangles[index + 4] = next + 2;
            triangles[index + 5] = i + 2;
        }
        var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static void CreateForest(Transform parent, Mesh cone)
    {
        Vector3[] positions =
        {
            new Vector3(-8f,0f,-5f), new Vector3(-9f,0f,-1f), new Vector3(-8f,0f,3f), new Vector3(-7f,0f,6f),
            new Vector3(-5.7f,0f,7.2f), new Vector3(8f,0f,-5f), new Vector3(9f,0f,-1f), new Vector3(8f,0f,3f),
            new Vector3(7f,0f,6f), new Vector3(5.7f,0f,7.2f), new Vector3(-4.5f,0f,-7f), new Vector3(4.5f,0f,-7f),
            new Vector3(-2.8f,0f,8.4f), new Vector3(3.2f,0f,8.8f), new Vector3(-9.2f,0f,4.2f), new Vector3(9.1f,0f,4.3f)
        };
        for (int i = 0; i < positions.Length; i++)
        {
            GameObject tree = new GameObject("Alpine Pine " + (i + 1).ToString("00"));
            tree.transform.SetParent(parent, false);
            tree.transform.localPosition = positions[i];
            float scale = 0.82f + (i % 5) * 0.09f;
            tree.transform.localScale = Vector3.one * scale;
            MakeCylinder(tree.transform, "Pine trunk", new Vector3(0f, 0.78f, 0f), new Vector3(0.30f, 0.78f, 0.30f), Mat("Bark"), false);
            MakeCone(tree.transform, "Lower boughs", new Vector3(0f, 0.70f, 0f), new Vector3(2.2f, 2.2f, 2.2f), cone, Mat(i % 3 == 0 ? "PineLight" : "Pine"));
            MakeCone(tree.transform, "Middle boughs", new Vector3(0f, 1.65f, 0f), new Vector3(1.75f, 1.9f, 1.75f), cone, Mat("Pine"));
            MakeCone(tree.transform, "Crown", new Vector3(0f, 2.40f, 0f), new Vector3(1.20f, 1.65f, 1.20f), cone, Mat("PineLight"));
        }
    }

    private static void CreateShrinesAndTokens(Transform parent, Mesh cone)
    {
        MakeCylinder(parent, "Creation Seed Altar", new Vector3(0f, 0.28f, -3.3f), new Vector3(5.7f, 0.28f, 2.8f), Mat("IslandStone"), false);
        MakeCylinder(parent, "Altar gilded lip", new Vector3(0f, 0.57f, -3.3f), new Vector3(5.8f, 0.08f, 2.9f), Mat("Gold"), false);
        Vector3[] tokenPositions = { new Vector3(-1.7f, 0.95f, -3.3f), new Vector3(0f, 0.95f, -3.3f), new Vector3(1.7f, 0.95f, -3.3f) };
        CreationPieceKind[] kinds = { CreationPieceKind.Mountain, CreationPieceKind.Water, CreationPieceKind.Forest };
        string[] labels = { "MOUNTAIN", "WATER", "FOREST" };
        string[] materialNames = { "StoneCrystal", "BlueCrystal", "ForestCrystal" };
        for (int i = 0; i < kinds.Length; i++)
        {
            GameObject token = new GameObject(labels[i] + " CREATION SEED");
            token.transform.SetParent(parent, false);
            token.transform.position = tokenPositions[i];
            GameObject gem = MakeCone(token.transform, "Cut crystal", new Vector3(0f, 0.08f, 0f), new Vector3(0.68f, 0.92f, 0.68f), cone, Mat(materialNames[i]));
            GameObject baseRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseRing.name = "Gold seed setting";
            baseRing.transform.SetParent(token.transform, false);
            baseRing.transform.localPosition = new Vector3(0f, -0.28f, 0f);
            baseRing.transform.localScale = new Vector3(1.25f, 0.12f, 1.25f);
            baseRing.GetComponent<Renderer>().sharedMaterial = Mat("Gold");
            UnityEngine.Object.DestroyImmediate(baseRing.GetComponent<Collider>());

            SphereCollider collider = token.AddComponent<SphereCollider>();
            collider.radius = 0.48f;
            Rigidbody body = token.AddComponent<Rigidbody>();
            body.mass = 0.45f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            XRGrabInteractable grab = token.AddComponent<XRGrabInteractable>();
            grab.throwOnDetach = false;
            CreationLevel1Token tokenScript = token.AddComponent<CreationLevel1Token>();
            SetSerializedEnum(tokenScript, "kind", (int)kinds[i]);
        }
    }

    private static TMP_Text CreateStatusUI(Transform xrRoot, CreationLevel1Controller controller, TMP_FontAsset font)
    {
        Camera camera = xrRoot.GetComponentInChildren<Camera>(true);
        if (camera == null) throw new InvalidOperationException("XR Origin has no Main Camera to parent the level HUD.");
        GameObject canvasObject = new GameObject("Creation Level 1 HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(TrackedDeviceGraphicRaycaster), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(camera.transform, false);
        canvasObject.transform.localPosition = new Vector3(0f, -0.42f, 1.45f);
        canvasObject.transform.localRotation = Quaternion.identity;
        canvasObject.transform.localScale = Vector3.one * 0.001f;
        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(860f, 260f);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        canvas.sortingOrder = 2;
        canvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

        GameObject panel = new GameObject("Celestial HUD Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvasObject.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(0.025f, 0.08f, 0.16f, 0.92f);

        TMP_Text status = CreateTmp(panel.transform, "Objective", "PLACE THE MOUNTAIN, WATER, AND FOREST SEEDS", font,
            new Vector2(0f, 54f), new Vector2(800f, 82f), 28f, Color.white);
        status.fontStyle = FontStyles.Bold;
        status.alignment = TextAlignmentOptions.Center;

        GameObject buttonObject = new GameObject("Return To Menu Button", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(panel.transform, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.sizeDelta = new Vector2(340f, 72f);
        buttonRect.anchoredPosition = new Vector2(0f, -63f);
        Image buttonImage = buttonObject.GetComponent<Image>();
        buttonImage.color = new Color(0.08f, 0.19f, 0.33f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = buttonImage;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = new ColorBlock
        {
            normalColor = new Color(0.08f, 0.19f, 0.33f),
            highlightedColor = new Color(0.25f, 0.69f, 0.90f),
            pressedColor = new Color(0.10f, 0.41f, 0.66f),
            selectedColor = new Color(0.20f, 0.52f, 0.72f),
            disabledColor = new Color(0.35f, 0.35f, 0.35f, 0.6f),
            colorMultiplier = 1f,
            fadeDuration = 0.12f
        };
        TMP_Text buttonText = CreateTmp(buttonObject.transform, "Label", "RETURN TO MENU", font,
            Vector2.zero, new Vector2(320f, 68f), 27f, new Color(1f, 0.86f, 0.52f));
        buttonText.fontStyle = FontStyles.Bold;
        buttonText.alignment = TextAlignmentOptions.Center;
        EditorUtility.SetDirty(controller);
        return status;
    }

    private static TMP_Text CreateTmp(Transform parent, string name, string value, TMP_FontAsset font, Vector2 position,
        Vector2 size, float fontSize, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = fontSize;
        text.color = color;
        text.font = font;
        text.enableWordWrapping = true;
        return text;
    }

    private static TMP_FontAsset FindDefaultFont()
    {
        string[] fontGuids = AssetDatabase.FindAssets("LiberationSans SDF t:TMP_FontAsset");
        foreach (string guid in fontGuids)
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (font != null) return font;
        }
        return null;
    }

    private static void AddEditorOnlyDeviceSimulator(Scene scene)
    {
        string[] guids = AssetDatabase.FindAssets("XR Device Simulator t:Prefab", new[] { "Assets/Samples/XR Interaction Toolkit/3.1.2" });
        if (guids.Length == 0) return;
        string path = AssetDatabase.GUIDToAssetPath(guids[0]);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) return;
        GameObject simulator = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        simulator.name = "XR Device Simulator (Editor Only)";
        simulator.tag = "EditorOnly";
    }

    private static void EnsureBuildSettings(StringBuilder report)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(scene => scene.path == NewScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(NewScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        else
        {
            EditorBuildSettingsScene existing = scenes.First(scene => scene.path == NewScenePath);
            existing.enabled = true;
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        report.AppendLine("Build Settings scenes: " + string.Join(" -> ", EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path)));
    }

    private static GameObject MakeCylinder(Transform parent, string name, Vector3 position, Vector3 scale, Material material, bool keepCollider)
    {
        GameObject instance = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        instance.name = name;
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = position;
        instance.transform.localScale = scale;
        instance.GetComponent<Renderer>().sharedMaterial = material;
        if (!keepCollider) UnityEngine.Object.DestroyImmediate(instance.GetComponent<Collider>());
        SetStatic(instance);
        return instance;
    }

    private static GameObject MakeSphere(Transform parent, string name, Vector3 position, Vector3 scale, Material material, bool keepCollider)
    {
        GameObject instance = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        instance.name = name;
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = position;
        instance.transform.localScale = scale;
        instance.GetComponent<Renderer>().sharedMaterial = material;
        if (!keepCollider) UnityEngine.Object.DestroyImmediate(instance.GetComponent<Collider>());
        SetStatic(instance);
        return instance;
    }

    private static GameObject MakeCone(Transform parent, string name, Vector3 position, Vector3 scale, Mesh cone, Material material)
    {
        GameObject instance = new GameObject(name);
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = position;
        instance.transform.localScale = scale;
        instance.AddComponent<MeshFilter>().sharedMesh = cone;
        instance.AddComponent<MeshRenderer>().sharedMaterial = material;
        SetStatic(instance);
        return instance;
    }

    private static GameObject Child(Transform parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private static void SetStatic(GameObject gameObject)
    {
        GameObjectUtility.SetStaticEditorFlags(gameObject, StaticEditorFlags.BatchingStatic);
    }

    private static Bounds CombinedBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return new Bounds(root.transform.position, Vector3.one);
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static int CountVertices(GameObject root)
    {
        int count = root.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.sharedMesh != null).Sum(filter => filter.sharedMesh.vertexCount);
        count += root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(renderer => renderer.sharedMesh != null).Sum(renderer => renderer.sharedMesh.vertexCount);
        return count;
    }

    private static long DependencyBytes(string assetPath)
    {
        return AssetDatabase.GetDependencies(assetPath, true).Distinct()
            .Where(File.Exists).Sum(path => new FileInfo(path).Length);
    }

    private static void SetSerializedEnum(UnityEngine.Object target, string propertyName, int value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(propertyName).intValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
#endif
