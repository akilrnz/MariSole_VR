using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>XR settings, tour controls, and confirmed exit for the History Module.</summary>
[DisallowMultipleComponent]
public sealed class HistoryModuleMenu : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HistoryTourSystem tourSystem;
    [SerializeField] private GameObject menuPanel;
    [SerializeField] private Button resetViewButton;
    [Tooltip("Optional. Limit Reset View to these walkable floor colliders.")]
    [SerializeField] private Collider[] viewHeightFloors;

    [Header("Exit")]
    [SerializeField] private string exitSceneName = "Start Scene";

    [Header("Placement")]
    [SerializeField, Min(0.5f)] private float panelDistance = 1.35f;
    [SerializeField] private float panelVerticalOffset = -0.05f;
    [SerializeField, Min(0.0001f)] private float panelScale = 0.00145f;

    [Header("Initial Audio")]
    [SerializeField, Range(0f, 1f)] private float initialMusicVolume = 0.2f;
    [SerializeField, Range(0f, 1f)] private float initialNarrationVolume = 1f;

    [Header("Theme")]
    [SerializeField] private Color panelColor = new(0.12f, 0.055f, 0.025f, 0.94f);
    [SerializeField] private Color accentColor = new(1f, 0.73f, 0.16f, 1f);
    [SerializeField] private Color buttonColor = new(0.31f, 0.14f, 0.055f, 1f);

    private InputAction menuAction;
    private Button skipButton;
    private Button skipTourButton;
    private TMP_Text musicMuteLabel;
    private TMP_Text narrationMuteLabel;
    private GameObject confirmationPanel;
    private Camera playerCamera;
    private bool menuVisible;
    private const string CloseHint = "Press the LEFT MENU button again to close";
    private const string ResetViewUnavailable = "No clear floor here. Step onto an open part of the floor and try again.";
    private TMP_Text menuHint;

    private void Awake()
    {
        tourSystem ??= FindFirstObjectByType<HistoryTourSystem>(FindObjectsInactive.Include);
        EnsureXRUIEventSystem();
        if (menuPanel == null)
            BuildMenuPanel();
        else if (resetViewButton != null)
            resetViewButton.onClick.AddListener(ResetView);

        tourSystem?.SetBackgroundMusicVolume(initialMusicVolume);
        tourSystem?.SetNarrationVolume(initialNarrationVolume);
        SetMenuVisible(false);

        menuAction = new InputAction("History Menu", InputActionType.Button);
        menuAction.AddBinding("<XRController>{LeftHand}/menuButton");
        menuAction.AddBinding("<Keyboard>/escape");
    }

    private void OnEnable() => menuAction?.Enable();
    private void OnDisable() => menuAction?.Disable();
    private void OnDestroy() => menuAction?.Dispose();

    private void Update()
    {
        if (menuAction != null && menuAction.WasPressedThisFrame())
            ToggleMenu();

        if (skipButton != null)
            skipButton.gameObject.SetActive(tourSystem != null && tourSystem.CanSkipCurrentNarration);
        if (skipTourButton != null)
            skipTourButton.gameObject.SetActive(tourSystem != null && tourSystem.CanSkipWholeTour);
    }

    public void ToggleMenu()
    {
        if (menuVisible)
            ResumeTour();
        else
            OpenMenu();
    }

    public void OpenMenu()
    {
        PositionPanelInFrontOfPlayer();
        tourSystem?.SetTourAudioPaused(true);
        SetMenuVisible(true);
        if (menuHint != null) menuHint.text = CloseHint;
        RefreshLabels();
    }

    public void ResumeTour()
    {
        tourSystem?.SetTourAudioPaused(false);
        SetMenuVisible(false);
    }

    public void ResetView()
    {
        if (!menuVisible || (confirmationPanel != null && confirmationPanel.activeSelf)) return;
        var camera = Camera.main != null ? Camera.main : playerCamera;
        if (WorkshopViewHeight.TryReset(camera, viewHeightFloors))
            ResumeTour();
        else if (menuHint != null)
            menuHint.text = ResetViewUnavailable;
    }

    public void SkipNarration()
    {
        tourSystem?.SkipCurrentNarration();
        ResumeTour();
    }

    public void SkipWholeTour()
    {
        tourSystem?.SetTourAudioPaused(false);
        tourSystem?.SkipWholeTour();
        SetMenuVisible(false);
    }

    public void ToggleMusicMute()
    {
        if (tourSystem == null)
            return;
        tourSystem.SetBackgroundMusicMuted(!tourSystem.BackgroundMusicMuted);
        RefreshLabels();
    }

    public void ToggleNarrationMute()
    {
        if (tourSystem == null)
            return;
        tourSystem.SetNarrationMuted(!tourSystem.NarrationMuted);
        RefreshLabels();
    }

    public void RestartTour()
    {
        SetMenuVisible(false);
        tourSystem?.SetTourAudioPaused(false);
        tourSystem?.BeginTour();
    }

    public void ShowExitConfirmation()
    {
        if (confirmationPanel != null)
            confirmationPanel.SetActive(true);
    }

    public void CancelExit()
    {
        if (confirmationPanel != null)
            confirmationPanel.SetActive(false);
    }

    public void ConfirmExit()
    {
        if (MariSoleSceneLoader.IsLoading) return;
        if (!Application.CanStreamedLevelBeLoaded(exitSceneName))
        {
            Debug.LogError($"History Module exit scene '{exitSceneName}' is not enabled in Build Settings.", this);
            return;
        }

        MariSoleSceneLoader.Load(exitSceneName);
    }

    private void SetMenuVisible(bool visible)
    {
        menuVisible = visible;
        if (menuPanel != null)
            menuPanel.SetActive(visible);
        if (!visible && confirmationPanel != null)
            confirmationPanel.SetActive(false);
    }

    private void RefreshLabels()
    {
        if (tourSystem == null)
            return;
        if (musicMuteLabel != null)
            musicMuteLabel.text = tourSystem.BackgroundMusicMuted ? "UNMUTE MUSIC" : "MUTE MUSIC";
        if (narrationMuteLabel != null)
            narrationMuteLabel.text = tourSystem.NarrationMuted ? "UNMUTE NARRATION" : "MUTE NARRATION";
    }

    private void PositionPanelInFrontOfPlayer()
    {
        playerCamera = Camera.main != null ? Camera.main : playerCamera;
        if (playerCamera == null || menuPanel == null)
            return;

        Transform cameraTransform = playerCamera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = Vector3.forward;

        menuPanel.transform.SetPositionAndRotation(
            cameraTransform.position + forward * panelDistance + Vector3.up * panelVerticalOffset,
            Quaternion.LookRotation(forward, Vector3.up));
        menuPanel.transform.localScale = Vector3.one * panelScale;
    }

    private void BuildMenuPanel()
    {
        GameObject canvasObject = new(
            "History Module Menu Panel",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
            typeof(TrackedDeviceGraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        menuPanel = canvasObject;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 150;
        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(800f, 760f);
        canvasRect.localScale = Vector3.one * panelScale;
        canvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 12f;

        Image panel = CreateImage(canvasRect, "Panel", panelColor, Vector2.zero, new Vector2(780f, 740f), false);
        TMP_Text title = CreateText(panel.rectTransform, "Title", "HISTORY MODULE", 43f,
            new Vector2(0f, 315f), new Vector2(700f, 65f), accentColor);
        title.fontStyle = FontStyles.Bold;

        CreateButton(panel.rectTransform, "Resume Button", "RESUME TOUR",
            new Vector2(-190f, 235f), ResumeTour, new Vector2(350f, 72f));
        resetViewButton = CreateButton(panel.rectTransform, "Reset View Button", "Reset View",
            new Vector2(190f, 235f), ResetView, new Vector2(350f, 72f));
        skipButton = CreateButton(panel.rectTransform, "Skip Button", "SKIP CURRENT NARRATION",
            new Vector2(-190f, 145f), SkipNarration, new Vector2(350f, 72f));
        skipTourButton = CreateButton(panel.rectTransform, "Skip Whole Tour Button", "SKIP WHOLE TOUR",
            new Vector2(190f, 145f), SkipWholeTour, new Vector2(350f, 72f));

        CreateText(panel.rectTransform, "Music Label", "BACKGROUND MUSIC", 25f,
            new Vector2(-205f, 58f), new Vector2(300f, 45f), Color.white);
        Button musicButton = CreateButton(panel.rectTransform, "Music Mute Button", "MUTE MUSIC",
            new Vector2(205f, 58f), ToggleMusicMute, new Vector2(300f, 62f));
        musicMuteLabel = musicButton.GetComponentInChildren<TMP_Text>(true);
        Slider musicSlider = CreateSlider(panel.rectTransform, "Music Volume", new Vector2(0f, 7f), initialMusicVolume);
        musicSlider.onValueChanged.AddListener(value => tourSystem?.SetBackgroundMusicVolume(value));

        CreateText(panel.rectTransform, "Narration Label", "NARRATION", 25f,
            new Vector2(-205f, -65f), new Vector2(300f, 45f), Color.white);
        Button narrationButton = CreateButton(panel.rectTransform, "Narration Mute Button", "MUTE NARRATION",
            new Vector2(205f, -65f), ToggleNarrationMute, new Vector2(300f, 62f));
        narrationMuteLabel = narrationButton.GetComponentInChildren<TMP_Text>(true);
        Slider narrationSlider = CreateSlider(panel.rectTransform, "Narration Volume", new Vector2(0f, -116f), initialNarrationVolume);
        narrationSlider.onValueChanged.AddListener(value => tourSystem?.SetNarrationVolume(value));

        CreateButton(panel.rectTransform, "Restart Button", "RESTART TOUR", new Vector2(-190f, -215f), RestartTour, new Vector2(330f, 72f));
        CreateButton(panel.rectTransform, "Exit Button", "EXIT HISTORY", new Vector2(190f, -215f), ShowExitConfirmation, new Vector2(330f, 72f));
        menuHint = CreateText(panel.rectTransform, "Hint", CloseHint, 21f,
            new Vector2(0f, -315f), new Vector2(680f, 45f), new Color(1f, 1f, 1f, 0.75f));

        BuildConfirmation(panel.rectTransform);
    }

    private void BuildConfirmation(Transform parent)
    {
        Image blocker = CreateImage(parent, "Exit Confirmation", new Color(0.055f, 0.022f, 0.01f, 0.98f),
            Vector2.zero, new Vector2(700f, 330f), true);
        confirmationPanel = blocker.gameObject;
        TMP_Text title = CreateText(blocker.rectTransform, "Title", "EXIT HISTORY MODULE?", 38f,
            new Vector2(0f, 90f), new Vector2(620f, 60f), accentColor);
        title.fontStyle = FontStyles.Bold;
        CreateText(blocker.rectTransform, "Message", "Your current tour progress will be reset.", 25f,
            new Vector2(0f, 30f), new Vector2(620f, 55f), Color.white);
        CreateButton(blocker.rectTransform, "Confirm Exit Button", "YES, EXIT", new Vector2(-165f, -75f), ConfirmExit, new Vector2(270f, 75f));
        CreateButton(blocker.rectTransform, "Cancel Exit Button", "CANCEL", new Vector2(165f, -75f), CancelExit, new Vector2(270f, 75f));
        confirmationPanel.SetActive(false);
    }

    private Button CreateButton(Transform parent, string name, string label, Vector2 position,
        UnityEngine.Events.UnityAction action, Vector2? size = null)
    {
        Image background = CreateImage(parent, name, buttonColor, position, size ?? new Vector2(500f, 72f), true);
        Button button = background.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        ColorBlock colors = button.colors;
        colors.highlightedColor = Color.Lerp(buttonColor, accentColor, 0.35f);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = Color.Lerp(buttonColor, Color.black, 0.25f);
        button.colors = colors;
        button.onClick.AddListener(action);
        TMP_Text text = CreateText(background.rectTransform, "Label", label, 25f, Vector2.zero,
            background.rectTransform.sizeDelta - new Vector2(20f, 10f), accentColor);
        text.fontStyle = FontStyles.Bold;
        text.enableAutoSizing = true;
        text.fontSizeMin = 17f;
        text.fontSizeMax = 25f;
        return button;
    }

    private Slider CreateSlider(Transform parent, string name, Vector2 position, float value)
    {
        Image background = CreateImage(parent, name, new Color(0.06f, 0.025f, 0.01f, 0.9f),
            position, new Vector2(650f, 28f), true);
        Slider slider = background.gameObject.AddComponent<Slider>();
        Image fill = CreateImage(background.rectTransform, "Fill", accentColor, Vector2.zero, Vector2.zero, false);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = new Vector2(8f, 6f);
        fill.rectTransform.offsetMax = new Vector2(-8f, -6f);
        slider.fillRect = fill.rectTransform;
        Image handle = CreateImage(background.rectTransform, "Handle", Color.white, Vector2.zero, new Vector2(34f, 45f), true);
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = value;
        slider.direction = Slider.Direction.LeftToRight;
        return slider;
    }

    private static Image CreateImage(Transform parent, string name, Color color, Vector2 position, Vector2 size, bool raycast)
    {
        GameObject item = new(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = item.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = item.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    private static TMP_Text CreateText(Transform parent, string name, string value, float size,
        Vector2 position, Vector2 dimensions, Color color)
    {
        GameObject item = new(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rect = item.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = dimensions;
        TextMeshProUGUI text = item.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    private static void EnsureXRUIEventSystem()
    {
        if (FindFirstObjectByType<XRUIInputModule>(FindObjectsInactive.Include) != null)
            return;

        GameObject eventObject;
        if (EventSystem.current != null)
        {
            eventObject = EventSystem.current.gameObject;
            foreach (BaseInputModule oldModule in eventObject.GetComponents<BaseInputModule>())
                oldModule.enabled = false;
        }
        else
        {
            eventObject = new GameObject("XR UI EventSystem", typeof(EventSystem));
        }
        eventObject.AddComponent<XRUIInputModule>();
    }
}
