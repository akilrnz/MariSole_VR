using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Phase 3 portrait matching activity. Portraits remain in the well display
/// area until grabbed, then snap into their mapped original altar targets.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitMatchingActivity : MonoBehaviour
{
    [Serializable]
    private sealed class PortraitEntry
    {
        public string portraitId;
        public Transform portrait;
        public Transform placementPoint;
        public Transform snapTransform;
        public Vector3 snapLocalScale;
        public XRGrabInteractable interactable;
        public PortraitHighlight highlight;
        public Rigidbody body;
        public Renderer[] renderers;
        public PortraitPlacementGuide guide;
        public Vector3 displayLocalPosition;
        public Quaternion displayLocalRotation;
        public Vector3 displayLocalScale;
        public bool placed;
    }

    [Header("Shared Activity Flow")]
    [SerializeField] private HistoryActivityFlowController flowController;

    [Header("Portrait Order")]
    [SerializeField] private Transform gervacioCarlos;
    [SerializeField] private Transform ambrocioStaInes;
    [SerializeField] private Transform tiburcioEustaquio;
    [SerializeField] private Transform laureanoGuevara;

    [Header("Original Altar Placement Points")]
    [SerializeField] private PortraitPlacementPoint gervacioCarlosPoint;
    [SerializeField] private PortraitPlacementPoint ambrocioStaInesPoint;
    [SerializeField] private PortraitPlacementPoint tiburcioEustaquioPoint;
    [SerializeField] private PortraitPlacementPoint laureanoGuevaraPoint;

    [Header("Visible Green Placement Guides")]
    [SerializeField] private PortraitPlacementGuide gervacioCarlosGuide;
    [SerializeField] private PortraitPlacementGuide ambrocioStaInesGuide;
    [SerializeField] private PortraitPlacementGuide tiburcioEustaquioGuide;
    [SerializeField] private PortraitPlacementGuide laureanoGuevaraGuide;

    [Header("Optional Big Shoe Puzzle Gate")]
    [SerializeField] private GameObject bigShoePuzzleRoot;

    private readonly List<PortraitEntry> portraits = new();
    private int currentIndex;
    private bool configured;

    public int CompletedCount { get; private set; }

    private void Awake()
    {
        flowController ??= GetComponent<HistoryActivityFlowController>();
        BuildEntries();
        SetPortraitsInteractable(false);
        if (bigShoePuzzleRoot != null)
            bigShoePuzzleRoot.SetActive(false);
    }

    private void OnEnable()
    {
        if (flowController == null)
            return;

        flowController.ActivityReady += OnActivityReady;
        flowController.ActivityStarted += OnActivityStarted;
        flowController.ActivityTimedOut += OnActivityTimedOut;
        flowController.ActivityNarrationStarted += OnActivityNarrationStarted;
        flowController.ActivityContinued += OnActivityContinued;
    }

    private void OnDisable()
    {
        if (flowController == null)
            return;

        flowController.ActivityReady -= OnActivityReady;
        flowController.ActivityStarted -= OnActivityStarted;
        flowController.ActivityTimedOut -= OnActivityTimedOut;
        flowController.ActivityNarrationStarted -= OnActivityNarrationStarted;
        flowController.ActivityContinued -= OnActivityContinued;
    }

    private void BuildEntries()
    {
        portraits.Clear();
        AddEntry("CARLOSV2", gervacioCarlos, gervacioCarlosPoint, gervacioCarlosGuide);
        AddEntry("INESV2", ambrocioStaInes, ambrocioStaInesPoint, ambrocioStaInesGuide);
        AddEntry("TIBURCIOV2", tiburcioEustaquio, tiburcioEustaquioPoint, tiburcioEustaquioGuide);
        AddEntry("GUEVARRAV2", laureanoGuevara, laureanoGuevaraPoint, laureanoGuevaraGuide);
        configured = portraits.Count == 4;
    }

    private void AddEntry(
        string portraitId,
        Transform portrait,
        PortraitPlacementPoint point,
        PortraitPlacementGuide guide)
    {
        if (portrait == null || point == null || guide == null)
        {
            Debug.LogError($"Portrait activity is missing '{portraitId}', its placement point, or its green guide.", this);
            return;
        }

        XRGrabInteractable interactable = portrait.GetComponent<XRGrabInteractable>();
        PortraitHighlight highlight = portrait.GetComponent<PortraitHighlight>();
        Rigidbody body = portrait.GetComponent<Rigidbody>();
        if (interactable == null || highlight == null)
        {
            Debug.LogError($"Portrait '{portraitId}' needs XRGrabInteractable and PortraitHighlight.", this);
            return;
        }

        PortraitEntry entry = new()
        {
            portraitId = portraitId,
            portrait = portrait,
            placementPoint = point.transform,
            snapTransform = point.SnapTransform,
            snapLocalScale = point.SnapLocalScale,
            interactable = interactable,
            highlight = highlight,
            body = body,
            renderers = portrait.GetComponentsInChildren<Renderer>(true),
            guide = guide,
            displayLocalPosition = portrait.localPosition,
            displayLocalRotation = portrait.localRotation,
            displayLocalScale = portrait.localScale
        };
        portraits.Add(entry);
        if (entry.body != null)
        {
            StabilizeBody(entry.body);
        }
        interactable.movementType = XRBaseInteractable.MovementType.Kinematic;
        interactable.throwOnDetach = false;
        interactable.forceGravityOnDetach = false;
        interactable.retainTransformParent = true;
        interactable.selectExited.AddListener(OnPortraitSelectExited);
    }

    private void LateUpdate()
    {
        // XR Grab may restore the Rigidbody's serialized state after detach.
        // Portraits use kinematic tracking, so keep them gravity-free and remove
        // any release velocity without interfering with controller tracking.
        foreach (PortraitEntry entry in portraits)
        {
            if (entry.body != null)
                StabilizeBody(entry.body);
        }
    }

    private void OnActivityReady(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.PortraitMatching)
            return;

        SetPortraitsInteractable(false);
        ClearHighlights();
        ClearGuides();
    }

    private void OnActivityStarted(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.PortraitMatching || !configured)
            return;

        currentIndex = 0;
        CompletedCount = 0;
        foreach (PortraitEntry entry in portraits)
            entry.placed = false;

        SetPortraitsInteractable(true);
        UpdateObjective();
        HighlightCurrentPortrait();
        ShowCurrentGuide();
    }

    private void OnActivityTimedOut(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.PortraitMatching || !IsCurrentPortraitAvailable())
            return;

        PlaceCurrentPortrait();
        if (CompletedCount >= portraits.Count)
        {
            SetPortraitsInteractable(false);
            flowController.CompleteCurrentActivity(HistoryActivityCompletionReason.Timeout);
            return;
        }

        flowController.ResetTimerForCurrentActivity();
        UpdateObjective();
        HighlightCurrentPortrait();
        ShowCurrentGuide();
    }

    private void OnActivityNarrationStarted(
        HistoryActivityId activity,
        HistoryActivityCompletionReason reason)
    {
        if (activity != HistoryActivityId.PortraitMatching)
            return;

        if (reason == HistoryActivityCompletionReason.Skipped)
            PlaceAllRemainingPortraits();

        SetPortraitsInteractable(false);
        ClearHighlights();
        ClearGuides();
    }

    private void OnActivityContinued(HistoryActivityId activity)
    {
        if (activity == HistoryActivityId.PortraitMatching && bigShoePuzzleRoot != null)
            bigShoePuzzleRoot.SetActive(true);
    }

    private void OnPortraitSelectExited(SelectExitEventArgs args)
    {
        if (flowController == null ||
            flowController.CurrentActivity != HistoryActivityId.PortraitMatching ||
            flowController.CurrentState != HistoryActivityState.Active)
        {
            return;
        }

        XRGrabInteractable selected = args.interactableObject as XRGrabInteractable;
        PortraitEntry entry = portraits.Find(candidate => candidate.interactable == selected);
        if (entry == null || entry.placed)
            return;

        if (portraits[currentIndex] != entry)
        {
            RestoreDisplayPose(entry);
            return;
        }

        float distance = Vector3.Distance(GetVisualCenter(entry), entry.placementPoint.position);
        if (distance > 0.65f)
        {
            RestoreDisplayPose(entry);
            return;
        }

        PlaceCurrentPortrait();
        if (CompletedCount >= portraits.Count)
        {
            SetPortraitsInteractable(false);
            flowController.CompleteCurrentActivity(HistoryActivityCompletionReason.Manual);
            return;
        }

        UpdateObjective();
        HighlightCurrentPortrait();
        ShowCurrentGuide();
    }

    private void PlaceCurrentPortrait()
    {
        if (!IsCurrentPortraitAvailable())
            return;

        PortraitEntry entry = portraits[currentIndex];
        if (entry.body != null)
            StabilizeBody(entry.body);
        entry.portrait.SetPositionAndRotation(
            entry.snapTransform.position,
            entry.snapTransform.rotation);
        entry.portrait.localScale = entry.snapLocalScale;
        Physics.SyncTransforms();
        entry.placed = true;
        entry.interactable.enabled = false;
        entry.highlight.SetHighlighted(false);
        entry.guide.SetVisible(false);
        CompletedCount++;
        currentIndex++;
    }

    private void PlaceAllRemainingPortraits()
    {
        while (currentIndex < portraits.Count)
            PlaceCurrentPortrait();
    }

    private bool IsCurrentPortraitAvailable() =>
        configured && currentIndex >= 0 && currentIndex < portraits.Count &&
        !portraits[currentIndex].placed;

    private void UpdateObjective()
    {
        if (!IsCurrentPortraitAvailable())
            return;

        string name = portraits[currentIndex].portraitId switch
        {
            "CARLOSV2" => "Gervacio Carlos",
            "INESV2" => "Ambrocio Sta. Ines",
            "TIBURCIOV2" => "Tiburcio Eustaquio",
            "GUEVARRAV2" => "Laureano Guevara",
            _ => portraits[currentIndex].portraitId
        };
        flowController.SetObjective(
            $"Find and place: {name}",
            $"Progress: {CompletedCount}/{portraits.Count}",
            "Follow Marisole’s request and place the portrait in the altar frame.");
    }

    private void HighlightCurrentPortrait()
    {
        ClearHighlights();
        if (IsCurrentPortraitAvailable())
            portraits[currentIndex].highlight.SetHighlighted(true);
    }

    private void ShowCurrentGuide()
    {
        ClearGuides();
        if (IsCurrentPortraitAvailable())
            portraits[currentIndex].guide.SetVisible(true);
    }

    private void ClearGuides()
    {
        foreach (PortraitEntry entry in portraits)
            entry.guide.SetVisible(false);
    }

    private void ClearHighlights()
    {
        foreach (PortraitEntry entry in portraits)
            entry.highlight.SetHighlighted(false);
    }

    private void SetPortraitsInteractable(bool value)
    {
        foreach (PortraitEntry entry in portraits)
            entry.interactable.enabled = value && !entry.placed;
    }

    private static void RestoreDisplayPose(PortraitEntry entry)
    {
        if (entry.body != null)
            StabilizeBody(entry.body);
        entry.portrait.localPosition = entry.displayLocalPosition;
        entry.portrait.localRotation = entry.displayLocalRotation;
        entry.portrait.localScale = entry.displayLocalScale;
    }

    private static void StabilizeBody(Rigidbody body)
    {
        body.useGravity = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    private static Vector3 GetVisualCenter(PortraitEntry entry)
    {
        bool hasBounds = false;
        Bounds bounds = default;
        foreach (Renderer renderer in entry.renderers)
        {
            if (renderer == null || !renderer.enabled)
                continue;

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds ? bounds.center : entry.portrait.position;
    }
}
