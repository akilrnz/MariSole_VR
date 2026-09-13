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
    [SerializeField] private AudioClip welcomeNarration;
    [SerializeField, Min(0f)] private float welcomePostNarrationDelay = 0.35f;

    [Header("Ordered Information Stands (14)")]
    [Tooltip("Order is the tour order. Element 0 is Stand 1, reached from the spawn area.")]
    [SerializeField] private HistoryTourStop[] tourStops = new HistoryTourStop[14];

    [Header("Narration")]
    [SerializeField] private AudioSource narrationSource;
    [SerializeField, Min(0f)] private float narrationEndPause = 0.35f;

    [Header("Completion")]
    [SerializeField] private GameObject completionPanel;
    [SerializeField] private TMP_Text completionText;
    [SerializeField] private string completionMessage = "History Tour Complete";
    [SerializeField] private AudioClip completionNarration;
    [SerializeField] private string workshopSceneName = "Workshop Module";
    [SerializeField] private UnityEvent onTourCompleted;

    private Coroutine sequenceRoutine;
    private int currentStopIndex = -1;

    public HistoryTourState CurrentState { get; private set; }
    public int CurrentStopIndex => currentStopIndex;
    public HistoryTourStop CurrentStop =>
        currentStopIndex >= 0 && currentStopIndex < tourStops.Length
            ? tourStops[currentStopIndex]
            : null;

    private void Awake()
    {
        EnsureNarrationSource();
        ResetTourVisuals();
    }

    private void Start() => BeginTour();

    private void OnDestroy()
    {
        if (sequenceRoutine != null)
            StopCoroutine(sequenceRoutine);
        narrationSource?.Stop();
    }

    public void BeginTour()
    {
        if (sequenceRoutine != null)
            StopCoroutine(sequenceRoutine);

        narrationSource?.Stop();
        ResetTourVisuals();
        CurrentState = HistoryTourState.Welcome;
        sequenceRoutine = StartCoroutine(RunWelcome());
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
        if (welcomePanel != null)
            welcomePanel.SetActive(true);

        yield return PlayClip(welcomeNarration);

        if (welcomePostNarrationDelay > 0f)
            yield return new WaitForSecondsRealtime(welcomePostNarrationDelay);

        if (welcomePanel != null)
            welcomePanel.SetActive(false);

        sequenceRoutine = null;
        ActivateStop(0);
    }

    private IEnumerator PlayStopNarration(HistoryTourStop stop)
    {
        yield return PlayClip(stop.Narration);

        if (narrationEndPause > 0f)
            yield return new WaitForSecondsRealtime(narrationEndPause);

        stop.MarkCompleted();
        sequenceRoutine = null;
        ActivateStop(currentStopIndex + 1);
    }

    private IEnumerator PlayClip(AudioClip clip)
    {
        if (clip == null || narrationSource == null)
            yield break;

        narrationSource.Stop();
        narrationSource.clip = clip;
        narrationSource.Play();

        // Waiting on isPlaying follows the real AudioSource state, including a manual stop.
        yield return null;
        while (narrationSource != null && narrationSource.isPlaying)
            yield return null;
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
            PositionCompletionPanel();
            completionPanel.SetActive(true);
        }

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

    private void PositionCompletionPanel()
    {
        Camera playerCamera = Camera.main;
        if (completionPanel == null || playerCamera == null)
            return;

        Transform cameraTransform = playerCamera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = cameraTransform.forward;

        completionPanel.transform.SetPositionAndRotation(
            cameraTransform.position + forward * 1.5f,
            Quaternion.LookRotation(forward, Vector3.up));
    }

    private void ResetTourVisuals()
    {
        currentStopIndex = -1;
        if (welcomePanel != null)
            welcomePanel.SetActive(false);
        if (completionPanel != null)
            completionPanel.SetActive(false);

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
    }
}
