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
/// Stage 3 Realistic River & Pond Upgrader and Multi-Level Validator (Creation Levels 1-4).
/// Preserves Stage 2 terrain/grass, exact river/pond bounds, NavMesh water carving, fish habitat, and boat routes.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage3WaterUpgrader
{
    private const string CmdFilePath = "Library/GOD_HAND_STAGE3_CMD.txt";
    private const string ReportFilePath = "Library/GOD_HAND_STAGE3_VALIDATION_REPORT.txt";
    private const string SessionKey = "GODHAND_STAGE3_VALIDATE_STATE";
    private const string PrevL2TestModeKey = "GODHAND_STAGE3_PREV_L2_TEST_MODE";

    private const string RiverMeshPath = "Assets/GOD_HAND/CreationLevel1/Meshes/OpenCreationRiver.asset";
    private const string RiverMatPath = "Assets/GOD_HAND/CreationLevel1/Materials/Water.mat";
    private const string PondWaterMatPath = "Assets/GODHAND_Assets/CreationLevel2/Generated/Materials/Level2_PondWater.mat";

    private const string PondWaterMeshPath = "Assets/GOD_HAND/Environment/Meshes/GodHandPondWaterMesh.asset";
    private const string PondBankMeshPath = "Assets/GOD_HAND/Environment/Meshes/GodHandPondBankMesh.asset";
    private const string PondShoreRocksMeshPath = "Assets/GOD_HAND/Environment/Meshes/GodHandPondShoreRocks.asset";
    private const string PondShoreFernsMeshPath = "Assets/GOD_HAND/Environment/Meshes/GodHandPondShoreFerns.asset";
    private const string RiverShoreRocksMeshPath = "Assets/GOD_HAND/Environment/Meshes/GodHandRiverShoreRocks.asset";
    private const string RiverShoreFernsMeshPath = "Assets/GOD_HAND/Environment/Meshes/GodHandRiverShoreFerns.asset";

    private const string PondBankMatPath = "Assets/GOD_HAND/Environment/Materials/GodHandPondBank.mat";
    private const string ShoreRocksMatPath = "Assets/GOD_HAND/Environment/Materials/GodHandShoreRocks.mat";
    private const string ShoreFernsMatPath = "Assets/GOD_HAND/Environment/Materials/GodHandShoreFerns.mat";

    private const string WaterTexRoot = "Assets/GOD_HAND/Environment/Textures/Water";
    private const string TerrainTexRoot = "Assets/GOD_HAND/Environment/Textures/Terrain";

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
    private static int _phase; // 0=boot, 1=wait CL1, 2=sample CL1(90f), 3=wait CL2, 4=sample Fish+Animals(3.0s), 5=wait CL3, 6=wait CL4
    private static double _phaseStart;
    private static int _frames;
    private static double _fpsSum;
    private static float _minMs, _maxMs;
    private static long _drawsSum, _batchesSum, _setPassSum, _trisSum, _vertsSum, _instancedSum, _shadowCastersSum;
    private static readonly Dictionary<int, Vector3> _l2InitialPositions = new Dictionary<int, Vector3>();
    private static int _errorCount;
    private static readonly StringBuilder _errorLog = new StringBuilder();
    private static readonly StringBuilder _playReport = new StringBuilder();
    private static string _editSummary = "";

    static GodHandStage3WaterUpgrader()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        RestorePlayState();
    }

    [MenuItem("Tools/GOD HAND/Stage 3/1. Upgrade River & Pond Water + Shorelines")]
    public static void MenuApplyStage3() => ApplyStage3Upgrade();

    [MenuItem("Tools/GOD HAND/Stage 3/2. Validate Creation Levels 1-4, Fish & NavMesh")]
    public static void MenuValidateStage3() => StartStage3Validation();

    private static void OnEditorUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdFilePath))
        {
            string cmd = File.ReadAllText(CmdFilePath).Trim();
            File.Delete(CmdFilePath);
            Debug.Log("[Stage3] Executing command: " + cmd);
            if (cmd == "APPLY_STAGE3")
                ApplyStage3Upgrade();
            else if (cmd == "VALIDATE_STAGE3")
                StartStage3Validation();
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
            if (active.name != "CreationLevel2" || now - _phaseStart < 1.5d) return;
            CaptureLevel2InitialPositions();
            _phase = 4;
            _phaseStart = now;
            return;
        }

        if (_phase == 4)
        {
            if (now - _phaseStart < 3.0d) return;
            RecordCreationLevel2Checks();
            SceneManager.LoadScene("CreationLevel3");
            _phase = 5;
            _phaseStart = now;
            return;
        }

        if (_phase == 5)
        {
            if (active.name != "CreationLevel3" || now - _phaseStart < 1.0d) return;
            RecordCreationLevel3Checks();
            SceneManager.LoadScene("CreationLevel4");
            _phase = 6;
            _phaseStart = now;
            return;
        }

        if (_phase == 6)
        {
            if (active.name != "CreationLevel4" || now - _phaseStart < 1.0d) return;
            FinalizeCreationLevel4AndExit();
        }
    }

    public static void ApplyStage3Upgrade()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before applying Stage 3 upgrade.");

        Directory.CreateDirectory("Assets/GOD_HAND/Environment/Meshes");
        Directory.CreateDirectory("Assets/GOD_HAND/Environment/Materials");

        // 1. Configure new water, rock & fern texture importers (Quest 2 compressed)
        ConfigureTexture($"{WaterTexRoot}/water_ripples_normal_256.png", isNormal: true, maxSize: 256, clamp: false);
        ConfigureTexture($"{WaterTexRoot}/mossy_rock_Diffuse_1k.jpg", isNormal: false, maxSize: 1024, clamp: false);
        ConfigureTexture($"{WaterTexRoot}/mossy_rock_nor_gl_1k.jpg", isNormal: true, maxSize: 1024, clamp: false);
        ConfigureTexture($"{WaterTexRoot}/river_small_rocks_Diffuse_1k.jpg", isNormal: false, maxSize: 1024, clamp: false);
        ConfigureTexture($"{WaterTexRoot}/river_small_rocks_nor_gl_1k.jpg", isNormal: true, maxSize: 1024, clamp: false);
        ConfigureTexture($"{WaterTexRoot}/fern_fronds_atlas_512.png", isNormal: false, maxSize: 512, clamp: true);

        // 2. Build/upgrade meshes & materials
        Mesh riverMesh = UpgradeRiverMesh();
        Material riverMat = UpgradeRiverWaterMaterial();

        Mesh pondWaterMesh = BuildPondWaterMesh();
        Material pondWaterMat = UpgradePondWaterMaterial();

        Mesh pondBankMesh = BuildPondBankMesh();
        Material pondBankMat = CreateOrUpdatePondBankMaterial();

        Material shoreRocksMat = CreateOrUpdateShoreRocksMaterial();
        Material shoreFernsMat = CreateOrUpdateShoreFernsMaterial();

        Mesh pondRocksMesh = BuildPondShoreRocksMesh();
        Mesh pondFernsMesh = BuildPondShoreFernsMesh();
        Mesh riverRocksMesh = BuildRiverShoreRocksMesh();
        Mesh riverFernsMesh = BuildRiverShoreFernsMesh();

        // 3. Bind cleanly across CreationLevel1..4 (preserving exact transforms & bounds of water surfaces)
        string origScene = SceneManager.GetActiveScene().path;
        foreach (string scenePath in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            GameObject riverObj = GameObject.Find("Winding River Through the Meadow");
            if (riverObj != null)
            {
                MeshFilter rmf = riverObj.GetComponent<MeshFilter>();
                MeshRenderer rmr = riverObj.GetComponent<MeshRenderer>();
                if (rmf != null) rmf.sharedMesh = riverMesh;
                if (rmr != null)
                {
                    rmr.sharedMaterial = riverMat;
                    rmr.shadowCastingMode = ShadowCastingMode.Off;
                    rmr.receiveShadows = true;
                }

                UpsertChildVisual(riverObj.transform, "River Shoreline Rocks", riverRocksMesh, shoreRocksMat, true);
                UpsertChildVisual(riverObj.transform, "River Shoreline Ferns", riverFernsMesh, shoreFernsMat, false);
                EditorUtility.SetDirty(riverObj);
            }

            GameObject pondRoot = GameObject.Find("Level 2 Pond \u2022 Fish Habitat");
            if (pondRoot != null)
            {
                Transform waterTr = pondRoot.transform.Find("Pond Water Surface");
                if (waterTr != null)
                {
                    MeshFilter wmf = waterTr.GetComponent<MeshFilter>();
                    MeshRenderer wmr = waterTr.GetComponent<MeshRenderer>();
                    if (wmf != null) wmf.sharedMesh = pondWaterMesh;
                    if (wmr != null)
                    {
                        wmr.sharedMaterial = pondWaterMat;
                        wmr.shadowCastingMode = ShadowCastingMode.Off;
                        wmr.receiveShadows = true;
                    }
                    EditorUtility.SetDirty(waterTr.gameObject);
                }

                Transform bankTr = pondRoot.transform.Find("Pond Meadow Bank");
                if (bankTr != null)
                {
                    bankTr.localPosition = Vector3.zero;
                    bankTr.localScale = new Vector3(11.6f, 1.0f, 9.6f);
                    MeshFilter bmf = bankTr.GetComponent<MeshFilter>();
                    MeshRenderer bmr = bankTr.GetComponent<MeshRenderer>();
                    if (bmf != null) bmf.sharedMesh = pondBankMesh;
                    if (bmr != null)
                    {
                        bmr.sharedMaterial = pondBankMat;
                        bmr.shadowCastingMode = ShadowCastingMode.Off;
                        bmr.receiveShadows = true;
                    }
                    EditorUtility.SetDirty(bankTr.gameObject);
                }

                UpsertChildVisual(pondRoot.transform, "Pond Shoreline Rocks", pondRocksMesh, shoreRocksMat, true);
                UpsertChildVisual(pondRoot.transform, "Pond Shoreline Ferns", pondFernsMesh, shoreFernsMat, false);
                EditorUtility.SetDirty(pondRoot);
            }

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

        Debug.Log("[Stage3] Upgraded OpenCreationRiver, Pond Water & sculpted shoreline banks + rocks/ferns across CreationLevel1-4.");
    }

    private static void UpsertChildVisual(Transform parent, string childName, Mesh mesh, Material mat, bool castShadows)
    {
        Transform tr = parent.Find(childName);
        if (tr == null)
        {
            GameObject go = new GameObject(childName, typeof(MeshFilter), typeof(MeshRenderer));
            tr = go.transform;
            tr.SetParent(parent, false);
        }
        tr.localPosition = Vector3.zero;
        tr.localRotation = Quaternion.identity;
        tr.localScale = Vector3.one;

        MeshFilter mf = tr.GetComponent<MeshFilter>() ?? tr.gameObject.AddComponent<MeshFilter>();
        MeshRenderer mr = tr.GetComponent<MeshRenderer>() ?? tr.gameObject.AddComponent<MeshRenderer>();
        mf.sharedMesh = mesh;
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
        EditorUtility.SetDirty(tr.gameObject);
    }

    private static void ConfigureTexture(string path, bool isNormal, int maxSize, bool clamp)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null)
            throw new FileNotFoundException("Missing texture: " + path);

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

    private static Mesh UpgradeRiverMesh()
    {
        // Preserve 144 segments, 2 verts across (290 verts, 288 full-width triangles) so CreationLevel2CreatureLife's
        // SharedRiverTriangles 36-box NavMesh carving still covers the entire river width seamlessly.
        const int segments = 144;
        Vector3[] vertices = new Vector3[(segments + 1) * 2];
        Vector3[] normals = new Vector3[(segments + 1) * 2];
        Vector2[] uvs = new Vector2[(segments + 1) * 2];
        Color[] colors = new Color[(segments + 1) * 2];
        int[] triangles = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector2 pt = SampleCatmullRom(RiverRoute, t);
            float z = pt.y;
            float cx = pt.x;
            float hw = 3.1f + 0.55f * Mathf.Sin(t * Mathf.PI * 4f) + 0.2f * Mathf.Sin(t * Mathf.PI * 9f);
            float lx = cx - hw;
            float rx = cx + hw;

            vertices[i * 2] = new Vector3(lx, SampleBaseTerrainHeight(lx, z) + 0.055f, z);
            vertices[i * 2 + 1] = new Vector3(rx, SampleBaseTerrainHeight(rx, z) + 0.055f, z);
            normals[i * 2] = Vector3.up;
            normals[i * 2 + 1] = Vector3.up;
            uvs[i * 2] = new Vector2(0f, t * 20f);
            uvs[i * 2 + 1] = new Vector2(1f, t * 20f);
            // Edge r=0 keeps bank vertex elevation pinned cleanly without vertical bobbing
            colors[i * 2] = new Color(0f, 0f, 0f, 1f);
            colors[i * 2 + 1] = new Color(0f, 0f, 0f, 1f);

            if (i < segments)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                int o = i * 6;
                triangles[o] = a; triangles[o + 1] = c; triangles[o + 2] = b;
                triangles[o + 3] = b; triangles[o + 4] = c; triangles[o + 5] = d;
            }
        }

        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(RiverMeshPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = "Open Creation River", indexFormat = IndexFormat.UInt16 };
            AssetDatabase.CreateAsset(mesh, RiverMeshPath);
        }

        mesh.Clear();
        mesh.name = "Open Creation River";
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Material UpgradeRiverWaterMaterial()
    {
        Shader waterShader = Shader.Find("GodHand/QuestWaterURP");
        if (waterShader == null)
            throw new InvalidOperationException("Missing shader GodHand/QuestWaterURP");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(RiverMatPath);
        if (mat == null)
            throw new FileNotFoundException("Missing Water.mat: " + RiverMatPath);

        mat.shader = waterShader;
        mat.enableInstancing = true;
        mat.SetTexture("_RippleNormal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterTexRoot}/water_ripples_normal_256.png"));
        mat.SetColor("_ShallowColor", new Color(0.18f, 0.43f, 0.39f, 0.48f));
        mat.SetColor("_DeepColor", new Color(0.04f, 0.21f, 0.28f, 0.86f));
        mat.SetColor("_FoamColor", new Color(0.88f, 0.94f, 0.95f, 0.72f));
        mat.SetFloat("_RippleScale", 0.36f);
        mat.SetFloat("_RippleStrength", 0.50f);
        mat.SetFloat("_FlowSpeed", 0.22f);
        mat.SetFloat("_WaveSpeed", 0.08f);
        mat.SetFloat("_ReflectionStrength", 0.72f);
        mat.SetFloat("_FresnelPower", 3.5f);
        mat.SetFloat("_SpecIntensity", 1.25f);
        mat.SetFloat("_Shininess", 128f);
        mat.SetFloat("_ShoreFoamWidth", 0.24f);
        mat.SetFloat("_EdgeFeather", 0.16f);
        mat.SetFloat("_UseUVDepth", 1f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Mesh BuildPondWaterMesh()
    {
        // Preserves exact unit cylinder bounding box (-0.5..0.5, -1..1, -0.5..0.5) so Pond Water Surface Renderer.bounds
        // stays Center(25.5, 0.10, 16.0), Extents(5.20, 0.24, 4.20) for fish swimming, boats, and NavMesh carving.
        const int slices = 48;
        const int rings = 5;
        List<Vector3> verts = new List<Vector3>();
        List<Vector3> norms = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<Color> cols = new List<Color>();
        List<int> tris = new List<int>();

        // Center vertex at local Y = +1.0 (matches cylinder top surface world Y = 0.34)
        verts.Add(new Vector3(0f, 1.0f, 0f));
        norms.Add(Vector3.up);
        uvs.Add(new Vector2(0.5f, 0.5f));
        cols.Add(new Color(1.0f, 1.0f, 0f, 1f)); // full deep center

        for (int r = 1; r <= rings; r++)
        {
            float rt = r / (float)rings;
            float baseR = 0.495f * rt;
            float depthVal = 1.0f - Mathf.Pow(rt, 1.45f);
            float edgeFade = r == rings ? 0.0f : (r == rings - 1 ? 0.78f : 1.0f);

            for (int s = 0; s < slices; s++)
            {
                float ang = (s / (float)slices) * Mathf.PI * 2f;
                float organicWobble = 1.0f + 0.032f * Mathf.Sin(ang * 3f + 0.6f) + 0.018f * Mathf.Cos(ang * 5f - 0.9f);
                float rad = Mathf.Min(0.499f, baseR * organicWobble);
                float x = Mathf.Cos(ang) * rad;
                float z = Mathf.Sin(ang) * rad;

                verts.Add(new Vector3(x, 1.0f, z));
                norms.Add(Vector3.up);
                uvs.Add(new Vector2(0.5f + x, 0.5f + z));
                cols.Add(new Color(depthVal, edgeFade, 0f, 1f));
            }
        }

        // Inner fan triangles
        for (int s = 0; s < slices; s++)
        {
            int next = (s + 1) % slices;
            tris.Add(0);
            tris.Add(1 + next);
            tris.Add(1 + s);
        }

        // Ring quads
        for (int r = 1; r < rings; r++)
        {
            int ringStart = 1 + (r - 1) * slices;
            int nextRingStart = 1 + r * slices;
            for (int s = 0; s < slices; s++)
            {
                int ns = (s + 1) % slices;
                int a = ringStart + s;
                int b = ringStart + ns;
                int c = nextRingStart + s;
                int d = nextRingStart + ns;
                tris.Add(a); tris.Add(b); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }
        }

        // Two invisible degenerate bounds-anchor triangles buried at (0, -1, 0) & (±0.5, -1, ±0.5)
        // Guarantees mesh.bounds stays exact [-0.5..0.5] x [-1..1] x [-0.5..0.5] with zero visible geometry!
        int anchorStart = verts.Count;
        verts.Add(new Vector3(-0.5f, -1.0f, -0.5f));
        verts.Add(new Vector3(0.5f, -1.0f, 0.5f));
        verts.Add(new Vector3(-0.5f, -1.0f, -0.5f)); // degenerate duplicate vertex -> zero screen area
        for (int k = 0; k < 3; k++)
        {
            norms.Add(Vector3.up);
            uvs.Add(Vector2.zero);
            cols.Add(Color.clear);
        }
        tris.Add(anchorStart); tris.Add(anchorStart + 1); tris.Add(anchorStart + 2);

        Mesh mesh = LoadOrCreateMesh(PondWaterMeshPath, "GodHand Pond Water Mesh");
        mesh.Clear();
        mesh.vertices = verts.ToArray();
        mesh.normals = norms.ToArray();
        mesh.uv = uvs.ToArray();
        mesh.colors = cols.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Material UpgradePondWaterMaterial()
    {
        Shader waterShader = Shader.Find("GodHand/QuestWaterURP");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(PondWaterMatPath);
        if (mat == null)
            throw new FileNotFoundException("Missing Level2_PondWater.mat: " + PondWaterMatPath);

        mat.shader = waterShader;
        mat.enableInstancing = true;
        mat.SetTexture("_RippleNormal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterTexRoot}/water_ripples_normal_256.png"));
        mat.SetColor("_ShallowColor", new Color(0.20f, 0.48f, 0.44f, 0.40f)); // translucent enough to see fish clearly
        mat.SetColor("_DeepColor", new Color(0.04f, 0.23f, 0.27f, 0.80f));
        mat.SetColor("_FoamColor", new Color(0.85f, 0.92f, 0.92f, 0.58f));
        mat.SetFloat("_RippleScale", 0.42f);
        mat.SetFloat("_RippleStrength", 0.44f);
        mat.SetFloat("_FlowSpeed", 0.015f);
        mat.SetFloat("_WaveSpeed", 0.065f);
        mat.SetFloat("_ReflectionStrength", 0.78f);
        mat.SetFloat("_FresnelPower", 3.4f);
        mat.SetFloat("_SpecIntensity", 1.15f);
        mat.SetFloat("_Shininess", 140f);
        mat.SetFloat("_ShoreFoamWidth", 0.28f);
        mat.SetFloat("_EdgeFeather", 0.16f);
        mat.SetFloat("_UseUVDepth", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Mesh BuildPondBankMesh()
    {
        // Sculpted natural pond basin & earthen rim sized inside Pond Meadow Bank local space (scaled 11.6 x 1.0 x 9.6):
        // Water surface sits at local Y = +0.38 above Level 2 Pond root. Berm gently rises from terrain Y = -0.04 (outer)
        // up to +0.39 lip at rim (r=0.45..0.48), then slopes down to submerged pebble bed Y = +0.02 inside r < 0.36.
        const int slices = 48;
        float[] radii = { 0.00f, 0.24f, 0.38f, 0.44f, 0.47f, 0.51f, 0.58f, 0.68f };
        float[] heights = { 0.02f, 0.05f, 0.20f, 0.39f, 0.40f, 0.31f, 0.12f, -0.04f };

        List<Vector3> verts = new List<Vector3>();
        List<Color> cols = new List<Color>();
        List<int> tris = new List<int>();

        // Vertex 0: basin center
        verts.Add(new Vector3(0f, heights[0], 0f));
        cols.Add(new Color(0f, 0f, 0.25f, 0.75f)); // wet submerged gravel + mud

        for (int r = 1; r < radii.Length; r++)
        {
            float baseRad = radii[r];
            float baseH = heights[r];
            for (int s = 0; s < slices; s++)
            {
                float ang = (s / (float)slices) * Mathf.PI * 2f;
                float wobble = 1.0f + 0.03f * Mathf.Sin(ang * 3f + 0.6f) + 0.02f * Mathf.Cos(ang * 5f - 0.9f);
                float hJitter = (r >= 2 && r <= 5) ? 0.035f * Mathf.Sin(ang * 7f + r) : 0f;
                float rad = baseRad * (r == radii.Length - 1 ? 1.0f : wobble);
                float x = Mathf.Cos(ang) * rad;
                float z = Mathf.Sin(ang) * rad;

                verts.Add(new Vector3(x, baseH + hJitter, z));

                // Splat weights for GodHand/QuestTerrainSplatURP:
                // R=LushGrass, G=WarmGrass, B=Mud/Soil, A=RiverSmallRocks
                Color splat;
                if (r <= 2)
                    splat = new Color(0f, 0f, 0.30f, 0.70f); // submerged pebbles & mud bed
                else if (r <= 4)
                    splat = new Color(0.05f, 0.05f, 0.52f, 0.38f); // wet muddy shore & cobbles
                else if (r == 5)
                    splat = new Color(0.28f, 0.18f, 0.40f, 0.14f); // damp bank grass/earth transition
                else
                    splat = new Color(0.68f, 0.22f, 0.10f, 0f); // blends seamlessly into Stage 2 meadow

                cols.Add(splat);
            }
        }

        for (int s = 0; s < slices; s++)
        {
            int ns = (s + 1) % slices;
            tris.Add(0);
            tris.Add(1 + ns);
            tris.Add(1 + s);
        }

        for (int r = 1; r < radii.Length - 1; r++)
        {
            int rs = 1 + (r - 1) * slices;
            int nrs = 1 + r * slices;
            for (int s = 0; s < slices; s++)
            {
                int ns = (s + 1) % slices;
                int a = rs + s, b = rs + ns, c = nrs + s, d = nrs + ns;
                tris.Add(a); tris.Add(b); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }
        }

        Mesh mesh = LoadOrCreateMesh(PondBankMeshPath, "GodHand Pond Bank Mesh");
        mesh.Clear();
        mesh.vertices = verts.ToArray();
        mesh.colors = cols.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Material CreateOrUpdatePondBankMaterial()
    {
        Shader shader = Shader.Find("GodHand/QuestTerrainSplatURP");
        Material mat = LoadOrCreateMaterial(PondBankMatPath, shader);
        mat.enableInstancing = true;

        mat.SetTexture("_Layer0Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TerrainTexRoot}/leafy_grass_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer0Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TerrainTexRoot}/leafy_grass_nor_gl_1k.jpg"));
        mat.SetColor("_Layer0Tint", new Color(0.90f, 0.98f, 0.86f, 1f));
        mat.SetFloat("_Layer0Scale", 0.30f);

        mat.SetTexture("_Layer1Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TerrainTexRoot}/sparse_grass_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer1Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TerrainTexRoot}/sparse_grass_nor_gl_1k.jpg"));
        mat.SetColor("_Layer1Tint", new Color(0.94f, 0.92f, 0.82f, 1f));
        mat.SetFloat("_Layer1Scale", 0.28f);

        mat.SetTexture("_Layer2Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TerrainTexRoot}/brown_mud_leaves_01_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer2Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TerrainTexRoot}/brown_mud_leaves_01_nor_gl_1k.jpg"));
        mat.SetColor("_Layer2Tint", new Color(0.86f, 0.80f, 0.74f, 1f));
        mat.SetFloat("_Layer2Scale", 0.35f);

        mat.SetTexture("_Layer3Albedo", AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterTexRoot}/river_small_rocks_Diffuse_1k.jpg"));
        mat.SetTexture("_Layer3Normal", AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterTexRoot}/river_small_rocks_nor_gl_1k.jpg"));
        mat.SetColor("_Layer3Tint", new Color(0.88f, 0.87f, 0.85f, 1f));
        mat.SetFloat("_Layer3Scale", 0.45f);

        mat.SetFloat("_NormalStrength", 0.95f);
        mat.SetFloat("_Smoothness", 0.14f);
        mat.SetFloat("_MacroVariation", 0.10f);
        mat.SetFloat("_HeightContrast", 0.16f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateShoreRocksMaterial()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        Material mat = LoadOrCreateMaterial(ShoreRocksMatPath, urpLit);
        mat.enableInstancing = true;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterTexRoot}/mossy_rock_Diffuse_1k.jpg"));
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterTexRoot}/mossy_rock_nor_gl_1k.jpg"));
        mat.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.90f, 1f));
        mat.SetFloat("_BumpScale", 0.9f);
        mat.SetFloat("_Smoothness", 0.22f);
        mat.SetFloat("_Metallic", 0.02f);
        mat.EnableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateShoreFernsMaterial()
    {
        Shader shader = Shader.Find("GodHand/GrassFoliageURP");
        Material mat = LoadOrCreateMaterial(ShoreFernsMatPath, shader);
        mat.enableInstancing = false;
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterTexRoot}/fern_fronds_atlas_512.png"));
        mat.SetFloat("_Cutoff", 0.34f);
        mat.SetColor("_BaseColor", new Color(0.68f, 0.85f, 0.56f, 1f));
        mat.SetColor("_TipColor", new Color(0.92f, 1.00f, 0.72f, 1f));
        mat.SetFloat("_RootAO", 0.45f);
        mat.SetFloat("_WindSpeed", 1.35f);
        mat.SetFloat("_WindAmplitude", 0.045f);
        mat.SetFloat("_Translucency", 0.36f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Mesh BuildPondShoreRocksMesh()
    {
        var combine = new List<CombineInstance>();
        Mesh baseStone = BuildDisplacedRockTemplate(seedOffset: 17f);
        UnityEngine.Random.State prev = UnityEngine.Random.state;
        UnityEngine.Random.InitState(9031);
        try
        {
            const int count = 38;
            for (int i = 0; i < count; i++)
            {
                float ang = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.08f, 0.08f);
                float rx = 5.38f + UnityEngine.Random.Range(-0.32f, 0.48f);
                float rz = 4.38f + UnityEngine.Random.Range(-0.26f, 0.42f);
                Vector3 pos = new Vector3(Mathf.Cos(ang) * rx, UnityEngine.Random.Range(0.28f, 0.38f), Mathf.Sin(ang) * rz);
                Vector3 scale = new Vector3(
                    UnityEngine.Random.Range(0.26f, 0.62f),
                    UnityEngine.Random.Range(0.14f, 0.30f),
                    UnityEngine.Random.Range(0.24f, 0.56f));
                Quaternion rot = Quaternion.Euler(UnityEngine.Random.Range(-10f, 10f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-10f, 10f));
                combine.Add(new CombineInstance { mesh = baseStone, transform = Matrix4x4.TRS(pos, rot, scale) });
            }
        }
        finally { UnityEngine.Random.state = prev; }

        Mesh finalMesh = CombineIntoAsset(PondShoreRocksMeshPath, "GodHand Pond Shore Rocks", combine);
        UnityEngine.Object.DestroyImmediate(baseStone);
        return finalMesh;
    }

    private static Mesh BuildPondShoreFernsMesh()
    {
        var combine = new List<CombineInstance>();
        Mesh fernTemplate = BuildFernClumpTemplate();
        UnityEngine.Random.State prev = UnityEngine.Random.state;
        UnityEngine.Random.InitState(9042);
        try
        {
            const int count = 34;
            for (int i = 0; i < count; i++)
            {
                float ang = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.09f, 0.09f);
                // Leave a clear sightline notch facing west toward player spawn/placement row (ang around pi)
                if (Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 180f)) < 18f)
                    continue;

                float rx = 5.65f + UnityEngine.Random.Range(-0.18f, 0.65f);
                float rz = 4.65f + UnityEngine.Random.Range(-0.15f, 0.55f);
                Vector3 pos = new Vector3(Mathf.Cos(ang) * rx, 0.24f, Mathf.Sin(ang) * rz);
                float s = UnityEngine.Random.Range(0.55f, 0.95f);
                Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                combine.Add(new CombineInstance { mesh = fernTemplate, transform = Matrix4x4.TRS(pos, rot, new Vector3(s, s * UnityEngine.Random.Range(0.85f, 1.15f), s)) });
            }
        }
        finally { UnityEngine.Random.state = prev; }

        Mesh finalMesh = CombineIntoAsset(PondShoreFernsMeshPath, "GodHand Pond Shore Ferns", combine);
        UnityEngine.Object.DestroyImmediate(fernTemplate);
        return finalMesh;
    }

    private static Mesh BuildRiverShoreRocksMesh()
    {
        var combine = new List<CombineInstance>();
        Mesh baseStone = BuildDisplacedRockTemplate(seedOffset: 53f);
        UnityEngine.Random.State prev = UnityEngine.Random.state;
        UnityEngine.Random.InitState(7123);
        try
        {
            const int samples = 72;
            for (int i = 1; i < samples; i++)
            {
                float t = i / (float)samples;
                Vector2 pt = SampleCatmullRom(RiverRoute, t);
                if (pt.y > -6f && pt.y < 10f && Mathf.Abs(pt.x) < 15f)
                    continue; // keep central shrine view tidy

                Vector2 nextPt = SampleCatmullRom(RiverRoute, Mathf.Min(1f, t + 0.01f));
                Vector2 tan = (nextPt - pt).normalized;
                Vector2 perp = new Vector2(-tan.y, tan.x);
                float hw = 3.1f + 0.55f * Mathf.Sin(t * Mathf.PI * 4f) + 0.2f * Mathf.Sin(t * Mathf.PI * 9f);

                for (int side = -1; side <= 1; side += 2)
                {
                    if (UnityEngine.Random.value > 0.72f) continue;
                    float radial = hw + UnityEngine.Random.Range(-0.25f, 0.55f);
                    Vector2 sp = pt + perp * (side * radial);
                    float y = SampleBaseTerrainHeight(sp.x, sp.y) + UnityEngine.Random.Range(-0.01f, 0.06f);
                    Vector3 scale = new Vector3(
                        UnityEngine.Random.Range(0.28f, 0.75f),
                        UnityEngine.Random.Range(0.16f, 0.34f),
                        UnityEngine.Random.Range(0.26f, 0.68f));
                    Quaternion rot = Quaternion.Euler(UnityEngine.Random.Range(-12f, 12f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-12f, 12f));
                    combine.Add(new CombineInstance { mesh = baseStone, transform = Matrix4x4.TRS(new Vector3(sp.x, y, sp.y), rot, scale) });
                }
            }
        }
        finally { UnityEngine.Random.state = prev; }

        Mesh finalMesh = CombineIntoAsset(RiverShoreRocksMeshPath, "GodHand River Shore Rocks", combine);
        UnityEngine.Object.DestroyImmediate(baseStone);
        return finalMesh;
    }

    private static Mesh BuildRiverShoreFernsMesh()
    {
        var combine = new List<CombineInstance>();
        Mesh fernTemplate = BuildFernClumpTemplate();
        UnityEngine.Random.State prev = UnityEngine.Random.state;
        UnityEngine.Random.InitState(7199);
        try
        {
            const int samples = 64;
            for (int i = 1; i < samples; i++)
            {
                float t = i / (float)samples;
                Vector2 pt = SampleCatmullRom(RiverRoute, t);
                if (pt.y > -6f && pt.y < 10f && Mathf.Abs(pt.x) < 16f)
                    continue;

                Vector2 nextPt = SampleCatmullRom(RiverRoute, Mathf.Min(1f, t + 0.01f));
                Vector2 tan = (nextPt - pt).normalized;
                Vector2 perp = new Vector2(-tan.y, tan.x);
                float hw = 3.1f + 0.55f * Mathf.Sin(t * Mathf.PI * 4f) + 0.2f * Mathf.Sin(t * Mathf.PI * 9f);

                for (int side = -1; side <= 1; side += 2)
                {
                    if (UnityEngine.Random.value > 0.62f) continue;
                    float radial = hw + UnityEngine.Random.Range(0.35f, 1.15f);
                    Vector2 sp = pt + perp * (side * radial);
                    float y = SampleBaseTerrainHeight(sp.x, sp.y) - 0.02f;
                    float s = UnityEngine.Random.Range(0.55f, 1.0f);
                    Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                    combine.Add(new CombineInstance { mesh = fernTemplate, transform = Matrix4x4.TRS(new Vector3(sp.x, y, sp.y), rot, new Vector3(s, s * UnityEngine.Random.Range(0.85f, 1.18f), s)) });
                }
            }
        }
        finally { UnityEngine.Random.state = prev; }

        Mesh finalMesh = CombineIntoAsset(RiverShoreFernsMeshPath, "GodHand River Shore Ferns", combine);
        UnityEngine.Object.DestroyImmediate(fernTemplate);
        return finalMesh;
    }

    private static Mesh BuildDisplacedRockTemplate(float seedOffset)
    {
        // Quest-2-optimized 1-subdivision icosphere (42 verts, 80 tris vs 768 tris on Unity Sphere)
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var verts = new List<Vector3>
        {
            new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
            new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
            new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
            new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
            new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
            new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
        };
        int[] baseTris =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
            1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
            4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
        };
        var midCache = new Dictionary<long, int>();
        var subTris = new List<int>(80 * 3);
        int GetMid(int a, int b)
        {
            long key = a < b ? ((long)a << 32) + b : ((long)b << 32) + a;
            if (midCache.TryGetValue(key, out int idx)) return idx;
            Vector3 m = ((verts[a] + verts[b]) * 0.5f).normalized;
            idx = verts.Count;
            verts.Add(m);
            midCache[key] = idx;
            return idx;
        }
        for (int i = 0; i < baseTris.Length; i += 3)
        {
            int a = baseTris[i], b = baseTris[i + 1], c = baseTris[i + 2];
            int ab = GetMid(a, b), bc = GetMid(b, c), ca = GetMid(c, a);
            subTris.Add(a); subTris.Add(ab); subTris.Add(ca);
            subTris.Add(b); subTris.Add(bc); subTris.Add(ab);
            subTris.Add(c); subTris.Add(ca); subTris.Add(bc);
            subTris.Add(ab); subTris.Add(bc); subTris.Add(ca);
        }

        Vector2[] uv = new Vector2[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 dir = verts[i];
            float n = Mathf.PerlinNoise(dir.x * 2.1f + seedOffset, dir.z * 2.1f + dir.y * 1.7f + seedOffset);
            float scale = 0.72f + n * 0.52f;
            verts[i] = new Vector3(dir.x * scale, dir.y * scale * 0.75f, dir.z * scale);
            uv[i] = new Vector2(dir.x * 0.5f + 0.5f, dir.z * 0.5f + 0.5f);
        }

        Mesh copy = new Mesh();
        copy.vertices = verts.ToArray();
        copy.uv = uv;
        copy.triangles = subTris.ToArray();
        copy.RecalculateNormals();
        copy.RecalculateBounds();
        return copy;
    }

    private static Mesh BuildFernClumpTemplate()
    {
        // 4 arching fern frond cards radiating outward cleanly (16 tris per clump)
        const int cards = 4;
        Vector3[] verts = new Vector3[cards * 6];
        Vector3[] norms = new Vector3[cards * 6];
        Vector2[] uvs = new Vector2[cards * 6];
        Color[] cols = new Color[cards * 6];
        int[] tris = new int[cards * 12];

        for (int c = 0; c < cards; c++)
        {
            float ang = c * 45f * Mathf.Deg2Rad;
            Vector3 r = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            Vector3 f = new Vector3(-r.z, 0f, r.x);
            int vb = c * 6;

            verts[vb + 0] = -r * 0.42f;
            verts[vb + 1] = r * 0.42f;
            verts[vb + 2] = -r * 0.48f + Vector3.up * 0.46f + f * 0.14f;
            verts[vb + 3] = r * 0.48f + Vector3.up * 0.46f + f * 0.14f;
            verts[vb + 4] = -r * 0.42f + Vector3.up * 0.85f + f * 0.34f;
            verts[vb + 5] = r * 0.42f + Vector3.up * 0.85f + f * 0.34f;

            Vector3 n = Vector3.Normalize(Vector3.up * 0.8f + f * 0.2f);
            for (int k = 0; k < 6; k++) norms[vb + k] = n;

            uvs[vb + 0] = new Vector2(0.05f, 0.02f);
            uvs[vb + 1] = new Vector2(0.95f, 0.02f);
            uvs[vb + 2] = new Vector2(0.05f, 0.50f);
            uvs[vb + 3] = new Vector2(0.95f, 0.50f);
            uvs[vb + 4] = new Vector2(0.05f, 0.98f);
            uvs[vb + 5] = new Vector2(0.95f, 0.98f);

            cols[vb + 0] = new Color(0f, 0f, 0f, 1f);
            cols[vb + 1] = new Color(0f, 0f, 0f, 1f);
            cols[vb + 2] = new Color(0.5f, 0f, 0f, 1f);
            cols[vb + 3] = new Color(0.5f, 0f, 0f, 1f);
            cols[vb + 4] = new Color(1f, 0f, 0f, 1f);
            cols[vb + 5] = new Color(1f, 0f, 0f, 1f);

            int tb = c * 12;
            tris[tb + 0] = vb + 0; tris[tb + 1] = vb + 2; tris[tb + 2] = vb + 1;
            tris[tb + 3] = vb + 1; tris[tb + 4] = vb + 2; tris[tb + 5] = vb + 3;
            tris[tb + 6] = vb + 2; tris[tb + 7] = vb + 4; tris[tb + 8] = vb + 3;
            tris[tb + 9] = vb + 3; tris[tb + 10] = vb + 4; tris[tb + 11] = vb + 5;
        }

        Mesh m = new Mesh();
        m.vertices = verts;
        m.normals = norms;
        m.uv = uvs;
        m.colors = cols;
        m.triangles = tris;
        m.RecalculateBounds();
        return m;
    }

    private static Mesh CombineIntoAsset(string path, string meshName, List<CombineInstance> instances)
    {
        Mesh combined = LoadOrCreateMesh(path, meshName);
        combined.Clear();
        combined.indexFormat = instances.Sum(c => c.mesh.vertexCount) > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        combined.CombineMeshes(instances.ToArray(), true, true, false);
        combined.RecalculateBounds();
        EditorUtility.SetDirty(combined);
        return combined;
    }

    private static Mesh LoadOrCreateMesh(string path, string meshName)
    {
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh != null) return mesh;
        mesh = new Mesh { name = meshName, indexFormat = IndexFormat.UInt16 };
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static Material LoadOrCreateMaterial(string path, Shader shader)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }
        return mat;
    }

    private static void StartStage3Validation()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Already in Play Mode.");

        bool prevL2Mode = EditorPrefs.GetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, false);
        EditorPrefs.SetBool(PrevL2TestModeKey, prevL2Mode);
        // Enable read-only animal+fish movement test mode ONLY during this Play validation run; restored on exit!
        EditorPrefs.SetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, true);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 STAGE 3 VALIDATION REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

        string orig = SceneManager.GetActiveScene().path;
        foreach (string path in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Renderer riverRen = GameObject.Find("Winding River Through the Meadow")?.GetComponent<Renderer>();
            MeshFilter riverMf = riverRen?.GetComponent<MeshFilter>();
            Renderer pondRen = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>();
            Renderer bankRen = GameObject.Find("Pond Meadow Bank")?.GetComponent<Renderer>();
            Renderer terrainRen = GameObject.Find("Wide Rolling Green Terrain")?.GetComponent<Renderer>();
            sb.AppendLine($"[{s.name}] RiverShader={riverRen?.sharedMaterial?.shader?.name} RiverReadable={riverMf?.sharedMesh?.isReadable} PondShader={pondRen?.sharedMaterial?.shader?.name} PondBounds={(pondRen != null ? pondRen.bounds.ToString() : "n/a")} BankShader={bankRen?.sharedMaterial?.shader?.name} TerrainShader={terrainRen?.sharedMaterial?.shader?.name}");
        }
        if (!string.IsNullOrEmpty(orig) && File.Exists(orig))
            EditorSceneManager.OpenScene(orig, OpenSceneMode.Single);

        _editSummary = sb.ToString();
        _validatingPlay = true;
        _phase = 0;
        _errorCount = 0;
        _errorLog.Clear();
        _playReport.Clear();
        _l2InitialPositions.Clear();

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
        _playReport.Clear();
        _l2InitialPositions.Clear();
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
                bool prev = EditorPrefs.GetBool(PrevL2TestModeKey, false);
                if (prev) EditorPrefs.SetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, true);
                else EditorPrefs.DeleteKey(GodHandPlayModeRestartController.Level2TestModePrefKey);
                EditorPrefs.DeleteKey(PrevL2TestModeKey);
                EditorPrefs.DeleteKey(SessionKey + "_ACTIVE");
                EditorPrefs.DeleteKey(SessionKey + "_EDIT");
                GodHandPlayModeRestartController.EnsurePlayModeStartScene();
                if (SceneManager.GetActiveScene().path != CreationScenes[0])
                    EditorSceneManager.OpenScene(CreationScenes[0], OpenSceneMode.Single);
            }
        }
    }

    private static void RecordCreationLevel1Checks()
    {
        double avgFps = _frames > 0 ? _fpsSum / _frames : 0d;
        double avgMs = avgFps > 0d ? 1000.0 / avgFps : 0d;
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel1 (90 Frames) ===");
        _playReport.AppendLine($"AvgFPS: {avgFps:F1} | AvgFrameTimeMs: {avgMs:F2} | MinMs: {_minMs:F2} | MaxMs: {_maxMs:F2}");
        _playReport.AppendLine($"AvgDrawCalls: {_drawsSum / (double)_frames:F1} | AvgBatches: {_batchesSum / (double)_frames:F1} | AvgSetPass: {_setPassSum / (double)_frames:F1} | AvgInstancedBatched: {_instancedSum / (double)_frames:F1}");
        _playReport.AppendLine($"AvgTriangles: {_trisSum / (double)_frames:F0} | AvgVertices: {_vertsSum / (double)_frames:F0} | AvgShadowCasters: {_shadowCastersSum / (double)_frames:F1}");
        GameObject hands = GameObject.Find("GOD HAND Paired Hand Mesh");
        _playReport.AppendLine($"CL1Controller={(UnityEngine.Object.FindFirstObjectByType<CreationLevel1Controller>() != null)} | PairedHands={(hands != null && hands.activeInHierarchy)}");
    }

    private static void CaptureLevel2InitialPositions()
    {
        _l2InitialPositions.Clear();
        CreationLevel2CreatureLife[] lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var life in lives)
            _l2InitialPositions[life.GetInstanceID()] = life.transform.position;
    }

    private static void RecordCreationLevel2Checks()
    {
        CreationLevel2CreatureLife[] lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        Renderer pondRen = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>();
        Bounds pondBounds = pondRen != null ? pondRen.bounds : default;

        int fishCount = 0, fishMoved = 0, fishInsidePond = 0;
        int landCount = 0, landMoved = 0;
        foreach (var life in lives)
        {
            bool moved = _l2InitialPositions.TryGetValue(life.GetInstanceID(), out Vector3 p0) && Vector3.Distance(p0, life.transform.position) > 0.05f;
            if (life.name.Contains("Fish"))
            {
                fishCount++;
                if (moved) fishMoved++;
                if (pondRen != null && Mathf.Abs(life.transform.position.x - pondBounds.center.x) <= pondBounds.extents.x
                    && Mathf.Abs(life.transform.position.z - pondBounds.center.z) <= pondBounds.extents.z)
                    fishInsidePond++;
            }
            else
            {
                landCount++;
                if (moved) landMoved++;
            }
        }

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        bool pondCarved = !NavMesh.SamplePosition(new Vector3(25.5f, 0f, 16f), out _, 0.4f, NavMesh.AllAreas);
        bool meadowWalkable = NavMesh.SamplePosition(new Vector3(42f, 0f, 42f), out _, 4f, NavMesh.AllAreas);

        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel2 (Fish Swimming, Pond Boundaries & Creature NavMesh) ===");
        _playReport.AppendLine($"FishTotal={fishCount} | FishMoved={fishMoved} | FishInsidePondBounds={fishInsidePond}");
        _playReport.AppendLine($"LandAndBirdCreatures={landCount} | CreaturesMoved={landMoved}");
        _playReport.AppendLine($"RuntimeNavMeshVerts={tri.vertices.Length} | PondCenterNotWalkable={pondCarved} | EastMeadowWalkable={meadowWalkable}");
        _playReport.AppendLine($"PondWaterBounds: Center={pondBounds.center}, Extents={pondBounds.extents}");
    }

    private static void RecordCreationLevel3Checks()
    {
        CreationLevel3Controller ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
        Renderer pondRen = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>();
        Renderer riverRen = GameObject.Find("Winding River Through the Meadow")?.GetComponent<Renderer>();
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel3 ===");
        _playReport.AppendLine($"CL3Controller={(ctrl != null ? "OK" : "MISSING")} | Zones={UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length} | PondOK={(pondRen != null)} | RiverOK={(riverRen != null)}");
    }

    private static void FinalizeCreationLevel4AndExit()
    {
        CreationLevel4Controller ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel4Controller>();
        Renderer pondRen = GameObject.Find("Pond Water Surface")?.GetComponent<Renderer>();
        Renderer riverRen = GameObject.Find("Winding River Through the Meadow")?.GetComponent<Renderer>();
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel4 ===");
        _playReport.AppendLine($"CL4Controller={(ctrl != null ? "OK" : "MISSING")} | Zones={UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length} | PondBounds={(pondRen != null ? pondRen.bounds.ToString() : "n/a")} | RiverOK={(riverRen != null)}");
        _playReport.AppendLine($"TotalRuntimeErrorsOrExceptions: {_errorCount}");
        if (_errorLog.Length > 0)
            _playReport.AppendLine(_errorLog.ToString());

        StringBuilder full = new StringBuilder();
        full.Append(_editSummary);
        full.Append(_playReport.ToString());
        File.WriteAllText(ReportFilePath, full.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage3] Validation complete -> {ReportFilePath} | Errors={_errorCount}");

        EditorApplication.isPlaying = false;
    }

    private static float SampleBaseTerrainHeight(float x, float z)
    {
        float broad = (Mathf.PerlinNoise((x + 220f) * 0.026f, (z + 410f) * 0.026f) - 0.5f) * 2f;
        float detail = (Mathf.PerlinNoise((x + 80f) * 0.071f, (z + 150f) * 0.071f) - 0.5f) * 2f;
        float edgeDistance = Mathf.Max(Mathf.Abs(x) - 16f, Mathf.Abs(z - 6f) - 25f);
        float relief = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeDistance / 32f));
        return (broad * 1.25f + detail * 0.28f) * relief;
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
