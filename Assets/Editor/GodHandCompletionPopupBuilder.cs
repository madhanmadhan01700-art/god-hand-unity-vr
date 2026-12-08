#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>Creates the completion popup in the existing Creation Level 1 world-space HUD.</summary>
public static class GodHandCompletionPopupBuilder
{
    private const string ScenePath = "Assets/Scenes/CreationLevel1.unity";
    private const string HudName = "Creation Level 1 HUD";
    private const string ArtPath = "Assets/GOD_HAND_UI/CompletionPopupPanel.png";

    [MenuItem("Tools/GOD HAND/Build Level Completion Popup")]
    public static void Build()
    {
        Scene previousScene = SceneManager.GetActiveScene();
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool openedAdditively = !scene.IsValid() || !scene.isLoaded;
        if (openedAdditively)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }

        try
        {
            SceneManager.SetActiveScene(scene);
            Transform hud = FindInScene(scene, HudName);
            CreationLevel1Controller levelController = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<CreationLevel1Controller>(true))
                .FirstOrDefault();
            if (hud == null || levelController == null)
            {
                throw new InvalidOperationException("Could not find the existing Creation Level 1 HUD or controller.");
            }

            LevelCompletionPopup existingPopup = hud.GetComponent<LevelCompletionPopup>();
            if (existingPopup != null)
            {
                GameObject existingRoot = FindInScene(scene, "LevelCompletionPopup")?.gameObject;
                GameObject existingDimmer = FindInScene(scene, "CompletionDimmer")?.gameObject;
                GameObject existingHudRoot = FindInScene(scene, "Celestial HUD Panel")?.gameObject;
                GameObject existingToolbarRoot = FindInScene(scene, "Creation Mode Toolbar")?.gameObject;
                Button existingMenu = FindInScene(scene, "CompletionMenuButton")?.GetComponent<Button>();
                Button existingRepeat = FindInScene(scene, "CompletionRepeatButton")?.GetComponent<Button>();
                Button existingNext = FindInScene(scene, "CompletionNextButton")?.GetComponent<Button>();
                TMP_Text existingTitle = FindInScene(scene, "CompletionTitle")?.GetComponent<TMP_Text>();
                TMP_Text existingSubtitle = FindInScene(scene, "CompletionSubtitle")?.GetComponent<TMP_Text>();
                GameObject existingLocked = FindInScene(scene, "NextLockedLabel")?.gameObject;
                if (existingRoot == null || existingDimmer == null || existingHudRoot == null || existingToolbarRoot == null || existingMenu == null ||
                    existingRepeat == null || existingNext == null || existingTitle == null ||
                    existingSubtitle == null || existingLocked == null)
                {
                    throw new InvalidOperationException("The existing popup hierarchy is incomplete and was not changed.");
                }

                ConfigureOverlayCanvas(existingDimmer, hud.GetComponent<Canvas>(), 5);
                ConfigureOverlayCanvas(existingRoot, hud.GetComponent<Canvas>(), 10);
                existingPopup.Configure(existingRoot, existingDimmer, new[] { existingHudRoot, existingToolbarRoot }, existingMenu, existingRepeat,
                    existingNext, existingTitle, existingSubtitle, existingLocked);
                EditorUtility.SetDirty(existingPopup);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Unity failed to save the corrected CreationLevel1 popup.");
                Debug.Log("GOD HAND completion popup references refreshed; dimmer is inactive until completion.");
                return;
            }

            AssetDatabase.ImportAsset(ArtPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(ArtPath) as TextureImporter;
            if (importer != null &&
                (importer.textureType != TextureImporterType.Sprite || !importer.alphaIsTransparency))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }

            Sprite panelSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath);
            if (panelSprite == null)
            {
                throw new InvalidOperationException("Popup sprite was not imported as a Sprite: " + ArtPath);
            }

            Transform hudRect = hud;
            GameObject dimmer = CreateUI("CompletionDimmer", hudRect);
            RectTransform dimmerRect = dimmer.GetComponent<RectTransform>();
            dimmerRect.anchorMin = dimmerRect.anchorMax = new Vector2(0.5f, 0.5f);
            dimmerRect.anchoredPosition = Vector2.zero;
            dimmerRect.sizeDelta = new Vector2(3000f, 1900f);
            Image dimmerImage = dimmer.AddComponent<Image>();
            dimmerImage.color = new Color(0.015f, 0.035f, 0.075f, 0.64f);
            dimmerImage.raycastTarget = true;
            ConfigureOverlayCanvas(dimmer, hud.GetComponent<Canvas>(), 5);

            GameObject popupRoot = CreateUI("LevelCompletionPopup", hudRect);
            RectTransform popupRect = popupRoot.GetComponent<RectTransform>();
            popupRect.anchorMin = popupRect.anchorMax = new Vector2(0.5f, 0.5f);
            popupRect.anchoredPosition = Vector2.zero;
            popupRect.sizeDelta = new Vector2(1450f, 817f);

            Image panel = popupRoot.AddComponent<Image>();
            panel.sprite = panelSprite;
            panel.preserveAspect = true;
            panel.raycastTarget = false;
            ConfigureOverlayCanvas(popupRoot, hud.GetComponent<Canvas>(), 10);

            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            TMP_Text title = CreateText("CompletionTitle", popupRoot.transform, font,
                "CREATION COMPLETE", 68f, FontStyles.Bold, new Color(0.98f, 0.91f, 0.69f, 1f),
                new Vector2(0f, 138f), new Vector2(1180f, 100f));
            TMP_Text subtitle = CreateText("CompletionSubtitle", popupRoot.transform, font,
                "LEVEL 2 UNLOCKED", 38f, FontStyles.Bold, new Color(0.86f, 0.96f, 1f, 1f),
                new Vector2(0f, 58f), new Vector2(1180f, 64f));

            Button menu = CreateButton("CompletionMenuButton", popupRoot.transform, font, "MENU",
                new Vector2(-395f, -88f));
            Button repeat = CreateButton("CompletionRepeatButton", popupRoot.transform, font, "REPEAT",
                new Vector2(0f, -88f));
            Button next = CreateButton("CompletionNextButton", popupRoot.transform, font, "NEXT",
                new Vector2(395f, -88f));
            TMP_Text locked = CreateText("NextLockedLabel", next.transform, font, "LOCKED", 23f,
                FontStyles.Bold, new Color(0.76f, 0.84f, 0.92f, 1f), new Vector2(0f, -48f),
                new Vector2(300f, 36f));
            locked.gameObject.SetActive(true);

            popupRoot.SetActive(false);
            dimmer.SetActive(false);
            LevelCompletionPopup popup = hud.gameObject.AddComponent<LevelCompletionPopup>();
            GameObject gameplayHud = FindInScene(scene, "Celestial HUD Panel")?.gameObject;
            GameObject creationToolbar = FindInScene(scene, "Creation Mode Toolbar")?.gameObject;
            if (gameplayHud == null || creationToolbar == null)
                throw new InvalidOperationException("Could not find the existing Creation Level 1 HUD content or toolbar.");
            popup.Configure(popupRoot, dimmer, new[] { gameplayHud, creationToolbar }, menu, repeat, next, title, subtitle, locked.gameObject);
            EditorUtility.SetDirty(popup);

            var serialized = new SerializedObject(levelController);
            serialized.FindProperty("completionPopup").objectReferenceValue = popup;
            serialized.FindProperty("nextLevelSceneName").stringValue = string.Empty;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException("Unity failed to save CreationLevel1.unity.");
            }

            Debug.Log("GOD HAND Level Completion Popup created and saved. NEXT remains locked until a valid next-level scene is assigned.");
        }
        finally
        {
            if (openedAdditively)
            {
                EditorSceneManager.CloseScene(scene, false);
                if (previousScene.IsValid() && previousScene.isLoaded)
                    SceneManager.SetActiveScene(previousScene);
            }
        }
    }

    private static GameObject CreateUI(string name, Transform parent)
    {
        var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        gameObject.layer = 5;
        gameObject.transform.SetParent(parent, false);
        return gameObject;
    }

    private static void ConfigureOverlayCanvas(GameObject overlayRoot, Canvas hudCanvas, int orderOffset)
    {
        if (hudCanvas == null)
            throw new InvalidOperationException("The existing Creation Level 1 HUD Canvas is missing.");

        Canvas overlayCanvas = overlayRoot.GetComponent<Canvas>();
        if (overlayCanvas == null) overlayCanvas = overlayRoot.AddComponent<Canvas>();
        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingLayerID = hudCanvas.sortingLayerID;
        overlayCanvas.sortingOrder = hudCanvas.sortingOrder + orderOffset;
        overlayCanvas.worldCamera = hudCanvas.worldCamera;

        // A nested Canvas needs its own raycasters so the existing mouse and XR
        // UI input modules can still click the modal's buttons.
        if (overlayRoot.GetComponent<GraphicRaycaster>() == null)
            overlayRoot.AddComponent<GraphicRaycaster>();
        if (overlayRoot.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
            overlayRoot.AddComponent<TrackedDeviceGraphicRaycaster>();
    }

    private static TMP_Text CreateText(string name, Transform parent, TMP_FontAsset font, string text,
        float size, FontStyles style, Color color, Vector2 position, Vector2 dimensions)
    {
        GameObject gameObject = CreateUI(name, parent);
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = dimensions;
        var label = gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.text = text;
        label.fontSize = size;
        label.fontStyle = style;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    private static Button CreateButton(string name, Transform parent, TMP_FontAsset font, string label,
        Vector2 position)
    {
        GameObject gameObject = CreateUI(name, parent);
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(390f, 160f);
        Image image = gameObject.AddComponent<Image>();
        image.color = Color.white;
        image.raycastTarget = true;

        Button button = gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(0.74f, 0.94f, 1f, 0.16f);
        colors.pressedColor = new Color(0.42f, 0.76f, 1f, 0.27f);
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = new Color(0.18f, 0.25f, 0.36f, 0.64f);
        button.colors = colors;

        TMP_Text buttonLabel = CreateText(name + "Label", gameObject.transform, font, label, 46f,
            FontStyles.Bold, Color.white, new Vector2(0f, 8f), new Vector2(360f, 120f));
        buttonLabel.outlineWidth = 0.16f;
        buttonLabel.outlineColor = new Color32(17, 50, 95, 210);
        return button;
    }

    private static Transform FindInScene(Scene scene, string objectName)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            Transform found = transforms.FirstOrDefault(t => t.name == objectName);
            if (found != null) return found;
        }

        return null;
    }
}
#endif
