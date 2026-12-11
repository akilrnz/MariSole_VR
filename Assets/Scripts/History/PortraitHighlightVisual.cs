using UnityEngine;

/// <summary>
/// Pulsing gold outline that follows the item's box collider in world space.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitHighlightVisual : MonoBehaviour
{
    [SerializeField] private LineRenderer outline;
    [SerializeField] private BoxCollider sourceCollider;
    [SerializeField] private Color highlightColor = new(1f, 0.72f, 0.12f, 0.72f);
    [SerializeField, Min(0.1f)] private float pulseSpeed = 2.5f;
    [SerializeField, Min(0f)] private float pulseAmount = 0.35f;

    private bool visible;
    private static readonly Vector3[] CornerSigns =
    {
        new(-1, -1, -1), new(-1, 1, -1), new(1, 1, -1), new(1, -1, -1),
        new(-1, -1, 1), new(-1, 1, 1), new(1, 1, 1), new(1, -1, 1)
    };
    private static readonly int[] EdgePath = { 0, 1, 2, 3, 0, 4, 5, 1, 5, 6, 2, 6, 7, 3, 7, 4 };

    public Material SharedMaterial => (outline != null ? outline : GetComponent<LineRenderer>())?.sharedMaterial;

    public static PortraitHighlightVisual CreateFor(BoxCollider collider, Material material)
    {
        if (collider == null || material == null)
            return null;

        var root = new GameObject("ToolHighlight_Gold");
        root.SetActive(false);
        root.transform.SetParent(collider.transform, false);
        var line = root.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        var visual = root.AddComponent<PortraitHighlightVisual>();
        visual.outline = line;
        visual.sourceCollider = collider;
        return visual;
    }

    private void Awake()
    {
        outline ??= GetComponent<LineRenderer>();
        sourceCollider ??= GetComponentInParent<BoxCollider>();
        if (outline == null)
            return;

        outline.useWorldSpace = true;
        outline.positionCount = EdgePath.Length;
        outline.startWidth = outline.endWidth = 0.012f;
        outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        outline.receiveShadows = false;
    }

    private void LateUpdate()
    {
        if (!visible || outline == null)
            return;

        RefreshOutline();
        float pulse = 1f - pulseAmount * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f));
        ApplyColor(pulse);
    }

    public void SetVisible(bool value)
    {
        visible = value;
        if (gameObject.activeSelf != value)
            gameObject.SetActive(value);

        if (value)
        {
            RefreshOutline();
            ApplyColor(1f);
        }
        else
            ApplyColor(0f);
    }

    private void RefreshOutline()
    {
        if (outline == null || sourceCollider == null)
            return;

        Transform frame = sourceCollider.transform;
        Vector3 scale = frame.lossyScale;
        Vector3 padding = new(0.025f / Mathf.Max(0.001f, Mathf.Abs(scale.x)),
            0.025f / Mathf.Max(0.001f, Mathf.Abs(scale.y)),
            0.025f / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
        Vector3 extents = sourceCollider.size * 0.5f + padding;
        for (int i = 0; i < EdgePath.Length; i++)
        {
            Vector3 offset = Vector3.Scale(extents, CornerSigns[EdgePath[i]]);
            outline.SetPosition(i, frame.TransformPoint(sourceCollider.center + offset));
        }
    }

    private void ApplyColor(float multiplier)
    {
        if (outline == null)
            return;

        Color color = highlightColor;
        color.a *= multiplier;
        outline.startColor = color;
        outline.endColor = color;
    }
}
