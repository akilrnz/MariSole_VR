using UnityEngine;

/// <summary>
/// Identity data for one Big Shoe puzzle piece.
/// Placement and progression are handled by BigShoePuzzleManager.
/// </summary>
[DisallowMultipleComponent]
public sealed class BigShoePuzzlePieceIdentity : MonoBehaviour
{
    [SerializeField] private string pieceId;
    [SerializeField] private string matchingSlotId;
    [SerializeField] private bool placed;

    public string PieceId => pieceId;
    public string MatchingSlotId => matchingSlotId;
    public bool Placed => placed;

    public void SetData(string id, string slotId)
    {
        pieceId = id;
        matchingSlotId = slotId;
    }

    public void SetPlaced(bool value) => placed = value;
}
