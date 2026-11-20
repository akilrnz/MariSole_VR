using UnityEngine;

/// <summary>
/// Named target data for a portrait altar frame. The Phase 3 manager will use
/// this component to validate the requested portrait and snap it into place.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitPlacementPoint : MonoBehaviour
{
    [SerializeField] private string expectedPortraitId;

    public string ExpectedPortraitId => expectedPortraitId;
    public Transform SnapTransform => transform;
}
