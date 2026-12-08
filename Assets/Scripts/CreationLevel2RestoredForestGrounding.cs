using System.Collections;
using UnityEngine;

/// <summary>
/// Level 2-only correction for the restored Level 1 forest meshes. The shared
/// Level 1 generator is left untouched; this aligns its combined trunk mesh to
/// the Level 2 terrain surface when that world is reconstructed here.
/// </summary>
[DefaultExecutionOrder(200)]
public sealed class CreationLevel2RestoredForestGrounding : MonoBehaviour
{
    private const string GeneratedRootName = "Generated Creation Elements";
    private const string ForestName = "Created Forest World Element";
    private const string TrunksName = "Forest Trunks";

    [SerializeField] private MeshCollider terrainCollider;

    public void Configure(MeshCollider terrain)
    {
        terrainCollider = terrain;
    }

    private IEnumerator Start()
    {
        for (int attempt = 0; attempt < 120; attempt++)
        {
            if (TryGroundRestoredForest(attempt))
                yield break;
            yield return null;
        }

        Debug.LogWarning("Creation Level 2 did not find the restored forest and terrain to ground.", this);
    }

    private bool TryGroundRestoredForest(int attempt)
    {
        if (terrainCollider == null || terrainCollider.sharedMesh == null)
        {
            GameObject terrainObject = GameObject.Find("Wide Rolling Green Terrain");
            if (terrainObject != null)
                terrainCollider = terrainObject.GetComponent<MeshCollider>();
        }

        if (terrainCollider == null || terrainCollider.sharedMesh == null)
            return false;

        CreationLevel1WorldBuilder worldBuilder = GetComponent<CreationLevel1WorldBuilder>();
        if (worldBuilder == null)
            worldBuilder = FindFirstObjectByType<CreationLevel1WorldBuilder>();
        if (worldBuilder == null)
            return true;

        Transform generatedRoot = worldBuilder.transform.Find(GeneratedRootName);
        Transform forest = generatedRoot != null ? generatedRoot.Find(ForestName) : null;
        if (forest == null)
        {
            if (attempt < 30)
                return false;

            // If no Level 1 procedural forest was saved/generated yet, verify the scene's grounded
            // Open Creation Landscape trees and terrain exist cleanly before giving up.
            GameObject landscape = GameObject.Find("Open Creation Landscape");
            if (landscape != null && landscape.transform.Find("Meadow Grove Pine 1") != null &&
                !CreationWorldSaveStore.TryLoad(out _))
            {
                return true;
            }
            return false;
        }

        Transform trunks = forest.Find(TrunksName);
        Renderer trunkRenderer = trunks != null ? trunks.GetComponent<Renderer>() : null;
        if (trunkRenderer == null)
        {
            Debug.LogWarning("The restored Creation Level 1 forest has no trunk renderer to align.", forest);
            return true;
        }

        Vector3 probe = forest.position;
        Ray ray = new Ray(new Vector3(probe.x, terrainCollider.bounds.max.y + 50f, probe.z), Vector3.down);
        if (!terrainCollider.Raycast(ray, out RaycastHit groundHit, terrainCollider.bounds.size.y + 100f))
        {
            Debug.LogWarning("The restored forest root has no Creation Level 2 terrain surface beneath it.", forest);
            return true;
        }

        float correction = groundHit.point.y - trunkRenderer.bounds.min.y;
        if (Mathf.Abs(correction) > 0.0001f)
            forest.position += Vector3.up * correction;

        float residual = Mathf.Abs(groundHit.point.y - trunkRenderer.bounds.min.y);
        Debug.Log("[CreationLevel2ForestGrounding] Restored forest trunk bounds aligned to terrain: " +
                  "vertical correction=" + correction.ToString("F4") + " m; " +
                  "measured trunk-to-ground residual=" + residual.ToString("F4") + " m.", forest);
        return true;
    }
}
