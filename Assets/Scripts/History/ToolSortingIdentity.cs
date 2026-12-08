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
    [SerializeField, Tooltip("Vertical correction in world metres for this tool's snapped pose.")]
    private float snapHeightOffset;
    [SerializeField, Tooltip("World X and Z corrections in metres for this tool's snapped pose.")]
    private Vector2 snapHorizontalOffset;
    [SerializeField, Tooltip("Use the authored position and rotation relative to this tool's parent.")]
    private bool useLocalSnapPose;
    [SerializeField] private Vector3 localSnapPosition;
    [SerializeField] private Vector3 localSnapEulerAngles;

    public string ToolId => toolId;
    public string DisplayName => displayName;
    public string CategoryId => categoryId;
    public bool Placed => placed;

    internal Pose GetSnapPose(Transform guide)
    {
        if (!useLocalSnapPose)
        {
            Vector3 offset = new(snapHorizontalOffset.x, snapHeightOffset, snapHorizontalOffset.y);
            return new Pose(guide.position + offset, guide.rotation);
        }

        Quaternion localRotation = Quaternion.Euler(localSnapEulerAngles);
        Transform parent = transform.parent;
        return parent != null
            ? new Pose(parent.TransformPoint(localSnapPosition), parent.rotation * localRotation)
            : new Pose(localSnapPosition, localRotation);
    }

    public void SetData(string id, string name, string category)
    {
        toolId = id;
        displayName = name;
        categoryId = category;
    }

    public void SetPlaced(bool value) => placed = value;
}
