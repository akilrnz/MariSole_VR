using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class StartMenuController : MonoBehaviour
{
    [SerializeField] private string startSceneName = "Workshop";
    [SerializeField] private GameObject mainPanel;
    [SerializeField] private GameObject optionsPanel;
    [SerializeField] private GameObject aboutPanel;

    [Header("Buttons")]
    [SerializeField] private Button startButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button aboutButton;
    [SerializeField] private Button quitButton;
    [SerializeField] private List<Button> returnButtons = new();

    private void Awake()
    {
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
        SceneManager.LoadScene(startSceneName);
    }

    public void ShowOptions()
    {
        SetPanelState(false, true, false);
    }

    public void ShowAbout()
    {
        SetPanelState(false, false, true);
    }

    public void ShowMainMenu()
    {
        SetPanelState(true, false, false);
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

    private void SetPanelState(bool showMain, bool showOptions, bool showAbout)
    {
        if (mainPanel != null)
            mainPanel.SetActive(showMain);
        if (optionsPanel != null)
            optionsPanel.SetActive(showOptions);
        if (aboutPanel != null)
            aboutPanel.SetActive(showAbout);
    }

    private void AddButtonListeners()
    {
        startButton?.onClick.AddListener(StartGame);
        optionsButton?.onClick.AddListener(ShowOptions);
        aboutButton?.onClick.AddListener(ShowAbout);
        quitButton?.onClick.AddListener(QuitGame);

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

        foreach (Button returnButton in returnButtons)
        {
            returnButton?.onClick.RemoveListener(ShowMainMenu);
        }
    }
}
