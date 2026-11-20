using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Lightweight highlight hook for a portrait. The matching manager can call
/// SetHighlighted without knowing how the portrait's renderer hierarchy is built.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitHighlight : MonoBehaviour
{
    [SerializeField] private Color highlightColor = new(1f, 0.72f, 0.18f, 1f);
    [SerializeField, Min(0f)] private float pulseAmount = 0.035f;
    [SerializeField, Min(0.1f)] private float pulseSpeed = 3f;

    private Renderer[] renderers;
    private Vector3 baseScale;
    private bool highlighted;
    private XRBaseInteractable interactable;

    public bool IsHighlighted => highlighted;

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        baseScale = transform.localScale;
        interactable = GetComponent<XRBaseInteractable>();
        if (interactable != null)
        {
            interactable.firstHoverEntered.AddListener(OnHoverEntered);
            interactable.lastHoverExited.AddListener(OnHoverExited);
            interactable.firstSelectEntered.AddListener(OnSelectEntered);
            interactable.lastSelectExited.AddListener(OnSelectExited);
        }
        ApplyVisualState();
    }

    private void OnDestroy()
    {
        if (interactable == null)
            return;

        interactable.firstHoverEntered.RemoveListener(OnHoverEntered);
        interactable.lastHoverExited.RemoveListener(OnHoverExited);
        interactable.firstSelectEntered.RemoveListener(OnSelectEntered);
        interactable.lastSelectExited.RemoveListener(OnSelectExited);
    }

    private void OnHoverEntered(HoverEnterEventArgs args) => SetHighlighted(true);

    private void OnHoverExited(HoverExitEventArgs args) => SetHighlighted(false);

    private void OnSelectEntered(SelectEnterEventArgs args) => SetHighlighted(true);

    private void OnSelectExited(SelectExitEventArgs args) => SetHighlighted(false);

    private void Update()
    {
        if (!highlighted)
            return;

        float pulse = 1f + (Mathf.Sin(Time.unscaledTime * pulseSpeed) * 0.5f + 0.5f) * pulseAmount * 8f;
        ApplyEmission(highlightColor * pulse);
    }

    public void SetHighlighted(bool value)
    {
        highlighted = value;
        ApplyVisualState();
    }

    private void ApplyVisualState()
    {
        if (renderers == null)
            return;

        transform.localScale = baseScale;
        ApplyEmission(highlighted ? highlightColor : Color.black);
    }

    private void ApplyEmission(Color color)
    {
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null)
                continue;

            MaterialPropertyBlock block = new();
            renderer.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", color);
            renderer.SetPropertyBlock(block);
        }
    }
}
