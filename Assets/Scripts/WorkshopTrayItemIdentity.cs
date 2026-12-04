using UnityEngine;

public enum WorkshopShoeSide
{
    Unspecified,
    Left,
    Right
}

public enum WorkshopTrayItemStage
{
    CutPiece,
    GluedUpper,
    StitchedUpper,
    LastedShoe,
    FinishedShoe,
    LastingWorkpiece
}

/// <summary>
/// Stable production identity for an item carried between workshop stations.
/// The tray and station zones use this instead of relying only on object names.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkshopTrayItemIdentity : MonoBehaviour
{
    [SerializeField] private string shoeId;
    [SerializeField] private WorkshopShoeSide shoeSide;
    [SerializeField] private WorkshopTrayItemStage stage;

    public string ShoeId => shoeId;
    public WorkshopShoeSide ShoeSide => shoeSide;
    public WorkshopTrayItemStage Stage => stage;

    public void Configure(
        string selectedShoeId,
        WorkshopShoeSide side,
        WorkshopTrayItemStage productionStage)
    {
        shoeId = selectedShoeId ?? string.Empty;
        shoeSide = side;
        stage = productionStage;
    }
}
