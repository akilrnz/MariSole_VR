using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Shows contextual information while an XR or mouse pointer is hovering over
/// a mode-selection button.
/// </summary>
public sealed class ModeButtonDetailsHover : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler
{
    [SerializeField] private string modeTitle;
    [SerializeField, TextArea] private string modeDescription;
    [SerializeField] private StartMenuController menuController;

    public void Configure(
        string title,
        string description,
        StartMenuController owner)
    {
        modeTitle = title;
        modeDescription = description;
        menuController = owner;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        FindControllerIfNeeded();
        menuController?.ShowModeDetails(modeTitle, modeDescription);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        FindControllerIfNeeded();
        menuController?.HideModeDetails();
    }

    private void OnDisable()
    {
        FindControllerIfNeeded();
        menuController?.HideModeDetails();
    }

    private void FindControllerIfNeeded()
    {
        if (menuController == null)
            menuController = FindFirstObjectByType<StartMenuController>();
    }
}
