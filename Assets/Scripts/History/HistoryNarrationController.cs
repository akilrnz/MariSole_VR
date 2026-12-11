using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shared narration controller for the History Module.
/// Owns narration state, audio playback, subtitles, Continue/Close behavior,
/// and optional activity-timer pausing. Activity-specific systems request
/// narration through this controller instead of creating their own panels.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryNarrationController : MonoBehaviour
{
    public enum NarrationState
    {
        Idle,
        Playing,
        WaitingForContinue,
        Closed
    }

    [Header("Narration UI")]
    [SerializeField, Min(0.5f)] private float panelDistance = 1.35f;
    [SerializeField] private float panelVerticalOffset = -0.05f;
    [SerializeField, Min(0.0005f)] private float panelScale = 0.00145f;
    [SerializeField] private HistoryMarisoleWelcomeHost marisoleHost;

    private Canvas canvas;
    private GameObject panel;
    private TMP_Text titleText;
    private TMP_Text speakerText;
    private TMP_Text subtitleText;
    private Button continueButton;
    private Button closeButton;
    private AudioSource audioSource;
    private AudioSource externalAudioSource;
    private Camera playerCamera;
    private float? narrationPanelSideOffset;
    private HistoryActivityFlowController flowController;
    private bool resumeActivityTimer;
    private bool closeAfterNarration;
    private bool audioOnly;
    private bool autoContinueOnFinish;
    private string narrationId;

    public NarrationState State { get; private set; } = NarrationState.Idle;
    public bool IsPlaying => State == NarrationState.Playing;
    public string CurrentNarrationId => narrationId;
    private AudioSource ActiveAudioSource => externalAudioSource != null ? externalAudioSource : audioSource;

    public event Action<string> NarrationStarted;
    public event Action<string> NarrationFinished;
    public event Action<string> NarrationContinued;
    public event Action<string> NarrationClosed;

    private void Awake()
    {
        flowController = GetComponentInParent<HistoryActivityFlowController>();
        BuildInterface();
        HidePanel();
    }

    private void Update()
    {
        if (State != NarrationState.Playing || audioSource == null)
            return;

        if (ActiveAudioSource.isPlaying)
            return;

        if (audioOnly)
        {
            FinishAudioOnly();
            return;
        }

        State = NarrationState.WaitingForContinue;
        string finishedId = narrationId;
        bool shouldContinue = autoContinueOnFinish;
        continueButton.gameObject.SetActive(!shouldContinue);
        closeButton.gameObject.SetActive(!shouldContinue && closeAfterNarration);
        NarrationFinished?.Invoke(finishedId);
        if (shouldContinue && narrationId == finishedId)
            ContinueNarration();
    }

    private void LateUpdate()
    {
        if (canvas == null || !panel.activeSelf)
            return;

        playerCamera ??= Camera.main;
        if (playerCamera == null)
            return;

        canvas.transform.localScale = Vector3.one * panelScale;
        narrationPanelSideOffset = HistoryVrUiFactory.PositionFloatingCanvas(
            canvas, playerCamera, panelDistance, panelVerticalOffset, marisoleHost, narrationPanelSideOffset);
    }

    public bool PlayNarration(
        string id,
        AudioClip clip,
        string title,
        string subtitle,
        bool pauseActivityTimer = false,
        bool allowClose = false,
        bool autoContinue = false)
    {
        if ((State == NarrationState.Playing && !audioOnly) ||
            State == NarrationState.WaitingForContinue)
            return false;

        narrationId = string.IsNullOrWhiteSpace(id) ? "HistoryNarration" : id;
        audioOnly = false;
        autoContinueOnFinish = autoContinue;
        closeAfterNarration = allowClose;
        resumeActivityTimer = pauseActivityTimer &&
                              flowController != null &&
                              flowController.CurrentState == HistoryActivityState.Active;

        if (resumeActivityTimer)
            flowController.PauseTimer();

        flowController?.HidePanelsForExternalNarration();

        titleText.text = title;
        speakerText.text = "MARISOLE";
        subtitleText.text = subtitle;
        continueButton.GetComponent<RectTransform>().anchoredPosition =
            allowClose ? new Vector2(-190f, -205f) : new Vector2(0f, -205f);
        closeButton.GetComponent<RectTransform>().anchoredPosition =
            new Vector2(190f, -205f);
        continueButton.gameObject.SetActive(false);
        closeButton.gameObject.SetActive(false);
        ShowPanel();

        StopAudioPlayback();
        audioSource.clip = clip;
        marisoleHost?.FacePlayerForNarration();
        State = NarrationState.Playing;
        NarrationStarted?.Invoke(narrationId);

        if (clip == null && !autoContinue)
        {
            State = NarrationState.WaitingForContinue;
            continueButton.gameObject.SetActive(true);
            closeButton.gameObject.SetActive(closeAfterNarration);
        }
        else if (clip != null)
        {
            audioSource.Play();
        }

        return true;
    }

    public bool PlayAudioOnly(
        string id,
        AudioClip clip,
        AudioSource playbackSource = null,
        bool interruptAudioOnly = false)
    {
        if ((State == NarrationState.Playing && (!audioOnly || !interruptAudioOnly)) ||
            State == NarrationState.WaitingForContinue ||
            clip == null)
            return false;

        narrationId = string.IsNullOrWhiteSpace(id) ? "HistoryAudio" : id;
        audioOnly = true;
        resumeActivityTimer = false;
        closeAfterNarration = false;
        HidePanel();
        StopAudioPlayback();
        externalAudioSource = playbackSource;
        AudioSource source = ActiveAudioSource;
        source.clip = clip;
        marisoleHost?.FacePlayerForNarration();
        State = NarrationState.Playing;
        NarrationStarted?.Invoke(narrationId);
        source.Play();
        return true;
    }

    public bool TryGetPlaybackTime(string id, out float seconds)
    {
        AudioSource source = ActiveAudioSource;
        if (IsPlaying && narrationId == id && source != null && source.isPlaying)
        {
            seconds = source.time;
            return true;
        }

        seconds = 0f;
        return false;
    }

    public void ContinueNarration()
    {
        if (State != NarrationState.WaitingForContinue)
            return;

        string continuedNarrationId = narrationId;
        FinishAndHide();
        NarrationContinued?.Invoke(continuedNarrationId);
    }

    public void CloseNarration()
    {
        if (State != NarrationState.Playing &&
            State != NarrationState.WaitingForContinue)
            return;

        StopAudioPlayback();
        NarrationClosed?.Invoke(narrationId);
        FinishAndHide();
    }

    public void StopNarration()
    {
        if (State == NarrationState.Idle)
            return;

        StopAudioPlayback();
        FinishAndHide();
    }

    private void StopAudioPlayback()
    {
        AudioSource source = ActiveAudioSource;
        if (source != null)
            source.Stop();
        externalAudioSource = null;
    }

    private void FinishAndHide()
    {
        if (resumeActivityTimer && flowController != null)
            flowController.ResumeTimer();

        resumeActivityTimer = false;
        audioOnly = false;
        autoContinueOnFinish = false;
        State = NarrationState.Closed;
        HidePanel();
        flowController?.RestorePanelsAfterExternalNarration();
    }

    private void FinishAudioOnly()
    {
        audioOnly = false;
        externalAudioSource = null;
        State = NarrationState.Closed;
        NarrationFinished?.Invoke(narrationId);
    }

    private void BuildInterface()
    {
        HistoryVrUiFactory.EnsureXrEventSystem();
        canvas = HistoryVrUiFactory.CreateWorldCanvas(
            "History Narration UI",
            new Vector2(900f, 620f),
            panelScale,
            45);

        audioSource = canvas.gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;

        Image surface = HistoryVrUiFactory.CreatePanel(
            canvas.transform,
            "Narration Panel",
            new Vector2(900f, 620f));
        panel = surface.gameObject;

        titleText = HistoryVrUiFactory.CreateText(
            panel.transform,
            "Narration Title",
            "HISTORY NARRATION",
            40f,
            new Vector2(0f, 195f),
            new Vector2(820f, 65f));

        speakerText = HistoryVrUiFactory.CreateText(
            panel.transform,
            "Marisole Display",
            "MARISOLE",
            24f,
            new Vector2(0f, 115f),
            new Vector2(780f, 75f));

        subtitleText = HistoryVrUiFactory.CreateText(
            panel.transform,
            "Narration Subtitles",
            "Narration subtitles",
            28f,
            new Vector2(0f, -10f),
            new Vector2(780f, 180f));

        continueButton = HistoryVrUiFactory.CreateButton(
            panel.transform,
            "Continue Narration",
            "CONTINUE",
            new Vector2(0f, -205f),
            new Vector2(340f, 80f),
            ContinueNarration);

        closeButton = HistoryVrUiFactory.CreateButton(
            panel.transform,
            "Close Narration",
            "CLOSE",
            new Vector2(190f, -205f),
            new Vector2(340f, 80f),
            CloseNarration);
    }

    private void ShowPanel()
    {
        // Choose clearance once per cue so face swaps and floating do not move the panel.
        narrationPanelSideOffset = null;
        panel.SetActive(true);
    }

    private void HidePanel()
    {
        if (panel != null)
            panel.SetActive(false);
    }
}
