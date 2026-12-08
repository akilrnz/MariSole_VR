using System;
using UnityEngine;

/// <summary>
/// History Module narration integration for Tools Hunt and Sorting.
/// Uses the shared narration controller for the exhibit introduction,
/// tool-stage explanations, and completion narration.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryToolSortingNarration : MonoBehaviour
{
    [Header("VO 09 - Tools Exhibit")]
    [SerializeField] private AudioClip vo09ToolsExhibitClip;
    [SerializeField, TextArea(2, 5)]
    private string vo09ToolsExhibitSubtitle =
        "DONE! Let's go and fix the next exhibit which are the tools in making shoes.";

    [Header("VO 10 - Tools Instruction")]
    [SerializeField] private AudioClip vo10ToolsInstructionClip;
    [SerializeField, TextArea(2, 5)]
    private string vo10ToolsInstructionSubtitle =
        "The tools are located in the table, follow your wristband on what tools you should fix first.";

    [Header("VO 11 - Tools Finish")]
    [SerializeField] private AudioClip vo11ToolsFinishClip;
    [SerializeField, TextArea(2, 5)]
    private string vo11ToolsFinishSubtitle =
        "WOOOOO! Now every tool is now in the right order. Every tool has its own purpose in creating a finished shoe.";

    [Header("Tool Search Narrations")]
    [SerializeField] private AudioClip tailorsChalkClip;
    [SerializeField] private AudioClip leatherScissorsClip;
    [SerializeField] private AudioClip rugbyAdhesiveClip;
    [SerializeField] private AudioClip threadSpoolClip;
    [SerializeField] private AudioClip shoeLastClip;
    [SerializeField] private AudioClip shoePolishClip;

    private HistoryActivityFlowController activityFlowController;
    private HistoryNarrationController narrationController;
    private ToolSortingActivity toolSortingActivity;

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

        if (toolSortingActivity != null)
            toolSortingActivity.ToolRequested += HandleToolRequested;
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

        if (toolSortingActivity != null)
            toolSortingActivity.ToolRequested -= HandleToolRequested;

    }

    private void HandleActivityReady(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.ToolsHuntSorting)
            return;

        EnsureReferences();
        narrationController?.PlayNarration(
            "History_Tools_VO09",
            vo09ToolsExhibitClip,
            "TOOLS HUNT AND SORTING",
            vo09ToolsExhibitSubtitle,
            false,
            false);
    }


    private void HandleNarrationContinued(string id)
    {
        if (id == "History_Tools_VO09")
        {
            narrationController?.PlayNarration(
                "History_Tools_VO10",
                vo10ToolsInstructionClip,
                "TOOLS HUNT AND SORTING",
                vo10ToolsInstructionSubtitle,
                false,
                false);
            return;
        }

        if (id == "History_Tools_VO11")
        {
            EnsureReferences();
            activityFlowController?.ContinueFromNarration();
        }
    }

    private void HandleToolRequested(string toolId, string categoryLabel)
    {
        EnsureReferences();

        string subtitle = GetToolEducation(toolId, categoryLabel);
        if (string.IsNullOrWhiteSpace(subtitle))
            return;

        narrationController?.PlayAudioOnly(
            "History_Tools_Education_" + toolId,
            GetToolEducationClip(toolId));
    }

    private void HandleActivityNarrationStarted(
        HistoryActivityId activity,
        HistoryActivityCompletionReason reason)
    {
        if (activity != HistoryActivityId.ToolsHuntSorting)
            return;

        EnsureReferences();

        narrationController?.PlayNarration(
            "History_Tools_VO11",
            vo11ToolsFinishClip,
            "TOOLS SORTING COMPLETE",
            vo11ToolsFinishSubtitle,
            false,
            false,
            autoContinue: true);
    }

    private string GetToolEducation(string toolId, string categoryLabel)
    {
        return toolId switch
        {
            "TailorsChalk" =>
                "Tailor's Chalk is used to mark patterns and designs onto leather before cutting.",
            "Scissors" =>
                "Leather Scissors are used to cut leather according to the marked patterns.",
            "Rugby" =>
                "Rugby Adhesive is used to bond leather and other shoe materials together.",
            "ThreadSpool" =>
                "A Thread Spool provides the thread used to stitch leather pieces together.",
            "ShoeLast" =>
                "A Shoe Last is a mold used to shape the shoe during the lasting process.",
            "ShoePolish" =>
                "Shoe Polish is used to improve the shoe's appearance and give it a smooth, shiny finish.",
            _ => string.IsNullOrWhiteSpace(categoryLabel)
                ? string.Empty
                : categoryLabel + " is an important stage in shoemaking."
        };
    }

    private AudioClip GetToolEducationClip(string toolId)
    {
        return toolId switch
        {
            "TailorsChalk" => tailorsChalkClip,
            "Scissors" => leatherScissorsClip,
            "Rugby" => rugbyAdhesiveClip,
            "ThreadSpool" => threadSpoolClip,
            "ShoeLast" => shoeLastClip,
            "ShoePolish" => shoePolishClip,
            _ => null
        };
    }

    private void EnsureReferences()
    {
        if (activityFlowController == null)
            activityFlowController = FindFirstObjectByType<HistoryActivityFlowController>();

        if (narrationController == null)
            narrationController = FindFirstObjectByType<HistoryNarrationController>();

        if (toolSortingActivity == null)
            toolSortingActivity = FindFirstObjectByType<ToolSortingActivity>();
    }
}
