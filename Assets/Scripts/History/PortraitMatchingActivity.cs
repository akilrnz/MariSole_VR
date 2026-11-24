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
        public Transform guideTransform;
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
        foreach (PortraitEntry entry in portraits)
        {
            entry.interactable.selectEntered.RemoveListener(OnPortraitSelectEntered);
            entry.interactable.selectExited.RemoveListener(OnPortraitSelectExited);
        }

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
        AddEntry("GervacioCarlos", gervacioCarlos, gervacioCarlosGuide);
        AddEntry("AmbrocioStaInes", ambrocioStaInes, ambrocioStaInesGuide);
        AddEntry("TiburcioEustaquio", tiburcioEustaquio, tiburcioEustaquioGuide);
        AddEntry("LaureanoGuevara", laureanoGuevara, laureanoGuevaraGuide);
        configured = portraits.Count == 4;
    }

    private void AddEntry(
        string portraitId,
        Transform portrait,
        PortraitPlacementGuide guide)
    {
        if (portrait == null || guide == null)
        {
            Debug.LogError($"Portrait activity is missing '{portraitId}' or its green guide.", this);
            return;
        }

        XRGrabInteractable interactable = portrait.GetComponent<XRGrabInteractable>();
        PortraitIdentity identity = portrait.GetComponent<PortraitIdentity>();
        PortraitHighlight highlight = portrait.GetComponent<PortraitHighlight>();
        Rigidbody body = portrait.GetComponent<Rigidbody>();
        if (interactable == null || identity == null || highlight == null)
        {
            Debug.LogError($"Portrait '{portraitId}' needs PortraitIdentity, XRGrabInteractable, and PortraitHighlight.", this);
            return;
        }

        if (!string.Equals(identity.PortraitId, portraitId, StringComparison.Ordinal))
        {
            Debug.LogError($"Portrait '{portraitId}' has mismatched PortraitIdentity '{identity.PortraitId}'.", this);
            return;
        }

        PortraitEntry entry = new()
        {
            portraitId = portraitId,
            portrait = portrait,
            guideTransform = guide.transform,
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
        interactable.selectEntered.AddListener(OnPortraitSelectEntered);
        interactable.selectExited.AddListener(OnPortraitSelectExited);
    }

    private void LateUpdate()
    {
        // Keep only placed portraits locked. While held, XR Grab owns the
        // transform and velocity state.
        foreach (PortraitEntry entry in portraits)
        {
            if (!entry.placed)
                continue;

            Quaternion targetRotation = entry.guideTransform.rotation;
            entry.portrait.rotation = targetRotation;
            Physics.SyncTransforms();

            Vector3 targetPosition = GetRootPositionForVisualCenter(
                entry,
                entry.guideTransform.position);
            entry.portrait.position = targetPosition;

            if (entry.body != null)
            {
                StopBody(entry.body);
                entry.body.position = targetPosition;
                entry.body.rotation = targetRotation;
            }
        }
    }

    private void OnActivityReady(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.PortraitMatching)
            return;

        SetPortraitsInteractable(false);
        ClearHighlights();
        ClearGuides();
        ResetGuideTriggers();
    }

    private void OnActivityStarted(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.PortraitMatching || !configured)
            return;

        currentIndex = 0;
        CompletedCount = 0;
        ResetGuideTriggers();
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

        PortraitEntry entry = portraits[currentIndex];
        if (!TryPlacePortrait(
                entry.interactable,
                entry.portraitId,
                HistoryActivityCompletionReason.Timeout,
                allowNarrationState: false,
                completeActivity: true,
                updateInterface: false))
        {
            return;
        }

        if (CompletedCount >= portraits.Count)
        {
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
        {
            while (currentIndex < portraits.Count)
            {
                PortraitEntry entry = portraits[currentIndex];
                TryPlacePortrait(
                    entry.interactable,
                    entry.portraitId,
                    HistoryActivityCompletionReason.Skipped,
                    allowNarrationState: true,
                    completeActivity: false,
                    updateInterface: false);
            }
        }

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
        XRGrabInteractable selected = args.interactableObject as XRGrabInteractable;
        PortraitEntry entry = portraits.Find(candidate => candidate.interactable == selected);
        if (entry == null || entry.placed)
            return;

        if (flowController == null ||
            flowController.CurrentActivity != HistoryActivityId.PortraitMatching ||
            flowController.CurrentState != HistoryActivityState.Active)
        {
            ReleasePortraitToGravity(entry);
            return;
        }

        if (portraits[currentIndex] != entry)
        {
            ReleasePortraitToGravity(entry);
            return;
        }

        float distance = Vector3.Distance(GetVisualCenter(entry), entry.guideTransform.position);
        if (distance > 0.65f)
        {
            ReleasePortraitToGravity(entry);
            return;
        }

        TryPlacePortrait(selected, entry.portraitId);
    }

    private void OnPortraitSelectEntered(SelectEnterEventArgs args)
    {
        XRGrabInteractable selected = args.interactableObject as XRGrabInteractable;
        PortraitEntry entry = portraits.Find(candidate => candidate.interactable == selected);
        if (entry == null || entry.placed || entry.body == null)
            return;

        entry.body.useGravity = false;
        entry.body.isKinematic = true;
        entry.body.interpolation = RigidbodyInterpolation.Interpolate;
        entry.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    public bool TryPlacePortrait(XRGrabInteractable interactable, string expectedPortraitId)
    {
        return TryPlacePortrait(
            interactable,
            expectedPortraitId,
            HistoryActivityCompletionReason.Manual,
            allowNarrationState: false,
            completeActivity: true,
            updateInterface: true);
    }

    private bool TryPlacePortrait(
        XRGrabInteractable interactable,
        string expectedPortraitId,
        HistoryActivityCompletionReason completionReason,
        bool allowNarrationState,
        bool completeActivity,
        bool updateInterface)
    {
        if (flowController == null ||
            flowController.CurrentActivity != HistoryActivityId.PortraitMatching ||
            (flowController.CurrentState != HistoryActivityState.Active &&
             (!allowNarrationState || flowController.CurrentState != HistoryActivityState.Narration)) ||
            !IsCurrentPortraitAvailable() ||
            interactable == null)
            return false;

        PortraitEntry entry = portraits[currentIndex];
        if (entry.placed || entry.interactable != interactable ||
            !string.Equals(entry.portraitId, expectedPortraitId, StringComparison.Ordinal))
        {
            return false;
        }

        PlaceCurrentPortrait();
        if (CompletedCount >= portraits.Count)
        {
            SetPortraitsInteractable(false);
            if (completeActivity)
                flowController.CompleteCurrentActivity(completionReason);
            return true;
        }

        if (updateInterface)
        {
            UpdateObjective();
            HighlightCurrentPortrait();
            ShowCurrentGuide();
        }
        return true;
    }

    private void PlaceCurrentPortrait()
    {
        if (!IsCurrentPortraitAvailable())
            return;

        PortraitEntry entry = portraits[currentIndex];
        if (entry.body != null)
            StopBody(entry.body);
        // The green guide marks the visible portrait center, not necessarily
        // the imported model's root pivot. Align the visible mesh center to
        // the guide so internal child offsets cannot place it behind the altar.
        Quaternion targetRotation = entry.guideTransform.rotation;
        entry.portrait.rotation = targetRotation;
        entry.portrait.localScale = entry.displayLocalScale;
        Physics.SyncTransforms();

        Vector3 targetPosition = GetRootPositionForVisualCenter(
            entry,
            entry.guideTransform.position);
        entry.portrait.position = targetPosition;
        if (entry.body != null)
        {
            entry.body.position = targetPosition;
            entry.body.rotation = targetRotation;
        }
        // Preserve the portrait's original authored scale. Snap poses define
        // the final position and rotation; they must not resize the portrait.
        Physics.SyncTransforms();
        entry.placed = true;
        entry.interactable.enabled = false;
        entry.highlight.SetHighlighted(false);
        entry.guide.SetVisible(false);
        CompletedCount++;
        currentIndex++;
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
            "GervacioCarlos" => "Gervacio Carlos",
            "AmbrocioStaInes" => "Ambrocio Sta. Ines",
            "TiburcioEustaquio" => "Tiburcio Eustaquio",
            "LaureanoGuevara" => "Laureano Guevara",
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

    private void ResetGuideTriggers()
    {
        foreach (PortraitEntry entry in portraits)
        {
            if (entry.guide != null)
                entry.guide.ResetTrigger();
        }
    }

    private void SetPortraitsInteractable(bool value)
    {
        foreach (PortraitEntry entry in portraits)
            entry.interactable.enabled = value && !entry.placed;
    }

    private static void StabilizeBody(Rigidbody body)
    {
        body.useGravity = false;
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    private static void StopBody(Rigidbody body)
    {
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        StabilizeBody(body);
    }

    private static void ReleasePortraitToGravity(PortraitEntry entry)
    {
        if (entry.body == null)
            return;

        entry.body.isKinematic = false;
        entry.body.useGravity = true;
        entry.body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        entry.body.linearVelocity = Vector3.zero;
        entry.body.angularVelocity = Vector3.zero;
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

    private static Vector3 GetRootPositionForVisualCenter(
        PortraitEntry entry,
        Vector3 desiredVisualCenter)
    {
        Vector3 visualOffsetFromRoot = GetVisualCenter(entry) - entry.portrait.position;
        return desiredVisualCenter - visualOffsetFromRoot;
    }
}
