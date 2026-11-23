using UnityEngine;

/// <summary>
/// Pulsing gold outline used to identify the currently requested portrait.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitHighlightVisual : MonoBehaviour
{
    [SerializeField] private LineRenderer outline;
    [SerializeField] private BoxCollider sourceCollider;
    [SerializeField, Min(0f)] private float padding = 0.08f;
    [SerializeField] private Color highlightColor = new(1f, 0.72f, 0.12f, 0.72f);
    [SerializeField, Min(0.1f)] private float pulseSpeed = 2.5f;
    [SerializeField, Min(0f)] private float pulseAmount = 0.35f;

    private bool visible;

    private void Awake()
    {
        outline ??= GetComponent<LineRenderer>();
        sourceCollider ??= GetComponentInParent<BoxCollider>();
        RefreshOutline();
        ApplyColor(0f);
        gameObject.SetActive(false);
    }

    private void OnValidate()
    {
        outline ??= GetComponent<LineRenderer>();
        sourceCollider ??= GetComponentInParent<BoxCollider>();
        RefreshOutline();
    }

    private void Update()
    {
        if (!visible || outline == null)
            return;

        float pulse = 1f - pulseAmount * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f));
        ApplyColor(pulse);
    }

    public void SetVisible(bool value)
    {
        visible = value;
        if (gameObject.activeSelf != value)
            gameObject.SetActive(value);

        if (!value)
            ApplyColor(0f);
    }

    private void RefreshOutline()
    {
        if (outline == null || sourceCollider == null)
            return;

        Vector3 center = sourceCollider.center;
        Vector3 size = sourceCollider.size;
        float halfWidth = size.x * 0.5f + padding;
        float halfHeight = size.y * 0.5f + padding;
        float z = center.z + size.z * 0.5f + 0.03f;

        outline.useWorldSpace = false;
        outline.positionCount = 5;
        outline.SetPosition(0, new Vector3(center.x - halfWidth, center.y - halfHeight, z));
        outline.SetPosition(1, new Vector3(center.x - halfWidth, center.y + halfHeight, z));
        outline.SetPosition(2, new Vector3(center.x + halfWidth, center.y + halfHeight, z));
        outline.SetPosition(3, new Vector3(center.x + halfWidth, center.y - halfHeight, z));
        outline.SetPosition(4, new Vector3(center.x - halfWidth, center.y - halfHeight, z));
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
