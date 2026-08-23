using Unity.XR.CoreUtils;
using UnityEngine;

public enum MariSoleMarkerVisualState { Inactive, Active, Completed }

[DisallowMultipleComponent]
public sealed class MariSoleMovementMarker : MonoBehaviour
{
    [SerializeField] private MariSoleTutorialManager manager;
    [SerializeField, Range(0, 2)] private int markerIndex;
    [SerializeField] private GameObject arrow;
    [SerializeField] private Renderer[] renderers;
    private Collider triggerCollider;

    public void Configure(MariSoleTutorialManager owner, int index, GameObject arrowObject)
    {
        manager = owner;
        markerIndex = index;
        arrow = arrowObject;
        renderers = GetComponentsInChildren<Renderer>(true);
        triggerCollider = GetComponent<Collider>();
        if (triggerCollider != null) triggerCollider.isTrigger = true;
    }

    private void Awake()
    {
        triggerCollider ??= GetComponent<Collider>();
        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<Renderer>(true);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<XROrigin>() != null || other.GetComponentInParent<CharacterController>() != null)
            manager?.ReachMarker(markerIndex);
    }

    public void SetVisualState(MariSoleMarkerVisualState visualState)
    {
        bool active = visualState == MariSoleMarkerVisualState.Active;
        if (triggerCollider != null) triggerCollider.enabled = active;
        if (renderers != null)
            foreach (Renderer item in renderers)
                if (item != null) item.enabled = active;
        if (arrow != null) arrow.SetActive(active);
    }
}
