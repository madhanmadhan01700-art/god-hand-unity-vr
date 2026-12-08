using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Reusable completion dialog for any GOD HAND mode and level. The completing
/// level records progress before calling ShowCompleted. A next scene is offered
/// only when it is unlocked and registered in Build Settings.
/// </summary>
public sealed class LevelCompletionPopup : MonoBehaviour
{
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private GameObject dimmerRoot;
    [SerializeField] private GameObject[] gameplayHudRoots;
    [SerializeField] private Button menuButton;
    [SerializeField] private Button repeatButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private GameObject nextLockedLabel;

    private static string _pendingFreshRepeatScene;

    private float _previousTimeScale = 1f;
    private bool _ownsPause;
    private bool _initialized;
    private bool _hasNextScene;
    private string _currentSceneName;
    private string _nextSceneName;
    private GodHandGameMode _mode;
    private int _completedLevel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearSessionRepeatState()
    {
        _pendingFreshRepeatScene = null;
    }

    public static bool IsPendingFreshRepeat(string sceneName)
    {
        return !string.IsNullOrEmpty(_pendingFreshRepeatScene) && _pendingFreshRepeatScene == sceneName;
    }

    public static bool ConsumePendingFreshRepeat(string sceneName)
    {
        if (!IsPendingFreshRepeat(sceneName))
            return false;
        _pendingFreshRepeatScene = null;
        return true;
    }

    private void Awake()
    {
        _initialized = true;
        BindButtonListeners();
        EnsureHomeButtonLabel();

        if (popupRoot != null)
        {
            popupRoot.SetActive(false);
        }
        if (dimmerRoot != null) dimmerRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        UnbindButtonListeners();
        RestoreTimeScale();
    }

    /// <summary>Shows the popup after the caller has recorded this level's completion.</summary>
    public void ShowCompleted(GodHandGameMode mode, int completedLevel, string nextSceneName)
    {
        if (popupRoot == null)
        {
            Debug.LogError("Level Completion Popup has no popup root assigned.", this);
            return;
        }

        _mode = mode;
        _completedLevel = completedLevel;
        _currentSceneName = SceneManager.GetActiveScene().name;
        _nextSceneName = nextSceneName;
        _hasNextScene = IsNextSceneAvailable(mode, completedLevel, nextSceneName);

        if (!_ownsPause)
        {
            _previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _ownsPause = true;
        }

        if (titleText != null)
        {
            titleText.text = mode == GodHandGameMode.Creation ? "CREATION COMPLETE" : "DESTROYER COMPLETE";
        }

        if (subtitleText != null)
        {
            if (completedLevel >= GameProgressManager.LevelCount)
            {
                subtitleText.text = mode == GodHandGameMode.Creation
                    ? "DESTROYER MODE UNLOCKED"
                    : "ALL DESTROYER LEVELS COMPLETE";
            }
            else if (GameProgressManager.IsLevelUnlocked(mode, completedLevel + 1))
            {
                subtitleText.text = "LEVEL " + (completedLevel + 1) + " UNLOCKED";
            }
            else
            {
                subtitleText.text = "LEVEL " + completedLevel + " COMPLETE";
            }
        }

        if (nextButton != null)
        {
            nextButton.interactable = _hasNextScene;
        }

        if (nextLockedLabel != null)
        {
            nextLockedLabel.GetComponent<TMP_Text>().text = completedLevel >= GameProgressManager.LevelCount
                ? "ALL COMPLETE"
                : "LOCKED";
            nextLockedLabel.SetActive(!_hasNextScene);
        }

        if (menuButton != null) EnsureHomeButtonLabel();
        if (dimmerRoot != null) dimmerRoot.SetActive(true);
        if (gameplayHudRoots != null)
        {
            foreach (GameObject hudRoot in gameplayHudRoots)
            {
                if (hudRoot != null) hudRoot.SetActive(false);
            }
        }
        popupRoot.SetActive(true);
    }

    /// <summary>Allows an Editor builder to assign the generated scene UI references.</summary>
    public void Configure(GameObject root, GameObject dimmer, GameObject[] gameplayHuds,
        Button menu, Button repeat, Button next,
        TMP_Text title, TMP_Text subtitle, GameObject lockedLabel)
    {
        if (_initialized) UnbindButtonListeners();
        popupRoot = root;
        dimmerRoot = dimmer;
        gameplayHudRoots = gameplayHuds;
        menuButton = menu;
        repeatButton = repeat;
        nextButton = next;
        titleText = title;
        subtitleText = subtitle;
        nextLockedLabel = lockedLabel;
        if (popupRoot != null) popupRoot.SetActive(false);
        if (dimmerRoot != null) dimmerRoot.SetActive(false);
        if (_initialized) BindButtonListeners();
        EnsureHomeButtonLabel();
    }

    private void EnsureHomeButtonLabel()
    {
        if (menuButton == null) return;
        TMP_Text label = menuButton.GetComponentInChildren<TMP_Text>(true);
        if (label != null && label.text != "HOME")
            label.text = "HOME";
    }

    private void BindButtonListeners()
    {
        if (menuButton != null) menuButton.onClick.AddListener(ReturnToMenu);
        if (repeatButton != null) repeatButton.onClick.AddListener(RepeatLevel);
        if (nextButton != null) nextButton.onClick.AddListener(LoadNextLevel);
    }

    private void UnbindButtonListeners()
    {
        if (menuButton != null) menuButton.onClick.RemoveListener(ReturnToMenu);
        if (repeatButton != null) repeatButton.onClick.RemoveListener(RepeatLevel);
        if (nextButton != null) nextButton.onClick.RemoveListener(LoadNextLevel);
    }

    private static bool IsNextSceneAvailable(GodHandGameMode mode, int completedLevel, string sceneName)
    {
        int nextLevel = completedLevel + 1;
        return completedLevel >= 1 && completedLevel < GameProgressManager.LevelCount &&
               GameProgressManager.IsLevelUnlocked(mode, nextLevel) &&
               !string.IsNullOrWhiteSpace(sceneName) &&
               Application.CanStreamedLevelBeLoaded(sceneName);
    }

    private void ReturnToMenu()
    {
        RestoreTimeScale();
        if (popupRoot != null) popupRoot.SetActive(false);
        if (dimmerRoot != null) dimmerRoot.SetActive(false);
        GodHandMenuFlow.ReturnToModeSelection();
    }

    private void RepeatLevel()
    {
        RestoreTimeScale();
        if (popupRoot != null) popupRoot.SetActive(false);
        if (dimmerRoot != null) dimmerRoot.SetActive(false);
        if (!string.IsNullOrEmpty(_currentSceneName))
        {
            _pendingFreshRepeatScene = _currentSceneName;
            SceneManager.LoadScene(_currentSceneName);
        }
    }

    private void LoadNextLevel()
    {
        if (!_hasNextScene || !Application.CanStreamedLevelBeLoaded(_nextSceneName) ||
            !GameProgressManager.IsLevelUnlocked(_mode, _completedLevel + 1))
        {
            if (nextButton != null) nextButton.interactable = false;
            if (nextLockedLabel != null) nextLockedLabel.SetActive(true);
            return;
        }

        RestoreTimeScale();
        if (popupRoot != null) popupRoot.SetActive(false);
        if (dimmerRoot != null) dimmerRoot.SetActive(false);
        SceneManager.LoadScene(_nextSceneName);
    }

    private void RestoreTimeScale()
    {
        if (_ownsPause)
        {
            Time.timeScale = _previousTimeScale;
            _ownsPause = false;
        }
    }
}
