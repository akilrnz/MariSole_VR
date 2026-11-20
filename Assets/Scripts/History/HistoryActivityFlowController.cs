using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum HistoryActivityId
{
    PortraitMatching,
    ToolsHuntSorting
}

public enum HistoryActivityState
{
    Inactive,
    Ready,
    Active,
    Narration,
    Completed
}

public enum HistoryActivityCompletionReason
{
    Manual,
    Timeout,
    Skipped
}

/// <summary>
/// Shared activity framework for the revised History Module activities.
/// It owns the common Ready Prompt, Activity HUD, timer, skip behavior,
/// narration handoff, and Continue flow. Activity-specific managers will
/// provide the actual portrait and tool interactions later.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryActivityFlowController : MonoBehaviour
{
    [Header("Phase 1 Safety")]
    [Tooltip("When false, the existing History Tour remains the active experience until the revised flow is explicitly started.")]
    [SerializeField] private bool autoStart;

    public bool AutoStart => autoStart;

    [Header("Activity Durations")]
    [SerializeField, Min(1f)] private float portraitDuration = 30f;
    [SerializeField, Min(1f)] private float toolsDuration = 150f;

    [Header("Narration")]
    [SerializeField] private AudioClip portraitNarration;
    [SerializeField] private AudioClip toolsNarration;
    [SerializeField, TextArea(3, 8)] private string portraitNarrationSubtitle = "Marisole explains the historical people represented by the restored portraits.";
    [SerializeField, TextArea(3, 8)] private string toolsNarrationSubtitle = "Marisole explains how traditional shoemaking tools support each stage of production.";

    [Header("World UI")]
    [SerializeField, Min(0.5f)] private float panelDistance = 1.35f;
    [SerializeField] private float panelVerticalOffset = -0.05f;
    [SerializeField, Min(0.0005f)] private float panelScale = 0.00145f;

    private Canvas canvas;
    private GameObject readyPanel;
    private GameObject hudPanel;
    private GameObject narrationPanel;
    private TMP_Text readyTitle;
    private TMP_Text readyBody;
    private TMP_Text hudTitle;
    private TMP_Text hudTimer;
    private TMP_Text hudObjective;
    private TMP_Text hudProgress;
    private TMP_Text hudMotivation;
    private TMP_Text narrationTitle;
    private TMP_Text narrationBody;
    private TMP_Text narrationGuide;
    private AudioSource narrationSource;
    private Camera playerCamera;
    private float remainingSeconds;
    private bool timerRunning;

    public HistoryActivityId CurrentActivity { get; private set; }
    public HistoryActivityState CurrentState { get; private set; } = HistoryActivityState.Inactive;
    public float RemainingSeconds => remainingSeconds;
    public event Action<HistoryActivityId> ActivityReady;
    public event Action<HistoryActivityId> ActivityStarted;
    public event Action<HistoryActivityId> ActivityTimedOut;
    public event Action<HistoryActivityId, HistoryActivityCompletionReason> ActivityNarrationStarted;
    public event Action<HistoryActivityId> ActivityContinued;

    private void Awake()
    {
        BuildInterface();
        HideAllPanels();
    }

    private void Start()
    {
        if (autoStart)
            BeginRevisedFlow();
    }

    private void Update()
    {
        if (!timerRunning || CurrentState != HistoryActivityState.Active)
            return;

        remainingSeconds -= Time.deltaTime;
        UpdateTimerText();
        if (remainingSeconds <= 0f)
        {
            remainingSeconds = 0f;
            timerRunning = false;

            if (CurrentActivity == HistoryActivityId.PortraitMatching)
            {
                ActivityTimedOut?.Invoke(CurrentActivity);
                return;
            }

            CompleteCurrentActivity(HistoryActivityCompletionReason.Timeout);
        }
    }

    private void LateUpdate()
    {
        if (canvas == null)
            return;

        playerCamera ??= Camera.main;
        if (playerCamera == null)
            return;

        Transform panel = canvas.transform;
        Vector3 forward = playerCamera.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = playerCamera.transform.forward;
        forward.Normalize();
        panel.position = playerCamera.transform.position + forward * panelDistance;
        panel.position += Vector3.up * panelVerticalOffset;
        panel.rotation = Quaternion.LookRotation(panel.position - playerCamera.transform.position, Vector3.up);
    }

    public void BeginRevisedFlow()
    {
        BeginActivity(HistoryActivityId.PortraitMatching);
    }

    public void BeginActivity(HistoryActivityId activity)
    {
        CurrentActivity = activity;
        CurrentState = HistoryActivityState.Ready;
        remainingSeconds = GetDuration(activity);
        timerRunning = false;

        readyTitle.text = GetActivityTitle(activity);
        readyBody.text = GetReadyInstructions(activity);
        hudTitle.text = GetActivityTitle(activity);
        hudObjective.text = GetInitialObjective(activity);
        hudProgress.text = activity == HistoryActivityId.PortraitMatching ? "Progress: 0/4" : "Progress: 0/6";
        hudMotivation.text = "Marisole is ready to guide you.";
        UpdateTimerText();

        ShowOnly(readyPanel);
        ActivityReady?.Invoke(activity);
    }

    public void StartCurrentActivity()
    {
        if (CurrentState != HistoryActivityState.Ready)
            return;

        CurrentState = HistoryActivityState.Active;
        timerRunning = true;
        ShowOnly(hudPanel);
        ActivityStarted?.Invoke(CurrentActivity);
    }

    public void SkipCurrentActivity()
    {
        if (CurrentState != HistoryActivityState.Ready && CurrentState != HistoryActivityState.Active)
            return;

        timerRunning = false;
        CompleteCurrentActivity(HistoryActivityCompletionReason.Skipped);
    }

    public void CompleteCurrentActivity(HistoryActivityCompletionReason reason = HistoryActivityCompletionReason.Manual)
    {
        timerRunning = false;
        CurrentState = HistoryActivityState.Narration;
        narrationTitle.text = GetActivityTitle(CurrentActivity);
        narrationGuide.text = "MARISOLE\nHISTORICAL NARRATION";
        narrationBody.text = GetNarrationSubtitle(CurrentActivity, reason);
        PlayNarration(CurrentActivity);
        ShowOnly(narrationPanel);
        ActivityNarrationStarted?.Invoke(CurrentActivity, reason);
    }

    public void ContinueFromNarration()
    {
        if (CurrentState != HistoryActivityState.Narration)
            return;

        ActivityContinued?.Invoke(CurrentActivity);
        if (CurrentActivity == HistoryActivityId.PortraitMatching)
        {
            BeginActivity(HistoryActivityId.ToolsHuntSorting);
            return;
        }

        CurrentState = HistoryActivityState.Completed;
        HideAllPanels();
    }

    public void SetObjective(string objective, string progress, string motivation)
    {
        if (hudObjective != null) hudObjective.text = objective;
        if (hudProgress != null) hudProgress.text = progress;
        if (hudMotivation != null) hudMotivation.text = motivation;
    }

    public void PauseTimer() => timerRunning = false;

    public void PauseForDialogue() => PauseTimer();

    public void ResumeTimer()
    {
        if (CurrentState == HistoryActivityState.Active && remainingSeconds > 0f)
            timerRunning = true;
    }

    public void ResumeAfterDialogue() => ResumeTimer();

    public void ResetTimerForCurrentActivity()
    {
        if (CurrentState != HistoryActivityState.Active)
            return;

        remainingSeconds = GetDuration(CurrentActivity);
        timerRunning = true;
        UpdateTimerText();
    }

    public void SetNarration(AudioClip clip, string subtitle)
    {
        if (CurrentActivity == HistoryActivityId.PortraitMatching)
        {
            portraitNarration = clip;
            portraitNarrationSubtitle = subtitle;
        }
        else
        {
            toolsNarration = clip;
            toolsNarrationSubtitle = subtitle;
        }
    }

    private void BuildInterface()
    {
        HistoryVrUiFactory.EnsureXrEventSystem();
        canvas = HistoryVrUiFactory.CreateWorldCanvas(
            "History Activity Flow UI",
            new Vector2(900f, 620f),
            panelScale,
            40);
        narrationSource = canvas.gameObject.AddComponent<AudioSource>();
        narrationSource.playOnAwake = false;
        narrationSource.loop = false;
        narrationSource.spatialBlend = 0f;

        readyPanel = CreatePanel("Ready Prompt", new Vector2(900f, 620f));
        readyTitle = HistoryVrUiFactory.CreateText(readyPanel.transform, "Activity Title", "Activity", 42f, new Vector2(0f, 205f), new Vector2(820f, 70f));
        readyBody = HistoryVrUiFactory.CreateText(readyPanel.transform, "Instructions", "Instructions", 27f, new Vector2(0f, 75f), new Vector2(780f, 150f));
        HistoryVrUiFactory.CreateButton(readyPanel.transform, "Start Activity", "START ACTIVITY", new Vector2(-205f, -205f), new Vector2(330f, 80f), StartCurrentActivity);
        HistoryVrUiFactory.CreateButton(readyPanel.transform, "Skip Activity", "SKIP ACTIVITY", new Vector2(205f, -205f), new Vector2(330f, 80f), SkipCurrentActivity);

        hudPanel = CreatePanel("Activity HUD", new Vector2(900f, 620f));
        hudTitle = HistoryVrUiFactory.CreateText(hudPanel.transform, "Activity Title", "Activity", 38f, new Vector2(0f, 230f), new Vector2(820f, 60f));
        hudTimer = HistoryVrUiFactory.CreateText(hudPanel.transform, "Timer", "01:00", 34f, new Vector2(0f, 155f), new Vector2(820f, 55f));
        hudObjective = HistoryVrUiFactory.CreateText(hudPanel.transform, "Objective", "Objective", 28f, new Vector2(0f, 65f), new Vector2(780f, 80f));
        hudProgress = HistoryVrUiFactory.CreateText(hudPanel.transform, "Progress", "Progress", 26f, new Vector2(0f, -25f), new Vector2(780f, 60f));
        hudMotivation = HistoryVrUiFactory.CreateText(hudPanel.transform, "Motivation", "Motivation", 25f, new Vector2(0f, -105f), new Vector2(780f, 60f));
        HistoryVrUiFactory.CreateButton(hudPanel.transform, "Skip Activity", "SKIP ACTIVITY", new Vector2(0f, -220f), new Vector2(360f, 80f), SkipCurrentActivity);

        narrationPanel = CreatePanel("Narration Panel", new Vector2(900f, 620f));
        narrationTitle = HistoryVrUiFactory.CreateText(narrationPanel.transform, "Narration Title", "Narration", 40f, new Vector2(0f, 195f), new Vector2(820f, 65f));
        narrationGuide = HistoryVrUiFactory.CreateText(narrationPanel.transform, "Marisole Display", "MARISOLE\nHISTORICAL NARRATION", 24f, new Vector2(0f, 115f), new Vector2(780f, 75f));
        narrationBody = HistoryVrUiFactory.CreateText(narrationPanel.transform, "Narration Subtitles", "Marisole's narration", 28f, new Vector2(0f, -10f), new Vector2(780f, 180f));
        HistoryVrUiFactory.CreateButton(narrationPanel.transform, "Continue", "CONTINUE", new Vector2(0f, -205f), new Vector2(340f, 80f), ContinueFromNarration);
    }

    private GameObject CreatePanel(string panelName, Vector2 size)
    {
        Image panel = HistoryVrUiFactory.CreatePanel(canvas.transform, panelName, size);
        return panel.gameObject;
    }

    private void ShowOnly(GameObject panel)
    {
        readyPanel?.SetActive(panel == readyPanel);
        hudPanel?.SetActive(panel == hudPanel);
        narrationPanel?.SetActive(panel == narrationPanel);
    }

    private void HideAllPanels()
    {
        readyPanel?.SetActive(false);
        hudPanel?.SetActive(false);
        narrationPanel?.SetActive(false);
    }

    private float GetDuration(HistoryActivityId activity) =>
        activity == HistoryActivityId.PortraitMatching ? portraitDuration : toolsDuration;

    private string GetActivityTitle(HistoryActivityId activity) =>
        activity == HistoryActivityId.PortraitMatching ? "PORTRAIT MATCHING" : "TOOLS HUNT AND SORTING";

    private string GetReadyInstructions(HistoryActivityId activity) => activity == HistoryActivityId.PortraitMatching
        ? "Find the requested portrait and bring it to the correct altar frame.\nTime limit: 30 seconds per portrait."
        : "Find the requested shoemaking tool and place it in the correct ToolMM case.\nTime limit: 2 minutes 30 seconds.";

    private string GetInitialObjective(HistoryActivityId activity) => activity == HistoryActivityId.PortraitMatching
        ? "Current objective: Awaiting portrait activity setup"
        : "Current objective: Awaiting tool activity setup";

    private string GetNarrationSubtitle(HistoryActivityId activity, HistoryActivityCompletionReason reason)
    {
        string subtitle = activity == HistoryActivityId.PortraitMatching
            ? portraitNarrationSubtitle
            : toolsNarrationSubtitle;

        string prefix = reason switch
        {
            HistoryActivityCompletionReason.Skipped => "Activity skipped. ",
            HistoryActivityCompletionReason.Timeout => "Time expired. The exhibit has been restored. ",
            _ => string.Empty
        };
        return prefix + subtitle;
    }

    private void PlayNarration(HistoryActivityId activity)
    {
        AudioClip clip = activity == HistoryActivityId.PortraitMatching
            ? portraitNarration
            : toolsNarration;
        if (narrationSource == null || clip == null)
            return;

        narrationSource.Stop();
        narrationSource.clip = clip;
        narrationSource.Play();
    }

    private void UpdateTimerText()
    {
        if (hudTimer == null)
            return;
        int seconds = Mathf.CeilToInt(Mathf.Max(0f, remainingSeconds));
        hudTimer.text = $"Time: {seconds / 60:00}:{seconds % 60:00}";
        hudTimer.color = remainingSeconds <= 5f
            ? Color.red
            : remainingSeconds <= 15f
                ? Color.yellow
                : Color.green;
    }
}
