using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public enum MariSoleTutorialState
{
    Welcome,
    Marker1,
    Look,
    Marker2,
    Grab,
    Complete
}

[DisallowMultipleComponent]
public sealed class MariSoleTutorialManager : MonoBehaviour
{
    [Header("Player and presentation")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Transform mainPanelAnchor;
    [SerializeField] private GameObject objectivesCanvas;
    [SerializeField] private TMP_Text objectivesText;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private TMP_Text countdownText;
    [SerializeField] private GameObject[] panels = new GameObject[6];
    [SerializeField] private XRSimpleInteractable enterWorkshopButton;

    [Header("Panel narration")]
    [SerializeField] private AudioSource narrationSource;
    [SerializeField] private AudioSource backgroundMusic;
    [SerializeField] private AudioClip welcomeNarration;
    [SerializeField] private AudioClip highlightedAreaNarration;
    [SerializeField] private AudioClip highlightedAreaCongratsNarration;
    [SerializeField] private AudioClip lookAroundNarration;
    [SerializeField] private AudioClip lookAroundCongratsNarration;
    [SerializeField] private AudioClip nextAreaNarration;
    [SerializeField] private AudioClip nextAreaCongratsNarration;
    [SerializeField] private AudioClip grabNarration;
    [SerializeField] private AudioClip grabSecondPromptNarration;
    [SerializeField] private AudioClip grabCongratsNarration;
    [SerializeField] private AudioClip tutorialCompleteNarration;
    [SerializeField, Min(0.5f)] private float feedbackFallbackSeconds = 4f;
    [SerializeField, Min(0f)] private float narrationEndPauseSeconds = 0.35f;

    [Header("Welcome timing")]
    [Tooltip("Used only when no Welcome narration clip is assigned.")]
    [SerializeField, Min(0.5f)] private float welcomeSeconds = 3f;
    [SerializeField, Min(0f)] private float welcomePostNarrationDelay = 3f;
    [SerializeField, Min(0.1f)] private float panelFollowSpeed = 6f;
    [SerializeField, Min(0.5f)] private float panelDistance = 1.9f;
    [SerializeField] private float panelHorizontalOffset;
    [SerializeField] private float panelVerticalOffset = -0.05f;
    [SerializeField, Min(0.0001f)] private float panelScale = 0.0018f;
    [SerializeField] private bool followPlayer = true;
    [SerializeField, Range(-180f, 180f)] private float panelYawOffset;

    [Header("Ordered objectives")]
    [SerializeField] private MariSoleMovementMarker[] movementMarkers =
        new MariSoleMovementMarker[2];
    [SerializeField] private XRGrabInteractable[] grabTargets =
        System.Array.Empty<XRGrabInteractable>();
    [SerializeField] private GameObject tableGrabIndicator;

    [Header("Completion")]
    [SerializeField] private string nextSceneName = "Workshop Module";
    [SerializeField, Range(0.25f, 0.95f)] private float turnStickThreshold = 0.65f;
    [SerializeField, Min(0.1f)] private float turnStickHoldSeconds = 0.3f;

    // Marker 1, Look/Turn, Marker 2, Grab.
    private readonly bool[] completed = new bool[4];
    private MariSoleTutorialState state = MariSoleTutorialState.Welcome;
    private InputDevice rightController;
    private float turnStickTimer;
    private float stateTimer;
    private int displayedCountdownSecond = -1;
    private bool panelDisplayFinished;
    private bool panelPositionInitialized;
    private GameObject feedbackPanel;
    private TMP_Text feedbackTitle;
    private TMP_Text feedbackBody;
    private Coroutine feedbackRoutine;
    private bool feedbackActive;
    private float narrationBaseVolume = 1f;
    private TMP_Text settingsHint;
    private float settingsHintUntil;
    private readonly HashSet<int> grabbedObjectIds = new();
    private readonly List<Behaviour> welcomeDisabledMoveProviders = new();

    public MariSoleTutorialState CurrentState => state;

    private void OnValidate()
    {
        if (Application.isPlaying)
            return;

        playerCamera ??= Camera.main;
        panelPositionInitialized = false;
        FollowPlayer(true);
    }

    private void Awake()
    {
        if (GetComponent<WorkshopSettingsMenu>() == null)
            gameObject.AddComponent<WorkshopSettingsMenu>();
        playerCamera ??= Camera.main;
        EnsureInteractionManagerIsActive();
        EnsureNarrationSource();
        narrationBaseVolume = narrationSource.volume;
        ApplySettingsAudio();
        CreateFeedbackPanel();
        BindEvents();
        SetState(MariSoleTutorialState.Welcome);
        if (backgroundMusic != null && backgroundMusic.clip != null)
        {
            backgroundMusic.volume = TutorialMusicVolume();
            backgroundMusic.Play();
        }
    }

    private void OnDestroy()
    {
        UnbindEvents();
        if (feedbackRoutine != null)
            StopCoroutine(feedbackRoutine);
        narrationSource?.Stop();
        SetWelcomeMovementEnabled(true);
    }

    private void Update()
    {
        if (settingsHint != null && settingsHint.gameObject.activeSelf && Time.unscaledTime >= settingsHintUntil)
            settingsHint.gameObject.SetActive(false);
        if (WorkshopSettingsMenu.IsOpen || MariSoleSceneLoader.IsLoading) return;
        if (!feedbackActive && state == MariSoleTutorialState.Look)
            UpdateRightStickLookObjective();

        UpdateWelcomeStep();
    }

    private void LateUpdate()
    {
        if (WorkshopSettingsMenu.IsOpen || MariSoleSceneLoader.IsLoading) return;
        if (narrationSource != null) narrationSource.volume = narrationBaseVolume * WorkshopSettingsMenu.VoiceGain;
        FollowPlayer();
        if (backgroundMusic != null)
            backgroundMusic.volume = Mathf.MoveTowards(
                backgroundMusic.volume, TutorialMusicVolume(), 0.2f * Time.unscaledDeltaTime);
    }

    private float TutorialMusicVolume() =>
        (narrationSource != null && narrationSource.isPlaying ? 0.025f : 0.06f) * WorkshopSettingsMenu.MusicGain;

    internal void ApplySettingsAudio()
    {
        if (narrationSource != null) narrationSource.volume = narrationBaseVolume * WorkshopSettingsMenu.VoiceGain;
        if (backgroundMusic != null) backgroundMusic.volume = TutorialMusicVolume();
    }

    internal void ShowSettingsHint()
    {
        if (mainPanelAnchor == null) return;
        if (settingsHint == null)
        {
            var go = new GameObject("Settings Hint", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(mainPanelAnchor, false);
            settingsHint = go.GetComponent<TMP_Text>();
            settingsHint.rectTransform.anchoredPosition = new Vector2(0f, -350f);
            settingsHint.rectTransform.sizeDelta = new Vector2(840f, 65f);
            settingsHint.fontSize = 27f;
            settingsHint.color = new Color(1f, 0.86f, 0.64f);
            settingsHint.alignment = TextAlignmentOptions.Center;
            settingsHint.raycastTarget = false;
        }
        settingsHint.text = "Put down the held tool, then press Y again.";
        settingsHint.gameObject.SetActive(true);
        settingsHintUntil = Time.unscaledTime + 4f;
    }

    public void ReachMarker(int markerIndex)
    {
        if (feedbackActive || WorkshopSettingsMenu.IsOpen || MariSoleSceneLoader.IsLoading)
            return;

        int expected = state switch
        {
            MariSoleTutorialState.Marker1 => 0,
            MariSoleTutorialState.Marker2 => 1,
            _ => -1
        };

        if (markerIndex != expected)
            return;

        int completionIndex = markerIndex == 0 ? 0 : 2;
        completed[completionIndex] = true;
        movementMarkers[markerIndex]?.SetVisualState(
            MariSoleMarkerVisualState.Completed);

        if (markerIndex == 0)
        {
            ShowFeedback(
                "NICE WORK!",
                "Before moving to the next highlighted area, let's practice looking around using the right thumbstick.",
                highlightedAreaCongratsNarration,
                MariSoleTutorialState.Look);
        }
        else
        {
            ShowFeedback(
                "WELL DONE!",
                "You can now move around and explore the environment using the thumbsticks.",
                nextAreaCongratsNarration,
                MariSoleTutorialState.Grab);
        }
    }

    public void EnterWorkshop()
    {
        if (state != MariSoleTutorialState.Complete || WorkshopSettingsMenu.IsOpen || MariSoleSceneLoader.IsLoading)
            return;

        if (!Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError(
                $"Tutorial complete, but scene '{nextSceneName}' is not enabled in Build Settings.");
            return;
        }

        MariSoleSceneLoader.Load(nextSceneName);
    }

    private void BindEvents()
    {
        enterWorkshopButton?.selectEntered.AddListener(OnEnterWorkshopSelected);
        foreach (XRGrabInteractable target in grabTargets)
            target?.selectEntered.AddListener(OnGrabbed);
    }

    private void UnbindEvents()
    {
        enterWorkshopButton?.selectEntered.RemoveListener(OnEnterWorkshopSelected);
        foreach (XRGrabInteractable target in grabTargets)
            target?.selectEntered.RemoveListener(OnGrabbed);
    }

    private void OnEnterWorkshopSelected(SelectEnterEventArgs args) =>
        EnterWorkshop();

    private void UpdateWelcomeStep()
    {
        if (feedbackActive || state != MariSoleTutorialState.Welcome)
        {
            if (countdownText != null)
                countdownText.gameObject.SetActive(false);
            return;
        }

        bool welcomeIsPlaying = welcomeNarration != null &&
                                narrationSource != null &&
                                narrationSource.clip == welcomeNarration &&
                                narrationSource.isPlaying;
        if (welcomeIsPlaying)
        {
            // Start the post-narration delay only after actual playback has stopped.
            stateTimer = 0f;
            if (countdownText != null)
                countdownText.gameObject.SetActive(false);
            return;
        }

        stateTimer += Time.unscaledDeltaTime;
        float duration = welcomeNarration != null
            ? welcomePostNarrationDelay
            : welcomeSeconds;
        float remaining = Mathf.Max(0f, duration - stateTimer);
        int remainingSecond = Mathf.CeilToInt(remaining);

        if (countdownText != null && displayedCountdownSecond != remainingSecond)
        {
            displayedCountdownSecond = remainingSecond;
            countdownText.gameObject.SetActive(true);
            countdownText.text = $"Continuing in {remainingSecond}...";
        }

        if (stateTimer >= duration)
            SetState(MariSoleTutorialState.Marker1);
    }

    private void UpdateRightStickLookObjective()
    {
        if (!rightController.isValid)
            rightController = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

        bool movedStick = rightController.isValid &&
                          rightController.TryGetFeatureValue(
                              CommonUsages.primary2DAxis,
                              out Vector2 axis) &&
                          Mathf.Abs(axis.x) >= turnStickThreshold;

        turnStickTimer = movedStick
            ? turnStickTimer + Time.unscaledDeltaTime
            : 0f;

        if (turnStickTimer < turnStickHoldSeconds)
            return;

        completed[1] = true;
        turnStickTimer = 0f;
        ShowFeedback(
            "GREAT JOB!",
            "You now know how to move and look around using the thumbsticks.",
            lookAroundCongratsNarration,
            MariSoleTutorialState.Marker2);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        if (WorkshopSettingsMenu.IsOpen || MariSoleSceneLoader.IsLoading || state != MariSoleTutorialState.Grab || feedbackActive || args?.interactableObject == null)
            return;

        int grabbedId = args.interactableObject.transform.GetInstanceID();
        if (!grabbedObjectIds.Add(grabbedId))
            return;

        if (grabbedObjectIds.Count == 1)
        {
            ShowFeedback(
                "NICE!",
                "Now, try grabbing one more tool.",
                grabSecondPromptNarration,
                null);
            return;
        }

        completed[3] = true;
        if (tableGrabIndicator != null)
            tableGrabIndicator.SetActive(false);
        ShowFeedback(
            "GREAT WORK!",
            "You now know how to pick up objects using your VR controllers.",
            grabCongratsNarration,
            MariSoleTutorialState.Complete);
    }

    private void SetState(MariSoleTutorialState next)
    {
        MariSoleTutorialState previous = state;
        feedbackActive = false;
        if (feedbackPanel != null)
            feedbackPanel.SetActive(false);

        bool keepPanelTimer = state != next &&
                              GetPanelIndex(state) == GetPanelIndex(next);
        state = next;
        SetWelcomeMovementEnabled(next != MariSoleTutorialState.Welcome);
        if (next == MariSoleTutorialState.Grab && previous != MariSoleTutorialState.Grab)
            grabbedObjectIds.Clear();
        turnStickTimer = 0f;
        if (!keepPanelTimer)
        {
            stateTimer = 0f;
            displayedCountdownSecond = -1;
            panelDisplayFinished = false;
        }

        foreach (GameObject panel in panels)
            if (panel != null)
                panel.SetActive(false);

        int panelIndex = GetPanelIndex(next);

        if (panelIndex >= 0 && panels[panelIndex] != null)
            panels[panelIndex].SetActive(true);

        if (countdownText != null && next != MariSoleTutorialState.Welcome)
            countdownText.gameObject.SetActive(false);

        if (objectivesCanvas != null)
        {
            objectivesCanvas.SetActive(
                next != MariSoleTutorialState.Welcome &&
                next != MariSoleTutorialState.Complete);
        }

        for (int i = 0; i < movementMarkers.Length; i++)
        {
            bool current = (next == MariSoleTutorialState.Marker1 && i == 0) ||
                           (next == MariSoleTutorialState.Marker2 && i == 1);
            int completionIndex = i == 0 ? 0 : 2;
            movementMarkers[i]?.SetVisualState(current
                ? MariSoleMarkerVisualState.Active
                : completed[completionIndex]
                    ? MariSoleMarkerVisualState.Completed
                    : MariSoleMarkerVisualState.Inactive);
        }

        bool grabStep = next == MariSoleTutorialState.Grab;
        if (tableGrabIndicator != null)
            tableGrabIndicator.SetActive(grabStep);

        FollowPlayer(true);
        UpdateObjectives();
        PlayNarration(GetNarration(next));
    }

    private void SetWelcomeMovementEnabled(bool enabled)
    {
        if (enabled)
        {
            foreach (Behaviour provider in welcomeDisabledMoveProviders)
                if (provider != null)
                    provider.enabled = true;
            welcomeDisabledMoveProviders.Clear();
            return;
        }

        if (welcomeDisabledMoveProviders.Count > 0)
            return;

        Behaviour[] behaviours = FindObjectsByType<Behaviour>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        foreach (Behaviour behaviour in behaviours)
        {
            if (behaviour == null || !behaviour.enabled || !IsContinuousMoveProvider(behaviour))
                continue;

            behaviour.enabled = false;
            welcomeDisabledMoveProviders.Add(behaviour);
        }
    }

    private static bool IsContinuousMoveProvider(Behaviour behaviour)
    {
        for (System.Type type = behaviour.GetType(); type != null; type = type.BaseType)
            if (type.Name == "ContinuousMoveProvider")
                return true;

        return false;
    }

    private void EnsureNarrationSource()
    {
        if (narrationSource == null)
            narrationSource = GetComponent<AudioSource>();
        if (narrationSource == null)
            narrationSource = gameObject.AddComponent<AudioSource>();

        narrationSource.playOnAwake = false;
        narrationSource.loop = false;
        narrationSource.spatialBlend = 0f;
    }

    private void CreateFeedbackPanel()
    {
        if (panels == null || panels.Length == 0 || panels[0] == null)
            return;

        feedbackPanel = Instantiate(panels[0], panels[0].transform.parent);
        feedbackPanel.name = "FeedbackPanel";
        Transform musicCredit = feedbackPanel.transform.Find("Music Credit");
        if (musicCredit != null) musicCredit.gameObject.SetActive(false);
        feedbackTitle = feedbackPanel.transform.Find("Title")?.GetComponent<TMP_Text>();
        feedbackBody = feedbackPanel.transform.Find("Instructions")?.GetComponent<TMP_Text>();
        TMP_Text feedbackLabel = feedbackPanel.transform.Find("Step Label")?.GetComponent<TMP_Text>();
        if (feedbackLabel != null) feedbackLabel.text = "PROGRESS UPDATE";
        TMP_Text feedbackHint = feedbackPanel.transform.Find("Control Hint")?.GetComponent<TMP_Text>();
        if (feedbackHint != null) feedbackHint.text = "Listen to the voice guide";
        foreach (Transform child in feedbackPanel.transform)
            if (child.name.StartsWith("Lesson Progress ")) child.gameObject.SetActive(false);
        feedbackPanel.SetActive(false);
    }

    private float PresentationDuration(AudioClip clip, float fallbackSeconds)
    {
        return clip != null
            ? clip.length + narrationEndPauseSeconds
            : fallbackSeconds;
    }

    private AudioClip GetNarration(MariSoleTutorialState tutorialState)
    {
        return tutorialState switch
        {
            MariSoleTutorialState.Welcome => welcomeNarration,
            MariSoleTutorialState.Marker1 => highlightedAreaNarration,
            MariSoleTutorialState.Look => lookAroundNarration,
            MariSoleTutorialState.Marker2 => nextAreaNarration,
            MariSoleTutorialState.Grab => grabNarration,
            MariSoleTutorialState.Complete => tutorialCompleteNarration,
            _ => null
        };
    }

    private void PlayNarration(AudioClip clip)
    {
        if (narrationSource == null)
            return;

        narrationSource.Stop();
        narrationSource.clip = clip;
        if (clip != null)
            narrationSource.Play();
    }

    private void ShowFeedback(
        string title,
        string body,
        AudioClip narration,
        MariSoleTutorialState? nextState)
    {
        feedbackActive = true;
        panelDisplayFinished = true;

        foreach (GameObject panel in panels)
            if (panel != null)
                panel.SetActive(false);

        if (countdownText != null)
            countdownText.gameObject.SetActive(false);
        if (feedbackTitle != null)
            feedbackTitle.text = MariSolePanelCopy.Clean(title);
        if (feedbackBody != null)
            feedbackBody.text = MariSolePanelCopy.Clean(body);
        if (feedbackPanel != null)
            feedbackPanel.SetActive(true);

        PlayNarration(narration);
        if (feedbackRoutine != null)
            StopCoroutine(feedbackRoutine);
        feedbackRoutine = StartCoroutine(FinishFeedback(
            PresentationDuration(narration, feedbackFallbackSeconds),
            nextState));
    }

    private IEnumerator FinishFeedback(
        float duration,
        MariSoleTutorialState? nextState)
    {
        float remaining = duration;
        while (remaining > 0f)
        {
            yield return null;
            if (!WorkshopSettingsMenu.IsOpen && !MariSoleSceneLoader.IsLoading) remaining -= Time.unscaledDeltaTime;
        }

        feedbackRoutine = null;
        feedbackActive = false;
        if (feedbackPanel != null)
            feedbackPanel.SetActive(false);

        if (nextState.HasValue)
            SetState(nextState.Value);
    }

    private static int GetPanelIndex(MariSoleTutorialState tutorialState)
    {
        return tutorialState switch
        {
            MariSoleTutorialState.Welcome => 0,
            MariSoleTutorialState.Marker1 => 1,
            MariSoleTutorialState.Look => 2,
            MariSoleTutorialState.Marker2 => 3,
            MariSoleTutorialState.Grab => 4,
            MariSoleTutorialState.Complete => 5,
            _ => -1
        };
    }

    private void FollowPlayer(bool immediate = false)
    {
        if (!followPlayer || playerCamera == null || mainPanelAnchor == null)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(
            playerCamera.transform.forward,
            Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = Vector3.forward;

        float distance = state == MariSoleTutorialState.Welcome
            ? panelDistance + 0.35f
            : panelDistance;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 targetPosition = playerCamera.transform.position +
                                 forward * distance +
                                 right * panelHorizontalOffset +
                                 Vector3.up * panelVerticalOffset;
        Quaternion targetRotation = Quaternion.LookRotation(forward, Vector3.up) *
                                    Quaternion.Euler(0f, panelYawOffset, 0f);

        if (immediate || !panelPositionInitialized)
        {
            mainPanelAnchor.SetPositionAndRotation(targetPosition, targetRotation);
            mainPanelAnchor.localScale = Vector3.one * panelScale;
            panelPositionInitialized = true;
            return;
        }

        float blend = 1f - Mathf.Exp(-panelFollowSpeed * Time.unscaledDeltaTime);
        mainPanelAnchor.position = Vector3.Lerp(mainPanelAnchor.position, targetPosition, blend);
        mainPanelAnchor.rotation = Quaternion.Slerp(mainPanelAnchor.rotation, targetRotation, blend);
        mainPanelAnchor.localScale = Vector3.Lerp(
            mainPanelAnchor.localScale,
            Vector3.one * panelScale,
            blend);
    }

    private void UpdateObjectives()
    {
        if (objectivesText == null)
            return;

        objectivesText.text =
            "<b><color=#6B3E26>TUTORIAL OBJECTIVES</color></b>\n" +
            Line(0, "Move to Highlighted Area", state == MariSoleTutorialState.Marker1) + "\n" +
            Line(1, "Look Around", state == MariSoleTutorialState.Look) + "\n" +
            Line(2, "Move to Next Highlighted Area", state == MariSoleTutorialState.Marker2) + "\n" +
            Line(3, "Grab an Object", state == MariSoleTutorialState.Grab);

        int count = 0;
        foreach (bool item in completed)
            if (item)
                count++;

        if (progressText != null)
            progressText.text = $"Progress: {count} / 4";
    }

    private string Line(int index, string label, bool current)
    {
        if (completed[index])
            return $"<color=#2F7D32>[x] {label}</color>";
        if (current)
            return $"<b><color=#C47A2C>> {label}</color></b>";
        return $"<color=#6D6259>[ ] {label}</color>";
    }

    private static void EnsureInteractionManagerIsActive()
    {
        XRInteractionManager manager = FindFirstObjectByType<XRInteractionManager>(
            FindObjectsInactive.Include);
        if (manager != null && !manager.gameObject.activeSelf)
            manager.gameObject.SetActive(true);
    }
}
