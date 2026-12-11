using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class StartMenuController : MonoBehaviour
{
    private const string SelectedModeKey = "SelectedGameMode";

    [Header("Scenes")]
    [SerializeField] private string tutorialSceneName = "Tutorial Module";
    [SerializeField] private string historySceneName = "History Module";
    [SerializeField] private string simulationSceneName = "Workshop Module";

    [Header("Panels")]
    [SerializeField] private GameObject mainPanel;
    [SerializeField] private GameObject optionsPanel;
    [SerializeField] private GameObject aboutPanel;
    [SerializeField] private GameObject modePanel;
    [SerializeField] private GameObject guidancePanel;
    [SerializeField] private GameObject workshopPreviewPanel;

    [Header("Buttons")]
    [SerializeField] private Button startButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button aboutButton;
    [SerializeField] private Button quitButton;
    [SerializeField] private Button tutorialButton;
    [SerializeField] private Button historyButton;
    [SerializeField] private Button simulationButton;
    [SerializeField] private Button modeBackButton;
    [SerializeField] private Button guidedButton;
    [SerializeField] private Button unguidedButton;
    [SerializeField] private Button guidanceBackButton;
    [SerializeField] private Button enterWorkshopButton;
    [SerializeField] private Button workshopPreviewBackButton;
    [SerializeField] private List<Button> returnButtons = new();

    private GameObject modeDetailsPanel;
    private TMP_Text modeDetailsTitle;
    private TMP_Text modeDetailsDescription;
    private bool loadingTutorial;

    private void Awake()
    {
        BuildModeMenu();
        BuildModeDetailsPanel();
        ShowMainMenu();
    }

    private void OnEnable()
    {
        AddButtonListeners();
    }

    private void OnDisable()
    {
        RemoveButtonListeners();
    }

    public void StartGame()
    {
        ShowModeMenu();
    }

    public void ShowModeMenu()
    {
        SetPanelState(false, false, false, true);
        HideModeDetails();
        EventSystem.current?.SetSelectedGameObject(tutorialButton?.gameObject);
    }

    public void StartTutorialMode()
    {
        LoadMode("Tutorial", tutorialSceneName);
    }

    public void StartHistoryModule()
    {
        LoadMode("History", historySceneName);
    }

    public void StartSimulationModule()
    {
        ShowGuidanceSelection();
    }

    public void ShowGuidanceSelection()
    {
        SetPanelState(false, false, false, false, true);
        EventSystem.current?.SetSelectedGameObject(guidedButton?.gameObject);
    }

    public void StartGuidedSimulation()
    {
        WorkshopGuidanceMode.Select(true);
        PlayerPrefs.Save();
        ShowWorkshopPreview();
    }

    public void StartUnguidedSimulation()
    {
        WorkshopGuidanceMode.Select(false);
        PlayerPrefs.Save();
        LoadMode("Simulation", simulationSceneName);
    }

    public void ShowWorkshopPreview()
    {
        SetPanelState(false, false, false, false, false, true);
        EventSystem.current?.SetSelectedGameObject(enterWorkshopButton?.gameObject);
    }

    public void EnterWorkshop()
    {
        LoadMode("Simulation", simulationSceneName);
    }

    public void ShowOptions()
    {
        SetPanelState(false, true, false, false);
    }

    public void ShowAbout()
    {
        SetPanelState(false, false, true, false);
    }

    public void ShowMainMenu()
    {
        SetPanelState(true, false, false, false);
    }

    public void SetMasterVolume(float value)
    {
        AudioListener.volume = Mathf.Clamp01(value);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void SetPanelState(
        bool showMain,
        bool showOptions,
        bool showAbout,
        bool showModes,
        bool showGuidance = false,
        bool showWorkshopPreview = false
    )
    {
        if (mainPanel != null)
            mainPanel.SetActive(showMain);
        if (optionsPanel != null)
            optionsPanel.SetActive(showOptions);
        if (aboutPanel != null)
            aboutPanel.SetActive(showAbout);
        if (modePanel != null)
            modePanel.SetActive(showModes);
        if (guidancePanel != null)
            guidancePanel.SetActive(showGuidance);
        if (workshopPreviewPanel != null)
            workshopPreviewPanel.SetActive(showWorkshopPreview);

        if (!showModes)
            HideModeDetails();
    }

    private void AddButtonListeners()
    {
        startButton?.onClick.AddListener(StartGame);
        optionsButton?.onClick.AddListener(ShowOptions);
        aboutButton?.onClick.AddListener(ShowAbout);
        quitButton?.onClick.AddListener(QuitGame);
        tutorialButton?.onClick.AddListener(StartTutorialMode);
        historyButton?.onClick.AddListener(StartHistoryModule);
        simulationButton?.onClick.AddListener(StartSimulationModule);
        modeBackButton?.onClick.AddListener(ShowMainMenu);
        guidedButton?.onClick.AddListener(StartGuidedSimulation);
        unguidedButton?.onClick.AddListener(StartUnguidedSimulation);
        guidanceBackButton?.onClick.AddListener(ShowModeMenu);
        enterWorkshopButton?.onClick.AddListener(EnterWorkshop);
        workshopPreviewBackButton?.onClick.AddListener(ShowGuidanceSelection);

        foreach (Button returnButton in returnButtons)
        {
            returnButton?.onClick.AddListener(ShowMainMenu);
        }
    }

    private void RemoveButtonListeners()
    {
        startButton?.onClick.RemoveListener(StartGame);
        optionsButton?.onClick.RemoveListener(ShowOptions);
        aboutButton?.onClick.RemoveListener(ShowAbout);
        quitButton?.onClick.RemoveListener(QuitGame);
        tutorialButton?.onClick.RemoveListener(StartTutorialMode);
        historyButton?.onClick.RemoveListener(StartHistoryModule);
        simulationButton?.onClick.RemoveListener(StartSimulationModule);
        modeBackButton?.onClick.RemoveListener(ShowMainMenu);
        guidedButton?.onClick.RemoveListener(StartGuidedSimulation);
        unguidedButton?.onClick.RemoveListener(StartUnguidedSimulation);
        guidanceBackButton?.onClick.RemoveListener(ShowModeMenu);
        enterWorkshopButton?.onClick.RemoveListener(EnterWorkshop);
        workshopPreviewBackButton?.onClick.RemoveListener(ShowGuidanceSelection);

        foreach (Button returnButton in returnButtons)
        {
            returnButton?.onClick.RemoveListener(ShowMainMenu);
        }
    }

    private void LoadMode(string modeName, string sceneName)
    {
        if (loadingTutorial)
            return;

        if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"Cannot open {modeName} mode because scene '{sceneName}' is not in Build Settings.");
            return;
        }

        PlayerPrefs.SetString(SelectedModeKey, modeName);
        PlayerPrefs.Save();
        if (modeName == "Tutorial")
        {
            loadingTutorial = true;
            StartCoroutine(LoadTutorial(sceneName));
            return;
        }
        SceneManager.LoadScene(sceneName);
    }

    private IEnumerator LoadTutorial(string sceneName)
    {
        var loading = MariSoleLoadingScreen.Show(Camera.main);
        EventSystem.current?.SetSelectedGameObject(null);
        var menuInput = modePanel != null ? modePanel.GetComponent<CanvasGroup>() : null;
        if (menuInput == null && modePanel != null)
            menuInput = modePanel.AddComponent<CanvasGroup>();
        bool wasInteractable = menuInput != null && menuInput.interactable;
        if (menuInput != null) menuInput.interactable = false;

        yield return loading.FadeIn();
        SetPanelState(false, false, false, false);

        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
        if (operation == null)
        {
            loading.Close();
            if (menuInput != null) menuInput.interactable = wasInteractable;
            loadingTutorial = false;
            ShowModeMenu();
            yield break;
        }

        operation.allowSceneActivation = false;
        const float revealSeconds = 3.1f;
        float start = Time.unscaledTime;
        float shown = 0f;
        while (shown < 1f)
        {
            float time = Time.unscaledTime - start;
            float limit = operation.progress >= 0.9f ? 1f : 0.9f;
            shown = Mathf.Min(time / revealSeconds, limit);
            loading.ShowProgress(shown, time);
            yield return null;
        }
        yield return new WaitForSecondsRealtime(0.15f);
        loading.ActivateAndFadeOut(operation);
    }

    private void BuildModeMenu()
    {
        if (modePanel != null)
            return;

        if (mainPanel == null || startButton == null)
        {
            Debug.LogError("StartMenuController needs a Main Panel and Start Button to build the mode menu.");
            return;
        }

        modePanel = new GameObject("Mode Selection", typeof(RectTransform));
        modePanel.layer = mainPanel.layer;

        RectTransform panelRect = modePanel.GetComponent<RectTransform>();
        panelRect.SetParent(mainPanel.transform.parent, false);
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        tutorialButton = CreateModeButton("Tutorial Mode", new Vector2(2f, 265f));
        historyButton = CreateModeButton("History Module", new Vector2(2f, 65f));
        simulationButton = CreateModeButton("Simulation Module", new Vector2(2f, -135f));
        modeBackButton = CreateModeButton("Back", new Vector2(2f, -335f));
    }

    private Button CreateModeButton(string label, Vector2 anchoredPosition)
    {
        GameObject buttonObject = Instantiate(startButton.gameObject, modePanel.transform);
        buttonObject.name = label;
        buttonObject.SetActive(true);

        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchoredPosition = anchoredPosition;

        TMP_Text buttonLabel = buttonObject.GetComponentInChildren<TMP_Text>(true);
        if (buttonLabel == null)
        {
            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            labelObject.layer = buttonObject.layer;

            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.SetParent(buttonObject.transform, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(18f, 8f);
            labelRect.offsetMax = new Vector2(-18f, -8f);

            buttonLabel = labelObject.GetComponent<TextMeshProUGUI>();
            TMP_Text menuText = mainPanel.GetComponentInChildren<TMP_Text>(true);
            if (menuText != null)
            {
                buttonLabel.font = menuText.font;
                buttonLabel.color = menuText.color;
            }

            buttonLabel.fontSize = 42f;
            buttonLabel.alignment = TextAlignmentOptions.Center;
            buttonLabel.raycastTarget = false;
        }

        buttonLabel.text = label;

        MenuButtonHover hover = buttonObject.GetComponent<MenuButtonHover>();
        if (hover != null)
            hover.enabled = true;

        return buttonObject.GetComponent<Button>();
    }

    private void BuildModeDetailsPanel()
    {
        if (modePanel == null)
            return;

        RectTransform modeRect = modePanel.GetComponent<RectTransform>();
        if (modeRect == null)
            return;

        // Leave room for a readable details card on the right side.
        PositionModeButton(tutorialButton, new Vector2(-285f, 280f));
        PositionModeButton(historyButton, new Vector2(-285f, 90f));
        PositionModeButton(simulationButton, new Vector2(-285f, -100f));
        PositionModeButton(modeBackButton, new Vector2(-285f, -290f));

        Transform existing = modePanel.transform.Find("Mode Details Panel");
        modeDetailsPanel = existing != null
            ? existing.gameObject
            : new GameObject(
                "Mode Details Panel",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Outline));

        modeDetailsPanel.layer = modePanel.layer;
        RectTransform panelRect = modeDetailsPanel.GetComponent<RectTransform>();
        panelRect.SetParent(modePanel.transform, false);
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = new Vector2(350f, 35f);
        panelRect.sizeDelta = new Vector2(430f, 570f);

        Image panelImage = modeDetailsPanel.GetComponent<Image>();
        panelImage.color = new Color32(0xF1, 0xDF, 0xB7, 0xF5);
        panelImage.raycastTarget = false;

        Outline outline = modeDetailsPanel.GetComponent<Outline>();
        outline.effectColor = new Color32(0x4B, 0x36, 0x1B, 0xFF);
        outline.effectDistance = new Vector2(4f, -4f);

        TMP_FontAsset font = GetMenuFont();
        modeDetailsTitle = CreateDetailsText(
            "Mode Title",
            panelRect,
            font,
            43f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            new Vector2(28f, 390f),
            new Vector2(-28f, -35f));

        modeDetailsDescription = CreateDetailsText(
            "Mode Description",
            panelRect,
            font,
            29f,
            FontStyles.Normal,
            TextAlignmentOptions.TopLeft,
            new Vector2(38f, 40f),
            new Vector2(-38f, -185f));

        ConfigureModeHover(
            tutorialButton,
            "TUTORIAL MODE",
            "Learn the basic VR controls through guided activities: moving, turning, clicking buttons, and grabbing workshop tools.");
        ConfigureModeHover(
            historyButton,
            "HISTORY MODULE",
            "Explore Kapitan Moy and discover the history and heritage of Marikina's shoemaking industry.");
        ConfigureModeHover(
            simulationButton,
            "SIMULATION MODULE",
            "Enter the virtual workshop, select a shoe, and experience the shoemaking process in Guided or Unguided mode.");

        HideModeDetails();
    }

    private static void PositionModeButton(Button button, Vector2 position)
    {
        if (button == null)
            return;

        RectTransform rect = button.GetComponent<RectTransform>();
        if (rect == null)
            return;

        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(570f, 145f);
    }

    private TMP_FontAsset GetMenuFont()
    {
        TMP_Text source = tutorialButton != null
            ? tutorialButton.GetComponentInChildren<TMP_Text>(true)
            : null;
        source ??= mainPanel != null
            ? mainPanel.GetComponentInChildren<TMP_Text>(true)
            : null;
        return source != null ? source.font : null;
    }

    private TMP_Text CreateDetailsText(
        string objectName,
        RectTransform parent,
        TMP_FontAsset font,
        float fontSize,
        FontStyles fontStyle,
        TextAlignmentOptions alignment,
        Vector2 offsetMin,
        Vector2 offsetMax)
    {
        Transform existing = parent.Find(objectName);
        GameObject textObject = existing != null
            ? existing.gameObject
            : new GameObject(
                objectName,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));

        textObject.layer = modePanel.layer;
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.SetParent(parent, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = offsetMin;
        textRect.offsetMax = offsetMax;

        TMP_Text text = textObject.GetComponent<TMP_Text>();
        if (font != null)
            text.font = font;
        text.fontSize = fontSize;
        text.enableAutoSizing = true;
        text.fontSizeMin = 21f;
        text.fontSizeMax = fontSize;
        text.fontStyle = fontStyle;
        text.alignment = alignment;
        text.color = new Color32(0x4B, 0x36, 0x1B, 0xFF);
        text.enableWordWrapping = true;
        text.raycastTarget = false;
        return text;
    }

    private void ConfigureModeHover(Button button, string title, string description)
    {
        if (button == null)
            return;

        ModeButtonDetailsHover hover =
            button.GetComponent<ModeButtonDetailsHover>() ??
            button.gameObject.AddComponent<ModeButtonDetailsHover>();
        hover.Configure(title, description, this);
    }

    public void ShowModeDetails(string title, string description)
    {
        if (modeDetailsPanel == null || modePanel == null || !modePanel.activeInHierarchy)
            return;

        modeDetailsTitle.text = title;
        modeDetailsDescription.text = description;
        modeDetailsPanel.SetActive(true);
    }

    public void HideModeDetails()
    {
        if (modeDetailsPanel != null)
            modeDetailsPanel.SetActive(false);
    }
}
