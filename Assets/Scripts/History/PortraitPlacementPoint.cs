using UnityEngine;

/// <summary>
/// Named target data for a portrait altar frame. The Phase 3 manager will use
/// this component to validate the requested portrait and snap it into place.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitPlacementPoint : MonoBehaviour
{
    [SerializeField] private string expectedPortraitId;
    [SerializeField] private Transform snapTransform;
    [SerializeField] private Vector3 snapLocalScale = Vector3.one;

    public string ExpectedPortraitId => expectedPortraitId;
    public Transform SnapTransform => snapTransform != null ? snapTransform : transform;
    public Vector3 SnapLocalScale => snapTransform != null ? snapLocalScale : Vector3.one;
}
