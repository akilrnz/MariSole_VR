using UnityEngine;
using System.Collections;

/// <summary>
/// History Module entry point for Marisole's three-part welcome narration.
/// This component owns the VO 01-03 sequence; the shared
/// HistoryNarrationController owns the narration panel, audio playback,
/// subtitles, and Continue behavior.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryWelcomeNarration : MonoBehaviour
{
    [Header("Welcome Narration")]
    [SerializeField] private bool playOnStart;
    [SerializeField, Min(0f)] private float startDelay = 2f;
    [SerializeField] private HistoryPortraitArrivalRoute portraitRoute;
    private HistoryActivityFlowController activityFlowController;
    [SerializeField] private string narrationTitle = "WELCOME TO KAPITAN MOY'S HOUSE";

    [Header("VO 01 - Welcome")]
    [SerializeField] private AudioClip vo01WelcomeClip;
    [SerializeField, TextArea(2, 5)]
    private string vo01WelcomeSubtitle =
        "Welcome to Kapitan Moy's house! This place holds an important part of " +
        "Marikina's shoemaking history.";

    [Header("VO 02 - The Storm")]
    [SerializeField] private AudioClip vo02StormClip;
    [SerializeField, TextArea(2, 5)]
    private string vo02StormSubtitle =
        "A storm recently passed through the house, leaving the exhibits scattered " +
        "and disorganized. We need to restore them!";

    [Header("VO 03 - Asking for Help")]
    [SerializeField] private AudioClip vo03HelpClip;
    [SerializeField, TextArea(2, 5)]
    private string vo03HelpSubtitle =
        "Can you help me put everything back in place? Let's start by restoring " +
        "the portraits of Marikina's shoemaking pioneers!";

    private HistoryNarrationController narrationController;
    private bool hasPlayed;
    private int currentStep = -1;

    private void OnEnable()
    {
        narrationController = FindFirstObjectByType<HistoryNarrationController>();
        if (narrationController != null)
            narrationController.NarrationContinued += HandleNarrationContinued;
    }

    private void OnDisable()
    {
        if (narrationController != null)
            narrationController.NarrationContinued -= HandleNarrationContinued;
    }

    private void Start()
    {
        if (playOnStart)
            StartCoroutine(PlayAfterSpawnDelay());
    }

    private IEnumerator PlayAfterSpawnDelay()
    {
        yield return new WaitForSeconds(startDelay);
        PlayWelcomeNarration();
    }

    public void PlayWelcomeNarration()
    {
        if (hasPlayed)
            return;

        EnsureControllerSubscription();
        if (narrationController == null)
        {
            Debug.LogWarning(
                "HistoryWelcomeNarration could not find HistoryNarrationController.",
                this);
            return;
        }

        currentStep = 0;
        if (!PlayCurrentStep())
            currentStep = -1;
    }

    public void ResetWelcomeNarration()
    {
        hasPlayed = false;
        currentStep = -1;
    }

    private bool PlayCurrentStep()
    {
        if (narrationController == null || currentStep < 0 || currentStep > 2)
            return false;

        string id;
        string subtitle;
        AudioClip clip;

        switch (currentStep)
        {
            case 0:
                id = "History_Welcome_VO01";
                subtitle = vo01WelcomeSubtitle;
                clip = vo01WelcomeClip;
                break;
            case 1:
                id = "History_Welcome_VO02";
                subtitle = vo02StormSubtitle;
                clip = vo02StormClip;
                break;
            default:
                id = "History_Welcome_VO03";
                subtitle = vo03HelpSubtitle;
                clip = vo03HelpClip;
                break;
        }

        bool started = narrationController.PlayNarration(
            id,
            clip,
            narrationTitle,
            subtitle,
            false,
            false);

        if (started && currentStep == 2)
            hasPlayed = true;

        return started;
    }

    private void HandleNarrationContinued(string id)
    {
        if (currentStep < 0 || id != $"History_Welcome_VO0{currentStep + 1}")
            return;

        if (currentStep < 2)
        {
            currentStep++;
            PlayCurrentStep();
            return;
        }

        currentStep = -1;
        if (portraitRoute != null)
        {
            portraitRoute.BeginGuidance();
            return;
        }

        EnsureActivityFlowController();
        activityFlowController?.BeginRevisedFlow();
    }

    private void EnsureControllerSubscription()
    {
        if (narrationController == null)
            narrationController = FindFirstObjectByType<HistoryNarrationController>();

        if (narrationController != null)
        {
            narrationController.NarrationContinued -= HandleNarrationContinued;
            narrationController.NarrationContinued += HandleNarrationContinued;
        }
    }

    private void EnsureActivityFlowController()
    {
        if (activityFlowController != null)
            return;

        activityFlowController = FindFirstObjectByType<HistoryActivityFlowController>();
    }
}
