using UnityEngine;
using UnityEngine.UI;

/// <summary>Clones display content without copying XR raycaster lifecycle state.</summary>
public static class WorkshopPanelCloneUtility
{
    public static GameObject CloneDisplay(GameObject template, Transform parent, string panelName)
    {
        GameObject panel = new(panelName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        panel.SetActive(false);
        panel.transform.SetParent(parent, false);
        RectTransform source = template.GetComponent<RectTransform>();
        RectTransform target = panel.GetComponent<RectTransform>();
        target.anchorMin = source.anchorMin;
        target.anchorMax = source.anchorMax;
        target.pivot = source.pivot;
        target.sizeDelta = source.sizeDelta;
        target.localScale = parent != null ? source.localScale : source.lossyScale;
        Canvas sourceCanvas = template.GetComponent<Canvas>();
        Canvas canvas = panel.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        if (sourceCanvas != null)
        {
            canvas.sortingOrder = sourceCanvas.sortingOrder;
            canvas.additionalShaderChannels = sourceCanvas.additionalShaderChannels;
        }
        foreach (Transform child in template.transform)
        {
            GameObject copy = Object.Instantiate(child.gameObject, panel.transform, false);
            copy.name = child.name;
        }
        WorkshopFlexiblePanel layout = panel.AddComponent<WorkshopFlexiblePanel>();
        layout.Configure(target.rect.width, false);
        return panel;
    }
}
