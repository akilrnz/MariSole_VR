using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;

public enum HistoryTourState
{
    Welcome,
    NavigateToStand,
    PlayingNarration,
    Quiz,
    Complete
}

/// <summary>
/// Central controller for the ordered History Module walkthrough.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryTourSystem : MonoBehaviour
{
    [Header("Welcome")]
    [SerializeField] private GameObject welcomePanel;
    [SerializeField] private GameObject welcomeIntroPanel;
    [SerializeField] private GameObject welcomeNarrationPanel;
    [SerializeField] private AudioClip welcomeNarration;
    [SerializeField, Min(0f)] private float welcomeSpawnDelay = 2.5f;
    [SerializeField, Min(0f)] private float welcomeIntroSeconds = 4f;
    [SerializeField, Min(0f)] private float welcomePostNarrationDelay;
    [SerializeField, Min(0.5f)] private float welcomePanelDistance = 2.25f;
    [SerializeField] private float welcomePanelVerticalOffset = -0.05f;
    [SerializeField, Min(0.0001f)] private float welcomePanelScale = 0.0018f;
    [SerializeField, Min(0.1f)] private float welcomePanelFollowSpeed = 6f;

    [Header("Narration Panel Obstacle Avoidance")]
    [SerializeField] private LayerMask panelObstacleLayers = ~0;
    [SerializeField, Min(0f)] private float panelObstacleClearance = 0.08f;
    [SerializeField, Min(0.02f)] private float panelPlacementCheckInterval = 0.12f;
    [SerializeField, Min(0.01f)] private float panelPositionSmoothTime = 0.18f;
    [SerializeField, Min(0.1f)] private float panelMaximumMoveSpeed = 4f;
    [SerializeField, Min(0.1f)] private float panelRotationFollowSpeed = 8f;

    [Header("Ordered Information Stands (14)")]
    [Tooltip("Order is the tour order. Element 0 is Stand 1, reached from the spawn area.")]
    [SerializeField] private HistoryTourStop[] tourStops = new HistoryTourStop[14];

    [Header("NPC Tour Guide")]
    [SerializeField] private HistoryTourNpcGuide npcTourGuide;

    [Header("Narration")]
    [SerializeField] private AudioSource narrationSource;
    [SerializeField, Min(0f)] private float narrationEndPause = 0.35f;

    [Header("Background Music")]
    [SerializeField] private AudioSource backgroundMusicSource;
    [SerializeField] private AudioClip backgroundMusic;
    [SerializeField, Range(0f, 1f)] private float backgroundMusicVolume = 0.2f;
    [SerializeField, Min(0f)] private float backgroundMusicFadeSeconds = 1.25f;

    [Header("Completion")]
    [SerializeField] private GameObject completionPanel;
    [SerializeField] private TMP_Text completionText;
    [SerializeField] private string completionMessage = "History Tour Complete";
    [SerializeField] private AudioClip completionNarration;
    [SerializeField] private GameObject simulationEntranceGuidance;
    [Tooltip("Keep the legacy completion and simulation transition hidden while the revised History activities are being built.")]
    [SerializeField] private bool enableSimulationTransition;
    [SerializeField] private string workshopSceneName = "Workshop Module";
    [SerializeField] private UnityEvent onTourCompleted;

    private Coroutine sequenceRoutine;
    private Coroutine musicFadeRoutine;
    private int currentStopIndex = -1;
    private Camera playerCamera;
    private bool welcomePanelPositionInitialized;
    private bool skipCurrentNarrationRequested;
    private bool backgroundMusicMuted;
    private bool narrationMuted;
    private bool tourAudioPaused;
    private bool narrationPlaybackActive;
    private HistoryQuizController quizController;
    private HistoryTourStop quizPendingStop;
    private HistoryNpcInteraction npcInteraction;
    private NpcMouthAnimator activeNpcMouthAnimator;
    private HistoryExhibitFactPresenter exhibitFactPresenter;
    private HistoryTourCompletionChoices completionChoices;
    private bool exitJourneyStarted;
    private bool freeExplorationActive;

    private sealed class PanelFollowState
    {
        public Vector3 TargetPosition;
        public Quaternion TargetRotation;
        public Vector3 Velocity;
        public float NextCheckTime;
        public bool HasTarget;
    }

    private static readonly float[] PanelYawOffsets =
        { 0f, -15f, 15f, -30f, 30f, -45f, 45f, -60f, 60f, -75f, 75f, -85f, 85f };
    private static readonly float[] PanelHeightOffsets =
        { 0f, 0.18f, -0.12f, 0.38f, -0.28f, 0.65f, 0.85f };
    private const int PanelPhysicsHitCapacity = 128;
    private readonly Collider[] panelOverlapHits = new Collider[PanelPhysicsHitCapacity];
    private readonly RaycastHit[] panelCastHits = new RaycastHit[PanelPhysicsHitCapacity];
    private readonly PanelFollowState welcomeFollowState = new();
    private readonly PanelFollowState completionFollowState = new();

    public HistoryTourState CurrentState { get; private set; }
    public int CurrentStopIndex => currentStopIndex;
    public HistoryTourStop CurrentStop =>
        currentStopIndex >= 0 && currentStopIndex < tourStops.Length
            ? tourStops[currentStopIndex]
            : null;
    public bool CanSkipCurrentNarration =>
        (CurrentState == HistoryTourState.Welcome ||
         CurrentState == HistoryTourState.PlayingNarration) &&
        narrationPlaybackActive && narrationSource != null &&
        (narrationSource.isPlaying || tourAudioPaused);
    public bool BackgroundMusicMuted => backgroundMusicMuted;
    public bool NarrationMuted => narrationMuted;
    public float BackgroundMusicVolume => backgroundMusicVolume;
    public float NarrationVolume => narrationSource != null ? narrationSource.volume : 1f;
    public bool IsFreeExplorationActive => freeExplorationActive;
    public bool IsWaitingAtSimulationEntrance =>
        CurrentState == HistoryTourState.Complete &&
        exitJourneyStarted &&
        (npcTourGuide == null || !npcTourGuide.IsTravelling);
    public bool CanSkipWholeTour => CurrentState != HistoryTourState.Complete;
    public event Action<bool> FreeExplorationChanged;
    public bool CanInteractWithNpc =>
        CurrentState == HistoryTourState.Complete &&
        (exhibitFactPresenter == null || !exhibitFactPresenter.IsShowing) &&
        (!exitJourneyStarted || npcTourGuide == null || !npcTourGuide.IsTravelling) &&
        (completionPanel == null || !completionPanel.activeInHierarchy);

    private void Awake()
    {
        EnsureNarrationSource();
        EnsureBackgroundMusicSource();
        EnsureNpcTourGuide();
        EnsureCompletionChoices();
        EnsureExhibitFactPresenter();
        quizController = GetComponent<HistoryQuizController>() ??
                         gameObject.AddComponent<HistoryQuizController>();
        ResetTourVisuals();
    }

    private void Start()
    {
        HistoryActivityFlowController revisedFlow =
            GetComponent<HistoryActivityFlowController>();
        if (revisedFlow != null && revisedFlow.AutoStart)
            return;

        BeginTour();
    }

    private void LateUpdate()
    {
        if (CurrentState == HistoryTourState.Welcome &&
            welcomePanel != null && welcomePanel.activeInHierarchy)
        {
            PositionWelcomePanel(false);
        }

        if (CurrentState == HistoryTourState.Complete &&
            completionPanel != null && completionPanel.activeInHierarchy)
        {
            PositionCompletionPanel(false);
        }
    }

    private void OnDestroy()
    {
        if (sequenceRoutine != null)
            StopCoroutine(sequenceRoutine);
        if (musicFadeRoutine != null)
            StopCoroutine(musicFadeRoutine);
        narrationSource?.Stop();
        StopNpcMouthAnimation();
        backgroundMusicSource?.Stop();
        narrationPlaybackActive = false;
    }

    public void BeginTour()
    {
        if (sequenceRoutine != null)
            StopCoroutine(sequenceRoutine);

        narrationSource?.Stop();
        StopNpcMouthAnimation();
        SetFreeExplorationActive(false);
        narrationPlaybackActive = false;
        skipCurrentNarrationRequested = false;
        exitJourneyStarted = false;
        StartBackgroundMusic();
        ResetTourVisuals();
        npcTourGuide?.SetVisible(true);
        npcTourGuide?.ResetToWelcome();
        FaceNpcTowardPlayer();
        CurrentState = HistoryTourState.Welcome;
        sequenceRoutine = StartCoroutine(RunWelcome());
    }

    public void SkipCurrentNarration()
    {
        if (!CanSkipCurrentNarration)
            return;

        skipCurrentNarrationRequested = true;
        narrationSource.Stop();
        StopNpcMouthAnimation();
    }

    public void SkipWholeTour()
    {
        if (!CanSkipWholeTour)
            return;

        StopCurrentSequence(true);
        SetFreeExplorationActive(false);
        quizPendingStop = null;
        quizController?.ResetSession();
        DisableAllGuidance();
        foreach (HistoryTourStop stop in tourStops)
            stop?.MarkCompleted();

        CompleteTour(false);
    }

    public void SetBackgroundMusicMuted(bool muted)
    {
        backgroundMusicMuted = muted;
        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
    }

    public void SetNarrationMuted(bool muted)
    {
        narrationMuted = muted;
        if (narrationSource != null)
            narrationSource.mute = muted;
    }

    public void SetBackgroundMusicVolume(float volume)
    {
        backgroundMusicVolume = Mathf.Clamp01(volume);
        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
    }

    public void SetNarrationVolume(float volume)
    {
        if (narrationSource != null)
            narrationSource.volume = Mathf.Clamp01(volume);
    }

    public void SetTourAudioPaused(bool paused)
    {
        if (tourAudioPaused == paused)
            return;

        tourAudioPaused = paused;
        if (paused)
        {
            if (musicFadeRoutine != null)
            {
                StopCoroutine(musicFadeRoutine);
                musicFadeRoutine = null;
            }
            narrationSource?.Pause();
            backgroundMusicSource?.Pause();
            return;
        }

        narrationSource?.UnPause();
        backgroundMusicSource?.UnPause();
        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
    }

    public void ReachStop(HistoryTourStop reachedStop)
    {
        if (CurrentState != HistoryTourState.NavigateToStand ||
            reachedStop == null || reachedStop != CurrentStop)
        {
            return;
        }

        reachedStop.SetGuidanceActive(false);
        CurrentState = HistoryTourState.PlayingNarration;
        sequenceRoutine = StartCoroutine(PlayStopNarration(reachedStop));
    }

    public void ProceedToWorkshop()
    {
        if (MariSoleSceneLoader.IsLoading) return;
        if (CurrentState != HistoryTourState.Complete)
            return;

        if (!Application.CanStreamedLevelBeLoaded(workshopSceneName))
        {
            Debug.LogError(
                $"History tour is complete, but scene '{workshopSceneName}' is not enabled in Build Settings.",
                this);
            return;
        }

        MariSoleSceneLoader.Load(workshopSceneName);
    }

    public void ExploreMuseum()
    {
        if (CurrentState != HistoryTourState.Complete)
            return;

        narrationSource?.Stop();
        narrationPlaybackActive = false;
        StopNpcMouthAnimation();
        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
        exitJourneyStarted = false;
        if (completionPanel != null)
            completionPanel.SetActive(false);
        if (simulationEntranceGuidance != null)
            simulationEntranceGuidance.SetActive(false);
        npcTourGuide?.StopAtCurrentPosition();
        FaceNpcTowardPlayer();
        SetFreeExplorationActive(true);
        Camera camera = ResolvePlayerCamera();
        if (camera != null)
        {
            XROrigin xrOrigin = camera.GetComponentInParent<XROrigin>();
            npcTourGuide?.StartFollowing(
                xrOrigin != null ? xrOrigin.transform : camera.transform);
        }
    }

    public void StartSimulationJourney()
    {
        if (!enableSimulationTransition || CurrentState != HistoryTourState.Complete)
            return;

        StopCurrentSequence(true);
        SetFreeExplorationActive(false);
        npcTourGuide?.StopFollowing();
        exitJourneyStarted = true;
        if (completionPanel != null)
            completionPanel.SetActive(false);
        if (simulationEntranceGuidance == null)
            return;

        simulationEntranceGuidance.SetActive(true);
        DynamicDirectionPath path =
            simulationEntranceGuidance.GetComponentInChildren<DynamicDirectionPath>(true);
        npcTourGuide?.MoveAlongPath(path, path != null ? path.Destination : null);
    }

    public void RestartFromFirstStand()
    {
        if (CurrentState != HistoryTourState.Complete)
            return;

        StopCurrentSequence(true);
        SetFreeExplorationActive(false);
        npcTourGuide?.StopFollowing();
        exitJourneyStarted = false;
        narrationPlaybackActive = false;
        skipCurrentNarrationRequested = false;
        StartBackgroundMusic();
        ResetTourVisuals();
        npcTourGuide?.SetVisible(true);
        ActivateStop(0);
    }

    private IEnumerator RunWelcome()
    {
        if (welcomeSpawnDelay > 0f)
            yield return new WaitForSecondsRealtime(welcomeSpawnDelay);

        if (welcomePanel != null)
        {
            PositionWelcomePanel(true);
            welcomePanel.SetActive(true);
        }

        SetWelcomePage(true);

        yield return PlayWelcomeNarration();

        if (welcomePostNarrationDelay > 0f)
            yield return new WaitForSecondsRealtime(welcomePostNarrationDelay);

        if (welcomePanel != null)
            welcomePanel.SetActive(false);

        sequenceRoutine = null;
        ActivateStop(0);
    }

    private IEnumerator PlayWelcomeNarration()
    {
        FaceNpcTowardPlayer();

        if (welcomeNarration == null || narrationSource == null)
        {
            if (welcomeIntroSeconds > 0f)
                yield return new WaitForSecondsRealtime(welcomeIntroSeconds);
            SetWelcomePage(false);
            yield break;
        }

        FadeBackgroundMusicTo(0f);
        narrationSource.Stop();
        narrationSource.clip = welcomeNarration;
        narrationPlaybackActive = true;
        narrationSource.Play();
        if (tourAudioPaused)
            narrationSource.Pause();

        float elapsed = 0f;
        bool showingIntro = true;
        yield return null;
        while (narrationSource != null && (narrationSource.isPlaying || tourAudioPaused))
        {
            if (!tourAudioPaused)
                elapsed += Time.unscaledDeltaTime;
            if (showingIntro && elapsed >= welcomeIntroSeconds)
            {
                showingIntro = false;
                SetWelcomePage(false);
            }
            yield return null;
        }

        narrationPlaybackActive = false;
        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
    }

    private void SetWelcomePage(bool showIntro)
    {
        if (welcomeIntroPanel != null)
            welcomeIntroPanel.SetActive(showIntro);
        if (welcomeNarrationPanel != null)
            welcomeNarrationPanel.SetActive(!showIntro);
    }

    private IEnumerator PlayStopNarration(HistoryTourStop stop)
    {
        skipCurrentNarrationRequested = false;
        while (npcTourGuide != null && npcTourGuide.IsTravelling)
            yield return null;

        FaceNpcTowardPlayer();
        StartNpcMouthAnimation(ResolveMouthAnimator(stop));
        yield return PlayClip(stop.Narration);
        StopNpcMouthAnimation();

        bool wasSkipped = skipCurrentNarrationRequested;
        skipCurrentNarrationRequested = false;
        if (!wasSkipped && narrationEndPause > 0f)
            yield return new WaitForSecondsRealtime(narrationEndPause);

        sequenceRoutine = null;
        int completedStopNumber = currentStopIndex + 1;
        if (quizController != null &&
            quizController.TryBeginQuiz(completedStopNumber, CompleteQuizAndAdvance))
        {
            quizPendingStop = stop;
            CurrentState = HistoryTourState.Quiz;
            yield break;
        }

        CompleteStopAndAdvance(stop);
    }

    private void CompleteQuizAndAdvance()
    {
        if (CurrentState != HistoryTourState.Quiz || quizPendingStop == null)
            return;

        HistoryTourStop completedStop = quizPendingStop;
        quizPendingStop = null;
        CompleteStopAndAdvance(completedStop);
    }

    private void CompleteStopAndAdvance(HistoryTourStop stop)
    {
        stop?.MarkCompleted();
        ActivateStop(currentStopIndex + 1);
    }

    private IEnumerator PlayClip(AudioClip clip)
    {
        if (clip == null || narrationSource == null)
            yield break;

        FadeBackgroundMusicTo(0f);
        narrationSource.Stop();
        narrationSource.clip = clip;
        narrationPlaybackActive = true;
        narrationSource.Play();
        if (tourAudioPaused)
            narrationSource.Pause();

        // Waiting on isPlaying follows the real AudioSource state, including a manual stop.
        yield return null;
        while (narrationSource != null && (narrationSource.isPlaying || tourAudioPaused))
            yield return null;

        narrationPlaybackActive = false;
        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
    }

    private void StartBackgroundMusic()
    {
        if (backgroundMusicSource == null || backgroundMusic == null)
            return;

        if (backgroundMusicSource.clip != backgroundMusic)
        {
            backgroundMusicSource.Stop();
            backgroundMusicSource.clip = backgroundMusic;
        }

        if (!backgroundMusicSource.isPlaying)
        {
            backgroundMusicSource.volume = 0f;
            backgroundMusicSource.Play();
            if (tourAudioPaused)
                backgroundMusicSource.Pause();
        }

        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
    }

    private float EffectiveBackgroundMusicVolume =>
        backgroundMusicMuted || (narrationSource != null && narrationSource.isPlaying)
            ? 0f
            : backgroundMusicVolume;

    private void FadeBackgroundMusicTo(float targetVolume)
    {
        if (backgroundMusicSource == null)
            return;

        if (musicFadeRoutine != null)
            StopCoroutine(musicFadeRoutine);
        musicFadeRoutine = StartCoroutine(FadeBackgroundMusic(targetVolume));
    }

    private IEnumerator FadeBackgroundMusic(float targetVolume)
    {
        float startVolume = backgroundMusicSource.volume;
        if (backgroundMusicFadeSeconds <= 0f)
        {
            backgroundMusicSource.volume = targetVolume;
            musicFadeRoutine = null;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < backgroundMusicFadeSeconds && backgroundMusicSource != null)
        {
            elapsed += Time.unscaledDeltaTime;
            backgroundMusicSource.volume = Mathf.Lerp(
                startVolume,
                targetVolume,
                Mathf.Clamp01(elapsed / backgroundMusicFadeSeconds));
            yield return null;
        }

        if (backgroundMusicSource != null)
            backgroundMusicSource.volume = targetVolume;
        musicFadeRoutine = null;
    }

    private void ActivateStop(int stopIndex)
    {
        StopNpcMouthAnimation();
        DisableAllGuidance();

        if (stopIndex >= tourStops.Length)
        {
            CompleteTour();
            return;
        }

        currentStopIndex = stopIndex;
        HistoryTourStop stop = CurrentStop;
        if (stop == null)
        {
            Debug.LogWarning($"History tour stop {stopIndex + 1} is missing; skipping it.", this);
            ActivateStop(stopIndex + 1);
            return;
        }

        CurrentState = HistoryTourState.NavigateToStand;
        stop.SetGuidanceActive(true);
        npcTourGuide?.MoveToStop(stop);
    }

    private void CompleteTour(bool playCompletionNarration = true)
    {
        SetFreeExplorationActive(false);
        currentStopIndex = tourStops.Length;
        CurrentState = HistoryTourState.Complete;
        exitJourneyStarted = false;
        narrationSource?.Stop();
        StopNpcMouthAnimation();

        if (completionText != null)
            completionText.text = completionMessage;
        if (enableSimulationTransition && completionPanel != null)
        {
            PositionCompletionPanel(true);
            completionPanel.SetActive(true);
        }
        if (simulationEntranceGuidance != null)
            simulationEntranceGuidance.SetActive(false);
        npcTourGuide?.StopAtCurrentPosition();
        FaceNpcTowardPlayer();

        if (playCompletionNarration && completionNarration != null)
            sequenceRoutine = StartCoroutine(RunCompletionNarration());
        else
        {
            sequenceRoutine = null;
            onTourCompleted?.Invoke();
        }
    }

    private IEnumerator RunCompletionNarration()
    {
        yield return PlayClip(completionNarration);

        if (narrationEndPause > 0f)
            yield return new WaitForSecondsRealtime(narrationEndPause);

        sequenceRoutine = null;
        onTourCompleted?.Invoke();
    }

    private void PositionWelcomePanel(bool immediate)
    {
        if (welcomePanel == null)
            return;

        welcomePanel.transform.localScale = Vector3.one * welcomePanelScale;
        UpdatePanelPlacement(
            welcomePanel,
            welcomePanelDistance,
            welcomePanelVerticalOffset,
            welcomeFollowState,
            immediate || !welcomePanelPositionInitialized);
        welcomePanelPositionInitialized = welcomeFollowState.HasTarget;
    }

    private void PositionCompletionPanel(bool immediate)
    {
        UpdatePanelPlacement(
            completionPanel,
            1.5f,
            0f,
            completionFollowState,
            immediate);
    }

    private void UpdatePanelPlacement(
        GameObject panel,
        float preferredDistance,
        float verticalOffset,
        PanelFollowState state,
        bool immediate)
    {
        Camera camera = ResolvePlayerCamera();
        if (panel == null || camera == null)
            return;

        if (immediate || !state.HasTarget || Time.unscaledTime >= state.NextCheckTime)
        {
            state.NextCheckTime = Time.unscaledTime + panelPlacementCheckInterval;
            if (TryFindSafePanelPose(
                    panel,
                    camera,
                    preferredDistance,
                    verticalOffset,
                    out Vector3 position,
                    out Quaternion rotation))
            {
                state.TargetPosition = position;
                state.TargetRotation = rotation;
                state.HasTarget = true;
            }
        }

        if (!state.HasTarget)
            return;

        bool resetImmediately = immediate ||
                                ShouldResetPanelPoseImmediately(
                                    panel,
                                    camera,
                                    Mathf.Max(2.4f, preferredDistance));
        if (resetImmediately)
        {
            panel.transform.SetPositionAndRotation(state.TargetPosition, state.TargetRotation);
            state.Velocity = Vector3.zero;
            return;
        }

        Vector3 nextPosition = Vector3.SmoothDamp(
            panel.transform.position,
            state.TargetPosition,
            ref state.Velocity,
            panelPositionSmoothTime,
            panelMaximumMoveSpeed,
            Time.unscaledDeltaTime);
        float rotationBlend = 1f - Mathf.Exp(-panelRotationFollowSpeed * Time.unscaledDeltaTime);
        Quaternion nextRotation = Quaternion.Slerp(
            panel.transform.rotation,
            state.TargetRotation,
            rotationBlend);

        if (!IsPanelPoseSafe(panel, nextPosition, nextRotation, camera, true) ||
            !IsPanelTransitionSafe(panel, panel.transform.position, nextPosition, panel.transform.rotation, camera))
        {
            state.Velocity = Vector3.zero;
            state.NextCheckTime = 0f;
            return;
        }

        panel.transform.SetPositionAndRotation(nextPosition, nextRotation);
    }

    private static bool ShouldResetPanelPoseImmediately(
        GameObject panel,
        Camera camera,
        float maximumDistance)
    {
        Vector3 toPanel = panel.transform.position - camera.transform.position;
        Vector3 horizontalToPanel = Vector3.ProjectOnPlane(toPanel, Vector3.up);
        if (horizontalToPanel.magnitude > maximumDistance + 0.75f)
            return true;

        if (horizontalToPanel.sqrMagnitude <= 0.001f)
            return true;

        Vector3 cameraForward = GetHorizontalForward(camera.transform.forward);
        return Vector3.Dot(cameraForward, horizontalToPanel.normalized) < -0.15f;
    }

    private bool TryFindSafePanelPose(
        GameObject panel,
        Camera camera,
        float preferredDistance,
        float verticalOffset,
        out Vector3 safePosition,
        out Quaternion safeRotation)
    {
        Vector3 cameraForward = GetHorizontalForward(camera.transform.forward);
        Vector3 cameraPosition = camera.transform.position;
        Vector3 preferredPosition = cameraPosition +
                                    cameraForward * preferredDistance +
                                    Vector3.up * verticalOffset;
        float minimumDistance = Mathf.Min(1.0f, preferredDistance);
        float maximumDistance = Mathf.Max(2.4f, preferredDistance);
        float[] distances =
        {
            preferredDistance,
            preferredDistance - 0.25f,
            preferredDistance + 0.25f,
            minimumDistance,
            maximumDistance
        };

        safePosition = default;
        safeRotation = default;
        float bestScore = float.PositiveInfinity;
        bool found = false;

        foreach (float heightOffset in PanelHeightOffsets)
        {
            foreach (float distanceValue in distances)
            {
                float distance = Mathf.Clamp(distanceValue, minimumDistance, maximumDistance);
                foreach (float yaw in PanelYawOffsets)
                {
                    Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) * cameraForward;
                    Vector3 candidatePosition = cameraPosition +
                                                direction * distance +
                                                Vector3.up * (verticalOffset + heightOffset);
                    Quaternion candidateRotation = Quaternion.LookRotation(direction, Vector3.up);
                    if (!IsPanelPoseSafe(panel, candidatePosition, candidateRotation, camera, true))
                        continue;

                    float score = (candidatePosition - preferredPosition).sqrMagnitude +
                                  Mathf.Abs(yaw) * 0.004f +
                                  Mathf.Abs(heightOffset) * 0.35f;
                    if (score >= bestScore)
                        continue;

                    bestScore = score;
                    safePosition = candidatePosition;
                    safeRotation = candidateRotation;
                    found = true;
                }
            }
        }

        return found;
    }

    private bool IsPanelPoseSafe(
        GameObject panel,
        Vector3 position,
        Quaternion rotation,
        Camera camera,
        bool requireLineOfSight)
    {
        Vector3 halfExtents = GetPanelHalfExtents(panel);
        int overlapCount = Physics.OverlapBoxNonAlloc(
            position,
            halfExtents,
            panelOverlapHits,
            rotation,
            panelObstacleLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < overlapCount; i++)
        {
            if (IsRelevantPanelObstacle(panelOverlapHits[i], panel, camera))
                return false;
        }

        if (!requireLineOfSight)
            return true;

        Vector3 toPanel = position - camera.transform.position;
        float distance = toPanel.magnitude;
        if (distance <= 0.01f)
            return false;

        int hitCount = Physics.SphereCastNonAlloc(
            camera.transform.position,
            0.06f,
            toPanel / distance,
            panelCastHits,
            Mathf.Max(0f, distance - 0.05f),
            panelObstacleLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            if (IsRelevantPanelObstacle(panelCastHits[i].collider, panel, camera))
                return false;
        }

        return true;
    }

    private bool IsPanelTransitionSafe(
        GameObject panel,
        Vector3 from,
        Vector3 to,
        Quaternion rotation,
        Camera camera)
    {
        Vector3 delta = to - from;
        float distance = delta.magnitude;
        if (distance <= 0.001f)
            return true;

        int hitCount = Physics.BoxCastNonAlloc(
            from,
            GetPanelHalfExtents(panel),
            delta / distance,
            panelCastHits,
            rotation,
            distance,
            panelObstacleLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            if (IsRelevantPanelObstacle(panelCastHits[i].collider, panel, camera))
                return false;
        }

        return true;
    }

    private bool IsRelevantPanelObstacle(Collider candidate, GameObject panel, Camera camera)
    {
        if (candidate == null || !candidate.enabled || candidate.isTrigger)
            return false;
        if (candidate.transform.IsChildOf(panel.transform))
            return false;
        if (candidate.transform.root == camera.transform.root)
            return false;

        return true;
    }

    private Vector3 GetPanelHalfExtents(GameObject panel)
    {
        RectTransform rect = panel.GetComponent<RectTransform>();
        if (rect == null)
            return Vector3.one * panelObstacleClearance;

        Vector3 scale = rect.lossyScale;
        return new Vector3(
            rect.rect.width * Mathf.Abs(scale.x) * 0.5f + panelObstacleClearance,
            rect.rect.height * Mathf.Abs(scale.y) * 0.5f + panelObstacleClearance,
            0.06f + panelObstacleClearance);
    }

    private static Vector3 GetHorizontalForward(Vector3 forward)
    {
        Vector3 horizontal = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        return horizontal.sqrMagnitude >= 0.1f ? horizontal : Vector3.forward;
    }

    private static void ResetPanelFollowState(PanelFollowState state)
    {
        state.TargetPosition = default;
        state.TargetRotation = default;
        state.Velocity = Vector3.zero;
        state.NextCheckTime = 0f;
        state.HasTarget = false;
    }

    private Camera ResolvePlayerCamera()
    {
        if (playerCamera != null && playerCamera.isActiveAndEnabled)
            return playerCamera;

        playerCamera = Camera.main;
        if (playerCamera != null && playerCamera.isActiveAndEnabled)
            return playerCamera;

        foreach (Camera candidate in FindObjectsByType<Camera>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (candidate != null && candidate.isActiveAndEnabled)
            {
                playerCamera = candidate;
                return playerCamera;
            }
        }

        return null;
    }

    private void ResetTourVisuals()
    {
        SetFreeExplorationActive(false);
        currentStopIndex = -1;
        quizPendingStop = null;
        quizController?.ResetSession();
        welcomePanelPositionInitialized = false;
        ResetPanelFollowState(welcomeFollowState);
        ResetPanelFollowState(completionFollowState);
        if (welcomePanel != null)
            welcomePanel.SetActive(false);
        if (completionPanel != null)
            completionPanel.SetActive(false);
        if (simulationEntranceGuidance != null)
            simulationEntranceGuidance.SetActive(false);

        foreach (HistoryTourStop stop in tourStops)
            stop?.ResetStop();
    }

    private void StopCurrentSequence(bool stopNarration)
    {
        if (sequenceRoutine != null)
        {
            StopCoroutine(sequenceRoutine);
            sequenceRoutine = null;
        }

        if (!stopNarration)
            return;

        narrationSource?.Stop();
        StopNpcMouthAnimation();
        narrationPlaybackActive = false;
        FadeBackgroundMusicTo(EffectiveBackgroundMusicVolume);
    }

    private void DisableAllGuidance()
    {
        foreach (HistoryTourStop stop in tourStops)
            stop?.SetGuidanceActive(false);
    }

    private void EnsureNarrationSource()
    {
        narrationSource ??= GetComponent<AudioSource>();
        narrationSource ??= gameObject.AddComponent<AudioSource>();
        narrationSource.playOnAwake = false;
        narrationSource.loop = false;
        narrationSource.spatialBlend = 0f;
        narrationSource.mute = narrationMuted;
    }

    private void EnsureBackgroundMusicSource()
    {
        if (backgroundMusicSource == null || backgroundMusicSource == narrationSource)
            backgroundMusicSource = gameObject.AddComponent<AudioSource>();

        backgroundMusicSource.playOnAwake = false;
        backgroundMusicSource.loop = true;
        backgroundMusicSource.spatialBlend = 0f;
        backgroundMusicSource.volume = backgroundMusicVolume;
    }

    private void EnsureNpcTourGuide()
    {
        npcTourGuide ??= FindFirstObjectByType<HistoryTourNpcGuide>(
            FindObjectsInactive.Include);
        if (npcTourGuide == null)
        {
            foreach (Transform candidate in FindObjectsByType<Transform>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                if (candidate == null)
                    continue;

                string normalizedName = candidate.name
                    .Replace("_", string.Empty)
                    .Replace("-", string.Empty)
                    .Replace(" ", string.Empty)
                    .ToLowerInvariant();
                if (normalizedName != "npcmarisole" && normalizedName != "npcmarisoler")
                    continue;

                npcTourGuide = candidate.GetComponent<HistoryTourNpcGuide>() ??
                               candidate.gameObject.AddComponent<HistoryTourNpcGuide>();
                break;
            }
        }

        if (npcTourGuide == null)
        {
            Debug.LogWarning(
                "History Tour could not find NPC_marisole. Assign an NPC Tour Guide in the Inspector.",
                this);
            return;
        }

        npcInteraction = npcTourGuide.GetComponent<HistoryNpcInteraction>() ??
                         npcTourGuide.gameObject.AddComponent<HistoryNpcInteraction>();
        npcInteraction.Configure(this);
    }

    private NpcMouthAnimator ResolveMouthAnimator(HistoryTourStop stop)
    {
        if (stop != null && stop.NpcMouthAnimator != null)
            return stop.NpcMouthAnimator;

        return npcTourGuide != null
            ? npcTourGuide.GetComponentInChildren<NpcMouthAnimator>(true)
            : null;
    }

    private void StartNpcMouthAnimation(NpcMouthAnimator mouthAnimator)
    {
        StopNpcMouthAnimation();
        activeNpcMouthAnimator = mouthAnimator;
        if (activeNpcMouthAnimator == null)
            return;

        activeNpcMouthAnimator.SetNarrationSource(narrationSource);
        activeNpcMouthAnimator.SetNarrationActive(true);
    }

    private void StopNpcMouthAnimation()
    {
        if (activeNpcMouthAnimator != null)
            activeNpcMouthAnimator.SetNarrationActive(false);
        activeNpcMouthAnimator = null;
    }

    private void EnsureCompletionChoices()
    {
        completionChoices = GetComponent<HistoryTourCompletionChoices>() ??
                            gameObject.AddComponent<HistoryTourCompletionChoices>();
        completionChoices.Configure(this, completionPanel);
    }

    private void EnsureExhibitFactPresenter()
    {
        exhibitFactPresenter = GetComponent<HistoryExhibitFactPresenter>() ??
                               gameObject.AddComponent<HistoryExhibitFactPresenter>();
        exhibitFactPresenter.Configure(this);
    }

    private void SetFreeExplorationActive(bool active)
    {
        if (freeExplorationActive == active)
            return;

        freeExplorationActive = active;
        if (!active)
            exhibitFactPresenter?.Hide();
        FreeExplorationChanged?.Invoke(active);
    }

    private void FaceNpcTowardPlayer()
    {
        Camera camera = ResolvePlayerCamera();
        if (camera != null)
            npcTourGuide?.FaceTarget(camera.transform);
    }
}
