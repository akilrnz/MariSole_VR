using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class WorkshopPanelContentEntry : MonoBehaviour
{
    public const string RuntimeValueMarker = "[KEEP RUNTIME VALUE]";

    [Header("Runtime Match")]
    [SerializeField] private string titleMatch;
    [SerializeField] private bool matchTitlePrefix;

    [Header("Edit These Preview Objects")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text instructionText;
    [SerializeField] private Image visual;

    public string TitleMatch => titleMatch;
    public Sprite Visual => visual != null ? visual.sprite : null;

    public bool Matches(string runtimeTitle)
    {
        if (string.IsNullOrWhiteSpace(titleMatch) || string.IsNullOrWhiteSpace(runtimeTitle))
            return false;

        return matchTitlePrefix
            ? runtimeTitle.StartsWith(titleMatch, System.StringComparison.OrdinalIgnoreCase)
            : string.Equals(runtimeTitle, titleMatch, System.StringComparison.OrdinalIgnoreCase);
    }

    public void Resolve(ref string title, ref string status, ref string instruction)
    {
        if (HasAuthoredValue(titleText)) title = titleText.text;
        if (HasAuthoredValue(statusText)) status = statusText.text;
        if (HasAuthoredValue(instructionText)) instruction = instructionText.text;
    }

    private static bool HasAuthoredValue(TMP_Text value)
    {
        return value != null &&
               !string.IsNullOrWhiteSpace(value.text) &&
               !value.text.StartsWith(RuntimeValueMarker, System.StringComparison.OrdinalIgnoreCase);
    }

#if UNITY_EDITOR
    public void ConfigureEditor(
        string match,
        bool prefix,
        TMP_Text authoredTitle,
        TMP_Text authoredStatus,
        TMP_Text authoredInstruction,
        Image authoredVisual)
    {
        titleMatch = match;
        matchTitlePrefix = prefix;
        titleText = authoredTitle;
        statusText = authoredStatus;
        instructionText = authoredInstruction;
        visual = authoredVisual;
    }
#endif
}
