using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Identity data for one Big Shoe puzzle slot.
/// Trigger detection and snapping will be added by the puzzle manager step.
/// </summary>
[DisallowMultipleComponent]
public sealed class BigShoePuzzleSlot : MonoBehaviour
{
    [SerializeField] private string slotId;
    [SerializeField] private string expectedPieceId;
    [SerializeField] private bool occupied;

    private BigShoePuzzleManager manager;
    private BoxCollider trigger;

    public string SlotId => slotId;
    public string ExpectedPieceId => expectedPieceId;
    public bool Occupied => occupied;

    private void Awake()
    {
        manager = GetComponentInParent<BigShoePuzzleManager>() ??
                  FindFirstObjectByType<BigShoePuzzleManager>();
        trigger = GetComponent<BoxCollider>();
    }

    private void OnTriggerEnter(Collider other)
    {
        TryDetectPiece(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryDetectPiece(other);
    }

    private void TryDetectPiece(Collider other)
    {
        if (manager == null || trigger == null || !trigger.enabled || occupied)
            return;

        XRGrabInteractable interactable = other.GetComponentInParent<XRGrabInteractable>();
        if (interactable == null)
            return;

        manager.TryPlacePiece(interactable, this);
    }

    public void SetData(string id, string pieceId)
    {
        slotId = id;
        expectedPieceId = pieceId;
    }

    public void SetOccupied(bool value) => occupied = value;

    public void SetDetectionEnabled(bool value)
    {
        if (trigger == null)
            trigger = GetComponent<BoxCollider>();

        if (trigger != null)
            trigger.enabled = value && !occupied;
    }
}
