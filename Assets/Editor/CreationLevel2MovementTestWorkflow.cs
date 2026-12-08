#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Reversible Editor-only Play Mode validation workflow for Creation Level 2 animal movement.
/// Redirects Editor Play Mode to CreationLevel2.unity and reads existing/test populations inside
/// the isolated temporary session folder without modifying PlayerPrefs or Application.persistentDataPath.
/// </summary>
public static class CreationLevel2MovementTestWorkflow
{
    private const string PrevStartScenePrefKey = "GODHAND_L2_PrevStartScenePath";

    [MenuItem("Tools/GOD HAND/Testing/Enable Level 2 Animal Movement Test Mode")]
    public static void EnableMovementTestMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("Stop Play Mode before toggling Level 2 Movement Test Mode.");

        if (!EditorPrefs.GetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, false))
        {
            string currentStartPath = EditorSceneManager.playModeStartScene != null
                ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)
                : GodHandPlayModeRestartController.MainMenuScenePath;
            EditorPrefs.SetString(PrevStartScenePrefKey, string.IsNullOrEmpty(currentStartPath)
                ? GodHandPlayModeRestartController.MainMenuScenePath
                : currentStartPath);
        }

        EditorPrefs.SetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, true);
        GodHandPlayModeRestartController.EnsurePlayModeStartScene();
        GameProgressManager.BeginFreshEditorPlaySessionSaves();
        Debug.Log("[GOD HAND] Level 2 Animal Movement Test Mode ENABLED. Press Play to test Dogs, Cats, Cows, Goats & Fish in CreationLevel2 without touching PlayerPrefs or persistent saves. Use 'Tools/GOD HAND/Testing/Disable Level 2 Animal Movement Test Mode' when finished.");
    }

    [MenuItem("Tools/GOD HAND/Testing/Disable Level 2 Animal Movement Test Mode")]
    public static void DisableMovementTestMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("Stop Play Mode before disabling Level 2 Movement Test Mode.");

        EditorPrefs.DeleteKey(GodHandPlayModeRestartController.Level2TestModePrefKey);
        string restorePath = EditorPrefs.GetString(PrevStartScenePrefKey, GodHandPlayModeRestartController.MainMenuScenePath);
        EditorPrefs.DeleteKey(PrevStartScenePrefKey);

        if (string.IsNullOrEmpty(restorePath) || restorePath == GodHandPlayModeRestartController.Level2ScenePath)
            restorePath = GodHandPlayModeRestartController.MainMenuScenePath;

        SceneAsset restoreScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(restorePath);
        EditorSceneManager.playModeStartScene = restoreScene;
        GameProgressManager.EndEditorPlaySessionSaves();
        GodHandPlayModeRestartController.EnsurePlayModeStartScene();
        Debug.Log("[GOD HAND] Level 2 Animal Movement Test Mode DISABLED. Play Mode restored to " + restorePath + " with all persistent saves intact.");
    }

    [MenuItem("Tools/GOD HAND/Testing/Enable Level 2 Animal Movement Test Mode", true)]
    private static bool ValidateEnable()
    {
        return !EditorPrefs.GetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, false);
    }

    [MenuItem("Tools/GOD HAND/Testing/Disable Level 2 Animal Movement Test Mode", true)]
    private static bool ValidateDisable()
    {
        return EditorPrefs.GetBool(GodHandPlayModeRestartController.Level2TestModePrefKey, false);
    }
}
#endif
