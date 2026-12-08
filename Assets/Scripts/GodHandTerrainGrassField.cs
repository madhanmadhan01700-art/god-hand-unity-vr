using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Renders Quest-2-friendly GPU-instanced grass tufts on OpenCreationTerrain with spatial cell
/// distance/frustum culling, zero colliders, and automatic clearance around river, pond, roads, and zones.
/// Purely visual: never modifies gameplay, NavMesh, colliders, hands, or saves.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class GodHandTerrainGrassField : MonoBehaviour
{
    private const int MaxInstancesPerBatch = 1023;
    private const float CellSize = 20f;

    [Header("Grass Assets")]
    [SerializeField] private Mesh grassClumpMesh;
    [SerializeField] private Material grassMaterial;

    [Header("Meadow Coverage & Culling")]
    [SerializeField, Range(800, 5000)] private int targetClumpCount = 2600;
    [SerializeField, Range(18f, 65f)] private float cullDistance = 38f;
    [SerializeField, Range(0.14f, 0.55f)] private float minScale = 0.22f;
    [SerializeField, Range(0.20f, 0.70f)] private float maxScale = 0.42f;
    [SerializeField] private int deterministicSeed = 202604;

    private struct GrassCell
    {
        public Bounds bounds;
        public Matrix4x4[][] matrixBatches;
        public MaterialPropertyBlock[] propertyBlocks;
    }

    private readonly List<GrassCell> _cells = new List<GrassCell>();
    private readonly Plane[] _frustumPlanes = new Plane[6];
    private bool _built;

    private static readonly int InstanceColorId = Shader.PropertyToID("_InstanceColor");

    private static readonly Vector2[] RiverRoute =
    {
        new Vector2(0f, -30f), new Vector2(-12f, -17f), new Vector2(-24f, -3f),
        new Vector2(-26f, 10f), new Vector2(-12f, 22f), new Vector2(13f, 35f),
        new Vector2(25f, 49f), new Vector2(28f, 63f), new Vector2(14f, 77f),
        new Vector2(-12f, 91f), new Vector2(-20f, 105f)
    };

    private void OnEnable()
    {
        _built = false;
        RebuildFieldIfReady();
    }

    private void OnDisable()
    {
        _cells.Clear();
        _built = false;
    }

    private void LateUpdate()
    {
        if (!_built)
            RebuildFieldIfReady();
        if (_cells.Count == 0 || grassClumpMesh == null || grassMaterial == null)
            return;

        Camera cam = Camera.main;
#if UNITY_EDITOR
        if (cam == null && !Application.isPlaying)
        {
            UnityEditor.SceneView sv = UnityEditor.SceneView.lastActiveSceneView;
            if (sv != null)
                cam = sv.camera;
        }
#endif
        if (cam == null)
            return;

        Vector3 camPos = cam.transform.position;
        float maxDistSq = cullDistance * cullDistance;
        GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);

        for (int i = 0; i < _cells.Count; i++)
        {
            GrassCell cell = _cells[i];
            Vector3 closest = cell.bounds.ClosestPoint(camPos);
            if ((closest - camPos).sqrMagnitude > maxDistSq)
                continue;
            if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, cell.bounds))
                continue;

            for (int b = 0; b < cell.matrixBatches.Length; b++)
            {
                Graphics.DrawMeshInstanced(
                    grassClumpMesh,
                    0,
                    grassMaterial,
                    cell.matrixBatches[b],
                    cell.matrixBatches[b].Length,
                    cell.propertyBlocks[b],
                    ShadowCastingMode.Off,
                    true,
                    gameObject.layer);
            }
        }
    }

    public void Configure(Mesh clumpMesh, Material material)
    {
        grassClumpMesh = clumpMesh;
        grassMaterial = material;
        _built = false;
        RebuildFieldIfReady();
    }

    public void RebuildFieldIfReady()
    {
        _cells.Clear();
        if (grassClumpMesh == null || grassMaterial == null)
            return;

        MeshFilter mf = GetComponent<MeshFilter>();
        MeshCollider mc = GetComponent<MeshCollider>();
        if (mf == null || mf.sharedMesh == null || mc == null)
            return;

        Mesh terrainMesh = mf.sharedMesh;
        Bounds localBounds = terrainMesh.bounds;
        Vector3 terrainOffset = transform.position;
        float minX = terrainOffset.x + localBounds.min.x + 2f;
        float maxX = terrainOffset.x + localBounds.max.x - 2f;
        float minZ = terrainOffset.z + localBounds.min.z + 2f;
        float maxZ = terrainOffset.z + localBounds.max.z - 2f;

        var buckets = new Dictionary<Vector2Int, List<(Matrix4x4 mat, Vector4 col)>>();
        UnityEngine.Random.State oldState = UnityEngine.Random.state;
        UnityEngine.Random.InitState(deterministicSeed);

        try
        {
            int placed = 0;
            int maxAttempts = targetClumpCount * 8;
            float boundsMaxY = mc.bounds.max.y + 40f;
            float raySpan = mc.bounds.size.y + 80f;

            for (int attempt = 0; attempt < maxAttempts && placed < targetClumpCount; attempt++)
            {
                float wx = UnityEngine.Random.Range(minX, maxX);
                float wz = UnityEngine.Random.Range(minZ, maxZ);

                if (IsExcludedCoordinate(wx, wz))
                    continue;

                if (!mc.Raycast(new Ray(new Vector3(wx, boundsMaxY, wz), Vector3.down), out RaycastHit hit, raySpan))
                    continue;

                // Skip steeper rocky slopes so grass only grows naturally on meadow/gentle soil
                if (hit.normal.y < 0.945f)
                    continue;

                float organicDensity = Mathf.PerlinNoise((wx + 130f) * 0.08f, (wz + 210f) * 0.08f);
                if (organicDensity < 0.26f)
                    continue;

                float yaw = UnityEngine.Random.Range(0f, 360f);
                float sXZ = UnityEngine.Random.Range(minScale, maxScale) * Mathf.Lerp(0.85f, 1.25f, organicDensity);
                float sY = sXZ * UnityEngine.Random.Range(0.75f, 1.18f);

                // Seat slightly into ground (-0.015m) so blades never float on slopes
                Vector3 pos = hit.point + new Vector3(0f, -0.015f, 0f);
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, yaw, 0f);
                Matrix4x4 mtx = Matrix4x4.TRS(pos, rot, new Vector3(sXZ, sY, sXZ));

                float warmShift = Mathf.PerlinNoise((wx + 310f) * 0.055f, (wz + 95f) * 0.055f);
                Color greenLush = new Color(0.76f, 0.95f, 0.66f, 1f);
                Color greenWarm = new Color(0.95f, 0.90f, 0.58f, 1f);
                Color shadeTint = Color.Lerp(greenLush, greenWarm, warmShift * 0.72f) * UnityEngine.Random.Range(0.86f, 1.08f);
                shadeTint.a = 1f;

                Vector2Int cellKey = new Vector2Int(Mathf.FloorToInt(wx / CellSize), Mathf.FloorToInt(wz / CellSize));
                if (!buckets.TryGetValue(cellKey, out var list))
                {
                    list = new List<(Matrix4x4, Vector4)>();
                    buckets[cellKey] = list;
                }
                list.Add((mtx, (Vector4)shadeTint));
                placed++;
            }
        }
        finally
        {
            UnityEngine.Random.state = oldState;
        }

        foreach (var kvp in buckets)
        {
            List<(Matrix4x4 mat, Vector4 col)> items = kvp.Value;
            if (items.Count == 0)
                continue;

            Bounds cellBounds = new Bounds(items[0].mat.GetPosition(), Vector3.one);
            for (int i = 1; i < items.Count; i++)
                cellBounds.Encapsulate(items[i].mat.GetPosition());
            cellBounds.Expand(new Vector3(1.5f, 1.5f, 1.5f));

            int batchCount = Mathf.CeilToInt(items.Count / (float)MaxInstancesPerBatch);
            Matrix4x4[][] matBatches = new Matrix4x4[batchCount][];
            MaterialPropertyBlock[] blockBatches = new MaterialPropertyBlock[batchCount];

            for (int b = 0; b < batchCount; b++)
            {
                int start = b * MaxInstancesPerBatch;
                int len = Mathf.Min(MaxInstancesPerBatch, items.Count - start);
                Matrix4x4[] mArr = new Matrix4x4[len];
                Vector4[] cArr = new Vector4[len];
                for (int k = 0; k < len; k++)
                {
                    mArr[k] = items[start + k].mat;
                    cArr[k] = items[start + k].col;
                }
                MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                mpb.SetVectorArray(InstanceColorId, cArr);
                matBatches[b] = mArr;
                blockBatches[b] = mpb;
            }

            _cells.Add(new GrassCell
            {
                bounds = cellBounds,
                matrixBatches = matBatches,
                propertyBlocks = blockBatches
            });
        }

        _built = true;
    }

    private static bool IsExcludedCoordinate(float x, float z)
    {
        // Keep central shrines, seed racks, and horizontal placement rows crisp and uncluttered.
        if (Mathf.Abs(x) < 10.5f && z > -5.5f && z < 9.5f)
            return true;

        // Keep Level 2 Pond water & immediate stone bank (25.5, 16) clear; allow scattered rim grass beyond 6.8m.
        float dxPond = x - 25.5f;
        float dzPond = z - 16f;
        if (dxPond * dxPond + dzPond * dzPond < 6.8f * 6.8f)
            return true;

        // Keep Winding River corridor clear (< 4.8m from centerline).
        if (DistanceToRiverSq(x, z) < 4.8f * 4.8f)
            return true;

        // Keep distant mountain cliff cluster interior west of -42, z in [36..86] light/clear.
        if (x < -46f && z > 36f && z < 86f)
            return true;

        return false;
    }

    private static float DistanceToRiverSq(float x, float z)
    {
        float minSq = float.MaxValue;
        const int steps = 48;
        Vector2 prev = SampleCatmullRom(RiverRoute, 0f);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 curr = SampleCatmullRom(RiverRoute, i / (float)steps);
            float sq = DistPointSegmentSq(new Vector2(x, z), prev, curr);
            if (sq < minSq)
                minSq = sq;
            prev = curr;
        }
        return minSq;
    }

    private static float DistPointSegmentSq(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 1e-6f)
            return (p - a).sqrMagnitude;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        Vector2 proj = a + ab * t;
        return (p - proj).sqrMagnitude;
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
