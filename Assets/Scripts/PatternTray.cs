using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public sealed class PatternTray : MonoBehaviour
{
    public event Action<int, int> PieceCountChanged;
    public event Action AllPiecesCollected;
    public event Action<PatternTray> Released;
    public event Action<WorkshopTrayItemIdentity> ProductionItemAccepted;

    [SerializeField] private int expectedPieceCount;
    private readonly HashSet<CutPatternPiece> pieces = new();
    private readonly List<WorkshopTrayAccessory> accessories = new();
    private XRGrabInteractable grab;
    private BoxCollider collectionTrigger;
    private float occupiedStackHeight;
    private bool hasProductionUpperTrayRotation;
    private bool deliveryArmed;
    private bool collectionCueArmed;
    private bool allowStitchedUpperRemoval;
    private bool holdLastedShoesForDelivery;
    private Quaternion productionUpperTrayRotation;

    public int PieceCount => pieces.Count;
    public int ExpectedPieceCount => expectedPieceCount;
    public bool AllCollected => expectedPieceCount > 0 && pieces.Count >= expectedPieceCount;
    public bool IsHeld => grab != null && grab.isSelected;
    internal bool NeedsDelivery => deliveryArmed;
    public bool HasBeenPickedUpForDelivery { get; private set; }

    public bool ContainsItem(
        WorkshopTrayItemStage stage,
        WorkshopShoeSide side = WorkshopShoeSide.Unspecified,
        string shoeId = null)
    {
        foreach (WorkshopTrayItemIdentity item in
                 GetComponentsInChildren<WorkshopTrayItemIdentity>(true))
        {
            if (item == null || item.Stage != stage)
                continue;
            if (side != WorkshopShoeSide.Unspecified && item.ShoeSide != side)
                continue;
            if (shoeId != null && !string.Equals(item.ShoeId, shoeId,
                    StringComparison.OrdinalIgnoreCase))
                continue;

            WorkshopTrayAccessory accessory =
                item.GetComponent<WorkshopTrayAccessory>();
            if (accessory != null && accessory.IsInTray)
                return true;
        }

        return false;
    }

    public int CountItems(WorkshopTrayItemStage stage)
    {
        int count = 0;
        foreach (WorkshopTrayItemIdentity item in
                 GetComponentsInChildren<WorkshopTrayItemIdentity>(true))
        {
            if (item == null || item.Stage != stage)
                continue;
            WorkshopTrayAccessory accessory =
                item.GetComponent<WorkshopTrayAccessory>();
            if (accessory != null && accessory.IsInTray)
                count++;
        }
        return count;
    }

    private void Awake()
    {
        EnsureInteractable();
        EnsureCollectionTrigger();
        grab.selectExited.AddListener(OnReleased);
        grab.selectEntered.AddListener(OnGrabbed);
    }

    private void OnDestroy()
    {
        if (grab != null)
        {
            grab.selectExited.RemoveListener(OnReleased);
            grab.selectEntered.RemoveListener(OnGrabbed);
        }
    }

    public void Configure(int requiredPieces)
    {
        expectedPieceCount = Mathf.Max(1, requiredPieces);
        pieces.Clear();
        occupiedStackHeight = 0f;
        deliveryArmed = false;
        collectionCueArmed = false;
        allowStitchedUpperRemoval = false;
        HasBeenPickedUpForDelivery = false;
        PieceCountChanged?.Invoke(0, expectedPieceCount);
    }

    public void AcceptPiece(CutPatternPiece piece)
    {
        if (piece == null || piece.IsInTray || !pieces.Add(piece))
            return;

        Vector3 dropPosition = CalculateDropPosition();
        float pieceThickness = piece.PlaceInTray(transform, dropPosition);
        occupiedStackHeight += Mathf.Max(0.001f, pieceThickness) + 0.001f;
        PieceCountChanged?.Invoke(pieces.Count, expectedPieceCount);

        if (AllCollected)
            AllPiecesCollected?.Invoke();
    }

    public void AcceptAccessory(WorkshopTrayAccessory accessory)
    {
        if (accessory == null || accessory.IsInTray)
            return;

        if (!accessories.Contains(accessory))
            accessories.Add(accessory);
        WorkshopTrayItemIdentity identity =
            accessory.GetComponent<WorkshopTrayItemIdentity>();
        bool isProductionUpper = identity != null &&
            (identity.Stage == WorkshopTrayItemStage.GluedUpper ||
             identity.Stage == WorkshopTrayItemStage.StitchedUpper);
        bool isLastedShoe = identity != null && identity.Stage == WorkshopTrayItemStage.LastedShoe;
        bool isShoe = isLastedShoe || (identity != null && identity.Stage == WorkshopTrayItemStage.FinishedShoe);
        Vector3 placement = isShoe ? CalculateLastedShoePosition(identity.ShoeSide) : isProductionUpper
            ? CalculateProductionItemPosition(accessory, identity.Stage)
            : CalculateAccessoryPosition(accessories.Count - 1);
        accessory.PlaceInTray(transform, placement, allowStitchedUpperRemoval);
        accessory.SetLastedShoeDeliveryLock(holdLastedShoesForDelivery);
        if (isProductionUpper && identity.Stage == WorkshopTrayItemStage.StitchedUpper &&
            hasProductionUpperTrayRotation)
        {
            accessory.MatchTrayPose(
                transform,
                placement,
                transform.rotation * productionUpperTrayRotation);
        }
        if (isProductionUpper) TryTurnUpperToFit(accessory, placement);
        if (isProductionUpper && identity.Stage == WorkshopTrayItemStage.GluedUpper)
        {
            productionUpperTrayRotation = Quaternion.Inverse(transform.rotation) * accessory.transform.rotation;
            hasProductionUpperTrayRotation = true;
        }
        KeepInsideCollectionZone(accessory.transform);

        if (identity != null && identity.Stage == WorkshopTrayItemStage.GluedUpper)
        {
            WorkshopSessionManager.Instance?.RecordEvent(
                "BondedUpperPlacedInTray",
                $"The {identity.ShoeSide} glued upper was placed in the PatternTray.");
        }
        if (isLastedShoe)
            WorkshopSessionManager.Instance?.RecordEvent("LastedShoeParkedInTray",
                $"The {identity.ShoeSide} lasted shoe was placed in the Pattern Tray.");
        if (identity != null)
            ProductionItemAccepted?.Invoke(identity);
    }

    internal bool IsAboveCollectionZone(Vector3 point)
    {
        if (collectionTrigger == null)
            return false;
        Bounds local = new(collectionTrigger.center, collectionTrigger.size);
        Vector3 offset = collectionTrigger.transform.InverseTransformPoint(point);
        float scaleY = Mathf.Max(0.001f, Mathf.Abs(collectionTrigger.transform.lossyScale.y));
        return offset.x >= local.min.x && offset.x <= local.max.x &&
               offset.z >= local.min.z && offset.z <= local.max.z &&
               offset.y >= local.min.y - 0.025f / scaleY &&
               offset.y <= local.max.y + 0.10f / scaleY;
    }

    public void PrepareForNextDelivery()
    {
        deliveryArmed = true;
        collectionCueArmed = false;
        HasBeenPickedUpForDelivery = false;
        if (grab != null)
            grab.enabled = true;
        if (!IsHeld) GuidedToolCue.Show(transform, false);
    }

    public void ShowCollectionCue()
    {
        collectionCueArmed = true;
        if (!IsHeld) GuidedToolCue.Show(transform, false);
    }

    public void HoldLastedShoesForDelivery(bool locked)
    {
        holdLastedShoesForDelivery = locked;
        foreach (WorkshopTrayAccessory accessory in accessories)
            if (accessory != null && accessory.IsInTray)
                accessory.SetLastedShoeDeliveryLock(locked);
    }

    private void EnsureInteractable()
    {
        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;

        BoxCollider solidCollider = GetComponent<BoxCollider>();
        if (solidCollider == null || solidCollider.isTrigger)
        {
            solidCollider = gameObject.AddComponent<BoxCollider>();
            solidCollider.center = new Vector3(0f, 0.025f, 0f);
            solidCollider.size = new Vector3(0.65f, 0.05f, 0.50f);
        }

        grab = GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = gameObject.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        grab.colliders.Add(solidCollider);
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
    }

    private void EnsureCollectionTrigger()
    {
        PatternTrayTrigger relay = null;
        Transform keptZone = null;
        foreach (Transform candidate in GetComponentsInChildren<Transform>(true))
        {
            if (candidate == transform || candidate.name != "Piece Collection Zone")
                continue;

            if (keptZone == null)
            {
                keptZone = candidate;
                relay = candidate.GetComponent<PatternTrayTrigger>();
                if (relay == null)
                    relay = candidate.gameObject.AddComponent<PatternTrayTrigger>();
                continue;
            }

            // Disable duplicates immediately. The editor setup permanently
            // removes them from the saved scene in Edit Mode.
            candidate.gameObject.SetActive(false);
        }

        if (relay == null)
        {
            GameObject triggerObject = new("Piece Collection Zone");
            triggerObject.transform.SetParent(transform, false);
            triggerObject.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            collectionTrigger = triggerObject.AddComponent<BoxCollider>();
            collectionTrigger.isTrigger = true;
            collectionTrigger.size = new Vector3(0.62f, 0.25f, 0.47f);
            relay = triggerObject.AddComponent<PatternTrayTrigger>();
        }

        collectionTrigger ??= relay.GetComponent<BoxCollider>();
        relay.Configure(this);
    }

    private Vector3 CalculateDropPosition()
    {
        if (collectionTrigger == null)
            return new Vector3(0f, 0.02f + occupiedStackHeight, 0f);

        // Place pieces inside the collection volume, on its bottom surface.
        Vector3 zoneSurfaceLocal = collectionTrigger.center -
            Vector3.up * (collectionTrigger.size.y * 0.5f);
        Vector3 zoneSurfaceWorld =
            collectionTrigger.transform.TransformPoint(zoneSurfaceLocal);
        Vector3 stackedWorld = zoneSurfaceWorld +
            transform.up * (0.006f + occupiedStackHeight);
        return transform.InverseTransformPoint(stackedWorld);
    }

    private Vector3 CalculateProductionItemPosition(WorkshopTrayAccessory incoming, WorkshopTrayItemStage stage)
    {
        float stack = 0f;
        foreach (WorkshopTrayAccessory item in accessories)
            if (item != null && item != incoming && item.IsInTray &&
                item.TryGetComponent(out WorkshopTrayItemIdentity identity) && identity.Stage == stage)
                stack += GetProjectedThickness(item.transform, transform.up) + 0.003f;

        if (collectionTrigger == null)
            return transform.position + transform.up * (0.01f + stack);
        Vector3 zoneSurfaceLocal = collectionTrigger.center -
            Vector3.up * (collectionTrigger.size.y * 0.5f);
        Vector3 zoneSurfaceWorld = collectionTrigger.transform.TransformPoint(zoneSurfaceLocal);
        // Completed uppers stack at the centre. This guarantees their centres
        // cannot drift outside the authored Piece Collection Zone.
        return zoneSurfaceWorld + transform.up * (0.006f + stack);
    }

    private Vector3 CalculateLastedShoePosition(WorkshopShoeSide side)
    {
        float sign = side == WorkshopShoeSide.Left ? -1f : side == WorkshopShoeSide.Right ? 1f : 0f;
        if (collectionTrigger == null)
            return transform.position + transform.right * (sign * 0.13f) + transform.up * 0.03f;

        Vector3 surface = collectionTrigger.transform.TransformPoint(
            collectionTrigger.center - Vector3.up * (collectionTrigger.size.y * 0.5f));
        Vector3 right = transform.right;
        Vector3 extents = collectionTrigger.bounds.extents;
        float halfWidth = Vector3.Dot(extents, new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z)));
        return surface + right * (sign * halfWidth * 0.48f) + transform.up * 0.006f;
    }

    private static float GetProjectedThickness(Transform root, Vector3 axis)
    {
        float minimum = float.PositiveInfinity;
        float maximum = float.NegativeInfinity;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!IsVisibleTrayRenderer(renderer)) continue;
            Bounds bounds = renderer.bounds;
            float center = Vector3.Dot(bounds.center, axis);
            float radius = Mathf.Abs(axis.x) * bounds.extents.x +
                           Mathf.Abs(axis.y) * bounds.extents.y +
                           Mathf.Abs(axis.z) * bounds.extents.z;
            minimum = Mathf.Min(minimum, center - radius);
            maximum = Mathf.Max(maximum, center + radius);
        }
        return float.IsInfinity(minimum) ? 0.012f : maximum - minimum;
    }

    private void KeepInsideCollectionZone(Transform item)
    {
        if (collectionTrigger == null || !TryGetCollectionVisualBounds(item, out Bounds itemBounds)) return;
        Bounds zoneBounds = new(collectionTrigger.center, collectionTrigger.size);
        Vector3 correction = Vector3.zero;
        correction.x = itemBounds.size.x >= zoneBounds.size.x
            ? zoneBounds.center.x - itemBounds.center.x
            : itemBounds.min.x < zoneBounds.min.x
                ? zoneBounds.min.x - itemBounds.min.x
                : itemBounds.max.x > zoneBounds.max.x
                    ? zoneBounds.max.x - itemBounds.max.x : 0f;
        correction.z = itemBounds.size.z >= zoneBounds.size.z
            ? zoneBounds.center.z - itemBounds.center.z
            : itemBounds.min.z < zoneBounds.min.z
                ? zoneBounds.min.z - itemBounds.min.z
                : itemBounds.max.z > zoneBounds.max.z
                    ? zoneBounds.max.z - itemBounds.max.z : 0f;
        item.position += collectionTrigger.transform.TransformVector(correction);
    }

    private void TryTurnUpperToFit(WorkshopTrayAccessory item, Vector3 placement)
    {
        if (collectionTrigger == null || !TryGetCollectionVisualBounds(item.transform, out Bounds first)) return;
        Vector3 limit = collectionTrigger.size;
        float firstOverhang = Mathf.Max(0f, first.size.x - limit.x) + Mathf.Max(0f, first.size.z - limit.z);
        if (firstOverhang <= 0f) return;
        Quaternion original = item.transform.rotation;
        Quaternion quarterTurn = Quaternion.AngleAxis(90f, transform.up) * original;
        item.MatchTrayPose(transform, placement, quarterTurn);
        if (!TryGetCollectionVisualBounds(item.transform, out Bounds turned) ||
            Mathf.Max(0f, turned.size.x - limit.x) + Mathf.Max(0f, turned.size.z - limit.z) >= firstOverhang)
            item.MatchTrayPose(transform, placement, original);
    }

    private bool TryGetCollectionVisualBounds(Transform item, out Bounds itemBounds)
    {
        itemBounds = default;
        if (item == null || collectionTrigger == null) return false;
        bool found = false;
        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
        {
            if (!IsVisibleTrayRenderer(renderer)) continue;
            Bounds mesh = renderer.localBounds;
            Matrix4x4 toZone = collectionTrigger.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 point = toZone.MultiplyPoint3x4(new Vector3(
                    (i & 1) == 0 ? mesh.min.x : mesh.max.x,
                    (i & 2) == 0 ? mesh.min.y : mesh.max.y,
                    (i & 4) == 0 ? mesh.min.z : mesh.max.z));
                if (found) itemBounds.Encapsulate(point);
                else { itemBounds = new Bounds(point, Vector3.zero); found = true; }
            }
        }
        return found;
    }

    internal static bool IsVisibleTrayRenderer(Renderer renderer) =>
        renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy &&
        !PatternGlueZone.IsGlueMarker(renderer.transform);

    private Vector3 CalculateAccessoryPosition(int index)
    {
        if (collectionTrigger == null)
            return transform.TransformPoint(new Vector3(
                index % 2 == 0 ? -0.16f : 0.16f,
                0.04f + occupiedStackHeight,
                -0.12f));

        // Rest accessories on the bottom surface of the collection volume.
        // Its centre is intentionally above the tray and made completed uppers float.
        Vector3 zoneSurfaceLocal = collectionTrigger.center -
            Vector3.up * (collectionTrigger.size.y * 0.5f);
        Vector3 zoneSurfaceWorld = collectionTrigger.transform.TransformPoint(
            zoneSurfaceLocal);
        float side = index % 2 == 0 ? -0.17f : 0.17f;
        int row = index / 2;
        return zoneSurfaceWorld + transform.right * side +
               transform.forward * (-0.12f + row * 0.10f) +
               transform.up * (0.004f + occupiedStackHeight);
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        if ((deliveryArmed || collectionCueArmed) && !args.isCanceled)
            GuidedToolCue.Show(transform, false);
        Released?.Invoke(this);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        // Later stations validate their own cargo; a stitching test has no cut pieces.
        if (AllCollected || deliveryArmed)
            HasBeenPickedUpForDelivery = true;
        GuidedToolCue.HideFor(transform);
    }

    public void SnapTo(Transform snapPoint)
    {
        SnapTo(snapPoint, snapPoint != null ? snapPoint.position : transform.position);
    }

    public void SnapTo(
        Transform snapPoint, Vector3 physicalSurfacePoint, bool unlockStitchedUppers = false, bool keepExactPose = false)
    {
        if (snapPoint == null)
            return;

        deliveryArmed = false;
        collectionCueArmed = false;
        GuidedToolCue.HideFor(transform);
        allowStitchedUpperRemoval = unlockStitchedUppers;
        if (grab != null)
            grab.enabled = false;
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            body.useGravity = false;
        }
        transform.SetPositionAndRotation(snapPoint.position, snapPoint.rotation);
        if (!keepExactPose) AlignVisibleTrayBottomTo(physicalSurfacePoint, snapPoint.up);

        // The tray is now at the next workstation. Pieces remain children
        // during transport, then become individually grabbable for gluing.
        foreach (CutPatternPiece piece in pieces)
        {
            if (piece != null)
                piece.EnableRemovalFromTray();
        }


        foreach (WorkshopTrayAccessory accessory in accessories)
        {
            if (accessory != null && accessory.IsInTray)
            {
                accessory.SetTrayRemovalAllowed(allowStitchedUpperRemoval);
                accessory.SetLastedShoeDeliveryLock(holdLastedShoesForDelivery);
            }
        }
    }

    private void AlignVisibleTrayBottomTo(Vector3 surfacePoint, Vector3 surfaceUp)
    {
        float minimum = float.PositiveInfinity;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null ||
                renderer.GetComponentInParent<CutPatternPiece>() != null ||
                renderer.GetComponentInParent<WorkshopTrayAccessory>() != null)
            {
                continue;
            }

            Bounds bounds = renderer.bounds;
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = center + Vector3.Scale(
                    extents,
                    new Vector3(x, y, z));
                minimum = Mathf.Min(minimum, Vector3.Dot(corner, surfaceUp));
            }
        }

        if (float.IsPositiveInfinity(minimum))
            return;

        float target = Vector3.Dot(surfacePoint, surfaceUp) + 0.003f;
        transform.position += surfaceUp * (target - minimum);
    }
}

public sealed class PatternTrayTrigger : MonoBehaviour
{
    private PatternTray tray;
    private readonly HashSet<CutPatternPiece> piecesInside = new();
    private readonly HashSet<CutPatternPiece> pending = new();
    private readonly HashSet<WorkshopTrayAccessory> accessoriesInside = new();
    private readonly HashSet<WorkshopTrayAccessory> accessoriesPending = new();

    public void Configure(PatternTray owner) => tray = owner;

    private void OnTriggerEnter(Collider other)
    {
        CutPatternPiece piece = other.GetComponentInParent<CutPatternPiece>();
        if (piece != null)
        {
            if (piece.IsInTray || !piecesInside.Add(piece))
                return;

            piece.Released -= OnPieceReleased;
            piece.Released += OnPieceReleased;
            if (!piece.IsHeld)
                QueueAcceptance(piece);
            return;
        }

        WorkshopTrayAccessory accessory =
            other.GetComponentInParent<WorkshopTrayAccessory>();
        if (accessory == null || accessory.IsInTray ||
            !accessoriesInside.Add(accessory))
            return;

        accessory.Released -= OnAccessoryReleased;
        accessory.Released += OnAccessoryReleased;
        if (!accessory.IsHeld && accessory.CanCollectOnTriggerEnter)
            QueueAccessoryAcceptance(accessory);
    }

    private void OnTriggerExit(Collider other)
    {
        CutPatternPiece piece = other.GetComponentInParent<CutPatternPiece>();
        if (piece != null)
        {
            if (piece.IsInTray)
                return;

            piecesInside.Remove(piece);
            pending.Remove(piece);
            piece.Released -= OnPieceReleased;
            return;
        }

        WorkshopTrayAccessory accessory =
            other.GetComponentInParent<WorkshopTrayAccessory>();
        if (accessory == null || accessory.IsInTray)
            return;
        accessoriesInside.Remove(accessory);
        accessoriesPending.Remove(accessory);
        accessory.Released -= OnAccessoryReleased;
    }

    private void OnPieceReleased(CutPatternPiece piece)
    {
        if (piecesInside.Contains(piece))
            QueueAcceptance(piece);
    }

    private void QueueAcceptance(CutPatternPiece piece)
    {
        if (piece == null || !pending.Add(piece))
            return;

        StartCoroutine(AcceptAfterInteractionUpdate(piece));
    }

    private void OnAccessoryReleased(WorkshopTrayAccessory accessory)
    {
        if (accessoriesInside.Contains(accessory))
            QueueAccessoryAcceptance(accessory);
    }

    private void QueueAccessoryAcceptance(WorkshopTrayAccessory accessory)
    {
        if (accessory == null || !accessoriesPending.Add(accessory))
            return;

        StartCoroutine(AcceptAccessoryAfterInteractionUpdate(accessory));
    }

    private IEnumerator AcceptAccessoryAfterInteractionUpdate(
        WorkshopTrayAccessory accessory)
    {
        yield return null;
        accessoriesPending.Remove(accessory);
        if (accessory == null || accessory.IsHeld ||
            !accessoriesInside.Contains(accessory))
            yield break;

        accessory.Released -= OnAccessoryReleased;
        accessoriesInside.Remove(accessory);
        tray?.AcceptAccessory(accessory);
    }

    private IEnumerator AcceptAfterInteractionUpdate(CutPatternPiece piece)
    {
        yield return null;
        pending.Remove(piece);
        if (piece == null || piece.IsHeld || !piecesInside.Contains(piece))
            yield break;

        piece.Released -= OnPieceReleased;
        piecesInside.Remove(piece);
        tray?.AcceptPiece(piece);
    }

    private void OnDisable()
    {
        foreach (CutPatternPiece piece in piecesInside)
        {
            if (piece != null)
                piece.Released -= OnPieceReleased;
        }
        piecesInside.Clear();
        pending.Clear();

        foreach (WorkshopTrayAccessory accessory in accessoriesInside)
        {
            if (accessory != null)
                accessory.Released -= OnAccessoryReleased;
        }
        accessoriesInside.Clear();
        accessoriesPending.Clear();
    }
}

[DisallowMultipleComponent]
public sealed class WorkshopTrayAccessory : MonoBehaviour
{
    public event Action<WorkshopTrayAccessory> Released;

    private XRGrabInteractable grab;
    private Rigidbody body;
    private bool hasAuthoredPoseReference;
    private Vector3 authoredFaceNormalLocal;
    private Vector3 authoredLongAxisLocal;
    private Quaternion lastedShoeUprightRotation;
    private bool needsPlacementRelease;
    private float lastPlacementReleaseAt = float.NegativeInfinity;

    public bool IsInTray { get; private set; }
    public bool IsHeld => grab != null && grab.isSelected;
    public bool CanCollectOnTriggerEnter => !needsPlacementRelease || Time.time - lastPlacementReleaseAt <= 0.20f;

    internal void DetachForWorkshopRetry(Transform storage)
    {
        IsInTray = false;
        transform.SetParent(storage, true);
    }

    public void Configure(XRGrabInteractable interactable)
    {
        if (grab != interactable)
        {
            Unsubscribe();
            grab = interactable;
            Subscribe();
        }

        body = GetComponent<Rigidbody>();
        CaptureAuthoredPoseReference();
        if (TryGetComponent(out WorkshopTrayItemIdentity identity) &&
            (identity.Stage == WorkshopTrayItemStage.LastedShoe || identity.Stage == WorkshopTrayItemStage.FinishedShoe))
        {
            needsPlacementRelease = true;
            lastedShoeUprightRotation = transform.rotation;
        }
    }

    private void OnEnable()
    {
        grab ??= GetComponent<XRGrabInteractable>();
        body ??= GetComponent<Rigidbody>();
        Subscribe();
    }

    private void OnDisable() => Unsubscribe();

    public void PlaceInTray(Transform tray, Vector3 targetWorldPosition, bool allowStitchedUpperRemoval)
    {
        if (tray == null)
            return;

        IsInTray = true;
        SetTrayRemovalAllowed(allowStitchedUpperRemoval);
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
        }

        transform.SetParent(tray, true);
        transform.position = targetWorldPosition;
        WorkshopTrayItemIdentity identity =
            GetComponent<WorkshopTrayItemIdentity>();
        if (identity != null && (identity.Stage == WorkshopTrayItemStage.LastedShoe || identity.Stage == WorkshopTrayItemStage.FinishedShoe))
        {
            Quaternion upright = lastedShoeUprightRotation;
            if (hasAuthoredPoseReference)
            {
                Vector3 heading = Vector3.ProjectOnPlane(upright * authoredLongAxisLocal, tray.up);
                if (heading.sqrMagnitude > 0.001f)
                    upright = Quaternion.AngleAxis(Vector3.SignedAngle(heading, tray.forward, tray.up), tray.up) * upright;
            }
            MatchTrayPose(tray, targetWorldPosition, upright);
        }
        else if (identity != null &&
            (identity.Stage == WorkshopTrayItemStage.GluedUpper ||
             identity.Stage == WorkshopTrayItemStage.StitchedUpper))
            LayFlatOnSurface(tray, targetWorldPosition);
        else
            RestVisualBottomOn(targetWorldPosition, tray.up);
    }

    public void SetTrayRemovalAllowed(bool allowStitchedUpperRemoval)
    {
        WorkshopTrayItemIdentity identity = GetComponent<WorkshopTrayItemIdentity>();
        bool lockedForDelivery = !allowStitchedUpperRemoval && identity != null &&
                                 identity.Stage == WorkshopTrayItemStage.StitchedUpper;
        // Keep the upper parented, but prevent it from intercepting a grab or
        // blocking the ray that should hit the tray. Other cargo is unchanged.
        if (grab != null)
            grab.enabled = !lockedForDelivery;
        if (body != null)
            body.detectCollisions = !lockedForDelivery;
    }

    public void SetLastedShoeDeliveryLock(bool locked)
    {
        if (!TryGetComponent(out WorkshopTrayItemIdentity identity) || identity.Stage != WorkshopTrayItemStage.LastedShoe)
            return;
        if (grab != null) grab.enabled = !locked;
        if (body != null) body.detectCollisions = !locked;
    }

    public void MatchTrayPose(
        Transform tray,
        Vector3 surfacePoint,
        Quaternion trayRotation)
    {
        if (tray == null)
            return;
        transform.rotation = trayRotation;
        if (TryGetWorldRendererBounds(out Bounds bounds))
            transform.position += Vector3.ProjectOnPlane(
                surfacePoint - bounds.center,
                tray.up);
        RestVisualBottomOn(surfacePoint, tray.up);
    }

    private void RestVisualBottomOn(Vector3 surfacePoint, Vector3 surfaceUp)
    {
        float minimum = float.PositiveInfinity;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!PatternTray.IsVisibleTrayRenderer(renderer))
                continue;
            Bounds bounds = renderer.bounds;
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = center + Vector3.Scale(
                    extents,
                    new Vector3(x, y, z));
                minimum = Mathf.Min(minimum, Vector3.Dot(corner, surfaceUp));
            }
        }

        if (!float.IsPositiveInfinity(minimum))
        {
            float target = Vector3.Dot(surfacePoint, surfaceUp) + 0.003f;
            transform.position += surfaceUp * (target - minimum);
        }
    }

    private void CaptureAuthoredPoseReference()
    {
        if (hasAuthoredPoseReference || !TryGetLocalRendererBounds(out Bounds bounds))
            return;

        Vector3 size = bounds.size;
        int thinAxis = size.x <= size.y && size.x <= size.z
            ? 0 : size.y <= size.z ? 1 : 2;
        int longAxis = size.x >= size.y && size.x >= size.z
            ? 0 : size.y >= size.z ? 1 : 2;
        Vector3 unsignedNormal = Axis(thinAxis);
        Vector3 worldNormal = transform.TransformDirection(unsignedNormal).normalized;
        authoredFaceNormalLocal = Vector3.Dot(worldNormal, Vector3.up) >= 0f
            ? unsignedNormal : -unsignedNormal;
        authoredLongAxisLocal = Axis(longAxis);
        hasAuthoredPoseReference = true;
    }

    internal void LayFlatOnSurface(Transform tray, Vector3 surfacePoint, float yawOffset = 0f)
    {
        CaptureAuthoredPoseReference();
        if (!hasAuthoredPoseReference)
        {
            RestVisualBottomOn(surfacePoint, tray.up);
            return;
        }

        Vector3 currentNormal =
            transform.TransformDirection(authoredFaceNormalLocal).normalized;
        transform.rotation = Quaternion.FromToRotation(currentNormal, tray.up) *
                             transform.rotation;

        Vector3 currentLong = Vector3.ProjectOnPlane(
            transform.TransformDirection(authoredLongAxisLocal), tray.up).normalized;
        if (currentLong.sqrMagnitude > 0.0001f)
        {
            float angle = Vector3.SignedAngle(currentLong, tray.right, tray.up);
            transform.rotation = Quaternion.AngleAxis(angle + yawOffset, tray.up) *
                                 transform.rotation;
        }

        if (TryGetWorldRendererBounds(out Bounds worldBounds))
        {
            Vector3 planarCorrection = Vector3.ProjectOnPlane(
                surfacePoint - worldBounds.center, tray.up);
            transform.position += planarCorrection;
        }
        RestVisualBottomOn(surfacePoint, tray.up);
    }

    private bool TryGetLocalRendererBounds(out Bounds result)
    {
        result = default;
        bool found = false;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!PatternTray.IsVisibleTrayRenderer(renderer))
                continue;
            foreach (Vector3 corner in BoundsCorners(renderer.localBounds))
            {
                Vector3 local = transform.InverseTransformPoint(
                    renderer.transform.TransformPoint(corner));
                if (!found)
                {
                    result = new Bounds(local, Vector3.zero);
                    found = true;
                }
                else result.Encapsulate(local);
            }
        }
        return found;
    }

    private bool TryGetWorldRendererBounds(out Bounds result)
    {
        result = default;
        bool found = false;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!PatternTray.IsVisibleTrayRenderer(renderer))
                continue;
            if (!found)
            {
                result = renderer.bounds;
                found = true;
            }
            else result.Encapsulate(renderer.bounds);
        }
        return found;
    }

    private static Vector3 Axis(int index) => index switch
    {
        0 => Vector3.right,
        1 => Vector3.up,
        _ => Vector3.forward
    };

    private static IEnumerable<Vector3> BoundsCorners(Bounds bounds)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        yield return new Vector3(min.x, min.y, min.z);
        yield return new Vector3(min.x, min.y, max.z);
        yield return new Vector3(min.x, max.y, min.z);
        yield return new Vector3(min.x, max.y, max.z);
        yield return new Vector3(max.x, min.y, min.z);
        yield return new Vector3(max.x, min.y, max.z);
        yield return new Vector3(max.x, max.y, min.z);
        yield return new Vector3(max.x, max.y, max.z);
    }

    private void Subscribe()
    {
        if (grab == null)
            return;
        grab.selectEntered.RemoveListener(OnSelected);
        grab.selectExited.RemoveListener(OnReleased);
        grab.selectEntered.AddListener(OnSelected);
        grab.selectExited.AddListener(OnReleased);
    }

    private void Unsubscribe()
    {
        if (grab != null)
        {
            grab.selectEntered.RemoveListener(OnSelected);
            grab.selectExited.RemoveListener(OnReleased);
        }
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        if (!IsInTray)
            return;

        IsInTray = false;
        // Do not let XRI reparent a workpiece to the tray on release.
        grab.retainTransformParent = false;
        transform.SetParent(null, true);
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        if (needsPlacementRelease && args.isCanceled) return;
        lastPlacementReleaseAt = Time.time;
        Released?.Invoke(this);
    }
}
