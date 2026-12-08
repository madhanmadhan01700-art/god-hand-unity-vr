
using UnityEngine;

public class GodHandProgressManager : MonoBehaviour
{
    private const string CreationProgressKey = "CreationUnlockedLevel";

    // Level 1 is unlocked by default.
    public int GetUnlockedCreationLevel()
    {
        return PlayerPrefs.GetInt(CreationProgressKey, 1);
    }

    // Call this only after the player completes a level.
    public void CompleteCreationLevel(int completedLevel)
    {
        int currentUnlocked = GetUnlockedCreationLevel();

        if (completedLevel >= currentUnlocked && completedLevel < 4)
        {
            PlayerPrefs.SetInt(CreationProgressKey, completedLevel + 1);
            PlayerPrefs.Save();
        }
    }

    public bool IsCreationLevelUnlocked(int level)
    {
        return level >= 1 && level <= GetUnlockedCreationLevel();
    }
}
