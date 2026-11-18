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

    public int PieceCount => pieces.Count;
    public int ExpectedPieceCount => expectedPieceCount;
    public bool AllCollected => expectedPieceCount > 0 && pieces.Count >= expectedPieceCount;
    public bool IsHeld => grab != null && grab.isSelected;
    public bool HasBeenPickedUpForDelivery { get; private set; }

    public bool ContainsItem(
        WorkshopTrayItemStage stage,
        WorkshopShoeSide side = WorkshopShoeSide.Unspecified)
    {
        foreach (WorkshopTrayItemIdentity item in
                 GetComponentsInChildren<WorkshopTrayItemIdentity>(true))
        {
            if (item == null || item.Stage != stage)
                continue;
            if (side != WorkshopShoeSide.Unspecified && item.ShoeSide != side)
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
        accessory.PlaceInTray(transform, CalculateAccessoryPosition(accessories.Count - 1));

        WorkshopTrayItemIdentity identity =
            accessory.GetComponent<WorkshopTrayItemIdentity>();
        if (identity != null && identity.Stage == WorkshopTrayItemStage.GluedUpper)
        {
            WorkshopSessionManager.Instance?.RecordEvent(
                "BondedUpperPlacedInTray",
                $"The {identity.ShoeSide} glued upper was placed in the PatternTray.");
        }
        if (identity != null)
            ProductionItemAccepted?.Invoke(identity);
    }

    public void PrepareForNextDelivery()
    {
        HasBeenPickedUpForDelivery = false;
        if (grab != null)
            grab.enabled = true;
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

        // The collider values are local to the collection-zone GameObject,
        // not necessarily local to PatternTray. Use the zone's top-center in
        // world space, then convert it back to tray space.
        Vector3 zoneTopLocal = collectionTrigger.center +
            Vector3.up * (collectionTrigger.size.y * 0.5f);
        Vector3 zoneTopWorld =
            collectionTrigger.transform.TransformPoint(zoneTopLocal);
        Vector3 stackedWorld = zoneTopWorld +
            transform.up * (0.004f + occupiedStackHeight);
        return transform.InverseTransformPoint(stackedWorld);
    }

    private Vector3 CalculateAccessoryPosition(int index)
    {
        if (collectionTrigger == null)
            return transform.TransformPoint(new Vector3(
                index % 2 == 0 ? -0.16f : 0.16f,
                0.04f + occupiedStackHeight,
                -0.12f));

        Vector3 zoneCenterWorld = collectionTrigger.transform.TransformPoint(
            collectionTrigger.center);
        float side = index % 2 == 0 ? -0.17f : 0.17f;
        int row = index / 2;
        return zoneCenterWorld + transform.right * side +
               transform.forward * (-0.12f + row * 0.10f) +
               transform.up * (0.02f + occupiedStackHeight);
    }

    private void OnReleased(SelectExitEventArgs args) => Released?.Invoke(this);

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        if (AllCollected)
            HasBeenPickedUpForDelivery = true;
    }

    public void SnapTo(Transform snapPoint)
    {
        SnapTo(snapPoint, snapPoint != null ? snapPoint.position : transform.position);
    }

    public void SnapTo(Transform snapPoint, Vector3 physicalSurfacePoint)
    {
        if (snapPoint == null)
            return;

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
        AlignVisibleTrayBottomTo(physicalSurfacePoint, snapPoint.up);

        // The tray is now at the next workstation. Pieces remain children
        // during transport, then become individually grabbable for gluing.
        foreach (CutPatternPiece piece in pieces)
        {
            if (piece != null)
                piece.EnableRemovalFromTray();
        }


        foreach (WorkshopTrayAccessory accessory in accessories)
        {
            if (accessory != null)
                accessory.EnableRemovalFromTray();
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
        if (!accessory.IsHeld)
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

    public bool IsInTray { get; private set; }
    public bool IsHeld => grab != null && grab.isSelected;

    public void Configure(XRGrabInteractable interactable)
    {
        if (grab != interactable)
        {
            Unsubscribe();
            grab = interactable;
            Subscribe();
        }

        body = GetComponent<Rigidbody>();
    }

    private void OnEnable()
    {
        grab ??= GetComponent<XRGrabInteractable>();
        body ??= GetComponent<Rigidbody>();
        Subscribe();
    }

    private void OnDisable() => Unsubscribe();

    public void PlaceInTray(Transform tray, Vector3 targetWorldPosition)
    {
        if (tray == null)
            return;

        IsInTray = true;
        if (grab != null)
            grab.enabled = false;
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = true;
        }

        transform.SetParent(tray, true);
        transform.position = targetWorldPosition;
        RestVisualBottomOn(targetWorldPosition, tray.up);
    }

    public void EnableRemovalFromTray()
    {
        IsInTray = false;
        if (grab != null)
            grab.enabled = true;
    }

    private void RestVisualBottomOn(Vector3 surfacePoint, Vector3 surfaceUp)
    {
        float minimum = float.PositiveInfinity;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null)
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

    private void Subscribe()
    {
        if (grab == null)
            return;
        grab.selectExited.RemoveListener(OnReleased);
        grab.selectExited.AddListener(OnReleased);
    }

    private void Unsubscribe()
    {
        if (grab != null)
            grab.selectExited.RemoveListener(OnReleased);
    }

    private void OnReleased(SelectExitEventArgs args) => Released?.Invoke(this);
}
