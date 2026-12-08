using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Durable, two-slot storage for the player's Creation Level 1 world.
/// Each save is first flushed to a temporary file, then replaces the older slot.
/// The newest valid slot is never touched while the other slot is being written.
/// </summary>
public static class CreationWorldSaveStore
{
    private const int SaveFormatVersion = 1;
    private const string SlotAFileName = "godhand_creation_world_a.json";
    private const string SlotBFileName = "godhand_creation_world_b.json";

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
        public string worldStateJson;
    }

    public static bool TryLoad(out string worldStateJson)
    {
        worldStateJson = null;
        SaveSlot slotA = ReadValidSlot(GetSlotAPath());
        SaveSlot slotB = ReadValidSlot(GetSlotBPath());
        SaveSlot newest = slotA == null ? slotB :
            slotB == null ? slotA :
            slotA.sequence >= slotB.sequence ? slotA : slotB;

        if (newest == null)
            return false;

        worldStateJson = newest.worldStateJson;
        return true;
    }

    /// <summary>Saves a validated world snapshot without changing level progression data.</summary>
    public static bool Save(string worldStateJson)
    {
        if (!IsValidWorldState(worldStateJson))
        {
            Debug.LogError("Refusing to save an invalid GOD HAND Creation world snapshot.");
            return false;
        }

        SaveSlot slotA = ReadValidSlot(GetSlotAPath());
        SaveSlot slotB = ReadValidSlot(GetSlotBPath());
        int latestSequence = Math.Max(slotA != null ? slotA.sequence : 0, slotB != null ? slotB.sequence : 0);
        if (latestSequence == int.MaxValue)
        {
            Debug.LogError("The GOD HAND world-save sequence reached its supported limit.");
            return false;
        }

        string targetPath;
        if (slotA == null)
            targetPath = GetSlotAPath();
        else if (slotB == null)
            targetPath = GetSlotBPath();
        else
            targetPath = slotA.sequence <= slotB.sequence ? slotA.path : slotB.path;

        Directory.CreateDirectory(GetSaveDirectory());
        string temporaryPath = targetPath + ".tmp";
        SaveEnvelope envelope = new SaveEnvelope
        {
            formatVersion = SaveFormatVersion,
            sequence = latestSequence + 1,
            worldStateJson = worldStateJson
        };

        try
        {
            Directory.CreateDirectory(GetSaveDirectory());
            byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(envelope));
            using (FileStream stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            SaveSlot verifiedTemporary = ReadValidSlot(temporaryPath);
            if (verifiedTemporary == null || verifiedTemporary.sequence != envelope.sequence)
                throw new IOException("The temporary world save did not pass validation.");

            // Replace only the older/inactive slot. If interrupted here, the newest
            // other slot remains valid and is selected on the next load.
            if (File.Exists(targetPath))
                File.Delete(targetPath);
            File.Move(temporaryPath, targetPath);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("Could not safely save the GOD HAND Creation world: " + exception.Message);
            try
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
            catch (Exception cleanupException)
            {
                Debug.LogWarning("Could not remove an incomplete GOD HAND world-save temporary file: " + cleanupException.Message);
            }

            return false;
        }
    }

    private static SaveSlot ReadValidSlot(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            SaveEnvelope envelope = JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(path));
            if (envelope == null || envelope.formatVersion != SaveFormatVersion || envelope.sequence < 1 ||
                !IsValidWorldState(envelope.worldStateJson))
            {
                return null;
            }

            return new SaveSlot
            {
                path = path,
                sequence = envelope.sequence,
                worldStateJson = envelope.worldStateJson
            };
        }
        catch (Exception)
        {
            // An invalid/newer slot is ignored; TryLoad can still use the other slot.
            return null;
        }
    }

    private static bool IsValidWorldState(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            CreationLevel1WorldState state = JsonUtility.FromJson<CreationLevel1WorldState>(json);
            if (state == null || state.formatVersion != 1 || state.sourceScene != "CreationLevel1" || state.elements == null)
                return false;

            HashSet<CreationPieceKind> kinds = new HashSet<CreationPieceKind>();
            foreach (CreationLevel1WorldElementState element in state.elements)
            {
                if (element == null || !Enum.IsDefined(typeof(CreationPieceKind), element.kind) ||
                    !kinds.Add(element.kind) || string.IsNullOrWhiteSpace(element.objectId))
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string GetSaveDirectory()
    {
#if UNITY_EDITOR
        return GameProgressManager.ResolveSaveStoreDirectory(EditorDirectoryOverride, nameof(CreationWorldSaveStore));
#else
        return Application.persistentDataPath;
#endif
    }

    private static string GetSlotAPath()
    {
        return Path.Combine(GetSaveDirectory(), SlotAFileName);
    }

    private static string GetSlotBPath()
    {
        return Path.Combine(GetSaveDirectory(), SlotBFileName);
    }
}
