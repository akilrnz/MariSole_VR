using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.UI;
using TMPro;

[RequireComponent(typeof(Button))]
public class ShoeSelectionButton : MonoBehaviour
{
    private Button uiButton;
    private ShoeSelectionPanel panel;
    [SerializeField] private ShoeDefinition shoe;
    [SerializeField] private bool available = true;
    [SerializeField, TextArea] private string unavailableMessage = "This shoe is coming soon.";
    [Tooltip("Enable only when this label should always copy the Shoe Definition name. Leave off to keep your scene-authored button wording.")]
    [SerializeField] private bool useShoeDefinitionName;

    private void Awake()
    {
        EnsureUiButton();

        // These buttons used to be 3D interactables, which made Grip (Select)
        // click them. Disable the legacy components so XR UI Press (Trigger)
        // is the only interaction path.
        if (TryGetComponent(out XRSimpleInteractable legacyInteractable))
            legacyInteractable.enabled = false;

        if (TryGetComponent(out Collider legacyCollider))
            legacyCollider.enabled = false;
    }

    private void OnEnable()
    {
        EnsureUiButton();
        uiButton.onClick.RemoveListener(OnSelected);
        uiButton.onClick.AddListener(OnSelected);
    }

    private void OnDisable()
    {
        if (uiButton != null)
            uiButton.onClick.RemoveListener(OnSelected);
    }

    public void Configure(ShoeSelectionPanel owner, ShoeDefinition definition, bool forceDefinitionLabel = false)
    {
        panel = owner;
        shoe = definition;

        TMP_Text label = GetComponentInChildren<TMP_Text>(true);
        if (label != null && shoe != null && (useShoeDefinitionName || forceDefinitionLabel))
            label.text = shoe.DisplayName;
    }

    public void ConfigureAvailability(bool isAvailable, string message = null)
    {
        available = isAvailable;
        if (!string.IsNullOrWhiteSpace(message))
            unavailableMessage = message;

        foreach (TMP_Text text in GetComponentsInChildren<TMP_Text>(true))
        {
            if (!text.gameObject.name.Equals(
                    "Availability Label",
                    System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            text.text = available ? "AVAILABLE" : "COMING SOON";
            text.color = available
                ? new Color(0.62f, 0.92f, 0.55f, 1f)
                : new Color(0.76f, 0.69f, 0.60f, 1f);
        }
    }

    private void OnSelected()
    {
        // ButtonClickSound already registers every UI Button globally. Calling
        // it again here layered the same metallic clip twice and made shoe
        // selection much harsher than the other UI interactions.
        panel ??= GetComponentInParent<ShoeSelectionPanel>();

        if (!available || shoe == null)
        {
            panel?.ShowFeedback(unavailableMessage);
            return;
        }

        panel?.SelectShoe(shoe);
    }

    private void EnsureUiButton()
    {
        uiButton = GetComponent<Button>();
        if (uiButton == null)
            uiButton = gameObject.AddComponent<Button>();

        Graphic graphic = GetComponent<Graphic>();
        if (graphic != null)
        {
            graphic.raycastTarget = true;
            uiButton.targetGraphic = graphic;
        }
    }
}
