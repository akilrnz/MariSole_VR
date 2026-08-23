using UnityEngine;

[DisallowMultipleComponent]
public sealed class MariSoleHighlight : MonoBehaviour
{
    [SerializeField] private GameObject indicator;
    [SerializeField] private Renderer[] targetRenderers;
    [SerializeField] private Color glowColor = new(1f, 0.52f, 0.08f, 1f);
    private MaterialPropertyBlock block;
    private bool highlighted;
    private Vector3 indicatorBase;

    public void Configure(GameObject indicatorObject)
    {
        indicator = indicatorObject;
        targetRenderers = GetComponentsInChildren<Renderer>(true);
        if (indicator != null) indicatorBase = indicator.transform.localPosition;
        SetHighlighted(false);
    }

    public void SetHighlighted(bool value)
    {
        block ??= new MaterialPropertyBlock();
        highlighted = value;
        if (indicator != null) indicator.SetActive(value);
        if (targetRenderers == null) return;
        foreach (Renderer targetRenderer in targetRenderers)
        {
            if (targetRenderer == null) continue;
            targetRenderer.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", value ? glowColor * 2.2f : Color.black);
            targetRenderer.SetPropertyBlock(block);
        }
    }

    private void Update()
    {
        if (highlighted && indicator != null)
            indicator.transform.localPosition = indicatorBase + Vector3.up * (Mathf.Sin(Time.time * 3f) * 0.08f);
    }
}
