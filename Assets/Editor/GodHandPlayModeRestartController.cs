#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ensures every Unity Editor Play Mode session starts fresh from Assets/god hand.unity
/// (unless the reversible Level 2 Animal Movement Test Mode is explicitly enabled)
/// without resetting or deleting persistent player saves or PlayerPrefs progression.
/// </summary>
[InitializeOnLoad]
public static class GodHandPlayModeRestartController
{
    public const string MainMenuScenePath = "Assets/god hand.unity";
    internal const string Level2ScenePath = "Assets/Scenes/CreationLevel2.unity";
    internal const string Level2TestModePrefKey = "GODHAND_L2_AnimalTestMode";
    internal const string IsolatedSuiteActivePrefKey = "GODHAND_STAGE7B_REG_STATE";
    internal const string ProgTestStatePrefKey = "GODHAND_PROG_TEST_STATE";

    static GodHandPlayModeRestartController()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        if (!EditorApplication.isPlayingOrWillChangePlaymode &&
            string.IsNullOrEmpty(EditorPrefs.GetString(IsolatedSuiteActivePrefKey, "")) &&
            string.IsNullOrEmpty(EditorPrefs.GetString(ProgTestStatePrefKey, "")) &&
            string.IsNullOrEmpty(SessionState.GetString("GODHAND_DS1_TEST_PHASE", "")))
        {
            GameProgressManager.EndIsolatedTestProgression();
        }
        EnsurePlayModeStartScene();
    }

    [MenuItem("Tools/GOD HAND/Ensure Play Mode Starts At Main Menu")]
    public static void EnsurePlayModeStartScene()
    {
        string targetPath = EditorPrefs.GetBool(Level2TestModePrefKey, false)
            ? Level2ScenePath
            : MainMenuScenePath;
        SceneAsset startScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(targetPath);
        if (startScene != null && EditorSceneManager.playModeStartScene != startScene)
        {
            EditorSceneManager.playModeStartScene = startScene;
        }
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            Time.timeScale = 1f;
            CreationLayerSaveStore.EditorDirectoryOverride = null;
            GameProgressManager.BeginFreshEditorPlaySessionSaves();
            EnsurePlayModeStartScene();
        }
        else if (state == PlayModeStateChange.EnteredPlayMode)
        {
            if (!EditorPrefs.GetBool(Level2TestModePrefKey, false) &&
                SceneManager.GetActiveScene().path != MainMenuScenePath &&
                Application.CanStreamedLevelBeLoaded("god hand"))
            {
                SceneManager.LoadScene("god hand");
            }
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            Time.timeScale = 1f;
            // Preserve PlayerPrefs progression and persistent player data; clear only temporary play-session copies.
            GameProgressManager.EndEditorPlaySessionSaves();
            CreationLayerSaveStore.EditorDirectoryOverride = null;
            if (string.IsNullOrEmpty(EditorPrefs.GetString(IsolatedSuiteActivePrefKey, "")) &&
                string.IsNullOrEmpty(EditorPrefs.GetString(ProgTestStatePrefKey, "")) &&
                string.IsNullOrEmpty(SessionState.GetString("GODHAND_DS1_TEST_PHASE", "")))
                GameProgressManager.EndIsolatedTestProgression();
            EnsurePlayModeStartScene();
        }
    }
}
#endif
