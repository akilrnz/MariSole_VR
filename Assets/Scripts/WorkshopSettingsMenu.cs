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
using UnityEngine.XR.Interaction.Toolkit.UI;

[DisallowMultipleComponent]
internal sealed class WorkshopSettingsMenu : MonoBehaviour, IXRSelectFilter
{
    private const string MusicPreference = "MariSole.Workshop.Music";
    private const string EffectsPreference = "MariSole.Workshop.Effects";
    private const string MainMenuScene = "Start Scene";
    private static readonly Color Background = new(0.15f, 0.075f, 0.04f, 0.98f);
    private static readonly Color ButtonColor = new(0.31f, 0.16f, 0.085f, 1f);
    private static readonly Color Ink = new(1f, 0.86f, 0.64f, 1f);

    private static WorkshopSettingsMenu instance;
    private InputAction menuAction;
    private RectTransform panel, home, detail;
    private WorkshopSettingsCanvas view;
    private TMP_Text message, detailTitle, detailBody;
    private Button confirmButton;
    private Action confirmation;
    private AudioSource music;
    private float musicBaseVolume, musicGain, effectsGain, previousTimeScale;
    private bool open, changingScene;
    private double pausedAt, pausedTotal;
    private readonly List<XRInteractionManager> managers = new();
    private readonly List<BaseRaycaster> suspendedRaycasters = new();
    private readonly List<AudioSource> suspendedSources = new();
    private readonly Dictionary<AudioSource, float> loopGains = new();

    internal static bool IsOpen => instance != null && instance.open;
    internal static double ActiveClock
    {
        get
        {
            double now = Time.unscaledTimeAsDouble;
            return instance == null ? now : (instance.open ? instance.pausedAt : now) - instance.pausedTotal;
        }
    }
    internal static float EffectGain => instance != null ? instance.effectsGain : 1f;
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
        menuAction = new InputAction("Workshop menu", InputActionType.Button);
        menuAction.AddBinding("<XRController>{LeftHand}/menuButton");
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
            if (source.gameObject.scene == gameObject.scene && source.name == "Workshop Background Music")
            {
                music = source;
                musicBaseVolume = source.volume;
                music.volume = musicBaseVolume * musicGain;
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
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (changingScene || menuAction?.WasPressedThisFrame() != true) return;
        if (open) Resume();
        else Open();
    }

    private void Open()
    {
        Camera head = Camera.main;
        if (head == null) return;
        if (HandsAreBusy())
        {
            WorkshopEditablePanels.Instance?.ShowToast("Put down the held item, then press Left Menu again.");
            return;
        }

        if (panel == null) BindCanvas(CreateCanvas(transform));
        Canvas canvas = panel.GetComponent<Canvas>();
        canvas.worldCamera = head;
        Vector3 forward = Vector3.ProjectOnPlane(head.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        panel.SetPositionAndRotation(head.transform.position + forward * view.viewDistance + Vector3.up * view.heightOffset,
            Quaternion.LookRotation(forward, Vector3.up));
        foreach (var manager in FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
        {
            manager.selectFilters.Add(this);
            managers.Add(manager);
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
        message.text = view.pausedMessage;
        ShowHome();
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
        foreach (BaseRaycaster raycaster in suspendedRaycasters)
            if (raycaster != null) raycaster.enabled = true;
        suspendedRaycasters.Clear();
        foreach (AudioSource source in suspendedSources)
            if (source != null && source.isActiveAndEnabled) source.UnPause();
        suspendedSources.Clear();
        PlayerPrefs.Save();
    }

    private void ConfirmSceneChange(bool restart)
    {
        int currentIndex = gameObject.scene.buildIndex;
        if ((restart && currentIndex < 0) || (!restart && !Application.CanStreamedLevelBeLoaded(MainMenuScene)))
        {
            detailBody.text = "The target scene is not in the build scene list.";
            confirmButton.interactable = false;
            return;
        }

        changingScene = true;
        Resume();
        if (restart)
        {
            WorkshopSessionManager.BeginReplay();
            SceneManager.LoadSceneAsync(currentIndex, LoadSceneMode.Single);
        }
        else
        {
            LeatherMaterialSelection.Clear();
            SceneManager.LoadSceneAsync(MainMenuScene, LoadSceneMode.Single);
        }
    }

    private void BindCanvas(WorkshopSettingsCanvas canvas)
    {
        view = canvas;
        panel = (RectTransform)view.transform;
        panel.gameObject.SetActive(false);
        home = view.home;
        detail = view.detail;
        message = view.status;
        detailTitle = view.detailTitle;
        detailBody = view.detailBody;
        confirmButton = view.confirmButton;
        view.resumeButton.onClick.AddListener(Resume);
        view.returnButton.onClick.AddListener(ReturnToStation);
        EnsureHeightButton(view).onClick.AddListener(ResetViewHeight);
        view.scoringButton.onClick.AddListener(OpenScoring);
        view.restartButton.onClick.AddListener(() => AskConfirmation(true));
        view.exitButton.onClick.AddListener(() => AskConfirmation(false));
        view.backButton.onClick.AddListener(ShowHome);
        confirmButton.onClick.AddListener(() => confirmation?.Invoke());
        BindVolume(view.musicSlider, view.musicLabel, musicGain, value =>
        {
            musicGain = value;
            PlayerPrefs.SetFloat(MusicPreference, value);
            if (music != null) music.volume = musicBaseVolume * value;
        });
        BindVolume(view.effectsSlider, view.effectsLabel, effectsGain, value =>
        {
            effectsGain = value;
            PlayerPrefs.SetFloat(EffectsPreference, value);
            foreach (var pair in loopGains)
                if (pair.Key != null) pair.Key.volume = pair.Value * value;
        });
    }

    private void ReturnToStation()
    {
        if (!open || changingScene) return;
        var session = GetComponent<WorkshopSessionManager>();
        if (session != null && WorkshopStationReturn.TryMove(gameObject.scene, session.CurrentProcess, view))
            Resume();
        else
            message.text = view.returnUnavailableMessage;
    }

    private void ResetViewHeight()
    {
        if (!open || changingScene) return;
        if (WorkshopViewHeight.TryReset(Camera.main, view.viewHeightFloors))
            Resume();
        else
            message.text = view.viewHeightUnavailableMessage;
    }

    internal static Button EnsureHeightButton(WorkshopSettingsCanvas settings)
    {
        if (settings.resetHeightButton != null)
        {
            var existing = settings.resetHeightButton;
            if (existing.name == "Reset View Height") existing.name = "Reset View";
            var label = existing.transform.Find("Label")?.GetComponent<TMP_Text>();
            if (label != null && label.text == "Reset View Height") label.text = "Reset View";
            return existing;
        }
        // Split the Resume row; leave the Return to Current Station button exactly where it is.
        var resume = (RectTransform)settings.resumeButton.transform;
        const float gap = 16f;
        float width = resume.rect.width;
        float height = Mathf.Max(40f, resume.rect.height);
        float half = Mathf.Max(125f, (width - gap) / 2f);
        var parent = (RectTransform)resume.parent;
        Vector3 rowCenter = parent.InverseTransformPoint(resume.TransformPoint(resume.rect.center));
        Vector3 right = rowCenter + Vector3.right * ((half + gap) / 2f);
        var button = MakeButton(parent, "Reset View", Vector2.zero, new Vector2(half, height));
        var resetRect = (RectTransform)button.transform;
        if (width >= 2f * half + gap - 0.01f)
        {
            resume.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, half);
            Vector3 left = rowCenter - Vector3.right * ((half + gap) / 2f);
            resume.localPosition += left - parent.InverseTransformPoint(resume.TransformPoint(resume.rect.center));
            if (resume.Find("Label") is RectTransform label)
                label.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, half - 12f);
        }
        else
            right = rowCenter + Vector3.right * ((width + half) / 2f + gap);
        resetRect.localPosition = right;
        resetRect.SetSiblingIndex(resume.GetSiblingIndex() + 1);
        return settings.resetHeightButton = button;
    }

    internal static WorkshopSettingsCanvas CreateCanvas(Transform parent = null)
    {
        var canvas = new GameObject("Workshop Settings Canvas", typeof(RectTransform), typeof(Canvas),
            typeof(TrackedDeviceGraphicRaycaster), typeof(WorkshopSettingsCanvas));
        if (parent != null) canvas.transform.SetParent(parent, false);
        var settings = canvas.GetComponent<WorkshopSettingsCanvas>();
        var panel = (RectTransform)canvas.transform;
        panel.sizeDelta = new Vector2(780, 760);
        panel.localScale = Vector3.one * 0.00125f;
        canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        canvas.GetComponent<Canvas>().sortingOrder = 200;
        Image card = ImageAt(panel, "Leather Panel", Vector2.zero, panel.sizeDelta, Background, true);
        TextAt(card.rectTransform, "Title", "WORKSHOP SETTINGS", 44, new Vector2(0, 313), new Vector2(710, 65));
        settings.status = TextAt(card.rectTransform, "Status", settings.pausedMessage, 24,
            new Vector2(0, 257), new Vector2(710, 41));
        var home = settings.home = RectAt(card.rectTransform, "Settings controls", Vector2.zero, panel.sizeDelta);
        var detail = settings.detail = RectAt(card.rectTransform, "Settings detail", Vector2.zero, panel.sizeDelta);
        settings.resumeButton = MakeButton(home, "Resume Workshop", new Vector2(0, 188), new Vector2(635, 58));
        EnsureHeightButton(settings);
        settings.returnButton = MakeButton(home, "Return to Current Station", new Vector2(0, 118), new Vector2(635, 58));
        settings.musicSlider = AudioRow(home, "Background Music", 35, out settings.musicLabel);
        settings.effectsSlider = AudioRow(home, "Tool & Interaction Sounds", -58, out settings.effectsLabel);
        settings.scoringButton = MakeButton(home, "Scoring Mechanics", new Vector2(0, -149), new Vector2(635, 58));
        settings.restartButton = MakeButton(home, "Restart Workshop", new Vector2(-164, -231), new Vector2(307, 60));
        settings.exitButton = MakeButton(home, "Exit to Main Menu", new Vector2(164, -231), new Vector2(307, 60));
        TextAt(home, "Close shortcut", "Press Left Menu again to resume", 20, new Vector2(0, -312), new Vector2(700, 35));
        settings.detailTitle = TextAt(detail, "Detail title", settings.scoringTitle, 31, new Vector2(0, 155), new Vector2(675, 52));
        settings.detailBody = TextAt(detail, "Detail content", settings.unguidedScoring, 26, new Vector2(0, -14), new Vector2(650, 255));
        settings.backButton = MakeButton(detail, "Back", new Vector2(-162, -225), new Vector2(302, 58));
        settings.confirmButton = MakeButton(detail, "Confirm", new Vector2(162, -225), new Vector2(302, 58));
        detail.gameObject.SetActive(false);
        return settings;
    }

    private void ShowHome()
    {
        confirmation = null;
        detail.gameObject.SetActive(false);
        home.gameObject.SetActive(true);
    }

    private void AskConfirmation(bool restart)
    {
        home.gameObject.SetActive(false);
        detail.gameObject.SetActive(true);
        detailTitle.text = restart ? view.restartTitle : view.exitTitle;
        detailBody.text = restart ? view.restartMessage : view.exitMessage;
        confirmButton.gameObject.SetActive(true);
        confirmButton.interactable = true;
        confirmation = () => ConfirmSceneChange(restart);
    }

    private void OpenScoring()
    {
        home.gameObject.SetActive(false);
        detail.gameObject.SetActive(true);
        detailTitle.text = view.scoringTitle;
        confirmButton.gameObject.SetActive(false);
        detailBody.text = WorkshopGuidanceMode.IsGuided ? view.guidedScoring : view.unguidedScoring;
    }

    private static Slider AudioRow(RectTransform parent, string title, float y, out TMP_Text label)
    {
        label = TextAt(parent, title, title, 24,
            new Vector2(0, y + 18), new Vector2(635, 34));
        Image track = ImageAt(parent, title + " slider", new Vector2(0, y - 16), new Vector2(555, 19),
            new Color(0.25f, 0.14f, 0.075f), true);
        Slider slider = track.gameObject.AddComponent<Slider>();
        Image fill = ImageAt(track.rectTransform, "Fill", Vector2.zero, Vector2.zero, Ink, false);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
        Image handle = ImageAt(track.rectTransform, "Handle", Vector2.zero, new Vector2(34, 39), Color.white, true);
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        return slider;
    }

    private static void BindVolume(Slider slider, TMP_Text label, float initial, Action<float> apply)
    {
        string title = label.text;
        void SetLabel(float value) => label.text = title + "  " + Mathf.RoundToInt(value * 100) + "%";
        slider.SetValueWithoutNotify(initial);
        SetLabel(initial);
        slider.onValueChanged.AddListener(value =>
        {
            SetLabel(value);
            apply(value);
        });
    }

    private static Button MakeButton(RectTransform parent, string label, Vector2 position, Vector2 size)
    {
        Image image = ImageAt(parent, label, position, size, ButtonColor, true);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        TextAt(image.rectTransform, "Label", label, 26, Vector2.zero, size - new Vector2(12, 6));
        return button;
    }

    private static RectTransform RectAt(RectTransform parent, string name, Vector2 position, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image ImageAt(RectTransform parent, string name, Vector2 position, Vector2 size, Color color, bool hit)
    {
        Image image = RectAt(parent, name, position, size).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = hit;
        return image;
    }

    private static TMP_Text TextAt(RectTransform parent, string name, string value, float size, Vector2 position, Vector2 bounds)
    {
        var label = RectAt(parent, name, position, bounds).gameObject.AddComponent<TextMeshProUGUI>();
        label.text = value;
        label.fontSize = label.fontSizeMax = size;
        label.fontSizeMin = size * 0.7f;
        label.enableAutoSizing = true;
        label.color = Ink;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }
}
