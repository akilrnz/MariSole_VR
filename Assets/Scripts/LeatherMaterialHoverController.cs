using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DisallowMultipleComponent]
[RequireComponent(typeof(XRGrabInteractable))]
public sealed class LeatherMaterialHoverController : MonoBehaviour
{
    [SerializeField] private LeatherMaterialChoice[] choices;
    [SerializeField] private TMP_Text hoverLabel;
    [SerializeField] private float labelHeight = 0.14f;

    private XRGrabInteractable interactable;
    private IXRHoverInteractor currentInteractor;
    private LeatherMaterialChoice highlightedChoice;

    public void Configure(LeatherMaterialChoice[] materialChoices, TMP_Text label)
    {
        choices = materialChoices;
        hoverLabel = label;
    }

    private void Awake()
    {
        interactable = GetComponent<XRGrabInteractable>();
        interactable.hoverEntered.AddListener(OnHoverEntered);
        interactable.hoverExited.AddListener(OnHoverExited);
        interactable.selectEntered.AddListener(OnSelected);
        SetHighlight(null);
    }

    private void Update()
    {
        if (currentInteractor == null || interactable.isSelected)
            return;

        LeatherMaterialChoice choice = ResolveChoice(currentInteractor);
        SetHighlight(choice);

        if (hoverLabel != null && hoverLabel.gameObject.activeSelf && Camera.main != null)
        {
            Vector3 direction = hoverLabel.transform.position - Camera.main.transform.position;
            if (direction.sqrMagnitude > 0.0001f)
                hoverLabel.transform.rotation = Quaternion.LookRotation(direction, Camera.main.transform.up);
        }
    }

    private void OnHoverEntered(HoverEnterEventArgs args)
    {
        currentInteractor = args.interactorObject;
        SetHighlight(ResolveChoice(currentInteractor));
    }

    private void OnHoverExited(HoverExitEventArgs args)
    {
        if (currentInteractor == args.interactorObject)
            currentInteractor = null;
        SetHighlight(null);
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        SetHighlight(null);
    }

    private LeatherMaterialChoice ResolveChoice(IXRHoverInteractor interactor)
    {
        if (interactor is XRRayInteractor rayInteractor &&
            rayInteractor.TryGetCurrent3DRaycastHit(out RaycastHit hit))
        {
            LeatherMaterialChoice hitChoice =
                hit.collider.GetComponentInParent<LeatherMaterialChoice>();
            if (hitChoice != null)
                return hitChoice;
        }

        if (interactor == null || choices == null)
            return null;

        LeatherMaterialChoice closest = null;
        float closestDistance = float.PositiveInfinity;
        Vector3 interactorPosition = interactor.transform.position;
        foreach (LeatherMaterialChoice choice in choices)
        {
            if (choice == null || !choice.gameObject.activeInHierarchy)
                continue;
            float distance = (choice.transform.position - interactorPosition).sqrMagnitude;
            if (distance >= closestDistance)
                continue;
            closestDistance = distance;
            closest = choice;
        }
        return closest;
    }

    private void SetHighlight(LeatherMaterialChoice choice)
    {
        if (highlightedChoice != choice)
        {
            highlightedChoice?.SetHighlighted(false);
            highlightedChoice = choice;
            highlightedChoice?.SetHighlighted(true);
        }

        if (hoverLabel == null)
            return;

        bool visible = choice != null;
        hoverLabel.gameObject.SetActive(visible);
        if (!visible)
            return;

        hoverLabel.text = choice.DisplayName;
        Renderer renderer = choice.GetComponentInChildren<Renderer>(true);
        Vector3 position = renderer != null
            ? renderer.bounds.center + Vector3.up * (renderer.bounds.extents.y + labelHeight)
            : choice.transform.position + Vector3.up * labelHeight;
        hoverLabel.transform.position = position;
    }

    private void OnDestroy()
    {
        highlightedChoice?.SetHighlighted(false);
        if (interactable == null)
            return;
        interactable.hoverEntered.RemoveListener(OnHoverEntered);
        interactable.hoverExited.RemoveListener(OnHoverExited);
        interactable.selectEntered.RemoveListener(OnSelected);
    }
}
