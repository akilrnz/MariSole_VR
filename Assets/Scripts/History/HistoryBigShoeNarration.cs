using UnityEngine;

/// <summary>
/// History Module narration integration for the Big Shoe Puzzle.
/// VO 06 introduces the Big Shoe activity after Portrait Matching. After the
/// Big Shoe activity completes, VO 07 introduces the reveal, then the asset
/// is activated and VO 08 describes its meaning. Continue after VO 08
/// advances to Tools Sorting.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryBigShoeNarration : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject bigShoeRevealRoot;

    [Header("VO 06 - Big Shoe Introduction")]
    [SerializeField] private AudioClip vo06IntroductionClip;
    [SerializeField, TextArea(2, 5)]
    private string vo06IntroductionSubtitle =
        "Now let's go to the Big Shoe exhibit.";

    [Header("VO 07 - Before Reveal")]
    [SerializeField] private AudioClip vo07BeforeRevealClip;
    [SerializeField, TextArea(2, 5)]
    private string vo07BeforeRevealSubtitle =
        "Great job! Please step back and watch as we bring the Big Shoe back to life!";

    [Header("VO 08 - During Reveal")]
    [SerializeField] private AudioClip vo08DuringRevealClip;
    [SerializeField, TextArea(2, 5)]
    private string vo08DuringRevealSubtitle =
        "WOW, Look at that! This remarkable Big Shoe represents Marikina's creativity, " +
        "craftsmanship, and pride in shoemaking.";

    private HistoryActivityFlowController activityFlowController;
    private HistoryNarrationController narrationController;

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
        if (activity != HistoryActivityId.BigShoePuzzle)
            return;

        EnsureReferences();
        narrationController?.PlayNarration(
            "History_BigShoe_VO06",
            vo06IntroductionClip,
            "BIG SHOE PUZZLE",
            vo06IntroductionSubtitle,
            false,
            false);
    }

    private void HandleActivityNarrationStarted(
        HistoryActivityId activity,
        HistoryActivityCompletionReason reason)
    {
        if (activity != HistoryActivityId.BigShoePuzzle)
            return;

        EnsureReferences();
        narrationController?.PlayNarration(
            "History_BigShoe_VO07",
            vo07BeforeRevealClip,
            "BIG SHOE REVEAL",
            vo07BeforeRevealSubtitle,
            false,
            false);
    }

    private void HandleNarrationContinued(string id)
    {
        if (id == "History_BigShoe_VO07")
        {
            ActivateBigShoe();
            narrationController?.PlayNarration(
                "History_BigShoe_VO08",
                vo08DuringRevealClip,
                "MARIKINA'S BIG SHOE",
                vo08DuringRevealSubtitle,
                false,
                false);
            return;
        }

        if (id == "History_BigShoe_VO08")
        {
            EnsureReferences();
            activityFlowController?.ContinueFromNarration();
        }
    }

    private void ActivateBigShoe()
    {
        EnsureReferences();
        if (bigShoeRevealRoot != null)
            bigShoeRevealRoot.SetActive(true);
    }

    private void EnsureReferences()
    {
        if (activityFlowController == null)
            activityFlowController = FindFirstObjectByType<HistoryActivityFlowController>();

        if (narrationController == null)
            narrationController = FindFirstObjectByType<HistoryNarrationController>();

        if (bigShoeRevealRoot == null)
            bigShoeRevealRoot = GameObject.Find("MARIKINABIGSHOE");
    }
}
