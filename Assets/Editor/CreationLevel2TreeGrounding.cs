using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CreationLevel2TreeGrounding
{
    [MenuItem("Tools/GOD HAND/Creation Level 2/Align Meadow Grove Pines to Terrain")]
    private static void AlignMeadowGrovePinesToTerrain()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += AlignMeadowGrovePinesToTerrain;
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != "CreationLevel2")
        {
            Debug.LogError("Open the CreationLevel2 scene before running tree grounding.");
            return;
        }

        GameObject landscapeObject = GameObject.Find("Open Creation Landscape");
        Transform landscape = landscapeObject != null ? landscapeObject.transform : null;
        Transform terrainTransform = landscape != null ? landscape.Find("Wide Rolling Green Terrain") : null;
        MeshCollider terrain = terrainTransform != null ? terrainTransform.GetComponent<MeshCollider>() : null;
        if (landscape == null || terrain == null || terrain.sharedMesh == null)
        {
            Debug.LogError("CreationLevel2 tree grounding stopped: the landscape terrain MeshCollider is missing.");
            return;
        }

        CreationLevel1WorldBuilder worldBuilder = Object.FindObjectOfType<CreationLevel1WorldBuilder>();
        if (worldBuilder == null || worldBuilder.gameObject.scene != scene)
        {
            Debug.LogError("CreationLevel2 tree grounding stopped: the shared world builder is missing from this scene.");
            return;
        }

        CreationLevel2RestoredForestGrounding restoredForestGrounding =
            worldBuilder.GetComponent<CreationLevel2RestoredForestGrounding>();
        if (restoredForestGrounding == null)
            restoredForestGrounding = Undo.AddComponent<CreationLevel2RestoredForestGrounding>(worldBuilder.gameObject);
        restoredForestGrounding.Configure(terrain);
        EditorUtility.SetDirty(restoredForestGrounding);

        int aligned = 0;
        int relocatedFromTerrainEdge = 0;
        int failed = 0;
        float largestCorrection = 0f;
        float largestResidual = 0f;
        foreach (Transform tree in landscape)
        {
            if (tree == null || !tree.name.StartsWith("Meadow Grove Pine "))
                continue;

            Transform trunk = tree.Find("Pine Trunk");
            Renderer trunkRenderer = trunk != null ? trunk.GetComponent<Renderer>() : null;
            if (trunkRenderer == null)
            {
                Debug.LogError("Tree grounding skipped '" + tree.name + "': its Pine Trunk renderer is missing.", tree);
                failed++;
                continue;
            }

            Vector3 rootPosition = tree.position;
            Ray ray = new Ray(new Vector3(rootPosition.x, terrain.bounds.max.y + 50f, rootPosition.z), Vector3.down);
            if (!terrain.Raycast(ray, out RaycastHit groundHit, terrain.bounds.size.y + 100f))
            {
                const float edgeInset = 0.25f;
                Vector3 clampedPosition = rootPosition;
                clampedPosition.x = Mathf.Clamp(rootPosition.x, terrain.bounds.min.x + edgeInset, terrain.bounds.max.x - edgeInset);
                clampedPosition.z = Mathf.Clamp(rootPosition.z, terrain.bounds.min.z + edgeInset, terrain.bounds.max.z - edgeInset);
                if ((new Vector2(clampedPosition.x - rootPosition.x, clampedPosition.z - rootPosition.z)).sqrMagnitude > 0.000001f)
                {
                    Undo.RecordObject(tree, "Move Creation Level 2 Pine onto Terrain");
                    tree.position = clampedPosition;
                    rootPosition = tree.position;
                    ray = new Ray(new Vector3(rootPosition.x, terrain.bounds.max.y + 50f, rootPosition.z), Vector3.down);
                    if (terrain.Raycast(ray, out groundHit, terrain.bounds.size.y + 100f))
                        relocatedFromTerrainEdge++;
                    else
                    {
                        Debug.LogError("Tree grounding skipped '" + tree.name + "': the terrain MeshCollider has no surface beneath its nearest edge position.", tree);
                        failed++;
                        continue;
                    }
                }
                else
                {
                    Debug.LogError("Tree grounding skipped '" + tree.name + "': the terrain MeshCollider has no surface beneath it.", tree);
                    failed++;
                    continue;
                }
            }

            float correction = groundHit.point.y - trunkRenderer.bounds.min.y;
            if (Mathf.Abs(correction) > 0.0001f)
            {
                Undo.RecordObject(tree, "Ground Creation Level 2 Pine");
                tree.position += Vector3.up * correction;
                EditorUtility.SetDirty(tree);
                aligned++;
            }

            float residual = Mathf.Abs(groundHit.point.y - trunkRenderer.bounds.min.y);
            largestCorrection = Mathf.Max(largestCorrection, Mathf.Abs(correction));
            largestResidual = Mathf.Max(largestResidual, residual);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("CreationLevel2 tree grounding complete: aligned " + aligned + " pine roots against the terrain MeshCollider; moved " +
                  relocatedFromTerrainEdge + " out-of-bounds trees to the terrain edge; " +
                  failed + " skipped; largest correction " + largestCorrection.ToString("F4") + " m; " +
                  "largest measured trunk-to-ground residual " + largestResidual.ToString("F4") + " m.");
    }
}
