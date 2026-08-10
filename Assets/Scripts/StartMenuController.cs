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
    [SerializeField] private string tutorialSceneName = "Workshop";
    [SerializeField] private string historySceneName = "History Module";
    [SerializeField] private string simulationSceneName = "WorkShop SImulation Module";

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

    private void Awake()
    {
        BuildModeMenu();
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
        PlayerPrefs.SetString("SimulationGuidance", "Guided");
        PlayerPrefs.Save();
        ShowWorkshopPreview();
    }

    public void StartUnguidedSimulation()
    {
        PlayerPrefs.SetString("SimulationGuidance", "Unguided");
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
        if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"Cannot open {modeName} mode because scene '{sceneName}' is not in Build Settings.");
            return;
        }

        PlayerPrefs.SetString(SelectedModeKey, modeName);
        PlayerPrefs.Save();
        SceneManager.LoadScene(sceneName);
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
}
