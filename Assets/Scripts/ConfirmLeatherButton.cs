using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(XRSimpleInteractable))]
public class ConfirmLeatherButton : MonoBehaviour
{
    public LeatherWorkflow workflow;

    private XRSimpleInteractable interactable;

    private void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();

        Collider buttonCollider = GetComponent<Collider>();
        if (buttonCollider != null)
        {
            interactable.colliders.Clear();
            interactable.colliders.Add(buttonCollider);
        }

        if (workflow == null)
            workflow = FindFirstObjectByType<LeatherWorkflow>();
    }

    private void OnEnable()
    {
        interactable.selectEntered.AddListener(OnSelected);
    }

    private void OnDisable()
    {
        interactable.selectEntered.RemoveListener(OnSelected);
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        ConfirmPlacement();
    }

    public void ConfirmPlacement()
    {
        workflow?.ConfirmLeather();
    }
}
