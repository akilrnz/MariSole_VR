using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

[DisallowMultipleComponent]
internal sealed partial class WorkshopSettingsMenu : MonoBehaviour, IXRSelectFilter
{
    private const string MusicPreference = "MariSole.Workshop.Music";
    private const string EffectsPreference = "MariSole.Workshop.Effects";
    private const string MasterPreference = "MariSole.Settings.Master";
    private const string VoicePreference = "MariSole.Settings.Voice";
    private const string MainMenuScene = "Start Scene";
    private static readonly Color Background = MariSoleSettingsLayout.Background;
    private static readonly Color ButtonColor = MariSoleSettingsLayout.ButtonColor;
    private static readonly Color Ink = MariSoleSettingsLayout.Ink;
    private static readonly Color Accent = MariSoleSettingsLayout.Accent;
    internal static WorkshopSettingsCanvas CreateCanvas(Transform parent = null) => MariSoleSettingsLayout.CreateCanvas(parent);
    private static WorkshopSettingsMenu instance;
    private InputAction menuAction;
    private WorkshopSettingsCanvas view;
    private RectTransform panel;
    private Action confirmation;
    private AudioSource music;
    private float musicBaseVolume, musicGain, effectsGain, masterGain, voiceGain, previousListenerVolume, previousTimeScale;
    private bool open, changingScene;
    private int selectedCategory, guideIndex;
    private double pausedAt, pausedTotal;
    private readonly List<XRInteractionManager> managers = new();
    private readonly List<LocomotionProvider> suspendedLocomotion = new();
    private readonly List<BaseRaycaster> suspendedRaycasters = new();
    private readonly List<AudioSource> suspendedSources = new();
    private readonly Dictionary<AudioSource, float> loopGains = new();
    private bool IsTutorial => gameObject.scene.name == "Tutorial Module";

    internal static bool IsOpen => instance != null && instance.open;
    internal static float MusicGain => instance != null ? instance.musicGain : Mathf.Clamp01(PlayerPrefs.GetFloat(MusicPreference, 1f));
    internal static float VoiceGain => instance != null ? instance.voiceGain : Mathf.Clamp01(PlayerPrefs.GetFloat(VoicePreference, 1f));
    internal static float EffectGain => instance != null ? instance.effectsGain : 1f;
    internal static double ActiveClock
    {
        get
        {
            double now = Time.unscaledTimeAsDouble;
            return instance == null ? now : (instance.open ? instance.pausedAt : now) - instance.pausedTotal;
        }
    }

    internal static void PlayEffect(AudioClip clip, Vector3 position, float volume)
    {
        if (clip != null && EffectGain > 0f && !IsOpen)
            AudioSource.PlayClipAtPoint(clip, position, volume * EffectGain);
    }

    internal static void SetLoopVolume(AudioSource source, float volume)
    {
        if (source == null) return;
        if (instance != null) instance.loopGains[source] = volume;
        source.volume = volume * EffectGain;
    }

    public bool canProcess => isActiveAndEnabled && open;
    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) => false;

    private void Awake()
    {
        instance = this;
        musicGain = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicPreference, 1f));
        effectsGain = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsPreference, 1f));
        masterGain = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterPreference, 1f));
        voiceGain = Mathf.Clamp01(PlayerPrefs.GetFloat(VoicePreference, 1f));
        previousListenerVolume = AudioListener.volume;
        AudioListener.volume = masterGain;
        menuAction = new InputAction("MariSole Settings", InputActionType.Button);
        menuAction.AddBinding("<XRController>{LeftHand}/secondaryButton");
        menuAction.AddBinding("<Keyboard>/escape");
        foreach (var candidate in FindObjectsByType<WorkshopSettingsCanvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene && candidate.IsWired)
            {
                BindCanvas(candidate);
                break;
            }
    }

    private void Start()
    {
        foreach (AudioSource source in FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (source.gameObject.scene == gameObject.scene &&
                source.name == (IsTutorial ? "Tutorial Background Music" : "Workshop Background Music"))
            {
                music = source;
                musicBaseVolume = IsTutorial ? 0.06f : source.volume;
                if (!IsTutorial) music.volume = musicBaseVolume * musicGain;
                break;
            }
    }

    private void OnEnable() => menuAction?.Enable();
    private void OnDisable()
    {
        menuAction?.Disable();
        Resume();
    }
    private void OnDestroy()
    {
        menuAction?.Dispose();
        if (instance == this)
        {
            AudioListener.volume = previousListenerVolume;
            instance = null;
        }
    }

    private void Update()
    {
        if (changingScene || MariSoleSceneLoader.IsLoading || menuAction?.WasPressedThisFrame() != true) return;
        if (open) Resume();
        else Open();
    }

    private void Open()
    {
        Camera head = Camera.main;
        if (head == null || open || changingScene || MariSoleSceneLoader.IsLoading) return;
        if (HandsAreBusy())
        {
            WorkshopEditablePanels.Instance?.ShowToast("Put down the held item, then press Y again.");
            GetComponent<MariSoleTutorialManager>()?.ShowSettingsHint();
            return;
        }

        if (panel == null) BindCanvas(CreateCanvas(transform));
        panel.GetComponent<Canvas>().worldCamera = head;
        Vector3 forward = Vector3.ProjectOnPlane(head.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        panel.SetPositionAndRotation(head.transform.position + forward * view.viewDistance + Vector3.up * view.heightOffset,
            Quaternion.LookRotation(forward, Vector3.up));
        foreach (var manager in FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
        {
            manager.selectFilters.Add(this);
            managers.Add(manager);
        }
        foreach (var provider in FindObjectsByType<LocomotionProvider>(FindObjectsSortMode.None))
            if (provider.enabled)
            {
                suspendedLocomotion.Add(provider);
                provider.enabled = false;
            }
        foreach (BaseRaycaster raycaster in FindObjectsByType<BaseRaycaster>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (raycaster.enabled && !raycaster.transform.IsChildOf(panel) && raycaster.transform != panel)
            {
                suspendedRaycasters.Add(raycaster);
                raycaster.enabled = false;
            }
        foreach (AudioSource source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (source != music && source.gameObject.scene == gameObject.scene && source.isPlaying)
            {
                suspendedSources.Add(source);
                source.Pause();
            }

        pausedAt = Time.unscaledTimeAsDouble;
        previousTimeScale = Time.timeScale;
        open = true;
        Time.timeScale = 0f;
        view.status.text = IsTutorial ? "TUTORIAL  /  PAUSED" : "WORKSHOP  /  PAUSED";
        ShowCategory(0);
        panel.gameObject.SetActive(true);
    }

    private bool HandsAreBusy()
    {
        foreach (XRBaseInteractor interactor in FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None))
            if (interactor is IXRSelectInteractor hand && hand.hasSelection)
                foreach (IXRSelectInteractable item in hand.interactablesSelected)
                    if (item is XRGrabInteractable) return true;
        return GetComponent<FinishingBoxingWorkflowManager>()?.WorkshopMenuLaceHeld == true;
    }

    private void Resume()
    {
        if (!open) return;
        pausedTotal += Time.unscaledTimeAsDouble - pausedAt;
        open = false;
        Time.timeScale = previousTimeScale;
        if (panel != null) panel.gameObject.SetActive(false);
        foreach (var manager in managers)
            if (manager != null) manager.selectFilters.Remove(this);
        managers.Clear();
        foreach (var provider in suspendedLocomotion)
            if (provider != null) provider.enabled = true;
        suspendedLocomotion.Clear();
        foreach (var raycaster in suspendedRaycasters)
            if (raycaster != null) raycaster.enabled = true;
        suspendedRaycasters.Clear();
        foreach (var source in suspendedSources)
            if (source != null && source.isActiveAndEnabled) source.UnPause();
        suspendedSources.Clear();
        PlayerPrefs.Save();
    }

    private void BindCanvas(WorkshopSettingsCanvas canvas)
    {
        view = canvas;
        panel = (RectTransform)view.transform;
        panel.gameObject.SetActive(false);
        for (int i = 0; i < view.categoryButtons.Length; i++)
        {
            int category = i;
            view.categoryButtons[i].onClick.AddListener(() => ShowCategory(category));
        }
        view.resumeButton.onClick.AddListener(Resume);
        view.returnButton.onClick.AddListener(ReturnToStation);
        view.resetHeightButton.onClick.AddListener(ResetViewHeight);
        view.scoringButton.onClick.AddListener(OpenScoring);
        view.restartButton.onClick.AddListener(() => AskConfirmation(true));
        view.exitButton.onClick.AddListener(() => AskConfirmation(false));
        view.backButton.onClick.AddListener(() => ShowCategory(selectedCategory));
        view.confirmButton.onClick.AddListener(() => confirmation?.Invoke());
        view.previousGuideButton.onClick.AddListener(() => ShowGuide(guideIndex - 1));
        view.nextGuideButton.onClick.AddListener(() => ShowGuide(guideIndex + 1));
        MariSoleSettingsLayout.ConfigureModule(view, IsTutorial);
        view.creditsBody.text = MariSolePanelCopy.Clean(view.credits);
        BindVolume(view.masterSlider, view.masterLabel, masterGain, value =>
        {
            masterGain = value;
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(MasterPreference, value);
        });
        BindVolume(view.musicSlider, view.musicLabel, musicGain, value =>
        {
            musicGain = value;
            PlayerPrefs.SetFloat(MusicPreference, value);
            if (music != null && !IsTutorial) music.volume = musicBaseVolume * value;
            GetComponent<MariSoleTutorialManager>()?.ApplySettingsAudio();
        });
        BindVolume(view.effectsSlider, view.effectsLabel, effectsGain, value =>
        {
            effectsGain = value;
            PlayerPrefs.SetFloat(EffectsPreference, value);
            foreach (var pair in loopGains)
                if (pair.Key != null) pair.Key.volume = pair.Value * value;
        });
        BindVolume(view.voiceSlider, view.voiceLabel, voiceGain, value =>
        {
            voiceGain = value;
            PlayerPrefs.SetFloat(VoicePreference, value);
            GetComponent<MariSoleTutorialManager>()?.ApplySettingsAudio();
        });
        ShowGuide(0);
        ShowCategory(0);
    }

    private void ShowCategory(int category)
    {
        selectedCategory = Mathf.Clamp(category, 0, 3);
        confirmation = null;
        view.detail.gameObject.SetActive(false);
        view.exitButton.interactable = true;
        for (int i = 0; i < 4; i++)
        {
            view.categoryPages[i].gameObject.SetActive(i == selectedCategory);
            var button = view.categoryButtons[i];
            button.interactable = true;
            button.GetComponent<Image>().color = i == selectedCategory ? Accent : ButtonColor;
            button.GetComponentInChildren<TMP_Text>(true).color = i == selectedCategory ? Background : Ink;
        }
    }

    private void ShowGuide(int index)
    {
        guideIndex = (index + 4) % 4;
        string[] titles = { "Move", "Look around", "Grab & release", "Select & use" };
        string[] instructions = {
            "<b>LEFT THUMBSTICK</b>\n\nUse the left thumbstick to move.",
            "<b>RIGHT THUMBSTICK</b>\n\nUse the right thumbstick to turn. Turn your head to look around.",
            "<b>GRIP BUTTON</b>\n\nHold Grip to pick up a tool. Release Grip to put it down.",
            "<b>INDEX TRIGGER</b>\n\nPoint at a button and press Trigger to select it."
        };
        view.guideTitle.text = titles[guideIndex];
        view.guideBody.text = instructions[guideIndex];
        view.guideCounter.text = (guideIndex + 1) + " / 4";
        view.guideImage.texture = view.controllerPictures != null && guideIndex < view.controllerPictures.Length
            ? view.controllerPictures[guideIndex] : null;
        view.guideImage.enabled = view.guideImage.texture != null;
    }

    private void AskConfirmation(bool restart)
    {
        foreach (var page in view.categoryPages) page.gameObject.SetActive(false);
        view.detail.gameObject.SetActive(true);
        foreach (var button in view.categoryButtons) button.interactable = false;
        view.exitButton.interactable = false;
        view.detailTitle.text = restart ? (IsTutorial ? "Restart Tutorial?" : view.restartTitle) : view.exitTitle;
        view.detailBody.text = restart
            ? (IsTutorial ? "This starts the Tutorial again from the welcome lesson. Your current lesson progress will be cleared." : view.restartMessage)
            : (IsTutorial ? "This leaves the Tutorial and returns to the Main Menu. Your current lesson progress will not be kept." : view.exitMessage);
        view.confirmButton.gameObject.SetActive(true);
        view.confirmButton.interactable = true;
        SetButtonLabel(view.backButton, "Cancel");
        SetButtonLabel(view.confirmButton, restart ? "Restart" : "Exit to Menu");
        confirmation = () => ConfirmSceneChange(restart);
    }

    private void ConfirmSceneChange(bool restart)
    {
        if (changingScene || MariSoleSceneLoader.IsLoading) return;
        int currentIndex = gameObject.scene.buildIndex;
        if ((restart && currentIndex < 0) || (!restart && !Application.CanStreamedLevelBeLoaded(MainMenuScene)))
        {
            view.detailBody.text = "The target scene is not in the build scene list.";
            view.confirmButton.interactable = false;
            return;
        }
        changingScene = true;
        Resume();
        if (restart)
        {
            if (!IsTutorial) WorkshopSessionManager.BeginReplay();
            MariSoleSceneLoader.Load(currentIndex);
        }
        else
        {
            LeatherMaterialSelection.Clear();
            MariSoleSceneLoader.Load(MainMenuScene);
        }
    }

    private void ReturnToStation()
    {
        if (!open || changingScene) return;
        var session = GetComponent<WorkshopSessionManager>();
        if (session != null && WorkshopStationReturn.TryMove(gameObject.scene, session.CurrentProcess, view)) Resume();
        else view.status.text = view.returnUnavailableMessage;
    }

    private void ResetViewHeight()
    {
        if (!open || changingScene) return;
        if (WorkshopViewHeight.TryReset(Camera.main, view.viewHeightFloors)) Resume();
        else view.status.text = view.viewHeightUnavailableMessage;
    }

    private void OpenScoring()
    {
        foreach (var page in view.categoryPages) page.gameObject.SetActive(false);
        view.detail.gameObject.SetActive(true);
        view.detailTitle.text = view.scoringTitle;
        view.detailBody.text = WorkshopGuidanceMode.IsGuided ? view.guidedScoring : view.unguidedScoring;
        view.confirmButton.gameObject.SetActive(false);
        SetButtonLabel(view.backButton, "Back");
    }

    private static void BindVolume(Slider slider, TMP_Text label, float initial, Action<float> apply)
    {
        string title = label.text.Split(new[] { "  " }, StringSplitOptions.None)[0];
        void SetLabel(float value) => label.text = title + "  " + Mathf.RoundToInt(value * 100) + "%";
        slider.SetValueWithoutNotify(initial);
        SetLabel(initial);
        slider.onValueChanged.AddListener(value => { SetLabel(value); apply(value); });
    }

    private static void SetButtonLabel(Button button, string text) =>
        button.GetComponentInChildren<TMP_Text>(true).text = text;
}
