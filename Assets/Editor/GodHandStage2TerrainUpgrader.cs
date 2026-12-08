#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Stage 2 Terrain & Grass Upgrade Builder + Play Mode Validator.
/// Preserves exact terrain footprint, colliders, river/pond water heights, NavMesh, and placement zones.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage2TerrainUpgrader
{
    private const string CmdFilePath = "Library/GOD_HAND_STAGE2_CMD.txt";
    private const string ReportFilePath = "Library/GOD_HAND_STAGE2_VALIDATION_REPORT.txt";
    private const string TerrainMeshPath = "Assets/GOD_HAND/CreationLevel1/Meshes/OpenCreationTerrain.asset";
    private const string MeadowMatPath = "Assets/GOD_HAND/CreationLevel1/Materials/CreationMeadow.mat";
    private const string TerrainShaderName = "GodHand/QuestTerrainSplatURP";
    private const string GrassShaderName = "GodHand/GrassFoliageURP";
    private const string GrassMatPath = "Assets/GOD_HAND/Environment/Materials/GodHandGrassTuft.mat";
    private const string GrassMeshPath = "Assets/GOD_HAND/Environment/Meshes/GodHandGrassTuft.asset";
    private const string TexRoot = "Assets/GOD_HAND/Environment/Textures/Terrain";
    private const string SessionKey = "GODHAND_STAGE2_VALIDATE_STATE";

    private static readonly string[] CreationScenes =
    {
        "Assets/Scenes/CreationLevel1.unity",
        "Assets/Scenes/CreationLevel2.unity",
        "Assets/Scenes/CreationLevel3.unity",
        "Assets/Scenes/CreationLevel4.unity"
    };

    private static readonly Vector2[] RiverRoute =
    {
        new Vector2(0f, -30f), new Vector2(-12f, -17f), new Vector2(-24f, -3f),
        new Vector2(-26f, 10f), new Vector2(-12f, 22f), new Vector2(13f, 35f),
        new Vector2(25f, 49f), new Vector2(28f, 63f), new Vector2(14f, 77f),
        new Vector2(-12f, 91f), new Vector2(-20f, 105f)
    };

    private static bool _validatingPlay;
    private static int _phase; // 0=boot menu, 1=wait CL1, 2=sample CL1 (90f), 3=wait CL2, 4=check CL2 NavMesh
    private static double _phaseStart;
    private static int _frames;
    private static double _fpsSum;
    private static float _minMs;
    private static float _maxMs;
    private static long _drawsSum, _batchesSum, _setPassSum, _trisSum, _vertsSum, _instancedSum, _shadowCastersSum;
    private static int _errorCount;
    private static readonly StringBuilder _errorLog = new StringBuilder();
    private static readonly StringBuilder _cl1Summary = new StringBuilder();
    private static string _editSummary = "";

    static GodHandStage2TerrainUpgrader()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        RestorePlayState();
    }

    [MenuItem("Tools/GOD HAND/Stage 2/1. Apply Realistic Terrain & Grass Upgrade")]
    public static void MenuApplyStage2()
    {
        ApplyStage2Upgrade();
    }

    [MenuItem("Tools/GOD HAND/Stage 2/2. Validate Terrain, Colliders, NavMesh & FPS")]
    public static void MenuValidateStage2()
    {
        StartStage2Validation();
    }

    private static void OnEditorUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdFilePath))
        {
            string cmd = File.ReadAllText(CmdFilePath).Trim();
            File.Delete(CmdFilePath);
            Debug.Log("[Stage2] Executing command: " + cmd);
            if (cmd == "APPLY_STAGE2")
                ApplyStage2Upgrade();
            else if (cmd == "VALIDATE_STAGE2")
                StartStage2Validation();
        }

        if (!EditorApplication.isPlaying || !_validatingPlay)
            return;

        double now = EditorApplication.timeSinceStartup;
        Scene active = SceneManager.GetActiveScene();

        if (_phase == 0)
        {
            if (now - _phaseStart < 0.6d) return;
            if (active.name != "CreationLevel1")
                SceneManager.LoadScene("CreationLevel1");
            _phase = 1;
            _phaseStart = now;
            return;
        }

        if (_phase == 1)
        {
            if (active.name != "CreationLevel1" || now - _phaseStart < 1.5d) return;
            _phase = 2;
            _frames = 0;
            _fpsSum = 0d;
            _minMs = float.MaxValue;
            _maxMs = 0f;
            _drawsSum = _batchesSum = _setPassSum = _trisSum = _vertsSum = _instancedSum = _shadowCastersSum = 0;
            _phaseStart = now;
            return;
        }

        if (_phase == 2)
        {
            float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            float ms = dt * 1000f;
            _fpsSum += 1.0d / dt;
            if (ms < _minMs) _minMs = ms;
            if (ms > _maxMs) _maxMs = ms;
            _drawsSum += UnityStats.drawCalls;
            _batchesSum += UnityStats.batches;
            _setPassSum += UnityStats.setPassCalls;
            _trisSum += UnityStats.triangles;
            _vertsSum += UnityStats.vertices;
            _instancedSum += UnityStats.instancedBatchedDrawCalls;
            _shadowCastersSum += UnityStats.shadowCasters;
            _frames++;

            if (_frames >= 90)
            {
                RecordCreationLevel1Checks();
                SceneManager.LoadScene("CreationLevel2");
                _phase = 3;
                _phaseStart = now;
            }
            return;
        }

        if (_phase == 3)
        {
            if (active.name != "CreationLevel2" || now - _phaseStart < 2.0d) return;
            FinalizeWithCreationLevel2Checks();
        }
    }

    public static void ApplyStage2Upgrade()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before upgrading terrain.");

        Directory.CreateDirectory("Assets/GOD_HAND/Environment/Materials");
        Directory.CreateDirectory("Assets/GOD_HAND/Environment/Meshes");

        // 1. Configure imported CC0 PBR texture settings (Quest 2 compressed 1K + normal flags)
        ConfigureTexture("leafy_grass_Diffuse_1k.jpg", isNormal: false, maxSize: 1024, clamp: false);
        ConfigureTexture("leafy_grass_nor_gl_1k.jpg", isNormal: true, maxSize: 1024, clamp: false);
        ConfigureTexture("sparse_grass_Diffuse_1k.jpg", isNormal: false, maxSize: 1024, clamp: false);
        ConfigureTexture("sparse_grass_nor_gl_1k.jpg", isNormal: true, maxSize: 1024, clamp: false);
        ConfigureTexture("brown_mud_leaves_01_Diffuse_1k.jpg", isNormal: false, maxSize: 1024, clamp: false);
        ConfigureTexture("brown_mud_leaves_01_nor_gl_1k.jpg", isNormal: true, maxSize: 1024, clamp: false);
        ConfigureTexture("rocky_terrain_02_Diffuse_1k.jpg", isNormal: false, maxSize: 1024, clamp: false);
        ConfigureTexture("rocky_terrain_02_nor_gl_1k.jpg", isNormal: true, maxSize: 1024, clamp: false);
        ConfigureTexture("grass_blades_atlas_512.png", isNormal: false, maxSize: 512, clamp: true);

        // 2. Collect real tree & mountain coordinates from CreationLevel2 so soil/rock transitions align accurately
        CollectSceneFeaturePositions(out List<Vector2> pinePositions, out List<Vector2> peakPositions);

        // 3. Rebuild OpenCreationTerrain.asset in-place (preserves GUID, bounds, IsReadable=1, zones, river, pond)
        Mesh terrainMesh = UpgradeTerrainMesh(pinePositions, peakPositions);

        // 4. Upgrade CreationMeadow.mat in-place to GodHand/QuestTerrainSplatURP with 4 PBR layers
        Material meadowMat = UpgradeCreationMeadowMaterial();

        // 5. Build Quest-2-ready GPU-instanced grass clump mesh & material
        Mesh grassMesh = BuildOrUpdateGrassClumpMesh();
        Material grassMat = CreateOrUpdateGrassMaterial();

        // 6. Refresh MeshCollider & attach GodHandTerrainGrassField on Wide Rolling Green Terrain in CL1..CL4
        string origScene = SceneManager.GetActiveScene().path;
        for (int i = 0; i < CreationScenes.Length; i++)
        {
            string scenePath = CreationScenes[i];
            Scene s = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
            if (terrainObj == null)
                throw new InvalidOperationException("Wide Rolling Green Terrain missing in " + scenePath);

            MeshFilter mf = terrainObj.GetComponent<MeshFilter>();
            MeshRenderer mr = terrainObj.GetComponent<MeshRenderer>();
            MeshCollider mc = terrainObj.GetComponent<MeshCollider>();
            if (mf != null) mf.sharedMesh = terrainMesh;
            if (mr != null) mr.sharedMaterial = meadowMat;
            if (mc != null)
            {
                mc.sharedMesh = null;
                mc.sharedMesh = terrainMesh;
            }

            GodHandTerrainGrassField grassField = terrainObj.GetComponent<GodHandTerrainGrassField>();
            if (grassField == null)
                grassField = Undo.AddComponent<GodHandTerrainGrassField>(terrainObj);

            SerializedObject gfSo = new SerializedObject(grassField);
            bool isUrbanLevel = (i >= 2); // CreationLevel3 & Level4 have villages/roads across meadow
            gfSo.FindProperty("targetClumpCount").intValue = isUrbanLevel ? 1400 : 2800;
            gfSo.FindProperty("cullDistance").floatValue = 38f;
            gfSo.FindProperty("minScale").floatValue = isUrbanLevel ? 0.16f : 0.22f;
            gfSo.FindProperty("maxScale").floatValue = isUrbanLevel ? 0.28f : 0.42f;
            gfSo.ApplyModifiedPropertiesWithoutUndo();

            grassField.Configure(grassMesh, grassMat);
            EditorUtility.SetDirty(terrainObj);
            EditorUtility.SetDirty(grassField);
            EditorSceneManager.MarkSceneDirty(s);
            if (!EditorSceneManager.SaveScene(s))
                throw new IOException("Failed to save " + scenePath);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (!string.IsNullOrEmpty(origScene) && File.Exists(origScene))
            EditorSceneManager.OpenScene(origScene, OpenSceneMode.Single);
        else
            EditorSceneManager.OpenScene(CreationScenes[0], OpenSceneMode.Single);

        Debug.Log($"[Stage2] Upgraded OpenCreationTerrain ({terrainMesh.vertexCount} verts, {terrainMesh.triangles.Length / 3} tris), CreationMeadow.mat ({meadowMat.shader.name}), and GPU-instanced grass field across CreationLevel1-4.");
    }

    private static void ConfigureTexture(string fileName, bool isNormal, int maxSize, bool clamp)
    {
        string path = $"{TexRoot}/{fileName}";
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null)
            throw new FileNotFoundException("Texture missing: " + path);

        imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.sRGBTexture = !isNormal;
        imp.alphaIsTransparency = false;
        imp.mipmapEnabled = true;
        imp.anisoLevel = isNormal ? 2 : 4;
        imp.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        imp.maxTextureSize = maxSize;
        imp.textureCompression = TextureImporterCompression.Compressed;

        TextureImporterPlatformSettings android = imp.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = maxSize;
        android.textureCompression = TextureImporterCompression.Compressed;
        imp.SetPlatformTextureSettings(android);

        imp.SaveAndReimport();
    }

    private static void CollectSceneFeaturePositions(out List<Vector2> pines, out List<Vector2> peaks)
    {
        pines = new List<Vector2>();
        peaks = new List<Vector2>();
        string prev = SceneManager.GetActiveScene().path;
        Scene cl2 = EditorSceneManager.OpenScene(CreationScenes[1], OpenSceneMode.Single);
        GameObject landscape = GameObject.Find("Open Creation Landscape");
        if (landscape != null)
        {
            foreach (Transform child in landscape.transform)
            {
                if (child.name.StartsWith("Meadow Grove Pine "))
                    pines.Add(new Vector2(child.position.x, child.position.z));
                else if (child.name.Contains("Alpine Peak"))
                    peaks.Add(new Vector2(child.position.x, child.position.z));
            }
        }
        if (!string.IsNullOrEmpty(prev) && File.Exists(prev))
            EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
    }

    private static Mesh UpgradeTerrainMesh(List<Vector2> pinePositions, List<Vector2> peakPositions)
    {
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(TerrainMeshPath);
        if (mesh == null)
            throw new FileNotFoundException("Missing terrain mesh asset: " + TerrainMeshPath);

        const int columns = 121;
        const int rows = 113;
        const float width = 150f;
        const float depth = 140f;
        const float zCenterOffset = 35f;

        Vector3[] vertices = new Vector3[columns * rows];
        int[] triangles = new int[(columns - 1) * (rows - 1) * 6];

        for (int z = 0; z < rows; z++)
        {
            float localZ = -depth * 0.5f + depth * z / (rows - 1f);
            float worldZ = localZ + zCenterOffset;
            for (int x = 0; x < columns; x++)
            {
                float worldX = -width * 0.5f + width * x / (columns - 1f);
                float h = SampleStage2Height(worldX, worldZ, pinePositions, peakPositions);
                vertices[z * columns + x] = new Vector3(worldX, h, localZ);
            }
        }

        int t = 0;
        for (int z = 0; z < rows - 1; z++)
        {
            for (int x = 0; x < columns - 1; x++)
            {
                int a = z * columns + x;
                int b = a + 1;
                int c = a + columns;
                int d = c + 1;
                triangles[t++] = a;
                triangles[t++] = c;
                triangles[t++] = b;
                triangles[t++] = b;
                triangles[t++] = c;
                triangles[t++] = d;
            }
        }

        mesh.Clear();
        mesh.name = "Open Creation Terrain";
        mesh.indexFormat = IndexFormat.UInt16;
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        Vector3[] normals = mesh.normals;
        Color[] splats = new Color[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            float wx = vertices[i].x;
            float wz = vertices[i].z + zCenterOffset;
            float wy = vertices[i].y;
            float ny = Mathf.Clamp01(normals[i].y);
            splats[i] = ComputeTerrainSplatWeights(wx, wy, wz, ny, pinePositions, peakPositions);
        }
        mesh.colors = splats;
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static float SampleBaseTerrainHeight(float x, float z)
    {
        float broad = (Mathf.PerlinNoise((x + 220f) * 0.026f, (z + 410f) * 0.026f) - 0.5f) * 2f;
        float detail = (Mathf.PerlinNoise((x + 80f) * 0.071f, (z + 150f) * 0.071f) - 0.5f) * 2f;
        float edgeDistance = Mathf.Max(Mathf.Abs(x) - 16f, Mathf.Abs(z - 6f) - 25f);
        float relief = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeDistance / 32f));
        return (broad * 1.25f + detail * 0.28f) * relief;
    }

    private static float SampleStage2Height(float wx, float wz, List<Vector2> pines, List<Vector2> peaks)
    {
        float baseH = SampleBaseTerrainHeight(wx, wz);

        // Keep central placement & shrine plateau strictly flat (exact Y=0)
        float edgeDistance = Mathf.Max(Mathf.Abs(wx) - 17.5f, Mathf.Abs(wz - 6f) - 26f);
        float clearingMask = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeDistance / 12f));
        if (clearingMask <= 0.001f)
            return baseH;

        // Keep Winding River bed flush with SampleBaseTerrainHeight so water never clips or floats
        float riverDist = Mathf.Sqrt(DistanceToRiverSq(wx, wz));
        float riverMask = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((riverDist - 5.2f) / 4.0f));

        // Keep Pond basin & boat rim at (25.5, 16) intact
        float pondDist = Vector2.Distance(new Vector2(wx, wz), new Vector2(25.5f, 16f));
        float pondMask = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((pondDist - 7.8f) / 4.0f));

        // Keep existing pines & distant peaks anchored smoothly
        float propMask = 1f;
        float minTreeDistSq = MinDistSq(wx, wz, pines);
        if (minTreeDistSq < 16f)
            propMask *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.Sqrt(minTreeDistSq) - 1.5f) / 2.5f));
        float minPeakDistSq = MinDistSq(wx, wz, peaks);
        if (minPeakDistSq < 100f)
            propMask *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.Sqrt(minPeakDistSq) - 4f) / 6f));

        float safeMask = clearingMask * riverMask * pondMask * propMask;

        // Natural gentle meadow hummocks & micro-variation (keeps max slope gentle < 15 deg)
        float swell1 = (Mathf.PerlinNoise((wx + 512f) * 0.055f, (wz + 318f) * 0.055f) - 0.5f) * 2f;
        float swell2 = (Mathf.PerlinNoise((wx + 91f) * 0.145f, (wz + 207f) * 0.145f) - 0.5f) * 2f;
        float microDelta = (swell1 * 0.34f + swell2 * 0.11f) * safeMask;

        return baseH + microDelta;
    }

    private static Color ComputeTerrainSplatWeights(float wx, float wy, float wz, float normalY,
        List<Vector2> pines, List<Vector2> peaks)
    {
        // Layer 0 (R): Lush meadow grass
        // Layer 1 (G): Wild/warm clover grass variation
        // Layer 2 (B): Soil / dirt / forest floor
        // Layer 3 (A): Small rocks / gravel / rocky slope

        float macroPatch = Mathf.PerlinNoise((wx + 180f) * 0.048f, (wz + 260f) * 0.048f);
        float microPatch = Mathf.PerlinNoise((wx + 410f) * 0.14f, (wz + 90f) * 0.14f);
        float warmGrass = Mathf.SmoothStep(0.32f, 0.72f, macroPatch * 0.72f + microPatch * 0.28f);

        float wLush = 1f - warmGrass;
        float wWarm = warmGrass;
        float wSoil = 0f;
        float wRock = 0f;

        // Subtle dirt/path hints near central shrines & placement clearing edge
        float pathNoise = Mathf.PerlinNoise((wx + 75f) * 0.09f, (wz + 120f) * 0.09f);
        float shrineZoneMask = Mathf.Exp(-((wx * wx) / (15f * 15f) + ((wz - 4f) * (wz - 4f)) / (11f * 11f)));
        wSoil += shrineZoneMask * Mathf.SmoothStep(0.45f, 0.78f, pathNoise) * 0.28f;

        // Forest floor mud & needles around Meadow Grove Pine bases
        float minTreeDist = Mathf.Sqrt(MinDistSq(wx, wz, pines));
        if (minTreeDist < 5.5f)
        {
            float treeFactor = Mathf.SmoothStep(5.5f, 1.4f, minTreeDist);
            wSoil += treeFactor * (0.65f + 0.25f * microPatch);
            wRock += treeFactor * Mathf.SmoothStep(0.55f, 0.85f, pathNoise) * 0.18f;
        }

        // River bank soil + river stones transition (4.0m..8.8m from centerline)
        float riverDist = Mathf.Sqrt(DistanceToRiverSq(wx, wz));
        if (riverDist < 9.0f)
        {
            float bank = Mathf.SmoothStep(9.0f, 3.6f, riverDist);
            wSoil += bank * (0.58f + 0.22f * microPatch);
            wRock += bank * (0.28f + 0.25f * macroPatch);
        }

        // Pond rim soil + gravel transition around (25.5, 16)
        float pondDist = Vector2.Distance(new Vector2(wx, wz), new Vector2(25.5f, 16f));
        if (pondDist < 9.5f)
        {
            float pondBank = Mathf.SmoothStep(9.5f, 4.8f, pondDist);
            wSoil += pondBank * 0.65f;
            wRock += pondBank * (0.25f + 0.2f * pathNoise);
        }

        // Mountain foothills & terrain slopes transition into rocky terrain + earthy gravel
        float slope = 1f - normalY; // ~0 on flat, ~0.04+ on hills
        float slopeRock = Mathf.SmoothStep(0.012f, 0.065f, slope);
        float minPeakDist = Mathf.Sqrt(MinDistSq(wx, wz, peaks));
        float peakRock = minPeakDist < 22f ? Mathf.SmoothStep(22f, 8f, minPeakDist) : 0f;
        float elevRock = Mathf.SmoothStep(0.45f, 1.45f, Mathf.Abs(wy));
        wRock += Mathf.Clamp01(slopeRock * 0.85f + peakRock * 0.90f + elevRock * 0.25f);
        wSoil += peakRock * 0.35f + slopeRock * 0.25f;

        // Scattered subtle dirt/pebble patches across distant rolling hills so terrain stays organic from above
        float scatterNoise = Mathf.PerlinNoise((wx + 640f) * 0.065f, (wz + 520f) * 0.065f);
        if (scatterNoise > 0.66f)
        {
            float tScatter = Mathf.SmoothStep(0.66f, 0.86f, scatterNoise);
            wSoil += tScatter * 0.32f;
            wRock += tScatter * 0.14f;
        }

        // Subtract soil/rock dominance proportionally from grass channels and normalize
        float nonGrass = Mathf.Clamp01(wSoil + wRock);
        float grassRemain = Mathf.Max(0.02f, 1f - nonGrass * 0.82f);
        wLush *= grassRemain;
        wWarm *= grassRemain;

        float sum = Mathf.Max(0.0001f, wLush + wWarm + wSoil + wRock);
        return new Color(wLush / sum, wWarm / sum, wSoil / sum, wRock / sum);
    }

    private static Material UpgradeCreationMeadowMaterial()
    {
        Shader shader = Shader.Find(TerrainShaderName);
        if (shader == null)
            throw new InvalidOperationException("Shader missing: " + TerrainShaderName);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MeadowMatPath);
        if (mat == null)
            throw new FileNotFoundException("Material missing: " + MeadowMatPath);

        mat.shader = shader;
        mat.enableInstancing = true;

        mat.SetTexture("_Layer0Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/leafy_grass_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer0Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/leafy_grass_nor_gl_1k.jpg"));
        mat.SetColor("_Layer0Tint", new Color(0.92f, 1.00f, 0.88f, 1f));
        mat.SetFloat("_Layer0Scale", 0.28f);

        mat.SetTexture("_Layer1Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/sparse_grass_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer1Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/sparse_grass_nor_gl_1k.jpg"));
        mat.SetColor("_Layer1Tint", new Color(0.96f, 0.96f, 0.84f, 1f));
        mat.SetFloat("_Layer1Scale", 0.24f);

        mat.SetTexture("_Layer2Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/brown_mud_leaves_01_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer2Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/brown_mud_leaves_01_nor_gl_1k.jpg"));
        mat.SetColor("_Layer2Tint", new Color(0.95f, 0.91f, 0.85f, 1f));
        mat.SetFloat("_Layer2Scale", 0.30f);

        mat.SetTexture("_Layer3Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/rocky_terrain_02_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer3Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/rocky_terrain_02_nor_gl_1k.jpg"));
        mat.SetColor("_Layer3Tint", new Color(0.92f, 0.92f, 0.92f, 1f));
        mat.SetFloat("_Layer3Scale", 0.22f);

        mat.SetFloat("_NormalStrength", 0.85f);
        mat.SetFloat("_Smoothness", 0.08f);
        mat.SetFloat("_MacroVariation", 0.16f);
        mat.SetFloat("_HeightContrast", 0.18f);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Mesh BuildOrUpdateGrassClumpMesh()
    {
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(GrassMeshPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = "GodHand Grass Clump" };
            AssetDatabase.CreateAsset(mesh, GrassMeshPath);
        }

        // 3 crossed curved grass cards rotated 0, 60, 120 deg -> 6 verts & 4 tris per card? Wait: 2 segments tall (6 verts, 4 tris per card = 12 tris total, 18 verts)
        const int cardCount = 3;
        Vector3[] verts = new Vector3[cardCount * 6];
        Vector3[] norms = new Vector3[cardCount * 6];
        Vector2[] uvs = new Vector2[cardCount * 6];
        Color[] cols = new Color[cardCount * 6];
        int[] tris = new int[cardCount * 12];

        float halfW = 0.44f;
        float height = 1.0f;
        float[] uMin = { 0.02f, 0.34f, 0.64f };
        float[] uMax = { 0.36f, 0.68f, 0.98f };

        for (int c = 0; c < cardCount; c++)
        {
            float angle = c * 60f * Mathf.Deg2Rad;
            Vector3 right = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 forward = new Vector3(-right.z, 0f, right.x);
            Vector3 bend = forward * 0.11f;

            int vBase = c * 6;
            verts[vBase + 0] = -right * halfW;
            verts[vBase + 1] = right * halfW;
            verts[vBase + 2] = -right * (halfW * 0.92f) + Vector3.up * (height * 0.52f) + bend * 0.35f;
            verts[vBase + 3] = right * (halfW * 0.92f) + Vector3.up * (height * 0.52f) + bend * 0.35f;
            verts[vBase + 4] = -right * (halfW * 0.78f) + Vector3.up * height + bend;
            verts[vBase + 5] = right * (halfW * 0.78f) + Vector3.up * height + bend;

            Vector3 nBase = Vector3.Normalize(Vector3.up * 0.75f + forward * 0.25f);
            for (int k = 0; k < 6; k++) norms[vBase + k] = nBase;

            uvs[vBase + 0] = new Vector2(uMin[c], 0.02f);
            uvs[vBase + 1] = new Vector2(uMax[c], 0.02f);
            uvs[vBase + 2] = new Vector2(uMin[c], 0.52f);
            uvs[vBase + 3] = new Vector2(uMax[c], 0.52f);
            uvs[vBase + 4] = new Vector2(uMin[c], 0.98f);
            uvs[vBase + 5] = new Vector2(uMax[c], 0.98f);

            cols[vBase + 0] = new Color(0f, 0f, 0f, 1f);
            cols[vBase + 1] = new Color(0f, 0f, 0f, 1f);
            cols[vBase + 2] = new Color(0.45f, 0f, 0f, 1f);
            cols[vBase + 3] = new Color(0.45f, 0f, 0f, 1f);
            cols[vBase + 4] = new Color(1f, 0f, 0f, 1f);
            cols[vBase + 5] = new Color(1f, 0f, 0f, 1f);

            int tBase = c * 12;
            tris[tBase + 0] = vBase + 0; tris[tBase + 1] = vBase + 2; tris[tBase + 2] = vBase + 1;
            tris[tBase + 3] = vBase + 1; tris[tBase + 4] = vBase + 2; tris[tBase + 5] = vBase + 3;
            tris[tBase + 6] = vBase + 2; tris[tBase + 7] = vBase + 4; tris[tBase + 8] = vBase + 3;
            tris[tBase + 9] = vBase + 3; tris[tBase + 10] = vBase + 4; tris[tBase + 11] = vBase + 5;
        }

        mesh.Clear();
        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;
        mesh.colors = cols;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Material CreateOrUpdateGrassMaterial()
    {
        Shader shader = Shader.Find(GrassShaderName);
        if (shader == null)
            throw new InvalidOperationException("Shader missing: " + GrassShaderName);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(GrassMatPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "GodHandGrassTuft" };
            AssetDatabase.CreateAsset(mat, GrassMatPath);
        }
        else
        {
            mat.shader = shader;
        }

        mat.enableInstancing = true;
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/grass_blades_atlas_512.png"));
        mat.SetFloat("_Cutoff", 0.34f);
        mat.SetColor("_BaseColor", new Color(0.76f, 0.90f, 0.64f, 1f));
        mat.SetColor("_TipColor", new Color(0.98f, 1.04f, 0.78f, 1f));
        mat.SetFloat("_RootAO", 0.46f);
        mat.SetFloat("_WindSpeed", 1.65f);
        mat.SetFloat("_WindAmplitude", 0.05f);
        mat.SetFloat("_Translucency", 0.30f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void StartStage2Validation()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Already in Play Mode.");

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 STAGE 2 VALIDATION REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

        string orig = SceneManager.GetActiveScene().path;
        foreach (string p in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
            GameObject tObj = GameObject.Find("Wide Rolling Green Terrain");
            MeshFilter mf = tObj != null ? tObj.GetComponent<MeshFilter>() : null;
            MeshRenderer mr = tObj != null ? tObj.GetComponent<MeshRenderer>() : null;
            MeshCollider mc = tObj != null ? tObj.GetComponent<MeshCollider>() : null;
            GodHandTerrainGrassField gf = tObj != null ? tObj.GetComponent<GodHandTerrainGrassField>() : null;
            sb.AppendLine($"[{s.name}] Terrain={(tObj != null ? "OK" : "MISSING")} Verts={(mf?.sharedMesh != null ? mf.sharedMesh.vertexCount : 0)} Tris={(mf?.sharedMesh != null ? mf.sharedMesh.triangles.Length / 3 : 0)} Shader={mr?.sharedMaterial?.shader?.name} Instancing={mr?.sharedMaterial?.enableInstancing} Collider={(mc?.sharedMesh != null ? "OK bounds=" + mc.bounds.size : "MISSING")} GrassField={(gf != null && gf.enabled ? "OK" : "MISSING")}");
        }
        if (!string.IsNullOrEmpty(orig) && File.Exists(orig))
            EditorSceneManager.OpenScene(orig, OpenSceneMode.Single);

        _editSummary = sb.ToString();
        _validatingPlay = true;
        _phase = 0;
        _errorCount = 0;
        _errorLog.Clear();
        _cl1Summary.Clear();

        EditorPrefs.SetString(SessionKey + "_ACTIVE", "1");
        EditorPrefs.SetString(SessionKey + "_EDIT", _editSummary);

        Application.logMessageReceived -= OnPlayLog;
        Application.logMessageReceived += OnPlayLog;
        EditorApplication.isPlaying = true;
    }

    private static void RestorePlayState()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetString(SessionKey + "_ACTIVE", "") != "1") return;

        _validatingPlay = true;
        _phase = 0;
        _phaseStart = EditorApplication.timeSinceStartup;
        _editSummary = EditorPrefs.GetString(SessionKey + "_EDIT", "");
        _errorCount = 0;
        _errorLog.Clear();
        _cl1Summary.Clear();
        Application.logMessageReceived -= OnPlayLog;
        Application.logMessageReceived += OnPlayLog;
    }

    private static void OnPlayLog(string cond, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            _errorCount++;
            _errorLog.AppendLine($"[{type}] {cond}");
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            _phaseStart = EditorApplication.timeSinceStartup;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            Application.logMessageReceived -= OnPlayLog;
            if (_validatingPlay)
            {
                _validatingPlay = false;
                EditorPrefs.DeleteKey(SessionKey + "_ACTIVE");
                EditorPrefs.DeleteKey(SessionKey + "_EDIT");
                if (SceneManager.GetActiveScene().path != CreationScenes[0])
                    EditorSceneManager.OpenScene(CreationScenes[0], OpenSceneMode.Single);
            }
        }
    }

    private static void RecordCreationLevel1Checks()
    {
        double avgFps = _frames > 0 ? _fpsSum / _frames : 0d;
        double avgMs = avgFps > 0d ? 1000.0 / avgFps : 0d;

        _cl1Summary.AppendLine();
        _cl1Summary.AppendLine("=== PLAY MODE VALIDATION: CreationLevel1 ===");
        _cl1Summary.AppendLine($"FramesSampled: {_frames}");
        _cl1Summary.AppendLine($"AvgFPS: {avgFps:F1} | AvgFrameTimeMs: {avgMs:F2} | MinMs: {_minMs:F2} | MaxMs: {_maxMs:F2}");
        _cl1Summary.AppendLine($"AvgDrawCalls: {_drawsSum / (double)_frames:F1} | AvgBatches: {_batchesSum / (double)_frames:F1} | AvgSetPass: {_setPassSum / (double)_frames:F1} | AvgInstancedBatched: {_instancedSum / (double)_frames:F1}");
        _cl1Summary.AppendLine($"AvgTriangles: {_trisSum / (double)_frames:F0} | AvgVertices: {_vertsSum / (double)_frames:F0} | AvgShadowCasters: {_shadowCastersSum / (double)_frames:F1}");

        GameObject terrainObj = GameObject.Find("Wide Rolling Green Terrain");
        MeshCollider mc = terrainObj != null ? terrainObj.GetComponent<MeshCollider>() : null;
        int rayHits = 0;
        Vector2[] samplePts =
        {
            new Vector2(0, 0), new Vector2(-5.2f, 2.8f), new Vector2(5.2f, 2.8f),
            new Vector2(0, 4.5f), new Vector2(25.5f, 16f), new Vector2(-24, 25),
            new Vector2(40, 50), new Vector2(-48, 60), new Vector2(55, 80),
            new Vector2(-60, -20), new Vector2(60, -15), new Vector2(0, 85)
        };
        if (mc != null)
        {
            foreach (Vector2 p in samplePts)
            {
                if (mc.Raycast(new Ray(new Vector3(p.x, 50f, p.y), Vector3.down), out _, 120f))
                    rayHits++;
            }
        }

        CreationLevel1Controller l1 = UnityEngine.Object.FindFirstObjectByType<CreationLevel1Controller>();
        CreationLevel1Socket[] sockets = UnityEngine.Object.FindObjectsByType<CreationLevel1Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        CreationLevel1Token[] tokens = UnityEngine.Object.FindObjectsByType<CreationLevel1Token>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        XROrigin xr = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
        GodHandControllerHands hands = UnityEngine.Object.FindFirstObjectByType<GodHandControllerHands>();
        GameObject handMesh = GameObject.Find("GOD HAND Paired Hand Mesh");
        SkinnedMeshRenderer[] handRenderers = handMesh != null ? handMesh.GetComponentsInChildren<SkinnedMeshRenderer>(true) : Array.Empty<SkinnedMeshRenderer>();

        // Verify placement socket & clearing Y alignment strictly equals 0.05 / grounded
        float maxClearingDelta = 0f;
        foreach (CreationLevel1Socket sock in sockets)
        {
            if (sock != null && mc != null && mc.Raycast(new Ray(new Vector3(sock.transform.position.x, 20f, sock.transform.position.z), Vector3.down), out RaycastHit hit, 40f))
            {
                maxClearingDelta = Mathf.Max(maxClearingDelta, Mathf.Abs(hit.point.y));
            }
        }

        _cl1Summary.AppendLine($"TerrainRaycasts: {rayHits}/{samplePts.Length} | MaxSocketGroundDelta: {maxClearingDelta:F4}m | ColliderBounds: {(mc != null ? mc.bounds.size.ToString() : "none")}");
        _cl1Summary.AppendLine($"CL1Controller: {(l1 != null ? "OK" : "MISSING")} | Sockets: {sockets.Length} | Tokens: {tokens.Length}");
        _cl1Summary.AppendLine($"XROrigin: {(xr != null ? xr.name : "MISSING")} | Hands: {(hands != null && hands.gameObject.activeInHierarchy ? "OK" : "MISSING")} | PairedHandMesh: {(handMesh != null && handMesh.activeInHierarchy ? "OK" : "MISSING")} (SkinnedEnabled={handRenderers.Count(r => r != null && r.enabled)})");
    }

    private static void FinalizeWithCreationLevel2Checks()
    {
        StringBuilder sb = new StringBuilder();
        sb.Append(_editSummary);
        sb.Append(_cl1Summary.ToString());
        sb.AppendLine();
        sb.AppendLine("=== PLAY MODE VALIDATION: CreationLevel2 (NavMesh & Water) ===");

        CreationLevel2Controller l2 = UnityEngine.Object.FindFirstObjectByType<CreationLevel2Controller>();
        CreationLevel2Socket[] l2Sockets = UnityEngine.Object.FindObjectsByType<CreationLevel2Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        bool sampleWalkableCenter = NavMesh.SamplePosition(new Vector3(0f, 0f, 12f), out _, 3f, NavMesh.AllAreas);
        bool sampleWalkableEast = NavMesh.SamplePosition(new Vector3(45f, 0f, 40f), out _, 5f, NavMesh.AllAreas);
        Renderer pond = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>();

        sb.AppendLine($"CL2Controller: {(l2 != null ? "OK" : "MISSING")} | Sockets: {l2Sockets.Length}");
        sb.AppendLine($"RuntimeNavMesh: Verts={tri.vertices.Length}, Indices={tri.indices.Length}, SampleCenter={sampleWalkableCenter}, SampleEastMeadow={sampleWalkableEast}");
        sb.AppendLine($"PondWaterBounds: {(pond != null ? pond.bounds.ToString() : "MISSING")}");
        sb.AppendLine($"TotalRuntimeErrorsOrExceptions: {_errorCount}");
        if (_errorLog.Length > 0)
            sb.AppendLine(_errorLog.ToString());

        File.WriteAllText(ReportFilePath, sb.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage2] Validation complete -> {ReportFilePath} | Errors={_errorCount}, NavVerts={tri.vertices.Length}");

        EditorPrefs.DeleteKey(SessionKey + "_ACTIVE");
        EditorPrefs.DeleteKey(SessionKey + "_EDIT");
        EditorApplication.isPlaying = false;
    }

    private static float MinDistSq(float x, float z, List<Vector2> pts)
    {
        float best = float.MaxValue;
        for (int i = 0; i < pts.Count; i++)
        {
            float dx = x - pts[i].x;
            float dz = z - pts[i].y;
            float d = dx * dx + dz * dz;
            if (d < best) best = d;
        }
        return best;
    }

    private static float DistanceToRiverSq(float x, float z)
    {
        float minSq = float.MaxValue;
        const int steps = 48;
        Vector2 prev = SampleCatmullRom(RiverRoute, 0f);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 curr = SampleCatmullRom(RiverRoute, i / (float)steps);
            Vector2 ab = curr - prev;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(new Vector2(x, z) - prev, ab) / lenSq);
            Vector2 proj = prev + ab * t;
            float sq = (new Vector2(x, z) - proj).sqrMagnitude;
            if (sq < minSq) minSq = sq;
            prev = curr;
        }
        return minSq;
    }

    private static Vector2 SampleCatmullRom(Vector2[] points, float t)
    {
        float scaled = Mathf.Clamp01(t) * (points.Length - 1);
        int seg = Mathf.Min(Mathf.FloorToInt(scaled), points.Length - 2);
        float u = scaled - seg;
        Vector2 p0 = points[Mathf.Max(0, seg - 1)];
        Vector2 p1 = points[seg];
        Vector2 p2 = points[seg + 1];
        Vector2 p3 = points[Mathf.Min(points.Length - 1, seg + 2)];
        return 0.5f * ((2f * p1) + (-p0 + p2) * u +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * (u * u) +
            (-p0 + 3f * p1 - 3f * p2 + p3) * (u * u * u));
    }
}
#endif
