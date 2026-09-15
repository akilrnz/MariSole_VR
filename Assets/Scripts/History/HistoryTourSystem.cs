using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

public enum HistoryTourState
{
    Welcome,
    NavigateToStand,
    PlayingNarration,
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

    [Header("Ordered Information Stands (14)")]
    [Tooltip("Order is the tour order. Element 0 is Stand 1, reached from the spawn area.")]
    [SerializeField] private HistoryTourStop[] tourStops = new HistoryTourStop[14];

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

    public HistoryTourState CurrentState { get; private set; }
    public int CurrentStopIndex => currentStopIndex;
    public HistoryTourStop CurrentStop =>
        currentStopIndex >= 0 && currentStopIndex < tourStops.Length
            ? tourStops[currentStopIndex]
            : null;
    public bool CanSkipCurrentNarration =>
        CurrentState == HistoryTourState.PlayingNarration &&
        narrationSource != null && (narrationSource.isPlaying || tourAudioPaused);
    public bool BackgroundMusicMuted => backgroundMusicMuted;
    public bool NarrationMuted => narrationMuted;
    public float BackgroundMusicVolume => backgroundMusicVolume;
    public float NarrationVolume => narrationSource != null ? narrationSource.volume : 1f;

    private void Awake()
    {
        EnsureNarrationSource();
        EnsureBackgroundMusicSource();
        ResetTourVisuals();
    }

    private void Start() => BeginTour();

    private void LateUpdate()
    {
        if (CurrentState == HistoryTourState.Welcome &&
            welcomePanel != null && welcomePanel.activeInHierarchy)
        {
            PositionWelcomePanel(false);
        }
    }

    private void OnDestroy()
    {
        if (sequenceRoutine != null)
            StopCoroutine(sequenceRoutine);
        if (musicFadeRoutine != null)
            StopCoroutine(musicFadeRoutine);
        narrationSource?.Stop();
        backgroundMusicSource?.Stop();
    }

    public void BeginTour()
    {
        if (sequenceRoutine != null)
            StopCoroutine(sequenceRoutine);

        narrationSource?.Stop();
        skipCurrentNarrationRequested = false;
        StartBackgroundMusic();
        ResetTourVisuals();
        CurrentState = HistoryTourState.Welcome;
        sequenceRoutine = StartCoroutine(RunWelcome());
    }

    public void SkipCurrentNarration()
    {
        if (!CanSkipCurrentNarration)
            return;

        skipCurrentNarrationRequested = true;
        narrationSource.Stop();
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
        if (CurrentState != HistoryTourState.Complete)
            return;

        if (!Application.CanStreamedLevelBeLoaded(workshopSceneName))
        {
            Debug.LogError(
                $"History tour is complete, but scene '{workshopSceneName}' is not enabled in Build Settings.",
                this);
            return;
        }

        SceneManager.LoadScene(workshopSceneName);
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
        yield return PlayClip(stop.Narration);

        bool wasSkipped = skipCurrentNarrationRequested;
        skipCurrentNarrationRequested = false;
        if (!wasSkipped && narrationEndPause > 0f)
            yield return new WaitForSecondsRealtime(narrationEndPause);

        stop.MarkCompleted();
        sequenceRoutine = null;
        ActivateStop(currentStopIndex + 1);
    }

    private IEnumerator PlayClip(AudioClip clip)
    {
        if (clip == null || narrationSource == null)
            yield break;

        FadeBackgroundMusicTo(0f);
        narrationSource.Stop();
        narrationSource.clip = clip;
        narrationSource.Play();
        if (tourAudioPaused)
            narrationSource.Pause();

        // Waiting on isPlaying follows the real AudioSource state, including a manual stop.
        yield return null;
        while (narrationSource != null && (narrationSource.isPlaying || tourAudioPaused))
            yield return null;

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
    }

    private void CompleteTour()
    {
        currentStopIndex = tourStops.Length;
        CurrentState = HistoryTourState.Complete;
        narrationSource?.Stop();

        if (completionText != null)
            completionText.text = completionMessage;
        if (completionPanel != null)
        {
            PositionPanelInFront(completionPanel, 1.5f, 0f);
            completionPanel.SetActive(true);
        }
        if (simulationEntranceGuidance != null)
            simulationEntranceGuidance.SetActive(true);

        sequenceRoutine = StartCoroutine(RunCompletionNarration());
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
        Camera camera = ResolvePlayerCamera();
        if (welcomePanel == null || camera == null)
            return;

        Transform cameraTransform = camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = Vector3.forward;

        Vector3 targetPosition = cameraTransform.position +
                                 forward * welcomePanelDistance +
                                 Vector3.up * welcomePanelVerticalOffset;
        Quaternion targetRotation = Quaternion.LookRotation(forward, Vector3.up);
        Vector3 targetScale = Vector3.one * welcomePanelScale;

        if (immediate || !welcomePanelPositionInitialized)
        {
            welcomePanel.transform.SetPositionAndRotation(targetPosition, targetRotation);
            welcomePanel.transform.localScale = targetScale;
            welcomePanelPositionInitialized = true;
            return;
        }

        float blend = 1f - Mathf.Exp(-welcomePanelFollowSpeed * Time.unscaledDeltaTime);
        welcomePanel.transform.position = Vector3.Lerp(
            welcomePanel.transform.position,
            targetPosition,
            blend);
        welcomePanel.transform.rotation = Quaternion.Slerp(
            welcomePanel.transform.rotation,
            targetRotation,
            blend);
        welcomePanel.transform.localScale = Vector3.Lerp(
            welcomePanel.transform.localScale,
            targetScale,
            blend);
    }

    private void PositionPanelInFront(GameObject panel, float distance, float verticalOffset)
    {
        Camera camera = ResolvePlayerCamera();
        if (panel == null || camera == null)
            return;

        Transform cameraTransform = camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = Vector3.forward;

        panel.transform.SetPositionAndRotation(
            cameraTransform.position + forward * distance + Vector3.up * verticalOffset,
            Quaternion.LookRotation(forward, Vector3.up));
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
        currentStopIndex = -1;
        welcomePanelPositionInitialized = false;
        if (welcomePanel != null)
            welcomePanel.SetActive(false);
        if (completionPanel != null)
            completionPanel.SetActive(false);
        if (simulationEntranceGuidance != null)
            simulationEntranceGuidance.SetActive(false);

        foreach (HistoryTourStop stop in tourStops)
            stop?.ResetStop();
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
}
