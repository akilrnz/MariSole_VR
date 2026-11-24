using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Trigger and visual guide for one tool-sorting category. The activity
/// controller remains the authority for order and progression.
/// </summary>
[DisallowMultipleComponent]
public sealed class ToolPlacementGuide : MonoBehaviour
{
    private ToolSortingPlacement placement;
    private ToolSortingActivity activity;
    private bool activated;

    public string ExpectedToolId => placement != null ? placement.ExpectedToolId : string.Empty;

    private void Awake()
    {
        placement = GetComponent<ToolSortingPlacement>();
        activity = GetComponentInParent<ToolSortingActivity>() ?? FindFirstObjectByType<ToolSortingActivity>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!activated || activity == null)
            return;

        XRGrabInteractable interactable = other.GetComponentInParent<XRGrabInteractable>();
        if (interactable == null)
            return;

        activity.TryPlaceTool(interactable, ExpectedToolId, this);
    }

    public void SetVisible(bool visible)
    {
        if (placement == null)
            placement = GetComponent<ToolSortingPlacement>();

        activated = visible;
        BoxCollider trigger = GetComponent<BoxCollider>();
        if (trigger != null)
            trigger.enabled = visible;

        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }

    public void ResetGuide()
    {
        activated = false;
        SetVisible(false);
    }
}
