using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Visual altar guide for one portrait placement target. Interaction remains
/// handled by the placement point collider; this component only controls the
/// visible guide cube.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitPlacementGuide : MonoBehaviour
{
    [SerializeField] private string portraitId;
    [SerializeField] private PortraitMatchingActivity activity;

    private BoxCollider guideCollider;
    private bool triggered;

    public string PortraitId => portraitId;

    private void OnTriggerEnter(Collider other)
    {
        if (triggered || activity == null)
            return;

        XRGrabInteractable interactable = other.GetComponentInParent<XRGrabInteractable>();
        if (interactable == null)
            return;

        PortraitIdentity identity = interactable.GetComponent<PortraitIdentity>();
        if (identity == null ||
            !string.Equals(identity.PortraitId, portraitId, System.StringComparison.Ordinal))
            return;

        if (!activity.TryPlacePortrait(interactable, portraitId))
            return;

        triggered = true;
    }

    public void ResetTrigger()
    {
        triggered = false;
    }

    public void SetVisible(bool visible)
    {
        if (guideCollider == null)
            guideCollider = GetComponent<BoxCollider>();

        if (guideCollider != null)
            guideCollider.enabled = visible;

        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }


    private void Awake()
    {
        guideCollider = GetComponent<BoxCollider>();
        SetVisible(false);
    }
}
