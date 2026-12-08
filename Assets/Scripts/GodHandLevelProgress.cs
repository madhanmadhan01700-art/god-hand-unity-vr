using UnityEngine;

/// <summary>
/// Compatibility wrapper for existing Creation-mode callers. All persistence is
/// centralized in GameProgressManager.
/// </summary>
public class GodHandLevelProgress : MonoBehaviour
{
    public int GetUnlockedCreationLevel()
    {
        return GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation);
    }

    public void CompleteCreationLevel(int completedLevel)
    {
        GameProgressManager.CompleteLevel(GodHandGameMode.Creation, completedLevel);
    }

    public bool IsCreationLevelUnlocked(int level)
    {
        return GameProgressManager.IsLevelUnlocked(GodHandGameMode.Creation, level);
    }
}