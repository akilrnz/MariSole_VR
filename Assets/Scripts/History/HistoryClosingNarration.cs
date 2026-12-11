using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Owns the final narration, choices, and entry into optional exploration.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryClosingNarration : MonoBehaviour
{
    private const string InteractionVoiceId = "History_Explore_NpcInteraction";
    private const string StandVoiceId = "History_Explore_Stand";
    private const float StandExitGraceSeconds = 0.5f;

    [Header("Closing Narration")]
    [SerializeField] private AudioClip closingNarrationClip;
    [SerializeField, TextArea(3, 8)]
    private string closingNarrationSubtitle =
        "We did it! All the important exhibits have been restored. Thank you " +
        "for helping preserve Marikina's shoemaking history. You can continue " +
        "exploring the house or try making your own shoes in the shoemaking simulation!";

    [Header("Choice Events")]
    [SerializeField] private UnityEvent onContinueExploring;
    [SerializeField] private UnityEvent onProceedToSimulation;
    [SerializeField] private HistoryPortraitArrivalRoute simulationPortalRoute;
    [SerializeField] private HistoryMarisoleExplorer marisoleExplorer;
    [SerializeField] private AudioClip interactionVoiceClip;
    [SerializeField] private AudioSource marisoleVoiceSource;

    private HistoryActivityFlowController activityFlowController;
    private HistoryNarrationController narrationController;
    private HistoryMarisoleWelcomeHost marisoleHost;

    private Canvas choicesCanvas;
    private GameObject choicesPanel;
    private GameObject explorationInstructions;
    private GameObject standInfoPanel;
    private TMP_Text standTitle;
    private TMP_Text standDescription;
    private TMP_Text standSubtitle;
    private Button standPlayButton;
    private TMP_Text standPlayLabel;
    private Button previousStandPage;
    private Button nextStandPage;
    private TMP_Text standPageNumber;
    private AudioClip standClip;
    private HistoryExplorationStandContent.SubtitleCue[] standSubtitles;
    private List<HistoryExplorationExhibit> explorationExhibits;
    private HistoryExplorationExhibit selectedExhibit;
    private int standPage;
    private float standExitTime = -1f;
    private bool explorationStarted;
    private bool exhibitInteractionsAvailable;
    private bool waitingForInteractionVoice;
    private Camera playerCamera;

    private void Awake()
    {
        marisoleHost = marisoleExplorer != null
            ? marisoleExplorer.GetComponent<HistoryMarisoleWelcomeHost>()
            : null;
        BuildPanels();
        HideChoices();
        explorationInstructions.SetActive(false);
        HideStandInfo();
    }

    private void OnEnable()
    {
        EnsureReferences();
        if (activityFlowController != null)
            activityFlowController.ClosingNarrationRequested += PlayClosingNarration;

        if (narrationController != null)
        {
            narrationController.NarrationContinued += HandleNarrationContinued;
            narrationController.NarrationFinished += HandleNarrationFinished;
        }
    }

    private void OnDisable()
    {
        if (activityFlowController != null)
            activityFlowController.ClosingNarrationRequested -= PlayClosingNarration;

        if (narrationController != null)
        {
            narrationController.NarrationContinued -= HandleNarrationContinued;
            narrationController.NarrationFinished -= HandleNarrationFinished;
        }
        StopInteractionVoice();
        HideStandInfo();
        SetStandInteractions(false);
    }

    private void LateUpdate()
    {
        if (exhibitInteractionsAvailable)
            UpdateExhibitZones();

        if (choicesCanvas == null ||
            (!choicesPanel.activeSelf && !explorationInstructions.activeSelf && !standInfoPanel.activeSelf))
            return;

        UpdateStandSubtitle();

        playerCamera ??= Camera.main;
        if (playerCamera == null)
            return;

        choicesCanvas.transform.localScale = Vector3.one * 0.00145f;
        HistoryVrUiFactory.PositionFloatingCanvas(choicesCanvas, playerCamera, 1.35f, -0.05f, marisoleHost);
    }

    private void PlayClosingNarration()
    {
        EnsureReferences();
        HideChoices();

        narrationController?.PlayNarration(
            "History_Closing",
            closingNarrationClip,
            "HISTORY MODULE COMPLETE",
            closingNarrationSubtitle,
            autoContinue: true);
    }


    private void HandleNarrationContinued(string id)
    {
        if (id == "History_Closing")
            ShowChoices();
    }

    private void HandleNarrationFinished(string id)
    {
        if (id == StandVoiceId)
            ResetStandPlaybackUi();

        if (id == InteractionVoiceId && waitingForInteractionVoice)
        {
            waitingForInteractionVoice = false;
            ShowChoices();
        }
    }

    public void ContinueExploring()
    {
        StopInteractionVoice();
        HideChoices();
        if (!explorationStarted)
        {
            explorationInstructions.SetActive(true);
            return;
        }

        ResumeExploring();
    }

    private void StartExploring()
    {
        if (!explorationInstructions.activeInHierarchy)
            return;

        explorationInstructions.SetActive(false);
        explorationExhibits = HistoryExplorationExhibit.CreateAll(gameObject.scene);
        foreach (HistoryExplorationExhibit exhibit in explorationExhibits)
            exhibit.Interactable.selectEntered.AddListener(_ => ShowStandInfo(exhibit));
        explorationStarted = true;
        ResumeExploring();
    }

    private void ResumeExploring()
    {
        SetStandInteractions(true);
        marisoleExplorer?.BeginRoaming();
        onContinueExploring?.Invoke();
    }

    public void ProceedToSimulation()
    {
        StopInteractionVoice();
        HideChoices();
        explorationInstructions.SetActive(false);
        HideStandInfo();
        SetStandInteractions(false);
        marisoleExplorer?.EndRoaming();
        simulationPortalRoute?.BeginPortalGuidance(marisoleHost);
        onProceedToSimulation?.Invoke();
    }

    internal void ReopenExplorationChoices()
    {
        if (!isActiveAndEnabled || !explorationStarted || waitingForInteractionVoice ||
            activityFlowController?.CurrentState != HistoryActivityState.Completed ||
            choicesPanel == null || choicesPanel.activeSelf)
            return;

        HideStandInfo();
        marisoleExplorer.PauseForChoices();
        SetStandInteractions(false);
        waitingForInteractionVoice = true;
        if (narrationController?.PlayAudioOnly(InteractionVoiceId, interactionVoiceClip, marisoleVoiceSource) != true)
        {
            waitingForInteractionVoice = false;
            ShowChoices();
        }
    }

    private void StopInteractionVoice()
    {
        waitingForInteractionVoice = false;
        if (narrationController != null && narrationController.IsPlaying &&
            narrationController.CurrentNarrationId == InteractionVoiceId)
            narrationController.StopNarration();
    }

    private void SetStandInteractions(bool active)
    {
        exhibitInteractionsAvailable = active;
        if (active)
        {
            UpdateExhibitZones();
            return;
        }

        if (explorationExhibits != null)
        {
            foreach (HistoryExplorationExhibit exhibit in explorationExhibits)
                if (exhibit.Interactable != null)
                    exhibit.Interactable.enabled = false;
        }
    }

    private void ShowStandInfo(HistoryExplorationExhibit exhibit)
    {
        if (!exhibitInteractionsAvailable || playerCamera == null ||
            !exhibit.Interactable.isActiveAndEnabled || !exhibit.Contains(playerCamera.transform.position))
            return;

        selectedExhibit = exhibit;
        standExitTime = -1f;
        ShowStandPage(0);
        standInfoPanel.SetActive(true);
    }

    private void ShowStandPage(int index)
    {
        if (selectedExhibit == null || index < 0 || index >= selectedExhibit.Entries.Count)
            return;

        StopStandPlayback();
        standPage = index;
        int pageCount = selectedExhibit.Entries.Count;
        HistoryTourStop stand = selectedExhibit.Entries[index];
        var content = HistoryExplorationStandContent.Get(stand);
        standTitle.text = content.Title;
        standDescription.text = content.Description;
        standClip = stand.Narration;
        standSubtitles = HistoryExplorationStandContent.GetSubtitles(standClip);
        standPlayButton.interactable = standClip != null;
        standPlayLabel.text = "PLAY NARRATION";
        previousStandPage.gameObject.SetActive(pageCount > 1);
        nextStandPage.gameObject.SetActive(pageCount > 1);
        standPageNumber.gameObject.SetActive(pageCount > 1);
        previousStandPage.interactable = index > 0;
        nextStandPage.interactable = index < pageCount - 1;
        standPageNumber.text = $"{index + 1} / {pageCount}";
    }

    private void UpdateExhibitZones()
    {
        playerCamera ??= Camera.main;
        if (playerCamera == null || explorationExhibits == null)
            return;

        // Use the tracked head so the zone works for room-scale movement and locomotion.
        Vector3 head = playerCamera.transform.position;
        foreach (HistoryExplorationExhibit exhibit in explorationExhibits)
        {
            if (exhibit.Interactable != null)
                exhibit.Interactable.enabled = exhibit.Contains(head);
        }

        if (selectedExhibit == null || selectedExhibit.Contains(head))
        {
            standExitTime = -1f;
            return;
        }

        if (standExitTime < 0f)
            standExitTime = Time.unscaledTime + StandExitGraceSeconds;
        if (Time.unscaledTime < standExitTime)
            return;

        HideStandInfo();
    }

    private void HideStandInfo()
    {
        selectedExhibit = null;
        standExitTime = -1f;
        if (standInfoPanel == null)
            return;

        StopStandPlayback();
        standInfoPanel.SetActive(false);
        standClip = null;
    }

    private void ToggleStandPlayback()
    {
        if (!standInfoPanel.activeInHierarchy || standClip == null || narrationController == null)
            return;

        if (narrationController.IsPlaying && narrationController.CurrentNarrationId == StandVoiceId)
        {
            StopStandPlayback();
            return;
        }

        if (narrationController.PlayAudioOnly(StandVoiceId, standClip, interruptAudioOnly: true))
        {
            standPlayLabel.text = "STOP NARRATION";
            UpdateStandSubtitle();
        }
    }

    private void UpdateStandSubtitle()
    {
        if (!standInfoPanel.activeSelf || narrationController == null ||
            !narrationController.TryGetPlaybackTime(StandVoiceId, out float seconds))
            return;

        string subtitle = string.Empty;
        foreach (var cue in standSubtitles)
        {
            if (cue.start <= seconds && seconds < cue.end)
            {
                subtitle = cue.text;
                break;
            }
        }

        if (standSubtitle.text != subtitle)
            standSubtitle.text = subtitle;
    }

    private void StopStandPlayback()
    {
        if (narrationController != null && narrationController.IsPlaying &&
            narrationController.CurrentNarrationId == StandVoiceId)
        {
            narrationController.StopNarration();
            ResetStandPlaybackUi();
        }
    }

    private void ResetStandPlaybackUi()
    {
        standSubtitle.text = string.Empty;
        standPlayLabel.text = "REPLAY NARRATION";
    }

    private void BuildPanels()
    {
        HistoryVrUiFactory.EnsureXrEventSystem();
        choicesCanvas = HistoryVrUiFactory.CreateWorldCanvas(
            "History Closing Choices UI",
            new Vector2(900f, 620f),
            0.00145f,
            50);

        Image surface = HistoryVrUiFactory.CreatePanel(
            choicesCanvas.transform,
            "Closing Choices Panel",
            new Vector2(900f, 620f));
        choicesPanel = surface.gameObject;

        HistoryVrUiFactory.CreateText(
            choicesPanel.transform,
            "Closing Title",
            "HISTORY MODULE COMPLETE",
            40f,
            new Vector2(0f, 190f),
            new Vector2(820f, 70f));

        HistoryVrUiFactory.CreateText(
            choicesPanel.transform,
            "Closing Prompt",
            "What would you like to do next?",
            30f,
            new Vector2(0f, 70f),
            new Vector2(780f, 80f));

        HistoryVrUiFactory.CreateButton(
            choicesPanel.transform,
            "Continue Exploring the House",
            "CONTINUE EXPLORING",
            new Vector2(-205f, -150f),
            new Vector2(350f, 90f),
            ContinueExploring);

        HistoryVrUiFactory.CreateButton(
            choicesPanel.transform,
            "Proceed to Shoemaking Simulation",
            "PROCEED TO\nSHOEMAKING SIMULATION",
            new Vector2(205f, -150f),
            new Vector2(350f, 90f),
            ProceedToSimulation);

        explorationInstructions = HistoryVrUiFactory.CreatePanel(
            choicesCanvas.transform,
            "Free Exploration Instructions",
            new Vector2(900f, 620f)).gameObject;

        HistoryVrUiFactory.CreateText(
            explorationInstructions.transform,
            "Exploration Title",
            "FREE EXPLORATION",
            40f,
            new Vector2(0f, 190f),
            new Vector2(820f, 70f));

        HistoryVrUiFactory.CreateText(
            explorationInstructions.transform,
            "Exploration Instructions",
            "Step into an exhibit area, then point at an information sign and press the controller trigger. " +
            "Select Play Narration to listen. Explore in any order.",
            30f,
            new Vector2(0f, 35f),
            new Vector2(780f, 180f));

        HistoryVrUiFactory.CreateButton(
            explorationInstructions.transform,
            "Start Exploring",
            "START EXPLORING",
            new Vector2(0f, -150f),
            new Vector2(350f, 90f),
            StartExploring);

        BuildStandInfoPanel();
    }

    private void BuildStandInfoPanel()
    {
        standInfoPanel = HistoryVrUiFactory.CreatePanel(
            choicesCanvas.transform,
            "Information Stand Panel",
            new Vector2(900f, 620f)).gameObject;

        standTitle = HistoryVrUiFactory.CreateText(
            standInfoPanel.transform,
            "Stand Title",
            string.Empty,
            40f,
            new Vector2(0f, 175f),
            new Vector2(790f, 100f));

        standDescription = HistoryVrUiFactory.CreateText(
            standInfoPanel.transform,
            "Stand Description",
            string.Empty,
            30f,
            new Vector2(0f, 65f),
            new Vector2(780f, 135f));

        standSubtitle = HistoryVrUiFactory.CreateText(
            standInfoPanel.transform,
            "Stand Subtitle",
            string.Empty,
            27f,
            new Vector2(0f, -52f),
            new Vector2(780f, 100f));
        standSubtitle.color = Color.white;

        previousStandPage = HistoryVrUiFactory.CreateButton(
            standInfoPanel.transform, "Previous Entry", "PREVIOUS", new Vector2(-205f, -140f),
            new Vector2(200f, 56f), () => ShowStandPage(standPage - 1));
        nextStandPage = HistoryVrUiFactory.CreateButton(
            standInfoPanel.transform, "Next Entry", "NEXT", new Vector2(205f, -140f),
            new Vector2(200f, 56f), () => ShowStandPage(standPage + 1));
        standPageNumber = HistoryVrUiFactory.CreateText(
            standInfoPanel.transform, "Entry Number", string.Empty, 27f,
            new Vector2(0f, -140f), new Vector2(130f, 56f));

        standPlayButton = HistoryVrUiFactory.CreateButton(
            standInfoPanel.transform,
            "Play Narration",
            "PLAY NARRATION",
            new Vector2(-205f, -224f),
            new Vector2(350f, 90f),
            ToggleStandPlayback);
        standPlayLabel = standPlayButton.GetComponentInChildren<TMP_Text>();

        HistoryVrUiFactory.CreateButton(
            standInfoPanel.transform,
            "Close",
            "CLOSE",
            new Vector2(205f, -224f),
            new Vector2(350f, 90f),
            HideStandInfo);
    }

    private void ShowChoices()
    {
        if (choicesPanel != null)
            choicesPanel.SetActive(true);
    }

    private void HideChoices()
    {
        if (choicesPanel != null)
            choicesPanel.SetActive(false);
    }

    private void EnsureReferences()
    {
        if (activityFlowController == null)
            activityFlowController = FindFirstObjectByType<HistoryActivityFlowController>();

        if (narrationController == null)
            narrationController = FindFirstObjectByType<HistoryNarrationController>();
    }
}
