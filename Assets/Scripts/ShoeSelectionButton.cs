using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using TMPro;

[RequireComponent(typeof(XRSimpleInteractable))]
public class ShoeSelectionButton : MonoBehaviour
{
    private XRSimpleInteractable interactable;
    private ShoeSelectionPanel panel;
    [SerializeField] private ShoeDefinition shoe;

    private void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();

        if (TryGetComponent(out Collider buttonCollider))
        {
            interactable.colliders.Clear();
            interactable.colliders.Add(buttonCollider);
        }
    }

    private void OnEnable()
    {
        interactable.selectEntered.AddListener(OnSelected);
    }

    private void OnDisable()
    {
        interactable.selectEntered.RemoveListener(OnSelected);
    }

    public void Configure(ShoeSelectionPanel owner, ShoeDefinition definition)
    {
        panel = owner;
        shoe = definition;

        TMP_Text label = GetComponentInChildren<TMP_Text>(true);
        if (label != null && shoe != null)
            label.text = shoe.DisplayName;
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        ButtonClickSound.Play();
        panel ??= GetComponentInParent<ShoeSelectionPanel>();
        panel?.SelectShoe(shoe);
    }
}
