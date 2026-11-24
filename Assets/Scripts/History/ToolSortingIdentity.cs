using UnityEngine;

/// <summary>
/// Stable identity and category data for one tool in the History Module
/// tool-sorting activity. Placement and activity logic are handled elsewhere.
/// </summary>
[DisallowMultipleComponent]
public sealed class ToolSortingIdentity : MonoBehaviour
{
    [SerializeField] private string toolId;
    [SerializeField] private string displayName;
    [SerializeField] private string categoryId;
    [SerializeField] private bool placed;

    public string ToolId => toolId;
    public string DisplayName => displayName;
    public string CategoryId => categoryId;
    public bool Placed => placed;

    public void SetData(string id, string name, string category)
    {
        toolId = id;
        displayName = name;
        categoryId = category;
    }

    public void SetPlaced(bool value) => placed = value;
}
