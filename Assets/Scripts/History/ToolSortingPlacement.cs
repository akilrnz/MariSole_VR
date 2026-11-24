using UnityEngine;

/// <summary>
/// Data-only configuration for a tool-sorting placement guide.
/// Trigger and snapping behavior are implemented by the activity system.
/// </summary>
[DisallowMultipleComponent]
public sealed class ToolSortingPlacement : MonoBehaviour
{
    [SerializeField] private string expectedToolId;
    [SerializeField] private string categoryId;
    [SerializeField] private string categoryLabel;

    public string ExpectedToolId => expectedToolId;
    public string CategoryId => categoryId;
    public string CategoryLabel => categoryLabel;

    public void SetData(string toolId, string category, string label)
    {
        expectedToolId = toolId;
        categoryId = category;
        categoryLabel = label;
    }
}
