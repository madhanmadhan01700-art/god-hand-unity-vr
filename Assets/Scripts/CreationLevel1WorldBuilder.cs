using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable]
public sealed class CreationLevel1WorldState
{
    public int formatVersion = 1;
    public string sourceScene = "CreationLevel1";
    public List<CreationLevel1WorldElementState> elements = new List<CreationLevel1WorldElementState>();
}

[Serializable]
public sealed class CreationLevel1WorldElementState
{
    public string objectId;
    public CreationPieceKind kind;
    public Vector3 localPosition;
    public Quaternion localRotation;
    public Vector3 localScale = Vector3.one;
    public int randomSeed;
}

/// <summary>
/// Creates the world element represented by each successfully placed Creation Level 1 seed.
/// Its JSON state contains stable IDs, placement transforms, and deterministic generation seeds
/// so another scene can reconstruct the same created world later.
/// </summary>
[DisallowMultipleComponent]
public sealed class CreationLevel1WorldBuilder : MonoBehaviour
{
    private const string GeneratedRootName = "Generated Creation Elements";
    private const int WorldStateVersion = 1;

    [Header("Existing GOD HAND low-poly assets")]
    [SerializeField] private Mesh lowPolyCone;
    [SerializeField] private Material mountainMaterial;
    [SerializeField] private Material snowMaterial;
    [SerializeField] private Material waterMaterial;
    [SerializeField] private Material barkMaterial;
    [SerializeField] private Material pineMaterial;
    [SerializeField] private Material pineLightMaterial;

    private readonly Dictionary<CreationPieceKind, GameObject> _generatedElements =
        new Dictionary<CreationPieceKind, GameObject>();
    private readonly Dictionary<CreationPieceKind, CreationLevel1WorldElementState> _elementStates =
        new Dictionary<CreationPieceKind, CreationLevel1WorldElementState>();
    private readonly Dictionary<CreationPieceKind, List<Mesh>> _ownedMeshes =
        new Dictionary<CreationPieceKind, List<Mesh>>();

    private Transform _generatedRoot;

    public bool IsConfigured => lowPolyCone != null && mountainMaterial != null && snowMaterial != null &&
                                waterMaterial != null && barkMaterial != null && pineMaterial != null &&
                                pineLightMaterial != null;

    private void Awake()
    {
        if (!IsConfigured)
            return;

        if (LevelCompletionPopup.IsPendingFreshRepeat("CreationLevel1"))
        {
            ClearGeneratedElements();
            return;
        }

        if (CreationWorldSaveStore.TryLoad(out string savedWorldJson) && !RestoreWorldStateJson(savedWorldJson))
        {
            Debug.LogError("The saved Creation Level 1 world could not be restored. The save was kept for recovery.", this);
        }
    }

    /// <summary>Assigned by the existing editor scene setup using project assets.</summary>
    public void ConfigureAssets(Mesh cone, Material mountain, Material snow, Material water,
        Material bark, Material pine, Material pineLight)
    {
        lowPolyCone = cone;
        mountainMaterial = mountain;
        snowMaterial = snow;
        waterMaterial = water;
        barkMaterial = bark;
        pineMaterial = pine;
        pineLightMaterial = pineLight;
    }

    /// <summary>Called only after the matching socket accepts and locks the correct seed.</summary>
    public bool GeneratePlacedElement(CreationPieceKind kind, Transform matchingSocket)
    {
        if (matchingSocket == null || !IsConfigured)
        {
            Debug.LogError("Creation Level 1 world generation is missing its socket or existing low-poly assets.", this);
            return false;
        }

        if (_generatedElements.ContainsKey(kind))
            return true;

        EnsureGeneratedRoot();
        string objectName = GetGeneratedName(kind);
        Transform existing = _generatedRoot.Find(objectName);
        if (existing != null)
        {
            _generatedElements[kind] = existing.gameObject;
            return true;
        }

        float forwardOffset = GetForwardOffset(kind);
        Vector3 spawnWorldPosition = matchingSocket.position + matchingSocket.forward * forwardOffset;
        CreationLevel1WorldElementState state = new CreationLevel1WorldElementState
        {
            objectId = GetStableId(kind),
            kind = kind,
            localPosition = transform.InverseTransformPoint(spawnWorldPosition),
            localRotation = Quaternion.identity,
            localScale = Vector3.one,
            randomSeed = GetStableSeed(kind)
        };

        GameObject generated = BuildElement(state);
        if (generated == null)
            return false;

        _generatedElements[kind] = generated;
        _elementStates[kind] = CopyState(state);
        SaveCurrentWorldState();
        return true;
    }

    /// <summary>Returns whether a world element of this kind has already been restored or generated.</summary>
    public bool HasGeneratedElement(CreationPieceKind kind)
    {
        return _generatedElements.ContainsKey(kind) || _elementStates.ContainsKey(kind);
    }

    /// <summary>Serializes generated world state without coupling it to a storage backend.</summary>
    public string CaptureWorldStateJson(bool prettyPrint = false)
    {
        CreationLevel1WorldState state = new CreationLevel1WorldState();
        foreach (CreationPieceKind kind in new[] { CreationPieceKind.Mountain, CreationPieceKind.Water, CreationPieceKind.Forest })
        {
            if (_elementStates.TryGetValue(kind, out CreationLevel1WorldElementState element))
                state.elements.Add(CopyState(element));
        }

        return JsonUtility.ToJson(state, prettyPrint);
    }

    private void SaveCurrentWorldState()
    {
        if (!CreationWorldSaveStore.Save(CaptureWorldStateJson()))
        {
            Debug.LogError("Creation Level 1 generated an element, but its world state could not be saved.", this);
        }
    }

    /// <summary>Reconstructs a previously captured Creation Level 1 world state.</summary>
    public bool RestoreWorldStateJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || !IsConfigured)
            return false;

        CreationLevel1WorldState state;
        try
        {
            state = JsonUtility.FromJson<CreationLevel1WorldState>(json);
        }
        catch (Exception exception)
        {
            Debug.LogError("Could not read Creation Level 1 world state: " + exception.Message, this);
            return false;
        }

        if (state == null || state.formatVersion != WorldStateVersion || state.sourceScene != "CreationLevel1" || state.elements == null)
        {
            Debug.LogError("The saved Creation Level 1 world state has an unsupported format or source scene.", this);
            return false;
        }

        HashSet<CreationPieceKind> uniqueKinds = new HashSet<CreationPieceKind>();
        foreach (CreationLevel1WorldElementState element in state.elements)
        {
            if (element == null || !Enum.IsDefined(typeof(CreationPieceKind), element.kind) ||
                !uniqueKinds.Add(element.kind) || string.IsNullOrWhiteSpace(element.objectId))
            {
                Debug.LogError("The saved Creation Level 1 world state contains a duplicate or invalid element.", this);
                return false;
            }
        }

        ClearGeneratedElements();
        foreach (CreationLevel1WorldElementState element in state.elements)
        {
            GameObject generated = BuildElement(element);
            if (generated == null)
            {
                ClearGeneratedElements();
                return false;
            }

            _generatedElements[element.kind] = generated;
            _elementStates[element.kind] = CopyState(element);
        }

        return true;
    }

    private GameObject BuildElement(CreationLevel1WorldElementState state)
    {
        EnsureGeneratedRoot();
        GameObject root = new GameObject(GetGeneratedName(state.kind));
        root.transform.SetParent(_generatedRoot, false);
        root.transform.localPosition = state.localPosition;
        root.transform.localRotation = state.localRotation;
        root.transform.localScale = state.localScale;

        List<Mesh> meshes = new List<Mesh>();
        _ownedMeshes[state.kind] = meshes;

        bool built;
        switch (state.kind)
        {
            case CreationPieceKind.Mountain:
                built = BuildMountainFormation(root.transform, meshes);
                break;
            case CreationPieceKind.Water:
                built = BuildWindingWater(root.transform, meshes);
                break;
            case CreationPieceKind.Forest:
                built = BuildForestGrove(root.transform, state.randomSeed, meshes);
                break;
            default:
                built = false;
                break;
        }

        if (built)
            return root;

        DestroyUnityObject(root);
        ReleaseMeshes(meshes);
        _ownedMeshes.Remove(state.kind);
        return null;
    }

    private bool BuildMountainFormation(Transform parent, List<Mesh> meshes)
    {
        Vector3[] positions =
        {
            new Vector3(-8.5f, 0f, 2f), new Vector3(-4.3f, 0f, 5f), new Vector3(0f, 0f, 1f),
            new Vector3(4.4f, 0f, 4f), new Vector3(8f, 0f, 1.5f)
        };
        Vector3[] scales =
        {
            new Vector3(10f, 12f, 8f), new Vector3(13f, 17f, 10f), new Vector3(11f, 14f, 9f),
            new Vector3(12f, 16f, 9f), new Vector3(9f, 11f, 7f)
        };
        float[] rotations = { -12f, 9f, -4f, 15f, -8f };
        List<CombineInstance> rockParts = new List<CombineInstance>();
        List<CombineInstance> snowParts = new List<CombineInstance>();

        for (int i = 0; i < positions.Length; i++)
        {
            Quaternion rotation = Quaternion.Euler(0f, rotations[i], (i % 2 == 0 ? -1f : 1f) * (2f + i));
            AddCombinedPart(rockParts, lowPolyCone, Matrix4x4.TRS(positions[i], rotation, scales[i]));

            Vector3 capOffset = rotation * Vector3.Scale(scales[i], new Vector3(0f, 0.57f, 0f));
            Vector3 capScale = Vector3.Scale(scales[i], new Vector3(0.55f, 0.42f, 0.55f));
            AddCombinedPart(snowParts, lowPolyCone,
                Matrix4x4.TRS(positions[i] + capOffset, rotation, capScale));
        }

        Mesh rockMesh = CombineMeshes(rockParts, "Created Low-Poly Mountain Formation");
        Mesh snowMesh = CombineMeshes(snowParts, "Created Snow-Capped Mountain Summits");
        if (rockMesh == null || snowMesh == null)
        {
            if (rockMesh != null) meshes.Add(rockMesh);
            if (snowMesh != null) meshes.Add(snowMesh);
            return false;
        }

        meshes.Add(rockMesh);
        meshes.Add(snowMesh);
        GameObject rock = AddMeshObject(parent, "Mountain Formation", rockMesh, mountainMaterial);
        rock.AddComponent<MeshCollider>().sharedMesh = rockMesh;
        AddMeshObject(parent, "Snow-Capped Summits", snowMesh, snowMaterial);
        return true;
    }

    private bool BuildWindingWater(Transform parent, List<Mesh> meshes)
    {
        Mesh waterMesh = BuildRiverMesh();
        if (waterMesh == null)
            return false;

        meshes.Add(waterMesh);
        AddMeshObject(parent, "Winding Created Water Feature", waterMesh, waterMaterial);
        return true;
    }

    private bool BuildForestGrove(Transform parent, int seed, List<Mesh> meshes)
    {
        const int treesPerGrove = 9;
        Vector2[] groveCenters = { new Vector2(-6.5f, 3f), new Vector2(6.5f, 8f) };
        List<CombineInstance> trunks = new List<CombineInstance>();
        List<CombineInstance> darkCanopy = new List<CombineInstance>();
        List<CombineInstance> lightCanopy = new List<CombineInstance>();
        Mesh trunkMesh = BuildTrunkMesh();
        System.Random random = new System.Random(seed);

        for (int grove = 0; grove < groveCenters.Length; grove++)
        {
            for (int i = 0; i < treesPerGrove; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float radius = Mathf.Sqrt((float)random.NextDouble()) * 5f;
                Vector3 position = new Vector3(
                    groveCenters[grove].x + Mathf.Cos(angle) * radius,
                    0f,
                    groveCenters[grove].y + Mathf.Sin(angle) * radius);
                float scale = Mathf.Lerp(0.78f, 1.28f, (float)random.NextDouble());
                float height = Mathf.Lerp(2.2f, 3.1f, (float)random.NextDouble());
                Quaternion rotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
                Matrix4x4 treeTransform = Matrix4x4.TRS(position, rotation, Vector3.one * scale);

                AddCombinedPart(trunks, trunkMesh,
                    treeTransform * Matrix4x4.TRS(new Vector3(0f, 0.72f, 0f), Quaternion.identity,
                        new Vector3(0.28f, 0.72f, 0.28f)));
                AddCombinedPart(darkCanopy, lowPolyCone,
                    treeTransform * Matrix4x4.TRS(new Vector3(0f, 0.72f, 0f), Quaternion.identity,
                        new Vector3(2f, 2f, 2f)));
                AddCombinedPart(lightCanopy, lowPolyCone,
                    treeTransform * Matrix4x4.TRS(new Vector3(0f, height, 0f), Quaternion.identity,
                        new Vector3(1.35f, 1.9f, 1.35f)));
            }
        }

        Mesh trunkCombined = CombineMeshes(trunks, "Created Forest Trunks");
        Mesh darkCombined = CombineMeshes(darkCanopy, "Created Forest Canopy");
        Mesh lightCombined = CombineMeshes(lightCanopy, "Created Forest Highlights");
        DestroyUnityObject(trunkMesh);
        if (trunkCombined == null || darkCombined == null || lightCombined == null)
        {
            if (trunkCombined != null) meshes.Add(trunkCombined);
            if (darkCombined != null) meshes.Add(darkCombined);
            if (lightCombined != null) meshes.Add(lightCombined);
            return false;
        }

        meshes.Add(trunkCombined);
        meshes.Add(darkCombined);
        meshes.Add(lightCombined);
        AddMeshObject(parent, "Forest Trunks", trunkCombined, barkMaterial);
        AddMeshObject(parent, "Forest Canopy", darkCombined, pineMaterial);
        AddMeshObject(parent, "Forest Canopy Highlights", lightCombined, pineLightMaterial);
        return true;
    }

    private Mesh BuildRiverMesh()
    {
        Vector2[] route =
        {
            new Vector2(-2f, 0f), new Vector2(-3f, 4f), new Vector2(-0.5f, 8f),
            new Vector2(3f, 12f), new Vector2(2f, 16f), new Vector2(-2.5f, 20f),
            new Vector2(-3.5f, 25f), new Vector2(0f, 30f), new Vector2(3f, 34f)
        };
        const int segments = 72;
        Vector3[] vertices = new Vector3[(segments + 1) * 2];
        int[] triangles = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector2 point = SampleCatmullRom(route, t);
            Vector2 tangent = (SampleCatmullRom(route, Mathf.Min(1f, t + 0.004f)) -
                               SampleCatmullRom(route, Mathf.Max(0f, t - 0.004f))).normalized;
            Vector2 side = new Vector2(-tangent.y, tangent.x);
            float halfWidth = 1.25f + 0.24f * Mathf.Sin(t * Mathf.PI * 5f);
            Vector2 left = point + side * halfWidth;
            Vector2 right = point - side * halfWidth;
            vertices[i * 2] = new Vector3(left.x, 0.07f, left.y);
            vertices[i * 2 + 1] = new Vector3(right.x, 0.07f, right.y);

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

        Mesh mesh = new Mesh { name = "Created Winding Water Mesh", indexFormat = IndexFormat.UInt16 };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildTrunkMesh()
    {
        const int sides = 6;
        Vector3[] vertices = new Vector3[sides * 2 + 2];
        int[] triangles = new int[sides * 12];
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.PI * 2f / sides;
            float x = Mathf.Cos(angle) * 0.5f;
            float z = Mathf.Sin(angle) * 0.5f;
            vertices[i] = new Vector3(x, -0.5f, z);
            vertices[i + sides] = new Vector3(x, 0.5f, z);
        }
        vertices[sides * 2] = Vector3.down * 0.5f;
        vertices[sides * 2 + 1] = Vector3.up * 0.5f;

        int triangle = 0;
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            triangles[triangle++] = i;
            triangles[triangle++] = i + sides;
            triangles[triangle++] = next;
            triangles[triangle++] = next;
            triangles[triangle++] = i + sides;
            triangles[triangle++] = next + sides;
            triangles[triangle++] = sides * 2;
            triangles[triangle++] = i;
            triangles[triangle++] = next;
            triangles[triangle++] = sides * 2 + 1;
            triangles[triangle++] = next + sides;
            triangles[triangle++] = i + sides;
        }

        Mesh mesh = new Mesh { name = "Low-Poly Tree Trunk Mesh", indexFormat = IndexFormat.UInt16 };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddCombinedPart(List<CombineInstance> list, Mesh mesh, Matrix4x4 transformMatrix)
    {
        list.Add(new CombineInstance { mesh = mesh, transform = transformMatrix });
    }

    private static Mesh CombineMeshes(List<CombineInstance> parts, string meshName)
    {
        if (parts == null || parts.Count == 0)
            return null;
        Mesh mesh = new Mesh { name = meshName, indexFormat = IndexFormat.UInt16 };
        mesh.CombineMeshes(parts.ToArray(), true, true, false);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static GameObject AddMeshObject(Transform parent, string name, Mesh mesh, Material material)
    {
        GameObject gameObject = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        gameObject.transform.SetParent(parent, false);
        gameObject.GetComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = gameObject.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return gameObject;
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

    private void EnsureGeneratedRoot()
    {
        if (_generatedRoot != null)
            return;
        Transform existing = transform.Find(GeneratedRootName);
        if (existing != null)
        {
            _generatedRoot = existing;
            return;
        }

        GameObject generatedRoot = new GameObject(GeneratedRootName);
        _generatedRoot = generatedRoot.transform;
        _generatedRoot.SetParent(transform, false);
    }

    public void ClearGeneratedElements()
    {
        EnsureGeneratedRoot();
        for (int i = _generatedRoot.childCount - 1; i >= 0; i--)
            DestroyUnityObject(_generatedRoot.GetChild(i).gameObject);
        foreach (List<Mesh> meshes in _ownedMeshes.Values)
            ReleaseMeshes(meshes);
        _ownedMeshes.Clear();
        _generatedElements.Clear();
        _elementStates.Clear();
    }

    private void OnDestroy()
    {
        foreach (List<Mesh> meshes in _ownedMeshes.Values)
            ReleaseMeshes(meshes);
        _ownedMeshes.Clear();
    }

    private static void ReleaseMeshes(List<Mesh> meshes)
    {
        if (meshes == null)
            return;
        foreach (Mesh mesh in meshes)
            DestroyUnityObject(mesh);
        meshes.Clear();
    }

    private static void DestroyUnityObject(UnityEngine.Object target)
    {
        if (target == null)
            return;
        if (Application.isPlaying)
            UnityEngine.Object.Destroy(target);
        else
            UnityEngine.Object.DestroyImmediate(target);
    }

    private static CreationLevel1WorldElementState CopyState(CreationLevel1WorldElementState source)
    {
        return new CreationLevel1WorldElementState
        {
            objectId = source.objectId,
            kind = source.kind,
            localPosition = source.localPosition,
            localRotation = source.localRotation,
            localScale = source.localScale,
            randomSeed = source.randomSeed
        };
    }

    private static string GetGeneratedName(CreationPieceKind kind) => "Created " + kind + " World Element";
    private static string GetStableId(CreationPieceKind kind) => "god-hand.creation-level-1." + kind.ToString().ToLowerInvariant();
    private static int GetStableSeed(CreationPieceKind kind) => 4100 + ((int)kind + 1) * 137;

    private static float GetForwardOffset(CreationPieceKind kind)
    {
        switch (kind)
        {
            case CreationPieceKind.Mountain: return 10f;
            case CreationPieceKind.Water: return 8f;
            case CreationPieceKind.Forest: return 9f;
            default: return 8f;
        }
    }
}
