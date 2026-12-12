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
    internal const string InteractionVoiceId = "History_Explore_NpcInteraction";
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
    private HistoryMarisoleTrivia marisoleTrivia;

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
    private List<Renderer> explorationGuideMarkers;
    private Material explorationGuideMaterial;
    private HistoryExplorationExhibit selectedExhibit;
    private HistoryExplorationExhibit occupiedNarrationGuide;
    private int standPage;
    private float standExitTime = -1f;
    private bool explorationStarted;
    private bool exhibitInteractionsAvailable;
    private bool awaitingInteractionVoice;
    private bool useTriviaChoicesLayout;
    private Bounds triviaChoicesNpcBounds;
    private Vector3 triviaCaptionScale;
    private Camera playerCamera;

    private void Awake()
    {
        marisoleHost = marisoleExplorer != null
            ? marisoleExplorer.GetComponent<HistoryMarisoleWelcomeHost>()
            : null;
        if (marisoleExplorer != null)
            marisoleTrivia = marisoleExplorer.GetComponent<HistoryMarisoleTrivia>();
        if (marisoleTrivia != null)
            triviaCaptionScale = marisoleTrivia.CaptionRect.localScale;
        BuildPanels();
        ConfigureExplorationGuides();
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
        SetExplorationGuidesVisible(false);
    }

    private void OnDestroy()
    {
        if (explorationGuideMaterial != null)
            Destroy(explorationGuideMaterial);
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
        if (useTriviaChoicesLayout && choicesPanel.activeSelf)
        {
            RectTransform captionRect = marisoleTrivia.CaptionRect;
            captionRect.localScale = triviaCaptionScale;
            HistoryVrUiFactory.PositionTriviaChoices((RectTransform)choicesCanvas.transform, captionRect,
                playerCamera, triviaChoicesNpcBounds);
        }
        else
        {
            HistoryVrUiFactory.PositionFloatingCanvas(choicesCanvas, playerCamera, 1.35f, -0.05f, marisoleHost);
        }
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

        if (awaitingInteractionVoice && id == InteractionVoiceId)
        {
            awaitingInteractionVoice = false;
            ShowInteractionChoices();
        }
    }

    public void ContinueExploring()
    {
        StopInteractionVoice();
        simulationPortalRoute?.PausePortalGuidance(resetProgress: true);
        HideChoices();
        SetExplorationGuidesVisible(true);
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
        SetExplorationGuidesVisible(false);
        marisoleExplorer?.BeginPortalInteraction();
        simulationPortalRoute?.BeginPortalGuidance(marisoleHost);
        onProceedToSimulation?.Invoke();
    }

    internal void ReopenExplorationChoices()
    {
        if (!isActiveAndEnabled || marisoleExplorer == null || !marisoleExplorer.CanOpenChoices || awaitingInteractionVoice ||
            activityFlowController?.CurrentState != HistoryActivityState.Completed ||
            choicesPanel == null || choicesPanel.activeSelf)
            return;

        HideStandInfo();
        simulationPortalRoute?.PausePortalGuidance();
        marisoleExplorer.PauseForChoices();
        SetStandInteractions(false);
        SetExplorationGuidesVisible(false);
        awaitingInteractionVoice =
            narrationController?.PlayAudioOnly(InteractionVoiceId, interactionVoiceClip, marisoleVoiceSource) == true;
        if (!awaitingInteractionVoice)
            ShowInteractionChoices();
    }

    private void ShowInteractionChoices()
    {
        ShowChoices();
        useTriviaChoicesLayout = marisoleTrivia?.PlayRandomTrivia() != null;
        if (useTriviaChoicesLayout && marisoleHost != null && marisoleHost.TryGetVisualBounds(out triviaChoicesNpcBounds))
            triviaChoicesNpcBounds.Expand(0.10f);
    }

    private void StopInteractionVoice()
    {
        awaitingInteractionVoice = false;
        marisoleTrivia?.StopTrivia();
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

    private void ConfigureExplorationGuides()
    {
        explorationGuideMarkers = HistoryExplorationExhibit.FindGuideMarkers(gameObject.scene);
        foreach (Renderer marker in explorationGuideMarkers)
        {
            marker.enabled = false;
            if (marker.TryGetComponent(out Collider collider))
                collider.enabled = false;
            if (explorationGuideMaterial == null && marker.sharedMaterial != null)
                explorationGuideMaterial = CreateExplorationGuideMaterial(marker.sharedMaterial);
            if (explorationGuideMaterial != null)
                marker.sharedMaterial = explorationGuideMaterial;
            marker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker.receiveShadows = false;
        }
    }

    private static Material CreateExplorationGuideMaterial(Material source)
    {
        var material = new Material(source) { name = "Exploration Guide Green" };
        material.SetColor("_BaseColor", new Color(0.14f, 0.92f, 0.25f, 0.25f));
        material.SetTexture("_BaseMap", null);
        material.SetFloat("_Surface", 1f);
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_SrcBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
        material.SetInt("_DstBlendAlpha", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return material;
    }

    private void SetExplorationGuidesVisible(bool visible)
    {
        if (explorationGuideMarkers == null)
            return;

        foreach (Renderer marker in explorationGuideMarkers)
            if (marker != null)
                marker.enabled = visible;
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
        standPlayButton.gameObject.SetActive(true);
        standPlayButton.interactable = standClip != null;
        standPlayLabel.text = "PLAY NARRATION";
        previousStandPage.gameObject.SetActive(pageCount > 1);
        nextStandPage.gameObject.SetActive(pageCount > 1);
        standPageNumber.gameObject.SetActive(pageCount > 1);
        previousStandPage.interactable = index > 0;
        nextStandPage.interactable = index < pageCount - 1;
        standPageNumber.text = $"{index + 1} / {pageCount}";
    }

    private void ShowGuideNarration(HistoryExplorationExhibit exhibit)
    {
        StopStandPlayback();
        selectedExhibit = exhibit;
        standExitTime = -1f;
        standTitle.text = exhibit.GuideTitle;
        standDescription.text = exhibit.GuideDescription;
        standClip = exhibit.GuideNarration;
        standSubtitles = HistoryExplorationStandContent.GetSubtitles(standClip);
        standSubtitle.text = string.Empty;
        standPlayButton.gameObject.SetActive(false);
        previousStandPage.gameObject.SetActive(false);
        nextStandPage.gameObject.SetActive(false);
        standPageNumber.gameObject.SetActive(false);
        standInfoPanel.SetActive(true);
        ToggleStandPlayback();
    }

    private void UpdateExhibitZones()
    {
        playerCamera ??= Camera.main;
        if (playerCamera == null || explorationExhibits == null)
            return;

        // Use the tracked head so the zone works for room-scale movement and locomotion.
        Vector3 head = playerCamera.transform.position;
        HistoryExplorationExhibit enteredGuide = null;
        foreach (HistoryExplorationExhibit exhibit in explorationExhibits)
        {
            if (exhibit.PlaysOnEntry)
            {
                if (enteredGuide == null && exhibit.ContainsNarrationGuide(head))
                    enteredGuide = exhibit;
            }
            else if (exhibit.Interactable != null)
            {
                exhibit.Interactable.enabled = exhibit.Contains(head);
            }
        }

        if (enteredGuide != occupiedNarrationGuide)
        {
            occupiedNarrationGuide = enteredGuide;
            if (enteredGuide != null && enteredGuide != selectedExhibit)
                ShowGuideNarration(enteredGuide);
        }

        bool insideSelectedExhibit = selectedExhibit != null && (selectedExhibit.PlaysOnEntry
            ? selectedExhibit.ContainsNarrationGuide(head)
            : selectedExhibit.Contains(head));
        if (selectedExhibit == null || insideSelectedExhibit)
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
            "Step into a green exhibit guide to hear its narration.\n" +
            "Explore in any order.",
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
        useTriviaChoicesLayout = false;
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
