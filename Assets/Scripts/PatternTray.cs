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

    [SerializeField] private int expectedPieceCount;
    private readonly HashSet<CutPatternPiece> pieces = new();
    private XRGrabInteractable grab;
    private BoxCollider collectionTrigger;

    public int PieceCount => pieces.Count;
    public int ExpectedPieceCount => expectedPieceCount;
    public bool AllCollected => expectedPieceCount > 0 && pieces.Count >= expectedPieceCount;
    public bool IsHeld => grab != null && grab.isSelected;

    private void Awake()
    {
        EnsureInteractable();
        EnsureCollectionTrigger();
        grab.selectExited.AddListener(OnReleased);
    }

    private void OnDestroy()
    {
        if (grab != null)
            grab.selectExited.RemoveListener(OnReleased);
    }

    public void Configure(int requiredPieces)
    {
        expectedPieceCount = Mathf.Max(1, requiredPieces);
        pieces.Clear();
        PieceCountChanged?.Invoke(0, expectedPieceCount);
    }

    public void AcceptPiece(CutPatternPiece piece)
    {
        if (piece == null || piece.IsInTray || !pieces.Add(piece))
            return;

        Vector3 dropPosition = CalculateDropPosition(piece, pieces.Count - 1);
        piece.PlaceInTray(transform, dropPosition);
        PieceCountChanged?.Invoke(pieces.Count, expectedPieceCount);

        if (AllCollected)
            AllPiecesCollected?.Invoke();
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
        PatternTrayTrigger relay = GetComponentInChildren<PatternTrayTrigger>(true);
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

    private Vector3 CalculateDropPosition(CutPatternPiece piece, int stackIndex)
    {
        Bounds area = collectionTrigger != null
            ? new Bounds(collectionTrigger.center, collectionTrigger.size)
            : new Bounds(Vector3.zero, new Vector3(0.62f, 0.25f, 0.47f));

        Vector3 localDrop = transform.InverseTransformPoint(piece.transform.position);
        float edgePadding = 0.025f;
        return new Vector3(
            Mathf.Clamp(
                localDrop.x,
                area.min.x + edgePadding,
                area.max.x - edgePadding
            ),
            area.min.y + 0.004f + stackIndex * 0.004f,
            Mathf.Clamp(
                localDrop.z,
                area.min.z + edgePadding,
                area.max.z - edgePadding
            )
        );
    }

    private void OnReleased(SelectExitEventArgs args) => Released?.Invoke(this);

    public void SnapTo(Transform snapPoint)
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
    }
}

public sealed class PatternTrayTrigger : MonoBehaviour
{
    private PatternTray tray;
    private readonly HashSet<CutPatternPiece> piecesInside = new();
    private readonly HashSet<CutPatternPiece> pending = new();

    public void Configure(PatternTray owner) => tray = owner;

    private void OnTriggerEnter(Collider other)
    {
        CutPatternPiece piece = other.GetComponentInParent<CutPatternPiece>();
        if (piece == null || piece.IsInTray || !piecesInside.Add(piece))
            return;

        piece.Released -= OnPieceReleased;
        piece.Released += OnPieceReleased;
        if (!piece.IsHeld)
            QueueAcceptance(piece);
    }

    private void OnTriggerExit(Collider other)
    {
        CutPatternPiece piece = other.GetComponentInParent<CutPatternPiece>();
        if (piece == null || piece.IsInTray)
            return;

        piecesInside.Remove(piece);
        pending.Remove(piece);
        piece.Released -= OnPieceReleased;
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
    }
}
