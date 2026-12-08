using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Controls the History Module's six-tool hunt and sorting activity.
/// It is isolated from PortraitMatchingActivity and uses the shared flow
/// controller only through its public activity events and HUD methods.
/// </summary>
[DisallowMultipleComponent]
public sealed class ToolSortingActivity : MonoBehaviour
{
    private sealed class ToolEntry
    {
        public ToolSortingIdentity identity;
        public XRGrabInteractable interactable;
        public Rigidbody body;
        public ToolPlacementGuide guide;
        public string categoryLabel;
        public bool placed;
    }

    private static readonly string[] ToolOrder =
    {
        "TailorsChalk",
        "Scissors",
        "Rugby",
        "ThreadSpool",
        "ShoeLast",
        "ShoePolish"
    };

    [SerializeField] private HistoryActivityFlowController flowController;

    private readonly List<ToolEntry> entries = new();
    private int currentIndex;
    private bool configured;

    private void Start()
    {
        IsolateHistorySortingRecovery();
    }

    public int CompletedCount { get; private set; }
    public int TotalCount => entries.Count;
    public event Action<string, string> ToolRequested;

    private void Awake()
    {
        flowController ??= GetComponent<HistoryActivityFlowController>();
        BuildEntries();
    }

    private void OnEnable()
    {
        if (flowController == null)
            flowController = GetComponent<HistoryActivityFlowController>();

        if (flowController == null)
            return;

        flowController.ActivityReady += OnActivityReady;
        flowController.ActivityStarted += OnActivityStarted;
        flowController.ActivityNarrationStarted += OnActivityNarrationStarted;
    }

    private void OnDisable()
    {
        if (flowController == null)
            return;

        flowController.ActivityReady -= OnActivityReady;
        flowController.ActivityStarted -= OnActivityStarted;
        flowController.ActivityNarrationStarted -= OnActivityNarrationStarted;
    }

    private void BuildEntries()
    {
        entries.Clear();
        ToolSortingIdentity[] identities = GetComponentsInChildren<ToolSortingIdentity>(true);
        ToolSortingPlacement[] placements = GetComponentsInChildren<ToolSortingPlacement>(true);

        foreach (string toolId in ToolOrder)
        {
            ToolSortingIdentity identity = FindIdentity(identities, toolId);
            if (identity == null)
            {
                Debug.LogError($"Tool sorting is missing tool identity '{toolId}'.", this);
                continue;
            }

            ToolSortingPlacement placement = FindPlacement(placements, toolId);
            if (placement == null)
            {
                Debug.LogError($"Tool sorting is missing placement for '{toolId}'.", this);
                continue;
            }

            XRGrabInteractable interactable = identity.GetComponent<XRGrabInteractable>();
            Rigidbody body = identity.GetComponent<Rigidbody>();
            ToolPlacementGuide guide = placement.GetComponent<ToolPlacementGuide>();
            if (interactable == null || body == null || guide == null)
            {
                Debug.LogError(
                    $"Tool '{identity.name}' needs XRGrabInteractable, Rigidbody, and ToolPlacementGuide setup.",
                    identity);
                continue;
            }

            entries.Add(new ToolEntry
            {
                identity = identity,
                interactable = interactable,
                body = body,
                guide = guide,
                categoryLabel = placement.CategoryLabel
            });
        }

        configured = entries.Count == ToolOrder.Length;
    }

    private static ToolSortingIdentity FindIdentity(ToolSortingIdentity[] identities, string id)
    {
        foreach (ToolSortingIdentity identity in identities)
            if (identity != null && string.Equals(identity.ToolId, id, StringComparison.Ordinal))
                return identity;
        return null;
    }

    private static ToolSortingPlacement FindPlacement(ToolSortingPlacement[] placements, string id)
    {
        foreach (ToolSortingPlacement placement in placements)
            if (placement != null && string.Equals(placement.ExpectedToolId, id, StringComparison.Ordinal))
                return placement;
        return null;
    }

    private void OnActivityReady(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.ToolsHuntSorting || !configured)
            return;

        IsolateHistorySortingRecovery();
        currentIndex = 0;
        CompletedCount = 0;
        foreach (ToolEntry entry in entries)
        {
            entry.placed = false;
            entry.identity.SetPlaced(false);
            entry.guide.ResetGuide();
            entry.interactable.enabled = true;
            entry.body.isKinematic = false;
            entry.body.useGravity = true;
        }

        UpdateObjective();
    }

    private void OnActivityStarted(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.ToolsHuntSorting || !configured)
            return;

        IsolateHistorySortingRecovery();
        ShowCurrentGuide();
        UpdateObjective();
        RequestCurrentTool();
    }

    /// <summary>
    /// WorkshopToolBootstrap can add WorkshopToolRecovery to objects whose
    /// names contain Scissors or Rugby. History sorting owns only the tools
    /// under this activity root, so disable recovery only on those entries.
    /// The shared WorkshopToolRecovery implementation is never modified.
    /// </summary>
    private void IsolateHistorySortingRecovery()
    {
        if (!configured)
            return;

        foreach (ToolEntry entry in entries)
        {
            if (entry.identity == null ||
                !entry.identity.transform.IsChildOf(transform))
                continue;

            WorkshopToolRecovery recovery =
                entry.identity.GetComponent<WorkshopToolRecovery>();
            recovery?.CommitToWorkflowPose();
        }
    }

    private void OnActivityNarrationStarted(
        HistoryActivityId activity,
        HistoryActivityCompletionReason reason)
    {
        if (activity != HistoryActivityId.ToolsHuntSorting || !configured)
            return;

        if (reason == HistoryActivityCompletionReason.Timeout ||
            reason == HistoryActivityCompletionReason.Skipped)
        {
            for (int i = currentIndex; i < entries.Count; i++)
                PlaceEntry(entries[i]);

            currentIndex = entries.Count;
            UpdateObjective();
        }
    }

    public bool TryPlaceTool(
        XRGrabInteractable interactable,
        string expectedToolId,
        ToolPlacementGuide guide)
    {
        if (!configured || flowController == null ||
            flowController.CurrentActivity != HistoryActivityId.ToolsHuntSorting ||
            flowController.CurrentState != HistoryActivityState.Active ||
            currentIndex >= entries.Count)
            return false;

        ToolEntry current = entries[currentIndex];
        if (current.guide != guide || current.interactable != interactable ||
            !string.Equals(current.identity.ToolId, expectedToolId, StringComparison.Ordinal) ||
            current.placed)
            return false;

        PlaceEntry(current);
        currentIndex++;
        CompletedCount++;

        if (currentIndex >= entries.Count)
        {
            UpdateObjective();
            flowController.CompleteCurrentActivity(HistoryActivityCompletionReason.Manual);
            return true;
        }

        ShowCurrentGuide();
        UpdateObjective();
        RequestCurrentTool();
        return true;
    }

    private void RequestCurrentTool()
    {
        if (currentIndex >= entries.Count)
            return;

        ToolEntry current = entries[currentIndex];
        ToolRequested?.Invoke(current.identity.ToolId, current.categoryLabel);
    }

    private void PlaceEntry(ToolEntry entry)
    {
        if (entry == null || entry.placed)
            return;

        // Release any active XR selection before locking the body at its final pose.
        entry.interactable.enabled = false;
        Transform tool = entry.identity.transform;
        Pose snapPose = entry.identity.GetSnapPose(entry.guide.transform);
        tool.SetPositionAndRotation(snapPose.position, snapPose.rotation);
        entry.body.position = snapPose.position;
        entry.body.rotation = snapPose.rotation;
        entry.body.linearVelocity = Vector3.zero;
        entry.body.angularVelocity = Vector3.zero;
        entry.body.isKinematic = true;
        entry.body.useGravity = false;
        WorkshopToolRecovery recovery = entry.identity.GetComponent<WorkshopToolRecovery>();
        recovery?.CommitToWorkflowPose();
        entry.identity.SetPlaced(true);
        entry.placed = true;
        entry.guide.ResetGuide();
    }

    private void ShowCurrentGuide()
    {
        for (int i = 0; i < entries.Count; i++)
            entries[i].guide.SetVisible(i == currentIndex && !entries[i].placed);
    }

    private void UpdateObjective()
    {
        if (flowController == null || currentIndex >= entries.Count)
        {
            flowController?.SetObjective("All tools sorted.", $"Progress: {CompletedCount}/{entries.Count}", "Excellent work. You identified every shoemaking stage.");
            return;
        }

        ToolEntry current = entries[currentIndex];
        flowController.SetObjective(
            $"SHOEMAKING PROCESS\n{current.categoryLabel}\nTool needed: {current.identity.DisplayName}",
            $"Progress: {CompletedCount}/{entries.Count}",
            "Find the highlighted tool and place it in the matching category.");
    }
}
