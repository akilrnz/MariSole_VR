using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Core placement manager for the nine-piece Big Shoe puzzle.
/// Each slot detects proximity, while this manager owns validation,
/// snapping, locking, progress, timeout, and skip completion.
/// </summary>
[DisallowMultipleComponent]
public sealed class BigShoePuzzleManager : MonoBehaviour
{
    private sealed class PieceEntry
    {
        public BigShoePuzzlePieceIdentity identity;
        public XRGrabInteractable interactable;
        public Rigidbody body;
        public BigShoePuzzleSlot slot;
        public Transform authoredParent;
        public Vector3 authoredPosition;
        public Quaternion authoredRotation;
        public Vector3 authoredLocalScale;
        public Coroutine respawnRoutine;
        public bool placed;
    }

    [SerializeField] private HistoryActivityFlowController flowController;
    [SerializeField] private GameObject bigShoeRevealRoot;
    [SerializeField, Min(0.05f)] private float fallenPositionThreshold = 0.35f;
    [SerializeField, Min(1f)] private float fallenRotationThreshold = 15f;

    private readonly List<PieceEntry> entries = new();
    private bool configured;

    public int CompletedCount { get; private set; }
    public int TotalCount => entries.Count;

    private void Awake()
    {
        flowController ??= FindFlowController();
        if (bigShoeRevealRoot == null)
            bigShoeRevealRoot = GameObject.Find("MARIKINABIGSHOE");

        BuildEntries();
    }

    private void OnEnable()
    {
        if (flowController == null)
            flowController = FindFlowController();

        if (flowController == null)
            return;

        flowController.ActivityReady += OnActivityReady;
        flowController.ActivityStarted += OnActivityStarted;
        flowController.ActivityNarrationStarted += OnActivityNarrationStarted;
    }

    private void OnDisable()
    {
        foreach (PieceEntry entry in entries)
        {
            if (entry.interactable == null)
                continue;

            entry.interactable.selectEntered.RemoveListener(OnPieceSelected);
            entry.interactable.selectExited.RemoveListener(OnPieceReleased);
            CancelRespawn(entry);
        }

        if (flowController == null)
            return;

        flowController.ActivityReady -= OnActivityReady;
        flowController.ActivityStarted -= OnActivityStarted;
        flowController.ActivityNarrationStarted -= OnActivityNarrationStarted;
    }

    private HistoryActivityFlowController FindFlowController()
    {
        GameObject flowObject = GameObject.Find("History Tour System");
        return flowObject != null
            ? flowObject.GetComponent<HistoryActivityFlowController>()
            : FindFirstObjectByType<HistoryActivityFlowController>();
    }

    private void BuildEntries()
    {
        entries.Clear();
        Transform pieces = transform.Find("PuzzlePieces");
        Transform slots = transform.Find("PuzzleSlots");
        if (pieces == null || slots == null)
        {
            Debug.LogError("Big Shoe puzzle needs PuzzlePieces and PuzzleSlots children.", this);
            return;
        }

        for (int i = 1; i <= 9; i++)
        {
            Transform pieceTransform = pieces.Find(i.ToString());
            if (pieceTransform == null)
            {
                Debug.LogError($"Big Shoe puzzle is missing piece '{i}'.", this);
                continue;
            }

            BigShoePuzzlePieceIdentity identity =
                pieceTransform.GetComponent<BigShoePuzzlePieceIdentity>();
            BigShoePuzzleSlot slot = slots.Find("BigShoeSlot_" + i.ToString("00"))?
                .GetComponent<BigShoePuzzleSlot>();

            if (identity == null || slot == null)
            {
                Debug.LogError($"Big Shoe puzzle piece '{i}' needs identity and matching slot data.", this);
                continue;
            }

            XRGrabInteractable interactable =
                identity.GetComponent<XRGrabInteractable>();
            Rigidbody body = identity.GetComponent<Rigidbody>();
            if (interactable == null || body == null)
            {
                Debug.LogError($"Big Shoe puzzle piece '{i}' needs XRGrabInteractable and Rigidbody.", identity);
                continue;
            }

            if (!string.Equals(identity.MatchingSlotId, slot.SlotId, StringComparison.Ordinal) ||
                !string.Equals(identity.PieceId, slot.ExpectedPieceId, StringComparison.Ordinal))
            {
                Debug.LogError($"Big Shoe puzzle mapping mismatch for piece '{i}'.", identity);
                continue;
            }

            entries.Add(new PieceEntry
            {
                identity = identity,
                interactable = interactable,
                body = body,
                slot = slot,
                authoredParent = pieceTransform.parent,
                authoredPosition = identity.transform.position,
                authoredRotation = identity.transform.rotation,
                authoredLocalScale = identity.transform.localScale
            });

            interactable.movementType = XRBaseInteractable.MovementType.Kinematic;
            interactable.throwOnDetach = false;
            interactable.forceGravityOnDetach = false;
            interactable.useDynamicAttach = true;
            interactable.matchAttachRotation = false;
            interactable.trackRotation = false;
            interactable.trackScale = false;
            interactable.selectEntered.AddListener(OnPieceSelected);
            interactable.selectExited.AddListener(OnPieceReleased);
        }

        configured = entries.Count == 9;
    }

    private void OnActivityReady(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.BigShoePuzzle || !configured)
            return;

        CompletedCount = 0;
        foreach (PieceEntry entry in entries)
        {
            entry.placed = false;
            entry.identity.SetPlaced(false);
            entry.slot.SetOccupied(false);
            entry.slot.SetDetectionEnabled(false);
            CancelRespawn(entry);
            entry.identity.transform.SetPositionAndRotation(
                entry.authoredPosition,
                entry.authoredRotation);
            entry.identity.transform.localScale = entry.authoredLocalScale;
            entry.interactable.enabled = true;
            entry.identity.transform.localScale = entry.authoredLocalScale;
            entry.body.detectCollisions = true;
            entry.body.isKinematic = false;
            entry.body.useGravity = true;
        }

        if (bigShoeRevealRoot != null)
            bigShoeRevealRoot.SetActive(false);

        UpdateObjective();
    }

    private void OnActivityStarted(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.BigShoePuzzle || !configured)
            return;

        foreach (PieceEntry entry in entries)
            entry.slot.SetDetectionEnabled(true);

        UpdateObjective();
    }

    private void OnPieceSelected(SelectEnterEventArgs args)
    {
        XRGrabInteractable selected = args != null
            ? args.interactableObject as XRGrabInteractable
            : null;
        PieceEntry entry = FindEntry(selected);
        if (entry == null)
            return;

        CancelRespawn(entry);
        // XR Grab detaches the piece from its scaled parent before firing selectEntered.
        Transform piece = entry.identity.transform;
        if (piece.parent != entry.authoredParent)
        {
            piece.SetParent(entry.authoredParent, true);
            piece.localScale = entry.authoredLocalScale;
        }
    }

    private void OnPieceReleased(SelectExitEventArgs args)
    {
        XRGrabInteractable released = args != null
            ? args.interactableObject as XRGrabInteractable
            : null;
        PieceEntry entry = FindEntry(released);
        if (entry == null || entry.placed || flowController == null ||
            flowController.CurrentActivity != HistoryActivityId.BigShoePuzzle ||
            flowController.CurrentState != HistoryActivityState.Active)
            return;

        CancelRespawn(entry);
        entry.respawnRoutine = StartCoroutine(RespawnAfterDrop(entry));
    }

    private void Update()
    {
        if (!configured || flowController == null ||
            flowController.CurrentActivity != HistoryActivityId.BigShoePuzzle ||
            flowController.CurrentState != HistoryActivityState.Active)
            return;

        foreach (PieceEntry entry in entries)
        {
            if (entry.placed || entry.respawnRoutine != null ||
                entry.interactable == null || entry.interactable.isSelected)
                continue;

            // Fallback for XR select-cancel/drop cases where no release callback is delivered.
            bool displaced = Vector3.Distance(
                entry.identity.transform.position,
                entry.authoredPosition) > fallenPositionThreshold;
            bool dropped = entry.identity.transform.position.y <
                           entry.authoredPosition.y - fallenPositionThreshold * 0.5f;
            bool knockedOver = Quaternion.Angle(
                entry.identity.transform.rotation,
                entry.authoredRotation) > fallenRotationThreshold;

            if (displaced || dropped || knockedOver)
            {
                entry.respawnRoutine = StartCoroutine(RespawnAfterDrop(entry));
            }
        }
    }

    private IEnumerator RespawnAfterDrop(PieceEntry entry)
    {
        yield return new WaitForSeconds(1.5f);
        entry.respawnRoutine = null;

        if (entry.placed || entry.interactable == null || entry.interactable.isSelected)
            yield break;

        RespawnEntry(entry);
    }

    private void RespawnEntry(PieceEntry entry)
    {
        entry.interactable.enabled = false;
        entry.body.isKinematic = true;
        entry.body.detectCollisions = false;
        entry.body.linearVelocity = Vector3.zero;
        entry.body.angularVelocity = Vector3.zero;
        entry.identity.transform.SetPositionAndRotation(
            entry.authoredPosition,
            entry.authoredRotation);
        entry.identity.transform.localScale = entry.authoredLocalScale;
        entry.body.position = entry.authoredPosition;
        entry.body.rotation = entry.authoredRotation;
        entry.body.detectCollisions = true;
        entry.body.isKinematic = false;
        entry.body.useGravity = true;
        entry.interactable.enabled = true;
    }

    private void CancelRespawn(PieceEntry entry)
    {
        if (entry.respawnRoutine == null)
            return;

        StopCoroutine(entry.respawnRoutine);
        entry.respawnRoutine = null;
    }

    private void OnActivityNarrationStarted(
        HistoryActivityId activity,
        HistoryActivityCompletionReason reason)
    {
        if (activity != HistoryActivityId.BigShoePuzzle || !configured)
            return;

        if (reason == HistoryActivityCompletionReason.Timeout ||
            reason == HistoryActivityCompletionReason.Skipped)
        {
            foreach (PieceEntry entry in entries)
                if (!entry.placed)
                    PlaceEntry(entry);

            CompletedCount = entries.Count;
            UpdateObjective();
        }
    }

    public bool TryPlacePiece(
        XRGrabInteractable interactable,
        BigShoePuzzleSlot slot)
    {
        if (!configured || flowController == null ||
            flowController.CurrentActivity != HistoryActivityId.BigShoePuzzle ||
            flowController.CurrentState != HistoryActivityState.Active ||
            interactable == null || slot == null)
            return false;

        PieceEntry entry = FindEntry(interactable);
        if (entry == null || entry.placed || entry.slot != slot || slot.Occupied)
            return false;

        PlaceEntry(entry);
        CompletedCount++;
        UpdateObjective();

        if (CompletedCount >= entries.Count)
            flowController.CompleteCurrentActivity(HistoryActivityCompletionReason.Manual);

        return true;
    }

    private PieceEntry FindEntry(XRGrabInteractable interactable)
    {
        foreach (PieceEntry entry in entries)
            if (entry.interactable == interactable)
                return entry;
        return null;
    }

    private static void PlaceEntry(PieceEntry entry)
    {
        Transform piece = entry.identity.transform;
        Transform slot = entry.slot.transform;

        XRInteractionManager interactionManager = entry.interactable.interactionManager;
        if (interactionManager != null)
        {
            var selectingInteractors =
                new List<UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor>(entry.interactable.interactorsSelecting);
            foreach (UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor interactor in selectingInteractors)
                interactionManager.SelectExit(interactor, entry.interactable);
        }

        piece.localScale = entry.authoredLocalScale;

        Transform snapPose = slot.transform.Find("SlotGuide");
        Vector3 snapPosition = snapPose != null
            ? snapPose.position
            : slot.position;
        Quaternion snapRotation = snapPose != null
            ? snapPose.rotation
            : slot.rotation;

        piece.SetPositionAndRotation(snapPosition, snapRotation);
        piece.localScale = entry.authoredLocalScale;
        entry.body.position = snapPosition;
        entry.body.rotation = snapRotation;
        entry.body.linearVelocity = Vector3.zero;
        entry.body.angularVelocity = Vector3.zero;
        entry.body.isKinematic = true;
        entry.body.useGravity = false;
        entry.body.detectCollisions = false;
        entry.interactable.enabled = false;
        entry.identity.SetPlaced(true);
        entry.slot.SetOccupied(true);
        entry.slot.SetDetectionEnabled(false);
        entry.placed = true;
    }

    private void UpdateObjective()
    {
        flowController?.SetObjective(
            "Match any puzzle piece.",
            $"{CompletedCount}/{entries.Count}",
            "Use the matching slot.");
    }
}
