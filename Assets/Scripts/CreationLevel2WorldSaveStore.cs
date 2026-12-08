using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Independent, versioned two-slot persistence for Level 2 additions. Level 1's
/// existing save files and schema are deliberately left untouched.
/// </summary>
public static class CreationLevel2WorldSaveStore
{
    private const int SaveFormatVersion = 1;
    private const string SlotAFileName = "godhand_creation_level2_a.json";
    private const string SlotBFileName = "godhand_creation_level2_b.json";

#if UNITY_EDITOR
    public static string EditorDirectoryOverride { get; set; }
#endif

    [Serializable]
    private sealed class SaveEnvelope
    {
        public int formatVersion = SaveFormatVersion;
        public int sequence;
        public string worldStateJson;
    }

    private sealed class SaveSlot
    {
        public string path;
        public int sequence;
        public CreationLevel2WorldState state;
    }

    public static bool TryLoad(out CreationLevel2WorldState state)
    {
        SaveSlot a = ReadValidSlot(GetPath(SlotAFileName));
        SaveSlot b = ReadValidSlot(GetPath(SlotBFileName));
        SaveSlot latest = a == null ? b : b == null ? a : a.sequence >= b.sequence ? a : b;
        state = latest != null ? latest.state : null;
        return state != null;
    }

    public static bool Save(CreationLevel2WorldState state)
    {
        if (!IsValid(state))
        {
            Debug.LogError("Refusing to save an invalid GOD HAND Creation Level 2 world.");
            return false;
        }

        SaveSlot a = ReadValidSlot(GetPath(SlotAFileName));
        SaveSlot b = ReadValidSlot(GetPath(SlotBFileName));
        int sequence = Mathf.Max(a != null ? a.sequence : 0, b != null ? b.sequence : 0);
        if (sequence == int.MaxValue)
        {
            Debug.LogError("The Creation Level 2 save sequence reached its supported limit.");
            return false;
        }

        string target = a == null ? GetPath(SlotAFileName) :
            b == null ? GetPath(SlotBFileName) :
            a.sequence <= b.sequence ? a.path : b.path;
        string temporary = target + ".tmp";
        SaveEnvelope envelope = new SaveEnvelope
        {
            formatVersion = SaveFormatVersion,
            sequence = sequence + 1,
            worldStateJson = JsonUtility.ToJson(state)
        };

        try
        {
            Directory.CreateDirectory(GetSaveDirectory());
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(envelope));
            using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            SaveSlot verified = ReadValidSlot(temporary);
            if (verified == null || verified.sequence != envelope.sequence)
                throw new IOException("The temporary Level 2 save failed validation.");

            // Only replace the older slot; the latest valid save remains intact if
            // the process stops during this write.
            if (File.Exists(target))
                File.Delete(target);
            File.Move(temporary, target);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("Could not safely save the Creation Level 2 world: " + exception.Message);
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch (Exception cleanupException)
            {
                Debug.LogWarning("Could not remove an incomplete Level 2 save: " + cleanupException.Message);
            }

            return false;
        }
    }

    public static void ClearSavedState()
    {
        DeleteFileIfExists(GetPath(SlotAFileName));
        DeleteFileIfExists(GetPath(SlotBFileName));
        DeleteFileIfExists(GetPath(SlotAFileName) + ".tmp");
        DeleteFileIfExists(GetPath(SlotBFileName) + ".tmp");
    }

    private static void DeleteFileIfExists(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;
        try { File.Delete(path); } catch { }
    }

    private static SaveSlot ReadValidSlot(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            SaveEnvelope envelope = JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(path));
            if (envelope == null || envelope.formatVersion != SaveFormatVersion || envelope.sequence < 1)
                return null;
            CreationLevel2WorldState state = JsonUtility.FromJson<CreationLevel2WorldState>(envelope.worldStateJson);
            if (!IsValid(state))
                return null;
            return new SaveSlot { path = path, sequence = envelope.sequence, state = state };
        }
        catch
        {
            return null;
        }
    }

    private static bool IsValid(CreationLevel2WorldState state)
    {
        if (state == null || state.formatVersion != SaveFormatVersion || state.sourceScene != "CreationLevel2" ||
            state.targets == null || state.creatures == null)
            return false;

        HashSet<CreationCreatureKind> targetKinds = new HashSet<CreationCreatureKind>();
        foreach (CreationLevel2TargetState target in state.targets)
        {
            if (target == null || !Enum.IsDefined(typeof(CreationCreatureKind), target.kind) ||
                !targetKinds.Add(target.kind) || target.targetCount < 1 || target.targetCount > GetPopulationLimit(target.kind))
                return false;
        }

        if (state.placedKinds != null)
        {
            HashSet<int> uniquePlaced = new HashSet<int>();
            foreach (int rawKind in state.placedKinds)
            {
                if (!Enum.IsDefined(typeof(CreationCreatureKind), rawKind) || !uniquePlaced.Add(rawKind))
                    return false;
            }
        }

        if (state.creatures.Count > 80)
            return false;

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<CreationCreatureKind, int> populationCounts = new Dictionary<CreationCreatureKind, int>();
        foreach (CreationLevel2CreatureState creature in state.creatures)
        {
            if (creature == null || !Enum.IsDefined(typeof(CreationCreatureKind), creature.kind) ||
                string.IsNullOrWhiteSpace(creature.objectId) || string.IsNullOrWhiteSpace(creature.sourceSeedId) ||
                !ids.Add(creature.objectId))
                return false;

            int count = populationCounts.TryGetValue(creature.kind, out int current) ? current + 1 : 1;
            if (count > GetPopulationLimit(creature.kind))
                return false;
            populationCounts[creature.kind] = count;
        }

        return true;
    }

    private static int GetPopulationLimit(CreationCreatureKind kind)
    {
        return kind == CreationCreatureKind.Human ? 20 : 10;
    }
    private static string GetSaveDirectory()
    {
#if UNITY_EDITOR
        return GameProgressManager.ResolveSaveStoreDirectory(EditorDirectoryOverride, nameof(CreationLevel2WorldSaveStore));
#else
        return Application.persistentDataPath;
#endif
    }

    private static string GetPath(string fileName)
    {
        return Path.Combine(GetSaveDirectory(), fileName);
    }
}
