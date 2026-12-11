using UnityEngine;

/// <summary>
/// Lightweight highlight hook for a portrait. The matching manager can call
/// SetHighlighted without knowing how the portrait's renderer hierarchy is built.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitHighlight : MonoBehaviour
{
    private PortraitHighlightVisual highlightVisual;
    private bool highlighted;

    public bool IsHighlighted => highlighted;

    private void Awake()
    {
        highlightVisual = GetComponentInChildren<PortraitHighlightVisual>(true);
        highlightVisual?.SetVisible(false);
    }

    public void SetHighlighted(bool value)
    {
        highlighted = value;
        highlightVisual?.SetVisible(value);
    }
}
