using UnityEngine;

/// <summary>
/// History Module narration integration for Portrait Matching.
/// VO 04 introduces the activity. VO 05 plays after manual completion,
/// timeout, or skip, then Continue advances to the next activity.
/// The shared HistoryNarrationController owns the panel and playback.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryPortraitMatchingNarration : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HistoryActivityFlowController activityFlowController;
    [SerializeField] private HistoryNarrationController narrationController;

    [Header("VO 04 - Introduction")]
    [SerializeField] private AudioClip vo04IntroductionClip;
    [SerializeField, TextArea(2, 5)]
    private string vo04IntroductionSubtitle =
        "These portraits represent the pioneers who helped build Marikina's " +
        "shoemaking industry. Each has a story worth remembering.";

    [Header("VO 05 - After Completion")]
    [SerializeField] private AudioClip vo05CompletionClip;
    [SerializeField, TextArea(2, 5)]
    private string vo05CompletionSubtitle =
        "Wonderful! The portraits are back in place. Their hard work and " +
        "dedication helped make Marikina known as the Shoe Capital of the Philippines.";

    private void OnEnable()
    {
        EnsureReferences();
        if (activityFlowController != null)
        {
            activityFlowController.ActivityReady += HandleActivityReady;
            activityFlowController.ActivityNarrationStarted += HandleActivityNarrationStarted;
        }

        if (narrationController != null)
            narrationController.NarrationContinued += HandleNarrationContinued;
    }

    private void OnDisable()
    {
        if (activityFlowController != null)
        {
            activityFlowController.ActivityReady -= HandleActivityReady;
            activityFlowController.ActivityNarrationStarted -= HandleActivityNarrationStarted;
        }

        if (narrationController != null)
            narrationController.NarrationContinued -= HandleNarrationContinued;

    }

    private void HandleActivityReady(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.PortraitMatching)
            return;

        EnsureReferences();
        narrationController?.PlayNarration(
            "History_Portrait_VO04",
            vo04IntroductionClip,
            "PORTRAIT MATCHING",
            vo04IntroductionSubtitle,
            false,
            false);
    }


    private void HandleActivityNarrationStarted(
        HistoryActivityId activity,
        HistoryActivityCompletionReason reason)
    {
        if (activity != HistoryActivityId.PortraitMatching)
            return;

        EnsureReferences();
        narrationController?.PlayNarration(
            "History_Portrait_VO05",
            vo05CompletionClip,
            "PORTRAIT MATCHING COMPLETE",
            vo05CompletionSubtitle,
            false,
            false);
    }

    private void HandleNarrationContinued(string id)
    {
        if (id != "History_Portrait_VO05")
            return;

        EnsureReferences();
        activityFlowController?.ContinueFromNarration();
    }

    private void EnsureReferences()
    {
        if (activityFlowController == null)
        {
            GameObject flowObject = GameObject.Find("History Tour System");
            activityFlowController = flowObject != null
                ? flowObject.GetComponent<HistoryActivityFlowController>()
                : FindFirstObjectByType<HistoryActivityFlowController>();
        }

        if (narrationController == null)
            narrationController = FindFirstObjectByType<HistoryNarrationController>();
    }
}
