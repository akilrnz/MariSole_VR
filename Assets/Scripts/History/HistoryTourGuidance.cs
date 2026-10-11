using UnityEngine;

/// <summary>
/// Groups the floor-arrow path and the floating destination arrow for one tour target.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryTourGuidance : MonoBehaviour
{
    [SerializeField] private GameObject directionPath;
    [SerializeField] private GameObject destinationArrowPoint;

    public bool IsActive { get; private set; }
    public Transform DestinationTransform =>
        destinationArrowPoint != null ? destinationArrowPoint.transform : transform;

    private void Awake() => SetActive(false);

    public void SetActive(bool active)
    {
        IsActive = active;

        if (directionPath != null)
            directionPath.SetActive(active);
        if (destinationArrowPoint != null)
            destinationArrowPoint.SetActive(active);
    }
}
