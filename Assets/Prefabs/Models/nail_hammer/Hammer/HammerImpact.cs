using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class HammerImpact : MonoBehaviour
{
    private XRGrabInteractable grabInteractable;

    private void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Nail"))
        {
            TriggerHaptic();
        }
    }

    private void TriggerHaptic()
    {
        if (grabInteractable == null)
            return;

        if (!grabInteractable.isSelected)
            return;

        foreach (var interactor in grabInteractable.interactorsSelecting)
        {
            if (interactor is XRBaseInputInteractor inputInteractor)
            {
                inputInteractor.SendHapticImpulse(0.5f, 0.1f);
            }
        }
    }
}