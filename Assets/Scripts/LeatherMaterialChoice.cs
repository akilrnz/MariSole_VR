using UnityEngine;

[DisallowMultipleComponent]
public sealed class LeatherMaterialChoice : MonoBehaviour
{
    [SerializeField] private string choiceId;
    [SerializeField] private string displayName;
    [SerializeField] private Material leatherMaterial;

    private Renderer[] choiceRenderers;
    private MaterialPropertyBlock highlightProperties;

    public string ChoiceId => string.IsNullOrWhiteSpace(choiceId)
        ? gameObject.name
        : choiceId;

    public Material LeatherMaterial
    {
        get
        {
            if (leatherMaterial != null)
                return leatherMaterial;
            Renderer renderer = GetComponentInChildren<Renderer>(true);
            return renderer != null ? renderer.sharedMaterial : null;
        }
    }

    public string DisplayName => string.IsNullOrWhiteSpace(displayName)
        ? ChoiceId.Replace("Leather", " Leather")
        : displayName;

    public void Configure(string id, string label, Material material)
    {
        choiceId = id;
        displayName = label;
        leatherMaterial = material;
    }

    public void SetHighlighted(bool highlighted)
    {
        choiceRenderers ??= GetComponentsInChildren<Renderer>(true);
        highlightProperties ??= new MaterialPropertyBlock();
        foreach (Renderer renderer in choiceRenderers)
        {
            if (renderer == null)
                continue;
            if (!highlighted)
            {
                renderer.SetPropertyBlock(null);
                continue;
            }

            highlightProperties.Clear();
            Material source = renderer.sharedMaterial;
            Color baseColor = Color.white;
            if (source != null && source.HasProperty("_BaseColor"))
                baseColor = source.GetColor("_BaseColor");
            else if (source != null && source.HasProperty("_Color"))
                baseColor = source.GetColor("_Color");

            Color bright = Color.Lerp(baseColor, Color.white, 0.42f);
            highlightProperties.SetColor("_BaseColor", bright);
            highlightProperties.SetColor("_Color", bright);
            highlightProperties.SetColor("_EmissionColor", Color.white * 0.65f);
            renderer.SetPropertyBlock(highlightProperties);
        }
    }
}
