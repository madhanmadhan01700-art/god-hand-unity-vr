using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Connects the existing menu controls and transparent Creation level overlays.
/// The original opening background remains active behind every menu panel.
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class GodHandMenuFlow : MonoBehaviour
{
    private const string MenuSceneName = "god hand";
    private static GodHandMenuFlow _activeInstance;
    private static bool _openModeSelectionAfterLoad;

    public static GodHandGameMode SelectedMode { get; private set; } = GodHandGameMode.Creation;
    public static int SelectedLevel { get; private set; }
    public static event Action<GodHandGameMode, int> LevelSelected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticSessionState()
    {
        _activeInstance = null;
        _openModeSelectionAfterLoad = false;
        SelectedMode = GodHandGameMode.Creation;
        SelectedLevel = 0;
        LevelSelected = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void EnsureFreshSessionBeforeFirstScene()
    {
        _openModeSelectionAfterLoad = false;
        SelectedMode = GodHandGameMode.Creation;
        SelectedLevel = 0;
        Time.timeScale = 1f;
    }

    private Button _startButton;
    private Button _createModeButton;
    private Button _destroyModeButton;
    private Button _backButton;
    private GameObject _modePanel;
    private GameObject _createLevelPanel;
    private GameObject _destroyLevelPanel;
    private Image _creationLevelSelectionImage;
    private Sprite _defaultCreationLevelSelectionArtwork;
    private bool _isLoadingLevel;
    private readonly Button[] _createLevelButtons = new Button[GameProgressManager.LevelCount];
    private readonly Button[] _destroyLevelButtons = new Button[GameProgressManager.LevelCount];
    private readonly UnityAction[] _createLevelCallbacks = new UnityAction[GameProgressManager.LevelCount];
    private readonly UnityAction[] _destroyLevelCallbacks = new UnityAction[GameProgressManager.LevelCount];

    private void Awake()
    {
        if (_activeInstance != null && _activeInstance != this)
        {
            Destroy(gameObject);
            return;
        }
        _activeInstance = this;
        _isLoadingLevel = false;

        Transform root = transform.root;
        _startButton = FindButton(root, "StartGameButton_New");
        _createModeButton = FindButton(root, "CreateModeButton");
        _destroyModeButton = FindButton(root, "DestroyModeButton");
        _backButton = FindButton(root, "BackToOpeningButton");
        _modePanel = FindObject(root, "ModeSelectionPanel");
        _createLevelPanel = FindObject(root, "CreateLevelSelectionPanel");
        _destroyLevelPanel = FindObject(root, "DestroyLevelSelectionPanel");
        _creationLevelSelectionImage = _createLevelPanel != null ? _createLevelPanel.GetComponent<Image>() : null;
        _defaultCreationLevelSelectionArtwork = _creationLevelSelectionImage != null ? _creationLevelSelectionImage.sprite : null;

        LevelSelected -= HandleLevelSelected;
        LevelSelected += HandleLevelSelected;

        if (_startButton != null)
        {
            _startButton.onClick.AddListener(ShowModeSelection);
        }

        if (_createModeButton != null)
        {
            _createModeButton.onClick.AddListener(OpenCreationLevels);
        }

        if (_destroyModeButton != null)
        {
            _destroyModeButton.onClick.AddListener(OpenDestroyerLevels);
        }

        if (_backButton != null)
        {
            _backButton.onClick.AddListener(GoBack);
        }

        for (int i = 0; i < GameProgressManager.LevelCount; i++)
        {
            int level = i + 1;
            _createLevelButtons[i] = FindButton(root, "CreateLevel" + level + "Button");
            _destroyLevelButtons[i] = FindButton(root, "DestroyLevel" + level + "Button");

            if (_createLevelButtons[i] != null)
            {
                _createLevelCallbacks[i] = () => SelectCreationLevel(level);
                _createLevelButtons[i].onClick.AddListener(_createLevelCallbacks[i]);
            }

            if (_destroyLevelButtons[i] != null)
            {
                _destroyLevelCallbacks[i] = () => SelectDestroyerLevel(level);
                _destroyLevelButtons[i].onClick.AddListener(_destroyLevelCallbacks[i]);
            }
        }
    }

    private void OnEnable()
    {
        GameProgressManager.ProgressChanged -= HandleProgressChanged;
        GameProgressManager.ProgressChanged += HandleProgressChanged;
    }
    private void OnDisable()
    {
        GameProgressManager.ProgressChanged -= HandleProgressChanged;
    }
    private void HandleProgressChanged(GodHandGameMode mode, int unlockedLevel)
    {
        RefreshModeButtons();
        RefreshLevelButtons(mode);
    }
    private void Start()
    {
        if (_openModeSelectionAfterLoad)
        {
            _openModeSelectionAfterLoad = false;
            ShowModeSelection();
        }
        else
        {
            ShowOpeningScreen();
        }
        RefreshModeButtons();
        RefreshLevelButtons(GodHandGameMode.Creation);
        RefreshLevelButtons(GodHandGameMode.Destroyer);
    }

    /// <summary>Loads the existing menu scene directly into Create/Destroy mode selection.</summary>
    public static void ReturnToModeSelection()
    {
        _openModeSelectionAfterLoad = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(MenuSceneName);
    }

    private void OnDestroy()
    {
        if (_activeInstance == this)
            _activeInstance = null;
        LevelSelected -= HandleLevelSelected;
        if (_startButton != null) _startButton.onClick.RemoveListener(ShowModeSelection);
        if (_createModeButton != null) _createModeButton.onClick.RemoveListener(OpenCreationLevels);
        if (_destroyModeButton != null) _destroyModeButton.onClick.RemoveListener(OpenDestroyerLevels);
        if (_backButton != null) _backButton.onClick.RemoveListener(GoBack);

        for (int i = 0; i < GameProgressManager.LevelCount; i++)
        {
            if (_createLevelButtons[i] != null && _createLevelCallbacks[i] != null)
                _createLevelButtons[i].onClick.RemoveListener(_createLevelCallbacks[i]);
            if (_destroyLevelButtons[i] != null && _destroyLevelCallbacks[i] != null)
                _destroyLevelButtons[i].onClick.RemoveListener(_destroyLevelCallbacks[i]);
        }
    }

    private void HandleLevelSelected(GodHandGameMode mode, int level)
    {
        if (_isLoadingLevel || level < 1 || level > GameProgressManager.LevelCount ||
            !GameProgressManager.IsLevelUnlocked(mode, level))
        {
            return;
        }

        string sceneName = mode == GodHandGameMode.Creation
            ? "CreationLevel" + level
            : mode == GodHandGameMode.Destroyer
                ? "DestroyerLevel" + level
                : null;
        if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogWarning("The selected GOD HAND level is not registered in Build Settings yet: " + mode + " " + level);
            return;
        }

        _isLoadingLevel = true;
        SceneManager.LoadScene(sceneName);
    }

    private void ShowOpeningScreen()
    {
        SetActive(_modePanel, false);
        SetActive(_createLevelPanel, false);
        SetActive(_destroyLevelPanel, false);
        SetActive(_startButton, true);
        SetActive(_backButton, false);
    }

    private void ShowModeSelection()
    {
        RefreshModeButtons();
        SetActive(_startButton, false);
        SetActive(_createLevelPanel, false);
        SetActive(_destroyLevelPanel, false);
        SetActive(_modePanel, true);
        SetActive(_backButton, true);
    }

    private void OpenCreationLevels()
    {
        SelectedMode = GodHandGameMode.Creation;
        SetActive(_startButton, false);
        SetActive(_modePanel, false);
        SetActive(_destroyLevelPanel, false);
        SetActive(_createLevelPanel, true);
        SetActive(_backButton, true);
        RefreshLevelButtons(GodHandGameMode.Creation);
    }

    private void OpenDestroyerLevels()
    {
        if (!GameProgressManager.IsModeUnlocked(GodHandGameMode.Destroyer))
        {
            RefreshModeButtons();
            ShowModeSelection();
            return;
        }

        SelectedMode = GodHandGameMode.Destroyer;
        SetActive(_startButton, false);
        SetActive(_modePanel, false);
        SetActive(_createLevelPanel, false);
        SetActive(_destroyLevelPanel, true);
        SetActive(_backButton, true);
        RefreshLevelButtons(GodHandGameMode.Destroyer);
    }

    private void GoBack()
    {
        if ((_createLevelPanel != null && _createLevelPanel.activeSelf) ||
            (_destroyLevelPanel != null && _destroyLevelPanel.activeSelf))
        {
            ShowModeSelection();
            return;
        }

        ShowOpeningScreen();
    }

    public void SelectCreationLevel(int level)
    {
        SelectLevel(GodHandGameMode.Creation, level);
    }

    public void SelectDestroyerLevel(int level)
    {
        SelectLevel(GodHandGameMode.Destroyer, level);
    }

    private void SelectLevel(GodHandGameMode mode, int level)
    {
        if (!GameProgressManager.IsLevelUnlocked(mode, level))
        {
            return;
        }

        SelectedMode = mode;
        SelectedLevel = level;
        LevelSelected?.Invoke(mode, level);
    }

    private void RefreshModeButtons()
    {
        if (_destroyModeButton != null)
        {
            bool unlocked = GameProgressManager.IsModeUnlocked(GodHandGameMode.Destroyer);
            SetButtonLockState(_destroyModeButton, unlocked);
        }
    }

    private void RefreshCreationLevelArtwork()
    {
        if (_creationLevelSelectionImage == null)
            return;

        int unlockedLevel = Mathf.Clamp(GameProgressManager.GetUnlockedLevel(GodHandGameMode.Creation), 1,
            GameProgressManager.LevelCount);
        Sprite artwork = unlockedLevel > 1
            ? Resources.Load<Sprite>("CreationLevelSelections/CreationLevelsUnlocked" + unlockedLevel)
            : null;
        _creationLevelSelectionImage.sprite = artwork != null ? artwork : _defaultCreationLevelSelectionArtwork;
    }
    private void RefreshLevelButtons(GodHandGameMode mode)
    {
        if (mode == GodHandGameMode.Creation)
            RefreshCreationLevelArtwork();
        Button[] buttons = mode == GodHandGameMode.Creation ? _createLevelButtons : _destroyLevelButtons;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != null)
            {
                bool unlocked = GameProgressManager.IsLevelUnlocked(mode, i + 1);
                SetButtonLockState(buttons[i], unlocked);
            }
        }
    }

    private static void SetButtonLockState(Button button, bool unlocked)
    {
        button.interactable = unlocked;

        Transform lockIcon = button.transform.Find("LockIcon");
        if (lockIcon != null)
            lockIcon.gameObject.SetActive(!unlocked);

        Transform levelNumber = button.transform.Find("LevelNumber");
        if (levelNumber != null)
            levelNumber.gameObject.SetActive(unlocked);
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
        {
            target.SetActive(active);
        }
    }

    private static void SetActive(Component target, bool active)
    {
        if (target != null)
        {
            SetActive(target.gameObject, active);
        }
    }

    private static Button FindButton(Transform root, string objectName)
    {
        Transform found = FindTransform(root, objectName);
        return found != null ? found.GetComponent<Button>() : null;
    }

    private static GameObject FindObject(Transform root, string objectName)
    {
        Transform found = FindTransform(root, objectName);
        return found != null ? found.gameObject : null;
    }

    private static Transform FindTransform(Transform root, string objectName)
    {
        if (root == null)
        {
            return null;
        }

        if (root.name == objectName)
        {
            return root;
        }

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindTransform(root.GetChild(i), objectName);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
