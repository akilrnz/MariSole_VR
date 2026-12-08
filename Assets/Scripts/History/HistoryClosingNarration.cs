using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Final History Module narration and choice panel.
/// The two choice buttons expose UnityEvents so the next module or
/// exploration system can be connected later without re-enabling the
/// legacy History Tour system.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryClosingNarration : MonoBehaviour
{
    private const string InteractionVoiceId = "History_Explore_NpcInteraction";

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

    private Canvas choicesCanvas;
    private GameObject choicesPanel;
    private Camera playerCamera;

    private void Awake()
    {
        BuildChoicesPanel();
        HideChoices();
    }

    private void OnEnable()
    {
        EnsureReferences();
        if (activityFlowController != null)
            activityFlowController.ClosingNarrationRequested += PlayClosingNarration;

        if (narrationController != null)
            narrationController.NarrationContinued += HandleNarrationContinued;
    }

    private void OnDisable()
    {
        if (activityFlowController != null)
            activityFlowController.ClosingNarrationRequested -= PlayClosingNarration;

        if (narrationController != null)
            narrationController.NarrationContinued -= HandleNarrationContinued;

    }

    private void LateUpdate()
    {
        if (choicesCanvas == null || !choicesPanel.activeSelf)
            return;

        playerCamera ??= Camera.main;
        if (playerCamera == null)
            return;

        choicesCanvas.transform.localScale = Vector3.one * 0.00145f;
        Vector3 forward = playerCamera.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = playerCamera.transform.forward;
        forward.Normalize();

        choicesCanvas.transform.position =
            playerCamera.transform.position + forward * 1.35f + Vector3.down * 0.05f;
        choicesCanvas.transform.rotation = Quaternion.LookRotation(
            choicesCanvas.transform.position - playerCamera.transform.position,
            Vector3.up);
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
            false,
            false);
    }


    private void HandleNarrationContinued(string id)
    {
        if (id == "History_Closing")
            ShowChoices();
    }

    public void ContinueExploring()
    {
        StopInteractionVoice();
        HideChoices();
        marisoleExplorer?.BeginRoaming();
        onContinueExploring?.Invoke();
    }

    public void ProceedToSimulation()
    {
        StopInteractionVoice();
        HideChoices();
        marisoleExplorer?.EndRoaming();
        simulationPortalRoute?.BeginGuidance();
        onProceedToSimulation?.Invoke();
    }

    internal void ReopenExplorationChoices()
    {
        if (activityFlowController?.CurrentState != HistoryActivityState.Completed ||
            choicesPanel == null || choicesPanel.activeSelf)
            return;

        marisoleExplorer.PauseForChoices();
        ShowChoices();
        narrationController?.PlayAudioOnly(InteractionVoiceId, interactionVoiceClip, marisoleVoiceSource);
    }

    private void StopInteractionVoice()
    {
        if (narrationController != null && narrationController.IsPlaying &&
            narrationController.CurrentNarrationId == InteractionVoiceId)
            narrationController.StopNarration();
    }

    private void BuildChoicesPanel()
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
            "PROCEED TO SIMULATION",
            new Vector2(205f, -150f),
            new Vector2(350f, 90f),
            ProceedToSimulation);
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
