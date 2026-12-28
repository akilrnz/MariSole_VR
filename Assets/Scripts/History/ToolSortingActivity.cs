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
        public PortraitHighlightVisual highlight;
        public GameObject categoryVisual;
        public string categoryLabel;
        public bool placed;
    }

    private static readonly (string ToolId, string CategoryObjectName)[] ToolOrder =
    {
        ("TailorsChalk", "PatternMakingandTracing"),
        ("Scissors", "LeatherCutting"),
        ("Rugby", "BondingandGluing"),
        ("ThreadSpool", "Stitching"),
        ("ShoeLast", "Lasting"),
        ("ShoePolish", "Finishing")
    };

    [SerializeField] private HistoryActivityFlowController flowController;

    private readonly List<ToolEntry> entries = new();
    private int currentIndex;
    private bool configured;
    private Material nameplateMaterial;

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
        foreach (ToolEntry entry in entries)
            entry.categoryVisual?.SetActive(entry.placed);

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
        Material highlightMaterial = FindFirstObjectByType<PortraitHighlightVisual>(FindObjectsInactive.Include)?.SharedMaterial;

        foreach (var (toolId, categoryObjectName) in ToolOrder)
        {
            GameObject categoryVisual = transform.Find(categoryObjectName)?.gameObject;
            categoryVisual?.SetActive(false);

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

            ConfigureNameplate(categoryVisual, placement.CategoryLabel);

            entries.Add(new ToolEntry
            {
                identity = identity,
                interactable = interactable,
                body = body,
                guide = guide,
                highlight = PortraitHighlightVisual.CreateFor(identity.GetComponent<BoxCollider>(), highlightMaterial),
                categoryVisual = categoryVisual,
                categoryLabel = placement.CategoryLabel
            });
        }

        configured = entries.Count == ToolOrder.Length;
    }

    private void OnDestroy()
    {
        if (nameplateMaterial != null)
            Destroy(nameplateMaterial);
    }

    private void ConfigureNameplate(GameObject categoryVisual, string label)
    {
        if (categoryVisual == null)
            return;

        Transform plaque = categoryVisual.transform.Find("Cube");
        Transform bakedText = categoryVisual.transform.Find("Text.001");
        if (plaque == null || bakedText == null ||
            !plaque.TryGetComponent(out MeshRenderer plate) ||
            !bakedText.TryGetComponent(out MeshRenderer lettering))
            return;

        if (nameplateMaterial == null)
        {
            nameplateMaterial = new Material(plate.sharedMaterial) { name = "Sorting Nameplate Matte" };
            nameplateMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            nameplateMaterial.SetColor("_BaseColor", new Color32(46, 39, 34, 255));
            nameplateMaterial.SetFloat("_Metallic", 0f);
            nameplateMaterial.SetFloat("_Smoothness", 0f);
            nameplateMaterial.SetFloat("_SpecularHighlights", 0f);
            nameplateMaterial.SetFloat("_EnvironmentReflections", 0f);
            nameplateMaterial.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            nameplateMaterial.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }

        plate.sharedMaterial = nameplateMaterial;
        lettering.enabled = false;

        const float canvasScale = 0.001f;
        Bounds bounds = plate.localBounds;
        Vector3 scale = plaque.lossyScale;
        Vector2 size = new(bounds.size.x * Mathf.Abs(scale.x) * 0.92f / canvasScale,
            bounds.size.z * Mathf.Abs(scale.z) * 0.90f / canvasScale);
        Vector3 faceCenter = plaque.TransformPoint(bounds.center - Vector3.up * bounds.extents.y);

        var canvasObject = new GameObject("Category Name", typeof(RectTransform), typeof(Canvas));
        var rect = (RectTransform)canvasObject.transform;
        rect.SetParent(categoryVisual.transform, false);
        rect.localScale = Vector3.one * (canvasScale / Mathf.Abs(categoryVisual.transform.lossyScale.x));
        rect.sizeDelta = size;
        rect.SetPositionAndRotation(faceCenter - plaque.up * 0.001f,
            Quaternion.LookRotation(plaque.up, plaque.forward));
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

        var text = HistoryVrUiFactory.CreateText(rect, "Category Text", label, 28f, Vector2.zero, size);
        text.color = new Color32(222, 227, 231, 255);
        text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        text.margin = new Vector4(4f, 1f, 4f, 1f);
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = 28f;
        text.fontStyle = TMPro.FontStyles.Bold;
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
            entry.highlight?.SetVisible(false);
            entry.categoryVisual?.SetActive(false);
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
        entry.highlight?.SetVisible(false);
        entry.categoryVisual?.SetActive(true);
    }

    private void ShowCurrentGuide()
    {
        for (int i = 0; i < entries.Count; i++)
        {
            bool requested = i == currentIndex && !entries[i].placed;
            entries[i].guide.SetVisible(requested);
            entries[i].highlight?.SetVisible(requested);
            entries[i].categoryVisual?.SetActive(requested || entries[i].placed);
        }
    }

    private void UpdateObjective()
    {
        if (flowController == null || currentIndex >= entries.Count)
        {
            flowController?.SetObjective("All tools sorted.", $"{CompletedCount}/{entries.Count}", "Well done!");
            return;
        }

        ToolEntry current = entries[currentIndex];
        flowController.SetObjective(
            $"Find {current.identity.DisplayName}",
            $"{CompletedCount}/{entries.Count}",
            current.categoryLabel);
    }
}
