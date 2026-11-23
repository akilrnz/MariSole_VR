using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Forgiving proximity detector for one portrait placement area.
/// The trigger validates the portrait, then delegates placement and progression
/// to PortraitMatchingActivity.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitPlacementTrigger : MonoBehaviour
{
    [SerializeField] private string expectedPortraitId;
    [SerializeField] private PortraitMatchingActivity activity;

    private bool triggered;

    public string ExpectedPortraitId => expectedPortraitId;

    private void OnTriggerEnter(Collider other)
    {
        if (triggered || activity == null)
            return;

        XRGrabInteractable interactable = other.GetComponentInParent<XRGrabInteractable>();
        if (interactable == null)
            return;

        PortraitIdentity identity = interactable.GetComponent<PortraitIdentity>();
        if (identity == null ||
            !string.Equals(identity.PortraitId, expectedPortraitId, System.StringComparison.Ordinal))
            return;

        if (!activity.TryPlacePortrait(interactable, expectedPortraitId))
            return;

        triggered = true;
    }

    public void ResetTrigger()
    {
        triggered = false;
    }
}
