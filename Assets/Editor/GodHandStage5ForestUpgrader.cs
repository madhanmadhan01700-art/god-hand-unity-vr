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
/// Stage 5 Realistic Trees & Forest Vegetation Upgrader + Multi-Level Validator.
/// Replaces the 60 cone-based Meadow Grove Pine 1..60 trees with 3 LOD-equipped realistic conifer archetypes
/// (curved bark trunks + radiating alpha-cutout CC0 pine/fir needle boughs) and adds forest-edge shrubs & saplings
/// while preserving tree naming, NavMesh obstacle carving, Destroyer targets, and Stages 1-4 work.
/// </summary>
[InitializeOnLoad]
public static class GodHandStage5ForestUpgrader
{
    private const string CmdFilePath = "Library/GOD_HAND_STAGE5_CMD.txt";
    private const string ReportFilePath = "Library/GOD_HAND_STAGE5_VALIDATION_REPORT.txt";
    private const string SessionKey = "GODHAND_STAGE5_VALIDATE_STATE";
    private const string PrevL2TestModeKey = "GODHAND_STAGE5_PREV_L2_TEST_MODE";

    private const string TreeTexRoot = "Assets/GOD_HAND/Environment/Textures/Trees";
    private const string MeshDir = "Assets/GOD_HAND/Environment/Meshes";
    private const string MatDir = "Assets/GOD_HAND/Environment/Materials";

    private const string BarkMatPath = MatDir + "/GodHandTreeBark.mat";
    private const string PineFoliageMatPath = MatDir + "/GodHandPineFoliage.mat";
    private const string FirFoliageMatPath = MatDir + "/GodHandFirFoliage.mat";
    private const string ShrubBushMatPath = MatDir + "/GodHandShrubBush.mat";

    private const string ShrubMeshPath = MeshDir + "/GodHandForestShrubsCombined.asset";
    private const string SaplingMeshPath = MeshDir + "/GodHandForestSaplingsCombined.asset";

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
    private static int _phase;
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

    static GodHandStage5ForestUpgrader()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        RestorePlayState();
    }

    [MenuItem("Tools/GOD HAND/Stage 5/1. Upgrade Meadow Grove Pines & Forest Vegetation")]
    public static void MenuApplyStage5() => ApplyStage5Upgrade();

    [MenuItem("Tools/GOD HAND/Stage 5/2. Validate Creation Levels 1-4, Forests & Performance")]
    public static void MenuValidateStage5() => StartStage5Validation();

    private static void OnEditorUpdate()
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && File.Exists(CmdFilePath))
        {
            string cmd = File.ReadAllText(CmdFilePath).Trim();
            File.Delete(CmdFilePath);
            Debug.Log("[Stage5] Executing command: " + cmd);
            if (cmd == "APPLY_STAGE5")
                ApplyStage5Upgrade();
            else if (cmd == "VALIDATE_STAGE5")
                StartStage5Validation();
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
            if (now - _phaseStart < 2.8d) return;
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

    public static void ApplyStage5Upgrade()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before applying Stage 5 upgrade.");

        Directory.CreateDirectory(MeshDir);
        Directory.CreateDirectory(MatDir);

        // 1. Configure compressed Quest 2 texture importers
        ConfigureTexture($"{TreeTexRoot}/pine_bark_Diffuse_1k.jpg", false, 1024, false);
        ConfigureTexture($"{TreeTexRoot}/pine_bark_nor_gl_1k.jpg", true, 1024, false);
        ConfigureTexture($"{TreeTexRoot}/pine_bough_atlas_512.png", false, 512, true);
        ConfigureTexture($"{TreeTexRoot}/fir_bough_atlas_512.png", false, 512, true);
        ConfigureTexture($"{TreeTexRoot}/shrub_bush_atlas_512.png", false, 512, true);

        // 2. Build Materials
        Material barkMat = CreateOrUpdateBarkMaterial();
        Material pineFoliageMat = CreateOrUpdateFoliageMaterial(PineFoliageMatPath, "pine_bough_atlas_512.png",
            new Color(0.64f, 0.80f, 0.56f, 1f), new Color(0.95f, 1.03f, 0.78f, 1f), 1.05f, 0.032f);
        Material firFoliageMat = CreateOrUpdateFoliageMaterial(FirFoliageMatPath, "fir_bough_atlas_512.png",
            new Color(0.55f, 0.73f, 0.54f, 1f), new Color(0.86f, 0.96f, 0.72f, 1f), 1.15f, 0.035f);
        Material shrubMat = CreateOrUpdateFoliageMaterial(ShrubBushMatPath, "shrub_bush_atlas_512.png",
            new Color(0.64f, 0.82f, 0.50f, 1f), new Color(0.96f, 1.03f, 0.72f, 1f), 1.35f, 0.045f);

        // 3. Build 3 distinct conifer species/archetype variants, each with 3 LODs (Trunk + Foliage)
        Mesh[][] trunkLods = new Mesh[3][];
        Mesh[][] foliageLods = new Mesh[3][];
        for (int v = 0; v < 3; v++)
        {
            trunkLods[v] = new Mesh[3];
            foliageLods[v] = new Mesh[3];
            for (int l = 0; l < 3; l++)
            {
                trunkLods[v][l] = BuildTreeTrunkLod($"{MeshDir}/GodHandTree_V{v}_Trunk_LOD{l}.asset", v, l);
                foliageLods[v][l] = BuildTreeFoliageLod($"{MeshDir}/GodHandTree_V{v}_Foliage_LOD{l}.asset", v, l);
            }
        }

        // 4. Compute forest understory shrub & young sapling positions anchored cleanly onto Stage 2 terrain
        List<Vector3> groveCenters = new List<Vector3>();
        MeshCollider refTerrainCol = null;
        string origScene = SceneManager.GetActiveScene().path;
        {
            Scene cl2 = EditorSceneManager.OpenScene(CreationScenes[1], OpenSceneMode.Single);
            refTerrainCol = GameObject.Find("Wide Rolling Green Terrain")?.GetComponent<MeshCollider>();
            GameObject l2Landscape = GameObject.Find("Open Creation Landscape");
            if (l2Landscape != null)
            {
                for (int i = 0; i < l2Landscape.transform.childCount; i++)
                {
                    Transform ch = l2Landscape.transform.GetChild(i);
                    if (ch.name.StartsWith("Meadow Grove Pine "))
                        groveCenters.Add(ch.position);
                }
            }
        }
        Mesh shrubsCombined = BuildForestShrubsMesh(refTerrainCol, groveCenters);
        Mesh saplingsCombined = BuildForestSaplingsMesh(refTerrainCol, groveCenters);

        // 5. Upgrade all 60 Meadow Grove Pine objects + add Forest Understory across CreationLevel1..4
        foreach (string scenePath in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject landscape = GameObject.Find("Open Creation Landscape");
            MeshCollider terrainCol = GameObject.Find("Wide Rolling Green Terrain")?.GetComponent<MeshCollider>();
            if (landscape == null || terrainCol == null)
                throw new InvalidOperationException("Missing landscape or terrain collider in " + scenePath);

            List<Transform> pines = new List<Transform>();
            for (int i = 0; i < landscape.transform.childCount; i++)
            {
                Transform c = landscape.transform.GetChild(i);
                if (c.name.StartsWith("Meadow Grove Pine ", StringComparison.Ordinal))
                    pines.Add(c);
            }

            UnityEngine.Random.State prevRand = UnityEngine.Random.state;
            UnityEngine.Random.InitState(5051);
            try
            {
                for (int i = 0; i < pines.Count; i++)
                {
                    Transform tree = pines[i];
                    int variant = i % 3; // alternates tall alpine pine, broad fir, wind-shaped meadow conifer
                    Material foliageMat = (variant == 1) ? firFoliageMat : pineFoliageMat;

                    // Preserve exact grove footprint while introducing natural organic jitter, yaw, lean, and proportions
                    Vector3 pos = tree.position;
                    float jx = UnityEngine.Random.Range(-0.55f, 0.55f);
                    float jz = UnityEngine.Random.Range(-0.55f, 0.55f);
                    if (Mathf.Abs(pos.x + jx) > 21f && DistanceToRiverSq(pos.x + jx, pos.z + jz) > 9.2f * 9.2f)
                    {
                        pos.x += jx;
                        pos.z += jz;
                    }
                    if (terrainCol.Raycast(new Ray(new Vector3(pos.x, terrainCol.bounds.max.y + 40f, pos.z), Vector3.down), out RaycastHit hit, terrainCol.bounds.size.y + 80f))
                        pos.y = hit.point.y;
                    tree.position = pos;

                    float baseScale = Mathf.Clamp(tree.localScale.x, 0.72f, 1.35f);
                    float xzScale = baseScale * UnityEngine.Random.Range(0.90f, 1.18f);
                    float yScale = baseScale * UnityEngine.Random.Range(0.88f, 1.32f);
                    tree.localScale = new Vector3(xzScale, yScale, xzScale);
                    tree.localRotation = Quaternion.Euler(
                        UnityEngine.Random.Range(-2.5f, 2.5f),
                        UnityEngine.Random.Range(0f, 360f),
                        UnityEngine.Random.Range(-2.5f, 2.5f));

                    // Clear old primitive cylinder/cone children
                    for (int c = tree.childCount - 1; c >= 0; c--)
                        UnityEngine.Object.DestroyImmediate(tree.GetChild(c).gameObject);

                    // Create "Pine Trunk" on root (keeps CreationLevel2TreeGrounding compatible!) + LODGroup
                    Renderer[] lod0Rens = new Renderer[2];
                    Renderer[] lod1Rens = new Renderer[2];
                    Renderer[] lod2Rens = new Renderer[2];

                    lod0Rens[0] = CreateTreePart(tree, "Pine Trunk", trunkLods[variant][0], barkMat, true);
                    lod0Rens[1] = CreateTreePart(tree, "Pine Canopy LOD0", foliageLods[variant][0], foliageMat, true);
                    lod1Rens[0] = CreateTreePart(tree, "Pine Trunk LOD1", trunkLods[variant][1], barkMat, true);
                    lod1Rens[1] = CreateTreePart(tree, "Pine Canopy LOD1", foliageLods[variant][1], foliageMat, false);
                    lod2Rens[0] = CreateTreePart(tree, "Pine Trunk LOD2", trunkLods[variant][2], barkMat, false);
                    lod2Rens[1] = CreateTreePart(tree, "Pine Canopy LOD2", foliageLods[variant][2], foliageMat, false);

                    // Subtle capsule trunk collider (root level -> never blocks canopy air space!)
                    Collider existingCol = tree.GetComponent<Collider>();
                    if (existingCol != null && !(existingCol is CapsuleCollider))
                        UnityEngine.Object.DestroyImmediate(existingCol);
                    CapsuleCollider cap = tree.GetComponent<CapsuleCollider>();
                    if (cap == null)
                        cap = tree.gameObject.AddComponent<CapsuleCollider>();
                    cap.center = new Vector3(0f, 1.6f, 0f);
                    cap.radius = 0.24f;
                    cap.height = 3.2f;

                    LODGroup lg = tree.GetComponent<LODGroup>();
                    if (lg == null)
                        lg = tree.gameObject.AddComponent<LODGroup>();
                    lg.SetLODs(new[]
                    {
                        new LOD(0.28f, lod0Rens),
                        new LOD(0.10f, lod1Rens),
                        new LOD(0.01f, lod2Rens)
                    });
                    lg.RecalculateBounds();
                    EditorUtility.SetDirty(tree.gameObject);
                }
            }
            finally { UnityEngine.Random.state = prevRand; }

            // Upsert Forest Understory Vegetation sibling under Open Creation Landscape
            Transform understory = landscape.transform.Find("Forest Understory Vegetation");
            if (understory == null)
            {
                GameObject ug = new GameObject("Forest Understory Vegetation");
                understory = ug.transform;
                understory.SetParent(landscape.transform, false);
            }
            UpsertVisualChild(understory, "Forest Shrubs & Undergrowth", shrubsCombined, shrubMat, false);
            UpsertVisualChild(understory, "Forest Margin Saplings", saplingsCombined, pineFoliageMat, true);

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

        Debug.Log("[Stage5] Upgraded 60 Meadow Grove Pines to 3-LOD realistic pine/fir trees + forest understory across CreationLevel1-4.");
    }

    private static Renderer CreateTreePart(Transform parent, string name, Mesh mesh, Material mat, bool castShadows)
    {
        GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
        return mr;
    }

    private static void UpsertVisualChild(Transform parent, string name, Mesh mesh, Material mat, bool castShadows)
    {
        Transform t = parent.Find(name);
        if (t == null)
        {
            GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            t = go.transform;
            t.SetParent(parent, false);
        }
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
        t.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = t.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
    }

    private static Mesh BuildTreeTrunkLod(string path, int variant, int lod)
    {
        // Sculpted curved conifer trunk with root buttress flare (-0.12m skirt -> 4.3-5.2m height) + upper limb stubs
        float treeH = variant == 0 ? 5.1f : (variant == 1 ? 4.5f : 4.2f);
        float baseRad = variant == 0 ? 0.24f : (variant == 1 ? 0.27f : 0.23f);
        float leanX = variant == 2 ? 0.26f : (variant == 0 ? 0.08f : -0.10f);
        float leanZ = variant == 1 ? 0.12f : -0.07f;

        int rings = lod == 0 ? 7 : (lod == 1 ? 5 : 3);
        int sides = lod == 0 ? 8 : (lod == 1 ? 6 : 4);

        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        for (int r = 0; r <= rings; r++)
        {
            float t = r / (float)rings;
            float y = Mathf.Lerp(-0.12f, treeH * 0.90f, t);
            float flare = t < 0.14f ? Mathf.Lerp(1.45f, 1.0f, t / 0.14f) : 1.0f;
            float rad = baseRad * Mathf.Pow(1f - t * 0.90f, 1.05f) * flare;
            Vector3 center = new Vector3(Mathf.Sin(t * Mathf.PI * 0.7f) * leanX, y, Mathf.Sin(t * Mathf.PI * 0.9f) * leanZ);

            for (int s = 0; s <= sides; s++)
            {
                float ang = (s / (float)sides) * Mathf.PI * 2f;
                float rootFlute = (t < 0.18f) ? 1f + 0.18f * Mathf.Cos(ang * 4f) * (1f - t / 0.18f) : 1f;
                Vector3 pos = center + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (rad * rootFlute);
                verts.Add(pos);
                uvs.Add(new Vector2(s / (float)sides, t * 4.5f));
            }
        }

        int rowStride = sides + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = r * rowStride + s;
                int b = a + 1;
                int c = a + rowStride;
                int d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }

        // Add subtle exposed lower dead branch stubs on LOD0 for close-up realism
        if (lod == 0)
        {
            for (int k = 0; k < 4; k++)
            {
                float hFrac = 0.24f + k * 0.13f;
                float ang = k * 2.25f + variant;
                Vector3 dir = new Vector3(Mathf.Cos(ang), -0.18f, Mathf.Sin(ang)).normalized;
                Vector3 root = new Vector3(Mathf.Sin(hFrac * Mathf.PI * 0.7f) * leanX, hFrac * treeH * 0.85f, Mathf.Sin(hFrac * Mathf.PI * 0.9f) * leanZ);
                AddLimbStub(verts, uvs, tris, root, dir, 0.55f - k * 0.06f, 0.045f);
            }
        }

        Mesh mesh = LoadOrCreateMesh(path, $"Tree_V{variant}_Trunk_LOD{lod}");
        mesh.Clear();
        mesh.vertices = verts.ToArray();
        mesh.uv = uvs.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static void AddLimbStub(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 start, Vector3 dir, float len, float r0)
    {
        Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        Vector3 up = Vector3.Cross(side, dir).normalized;

        int vb = verts.Count;
        Vector3 end = start + dir * len;
        for (int s = 0; s <= 4; s++)
        {
            float a = (s / 4f) * Mathf.PI * 2f;
            Vector3 ringDir = side * Mathf.Cos(a) + up * Mathf.Sin(a);
            verts.Add(start + ringDir * r0);
            uvs.Add(new Vector2(s / 4f, 0f));
            verts.Add(end + ringDir * (r0 * 0.25f));
            uvs.Add(new Vector2(s / 4f, 1f));
        }
        for (int s = 0; s < 4; s++)
        {
            int i0 = vb + s * 2;
            tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
            tris.Add(i0 + 2); tris.Add(i0 + 1); tris.Add(i0 + 3);
        }
    }

    private static Mesh BuildTreeFoliageLod(string path, int variant, int lod)
    {
        // Multi-tier spiraling radiating arched pine/fir bough cards:
        // Branch cards map UV.x = 0 (attached into trunk) -> UV.x = 1 (outer drooping bough tip)
        // matching pine_bough_atlas_512 & fir_bough_atlas_512 stem orientation!
        float treeH = variant == 0 ? 5.2f : (variant == 1 ? 4.6f : 4.3f);
        float maxRadius = variant == 0 ? 1.55f : (variant == 1 ? 1.85f : 1.65f);
        float leanX = variant == 2 ? 0.26f : (variant == 0 ? 0.08f : -0.10f);
        float leanZ = variant == 1 ? 0.12f : -0.07f;

        List<Vector3> verts = new List<Vector3>();
        List<Vector3> norms = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<Color> cols = new List<Color>();
        List<int> tris = new List<int>();

        if (lod <= 1)
        {
            int tiers = lod == 0 ? 6 : 4;
            int boughsPerTierBase = lod == 0 ? 6 : 4;

            for (int ti = 0; ti < tiers; ti++)
            {
                float ht = ti / (float)(tiers - 1);
                float yBase = Mathf.Lerp(treeH * 0.26f, treeH * 0.88f, ht);
                float tierRadius = maxRadius * Mathf.Lerp(1.0f, 0.34f, Mathf.Pow(ht, 0.85f));
                int count = Mathf.Max(3, Mathf.RoundToInt(Mathf.Lerp(boughsPerTierBase, 3, ht)));
                float phaseOffset = ti * 0.82f + variant * 1.3f;

                Vector3 trunkCenter = new Vector3(Mathf.Sin(ht * Mathf.PI * 0.7f) * leanX, yBase, Mathf.Sin(ht * Mathf.PI * 0.9f) * leanZ);

                for (int b = 0; b < count; b++)
                {
                    float ang = phaseOffset + (b / (float)count) * Mathf.PI * 2f + ((b % 2 == 0) ? 0.12f : -0.10f);
                    float len = tierRadius * (0.86f + 0.24f * Mathf.Sin(b * 2.1f + ti));
                    float halfWidth = len * (lod == 0 ? 0.48f : 0.56f);
                    float droop = Mathf.Lerp(-0.34f, 0.14f, ht);
                    float rollTilt = (b % 2 == 0 ? 16f : -16f) * Mathf.Deg2Rad;
                    AddBoughCard(verts, norms, uvs, cols, tris, trunkCenter, ang, len, halfWidth, droop, rollTilt);
                }
            }

            // Crown leader tuft at top apex
            Vector3 crownBase = new Vector3(leanX * 0.45f, treeH * 0.86f, leanZ * 0.45f);
            for (int k = 0; k < 2; k++)
            {
                AddCrownLeaderCard(verts, norms, uvs, cols, tris, crownBase, k * 90f * Mathf.Deg2Rad + variant, maxRadius * 0.35f, treeH * 0.22f);
            }
        }
        else
        {
            // LOD2: Crisp 3 intersecting vertical silhouette cards for distant forests (only 12 tris!)
            Vector3 basePos = new Vector3(leanX * 0.3f, treeH * 0.24f, leanZ * 0.3f);
            for (int k = 0; k < 3; k++)
            {
                AddCrownLeaderCard(verts, norms, uvs, cols, tris, basePos, k * 60f * Mathf.Deg2Rad, maxRadius * 0.95f, treeH * 0.78f);
            }
        }

        Mesh mesh = LoadOrCreateMesh(path, $"Tree_V{variant}_Foliage_LOD{lod}");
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

    private static void AddBoughCard(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> cols, List<int> tris,
        Vector3 origin, float yawRad, float length, float halfWidth, float droopY, float rollRad)
    {
        // 2-segment arched V-folded bough card attached at origin (U=0) extending radially to tip (U=1)
        Vector3 outDir = new Vector3(Mathf.Cos(yawRad), 0f, Mathf.Sin(yawRad));
        Vector3 sideDir = Vector3.Cross(Vector3.up, outDir).normalized;
        Vector3 tiltedSide = sideDir * Mathf.Cos(rollRad) + Vector3.up * Mathf.Sin(rollRad);

        Vector3 mid = origin + outDir * (length * 0.52f) + Vector3.up * (droopY * 0.32f + 0.08f);
        Vector3 tip = origin + outDir * length + Vector3.up * droopY;

        int vb = verts.Count;
        // 6 vertices: 2 at trunk (0,1), 2 at mid arch (2,3), 2 at tip (4,5)
        verts.Add(origin - tiltedSide * (halfWidth * 0.55f));
        verts.Add(origin + tiltedSide * (halfWidth * 0.55f));
        verts.Add(mid - tiltedSide * halfWidth - Vector3.up * 0.06f);
        verts.Add(mid + tiltedSide * halfWidth - Vector3.up * 0.06f);
        verts.Add(tip - tiltedSide * (halfWidth * 0.65f) - Vector3.up * 0.14f);
        verts.Add(tip + tiltedSide * (halfWidth * 0.65f) - Vector3.up * 0.14f);

        Vector3 n = Vector3.Normalize(Vector3.up * 0.85f + outDir * 0.15f);
        for (int k = 0; k < 6; k++) norms.Add(n);

        // U goes 0 (trunk attach) -> 1 (branch tip); V spans across bough width
        uvs.Add(new Vector2(0.02f, 0.12f));
        uvs.Add(new Vector2(0.02f, 0.88f));
        uvs.Add(new Vector2(0.50f, 0.05f));
        uvs.Add(new Vector2(0.50f, 0.95f));
        uvs.Add(new Vector2(0.98f, 0.12f));
        uvs.Add(new Vector2(0.98f, 0.88f));

        // color.r drives wind sway + root AO (0 shaded inside trunk -> 1 sunlit at tips)
        cols.Add(new Color(0.05f, 0f, 0f, 1f));
        cols.Add(new Color(0.05f, 0f, 0f, 1f));
        cols.Add(new Color(0.55f, 0f, 0f, 1f));
        cols.Add(new Color(0.55f, 0f, 0f, 1f));
        cols.Add(new Color(1.00f, 0f, 0f, 1f));
        cols.Add(new Color(1.00f, 0f, 0f, 1f));

        tris.Add(vb + 0); tris.Add(vb + 2); tris.Add(vb + 1);
        tris.Add(vb + 1); tris.Add(vb + 2); tris.Add(vb + 3);
        tris.Add(vb + 2); tris.Add(vb + 4); tris.Add(vb + 3);
        tris.Add(vb + 3); tris.Add(vb + 4); tris.Add(vb + 5);
    }

    private static void AddCrownLeaderCard(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> cols, List<int> tris,
        Vector3 basePos, float yawRad, float halfW, float height)
    {
        Vector3 right = new Vector3(Mathf.Cos(yawRad), 0f, Mathf.Sin(yawRad));
        Vector3 n = Vector3.Normalize(Vector3.up * 0.7f + new Vector3(-right.z, 0f, right.x) * 0.3f);
        int vb = verts.Count;

        verts.Add(basePos - right * halfW);
        verts.Add(basePos + right * halfW);
        verts.Add(basePos + Vector3.up * height - right * (halfW * 0.55f));
        verts.Add(basePos + Vector3.up * height + right * (halfW * 0.55f));
        for (int k = 0; k < 4; k++) norms.Add(n);

        // Rotate UV so U=0 sits at base & U=1 sits at pointed crown top
        uvs.Add(new Vector2(0.02f, 0.08f));
        uvs.Add(new Vector2(0.02f, 0.92f));
        uvs.Add(new Vector2(0.98f, 0.22f));
        uvs.Add(new Vector2(0.98f, 0.78f));

        cols.Add(new Color(0.15f, 0f, 0f, 1f));
        cols.Add(new Color(0.15f, 0f, 0f, 1f));
        cols.Add(new Color(1.00f, 0f, 0f, 1f));
        cols.Add(new Color(1.00f, 0f, 0f, 1f));

        tris.Add(vb + 0); tris.Add(vb + 2); tris.Add(vb + 1);
        tris.Add(vb + 1); tris.Add(vb + 2); tris.Add(vb + 3);
    }

    private static Mesh BuildForestShrubsMesh(MeshCollider terrainCol, List<Vector3> pinePositions)
    {
        var combine = new List<CombineInstance>();
        Mesh shrubTemplate = BuildShrubClumpTemplate();
        UnityEngine.Random.State prev = UnityEngine.Random.state;
        UnityEngine.Random.InitState(5111);
        try
        {
            int targetShrubs = 110;
            int placed = 0;
            // Cluster bushes naturally around grove edges, mountain foothills, and forest-meadow transitions
            for (int attempt = 0; attempt < 900 && placed < targetShrubs; attempt++)
            {
                Vector3 anchor = pinePositions.Count > 0 && attempt % 3 != 0
                    ? pinePositions[attempt % pinePositions.Count]
                    : new Vector3(UnityEngine.Random.Range(-65f, 65f), 0f, UnityEngine.Random.Range(-24f, 98f));

                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float dist = attempt % 3 != 0 ? UnityEngine.Random.Range(2.0f, 7.2f) : 0f;
                float x = anchor.x + Mathf.Cos(ang) * dist;
                float z = anchor.z + Mathf.Sin(ang) * dist;

                if (IsExcludedForestUnderstory(x, z))
                    continue;

                if (terrainCol != null && terrainCol.Raycast(new Ray(new Vector3(x, terrainCol.bounds.max.y + 40f, z), Vector3.down), out RaycastHit hit, terrainCol.bounds.size.y + 80f))
                {
                    if (hit.normal.y < 0.88f) continue;
                    float s = UnityEngine.Random.Range(0.65f, 1.35f);
                    Quaternion rot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                    combine.Add(new CombineInstance { mesh = shrubTemplate, transform = Matrix4x4.TRS(hit.point - Vector3.up * 0.03f, rot, new Vector3(s, s * UnityEngine.Random.Range(0.75f, 1.15f), s)) });
                    placed++;
                }
            }
        }
        finally { UnityEngine.Random.state = prev; }

        Mesh final = CombineIntoAsset(ShrubMeshPath, "GodHand Forest Shrubs Combined", combine);
        UnityEngine.Object.DestroyImmediate(shrubTemplate);
        return final;
    }

    private static Mesh BuildForestSaplingsMesh(MeshCollider terrainCol, List<Vector3> pinePositions)
    {
        // Small evergreen saplings (0.9-2.0m) ringing grove edges to soften forest-to-grassland transition
        var combine = new List<CombineInstance>();
        Mesh saplingTemplate = BuildTreeFoliageLod($"{MeshDir}/_TempSaplingRef.asset", 0, 1);
        UnityEngine.Random.State prev = UnityEngine.Random.state;
        UnityEngine.Random.InitState(5222);
        try
        {
            int targetSaplings = 44;
            int placed = 0;
            for (int attempt = 0; attempt < 400 && placed < targetSaplings && pinePositions.Count > 0; attempt++)
            {
                Vector3 anchor = pinePositions[attempt % pinePositions.Count];
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float dist = UnityEngine.Random.Range(3.2f, 8.5f);
                float x = anchor.x + Mathf.Cos(ang) * dist;
                float z = anchor.z + Mathf.Sin(ang) * dist;

                if (IsExcludedForestUnderstory(x, z))
                    continue;

                if (terrainCol != null && terrainCol.Raycast(new Ray(new Vector3(x, terrainCol.bounds.max.y + 40f, z), Vector3.down), out RaycastHit hit, terrainCol.bounds.size.y + 80f))
                {
                    if (hit.normal.y < 0.90f) continue;
                    float s = UnityEngine.Random.Range(0.24f, 0.44f);
                    Quaternion rot = Quaternion.Euler(UnityEngine.Random.Range(-3f, 3f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-3f, 3f));
                    combine.Add(new CombineInstance { mesh = saplingTemplate, transform = Matrix4x4.TRS(hit.point - Vector3.up * 0.20f, rot, new Vector3(s, s * UnityEngine.Random.Range(0.9f, 1.25f), s)) });
                    placed++;
                }
            }
        }
        finally { UnityEngine.Random.state = prev; }

        Mesh final = CombineIntoAsset(SaplingMeshPath, "GodHand Forest Saplings Combined", combine);
        AssetDatabase.DeleteAsset($"{MeshDir}/_TempSaplingRef.asset");
        return final;
    }

    private static Mesh BuildShrubClumpTemplate()
    {
        // 5 radiating arched leafy bush cards (20 tris per shrub clump), U=0 at ground root -> U=1 outward
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var cols = new List<Color>();
        var tris = new List<int>();

        for (int b = 0; b < 5; b++)
        {
            float ang = b * 72f * Mathf.Deg2Rad;
            AddBoughCard(verts, norms, uvs, cols, tris, new Vector3(0f, 0.08f, 0f), ang, 0.85f, 0.42f, 0.45f, (b % 2 == 0 ? 22f : -22f) * Mathf.Deg2Rad);
        }

        Mesh m = new Mesh();
        m.vertices = verts.ToArray();
        m.normals = norms.ToArray();
        m.uv = uvs.ToArray();
        m.colors = cols.ToArray();
        m.triangles = tris.ToArray();
        m.RecalculateBounds();
        return m;
    }

    private static bool IsExcludedForestUnderstory(float x, float z)
    {
        if (Mathf.Abs(x) < 18f && z > -22f && z < 32f) return true; // Keep central creation clearing & zones open
        float dxP = x - 25.5f, dzP = z - 16f;
        if (dxP * dxP + dzP * dzP < 8.5f * 8.5f) return true; // Keep pond & rim clear
        if (DistanceToRiverSq(x, z) < 6.0f * 6.0f) return true; // Keep river & immediate shore clear
        if (Mathf.Abs(x) > 71f || z < -31f || z > 101f) return true;
        return false;
    }

    private static Material CreateOrUpdateBarkMaterial()
    {
        Material mat = LoadOrCreateMaterial(BarkMatPath, Shader.Find("Universal Render Pipeline/Lit"));
        mat.enableInstancing = true;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TreeTexRoot}/pine_bark_Diffuse_1k.jpg"));
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TreeTexRoot}/pine_bark_nor_gl_1k.jpg"));
        mat.SetColor("_BaseColor", new Color(0.88f, 0.84f, 0.80f, 1f));
        mat.SetFloat("_BumpScale", 1.15f);
        mat.SetFloat("_Smoothness", 0.08f);
        mat.SetFloat("_Metallic", 0f);
        mat.EnableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateFoliageMaterial(string path, string texFile, Color baseCol, Color tipCol, float windSpeed, float windAmp)
    {
        Material mat = LoadOrCreateMaterial(path, Shader.Find("GodHand/GrassFoliageURP"));
        mat.enableInstancing = true;
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TreeTexRoot}/{texFile}"));
        mat.SetFloat("_Cutoff", 0.34f);
        mat.SetColor("_BaseColor", baseCol);
        mat.SetColor("_TipColor", tipCol);
        mat.SetFloat("_RootAO", 0.48f);
        mat.SetFloat("_WindSpeed", windSpeed);
        mat.SetFloat("_WindAmplitude", windAmp);
        mat.SetFloat("_Translucency", 0.28f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureTexture(string path, bool isNormal, int maxSize, bool clamp)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) throw new FileNotFoundException("Missing texture: " + path);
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

    private static Mesh CombineIntoAsset(string path, string name, List<CombineInstance> instances)
    {
        Mesh combined = LoadOrCreateMesh(path, name);
        combined.Clear();
        combined.indexFormat = instances.Sum(c => c.mesh.vertexCount) > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        combined.CombineMeshes(instances.ToArray(), true, true, false);
        combined.RecalculateBounds();
        EditorUtility.SetDirty(combined);
        return combined;
    }

    private static Mesh LoadOrCreateMesh(string path, string meshName)
    {
        Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (m != null) return m;
        m = new Mesh { name = meshName, indexFormat = IndexFormat.UInt16 };
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Material LoadOrCreateMaterial(string path, Shader shader)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(m, path);
        }
        else m.shader = shader;
        return m;
    }

    private static void StartStage5Validation()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Already in Play Mode.");

        bool prevL2 = EditorPrefs.GetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, false);
        EditorPrefs.SetBool(PrevL2TestModeKey, prevL2);
        EditorPrefs.SetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, true);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== GOD HAND 2.0 STAGE 5 VALIDATION REPORT ===");
        sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

        string orig = SceneManager.GetActiveScene().path;
        foreach (string p in CreationScenes)
        {
            Scene s = EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
            GameObject landscape = GameObject.Find("Open Creation Landscape");
            int treeCount = 0, lodCount = 0, trunkColCount = 0;
            if (landscape != null)
            {
                for (int i = 0; i < landscape.transform.childCount; i++)
                {
                    Transform c = landscape.transform.GetChild(i);
                    if (!c.name.StartsWith("Meadow Grove Pine ")) continue;
                    treeCount++;
                    if (c.GetComponent<LODGroup>() != null) lodCount++;
                    if (c.GetComponent<CapsuleCollider>() != null) trunkColCount++;
                }
            }
            bool understoryOk = landscape != null && landscape.transform.Find("Forest Understory Vegetation") != null;
            string terrainShader = GameObject.Find("Wide Rolling Green Terrain")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "missing";
            string riverShader = GameObject.Find("Winding River Through the Meadow")?.GetComponent<Renderer>()?.sharedMaterial?.shader?.name ?? "missing";
            string mtnShader = landscape?.transform.Find("Distant Alpine Peak")?.GetComponentInChildren<Renderer>()?.sharedMaterial?.shader?.name ?? "missing";
            sb.AppendLine($"[{s.name}] Pines={treeCount} LODGroups={lodCount} CapsuleCols={trunkColCount} Understory={understoryOk} | Terrain={terrainShader} River={riverShader} Mountain={mtnShader}");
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
            _phaseStart = EditorApplication.timeSinceStartup;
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

        CreationLevel1Controller l1 = UnityEngine.Object.FindFirstObjectByType<CreationLevel1Controller>();
        CreationLevel1WorldBuilder wb = UnityEngine.Object.FindFirstObjectByType<CreationLevel1WorldBuilder>();
        GameObject hands = GameObject.Find("GOD HAND Paired Hand Mesh");
        var socks = UnityEngine.Object.FindObjectsByType<CreationLevel1Socket>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var forestSock = socks.FirstOrDefault(s => s.RequiredPiece == CreationPieceKind.Forest);
        _playReport.AppendLine($"CL1Controller={(l1 != null)} | WorldBuilderConfigured={(wb != null && wb.IsConfigured)} | ForestSocket={(forestSock != null)} | PairedHands={(hands != null && hands.activeInHierarchy)}");
    }

    private static void CaptureLevel2InitialPositions()
    {
        _l2InitialPositions.Clear();
        foreach (var life in UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            _l2InitialPositions[life.GetInstanceID()] = life.transform.position;
    }

    private static void RecordCreationLevel2Checks()
    {
        var lives = UnityEngine.Object.FindObjectsByType<CreationLevel2CreatureLife>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int fishCount = 0, fishMoved = 0, landCount = 0, landMoved = 0, insideTrunk = 0;

        GameObject landscape = GameObject.Find("Open Creation Landscape");
        List<CapsuleCollider> trunkCols = new List<CapsuleCollider>();
        if (landscape != null)
        {
            for (int i = 0; i < landscape.transform.childCount; i++)
            {
                Transform c = landscape.transform.GetChild(i);
                if (!c.name.StartsWith("Meadow Grove Pine ")) continue;
                var cc = c.GetComponent<CapsuleCollider>();
                if (cc != null) trunkCols.Add(cc);
            }
        }

        foreach (var life in lives)
        {
            bool moved = _l2InitialPositions.TryGetValue(life.GetInstanceID(), out Vector3 p0) && Vector3.Distance(p0, life.transform.position) > 0.05f;
            if (life.name.Contains("Fish"))
            {
                fishCount++;
                if (moved) fishMoved++;
            }
            else
            {
                landCount++;
                if (moved) landMoved++;
                if (!life.name.Contains("Bird"))
                {
                    foreach (CapsuleCollider cc in trunkCols)
                    {
                        float d = Vector2.Distance(new Vector2(life.transform.position.x, life.transform.position.z), new Vector2(cc.transform.position.x, cc.transform.position.z));
                        if (d < 0.20f) insideTrunk++;
                    }
                }
            }
        }

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        bool meadowWalkable = NavMesh.SamplePosition(new Vector3(40f, 0f, 42f), out _, 4f, NavMesh.AllAreas);
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel2 (Forests, Tree Collisions & NavMesh) ===");
        _playReport.AppendLine($"FishMoved={fishMoved}/{fishCount} | LandAndBirdMoved={landMoved}/{landCount} | LandCreaturesInsideTrunk={insideTrunk} | TrunkColliders={trunkCols.Count}");
        _playReport.AppendLine($"RuntimeNavMeshVerts={tri.vertices.Length} | EastMeadowWalkable={meadowWalkable}");
    }

    private static void RecordCreationLevel3Checks()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel3Controller>();
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel3 ===");
        _playReport.AppendLine($"CL3Controller={(ctrl != null ? "OK" : "MISSING")} | Zones={UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}");
    }

    private static void FinalizeCreationLevel4AndExit()
    {
        var ctrl = UnityEngine.Object.FindFirstObjectByType<CreationLevel4Controller>();
        _playReport.AppendLine();
        _playReport.AppendLine("=== PLAY MODE: CreationLevel4 ===");
        _playReport.AppendLine($"CL4Controller={(ctrl != null ? "OK" : "MISSING")} | Zones={UnityEngine.Object.FindObjectsByType<CreationObjectPlacementSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}");
        _playReport.AppendLine($"TotalRuntimeErrorsOrExceptions: {_errorCount}");
        if (_errorLog.Length > 0)
            _playReport.AppendLine(_errorLog.ToString());

        StringBuilder full = new StringBuilder();
        full.Append(_editSummary);
        full.Append(_playReport.ToString());
        File.WriteAllText(ReportFilePath, full.ToString(), Encoding.UTF8);
        Debug.Log($"[Stage5] Validation complete -> {ReportFilePath} | Errors={_errorCount}");

        EditorApplication.isPlaying = false;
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
