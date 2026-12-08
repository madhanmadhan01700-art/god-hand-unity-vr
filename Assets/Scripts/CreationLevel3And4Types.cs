using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

public enum CreationLevel3ElementKind
{
    House = 0,
    Road = 1,
    Bridge = 2,
    Industry = 3,
    Building = 4
}

public enum CreationLevel4VehicleKind
{
    Car = 0,
    Truck = 1,
    Train = 2,
    Boat = 3,
    Plane = 4
}

[Serializable]
public sealed class CreationLevel3Config
{
    public CreationLevel3ElementKind kind;
    public GameObject seedPrefab;
    public GameObject elementPrefab;
    public CreationObjectPlacementSocket placementZone;
    public Vector3 seedRackLocalPosition;
    public Vector3 spawnLocalPosition;
    public Vector3 spawnEulerAngles;
    public Vector3 spawnScale = Vector3.one;
}

[Serializable]
public sealed class CreationLevel4Config
{
    public CreationLevel4VehicleKind kind;
    public GameObject seedPrefab;
    public GameObject vehiclePrefab;
    public GameObject infrastructurePrefab;
    public CreationObjectPlacementSocket placementZone;
    public int spawnCount = 3;
    public Vector3 seedRackLocalPosition;
    public Vector3 spawnLocalPosition;
    public Vector3 spawnScale = Vector3.one;
    public Vector3 infrastructureLocalPosition;
    public Vector3 infrastructureEulerAngles;
}

[Serializable]
public sealed class CreationLevel3ElementPlacementState
{
    public int kind;
    public Vector3 localPosition;
    public Vector3 localEulerAngles;
    public Vector3 localScale = Vector3.one;
}

[Serializable]
public sealed class CreationLevel3SaveState
{
    public int formatVersion = 1;
    public List<int> placedKinds = new List<int>();
    public List<CreationLevel3ElementPlacementState> elements = new List<CreationLevel3ElementPlacementState>();
}

[Serializable]
public sealed class CreationLevel4SaveState
{
    public int formatVersion = 1;
    public List<int> placedKinds = new List<int>();
}

public static class CreationLayerTerrainGrounding
{
    public static void GroundHierarchyToTerrain(Transform root, MeshCollider terrainCollider, float yOffset)
    {
        if (root == null || terrainCollider == null || terrainCollider.sharedMesh == null)
            return;

        if (root.childCount > 0)
        {
            for (int i = 0; i < root.childCount; i++)
                GroundTransformToTerrain(root.GetChild(i), terrainCollider, yOffset);
        }
        else
        {
            GroundTransformToTerrain(root, terrainCollider, yOffset);
        }
    }

    public static void GroundTransformToTerrain(Transform target, MeshCollider terrainCollider, float yOffset)
    {
        if (target == null || terrainCollider == null || terrainCollider.sharedMesh == null)
            return;

        Vector3 worldPos = target.position;
        Bounds bounds = terrainCollider.bounds;
        Ray ray = new Ray(new Vector3(worldPos.x, bounds.max.y + 50f, worldPos.z), Vector3.down);
        if (terrainCollider.Raycast(ray, out RaycastHit hit, bounds.size.y + 100f))
        {
            worldPos.y = hit.point.y + yOffset;
            target.position = worldPos;
        }
    }
}

/// <summary>
/// Lightweight, isolated save persistence for Creation Levels 3 and 4.
/// Preserves existing Level 1 and Level 2 save files and schemas untouched.
/// </summary>
public static class CreationLayerSaveStore
{
    private const string Level3FileName = "godhand_creation_level3.json";
    private const string Level4FileName = "godhand_creation_level4.json";

#if UNITY_EDITOR
    public static string EditorDirectoryOverride { get; set; }
#endif

    public static bool TryLoadLevel3(out CreationLevel3SaveState state)
    {
        state = LoadJson<CreationLevel3SaveState>(Level3FileName);
        return state != null && state.formatVersion == 1 && state.placedKinds != null;
    }

    public static bool SaveLevel3(CreationLevel3SaveState state)
    {
        return state != null && SaveJson(Level3FileName, state);
    }

    public static bool TryLoadLevel4(out CreationLevel4SaveState state)
    {
        state = LoadJson<CreationLevel4SaveState>(Level4FileName);
        return state != null && state.formatVersion == 1 && state.placedKinds != null;
    }

    public static bool SaveLevel4(CreationLevel4SaveState state)
    {
        return state != null && SaveJson(Level4FileName, state);
    }

    private static T LoadJson<T>(string fileName) where T : class
    {
        string path = GetPath(fileName);
        if (!File.Exists(path))
            return null;

        try
        {
            return JsonUtility.FromJson<T>(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }

    private static bool SaveJson<T>(string fileName, T state)
    {
        try
        {
            Directory.CreateDirectory(GetSaveDirectory());
            string path = GetPath(fileName);
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(state));
            File.WriteAllBytes(path, bytes);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError("Could not save Creation layer state: " + ex.Message);
            return false;
        }
    }

    private static string GetSaveDirectory()
    {
#if UNITY_EDITOR
        return GameProgressManager.ResolveSaveStoreDirectory(EditorDirectoryOverride, nameof(CreationLayerSaveStore));
#else
        return Application.persistentDataPath;
#endif
    }

    private static string GetPath(string fileName)
    {
        return Path.Combine(GetSaveDirectory(), fileName);
    }
}
