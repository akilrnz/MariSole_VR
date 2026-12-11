using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

internal static class HistoryVrUiFactory
{
    private static readonly Color PanelColor = new(0.12f, 0.065f, 0.035f, 0.92f);
    private static readonly Color ButtonColor = new(0.32f, 0.16f, 0.07f, 0.98f);
    private static readonly Color HighlightColor = new(0.48f, 0.27f, 0.10f, 1f);
    private static readonly Color Gold = new(1f, 0.76f, 0.18f, 1f);

    public static float PositionFloatingCanvas(Canvas canvas, Camera camera, float distance,
        float verticalOffset, HistoryMarisoleWelcomeHost marisole, float? fixedSideOffset = null)
    {
        Transform eye = camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.Cross(eye.right, Vector3.up);
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 center = eye.position + forward * distance + Vector3.up * verticalOffset;
        float sideOffset = fixedSideOffset.GetValueOrDefault();

        if (!fixedSideOffset.HasValue && marisole != null && marisole.TryGetVisualBounds(out Bounds bounds))
        {
            Vector3 relative = bounds.center - eye.position;
            float depth = Vector3.Dot(relative, forward);
            if (depth > 0.2f)
            {
                var rect = (RectTransform)canvas.transform;
                float halfWidth = rect.rect.width * Mathf.Abs(rect.lossyScale.x) * 0.5f;
                float halfHeight = rect.rect.height * Mathf.Abs(rect.lossyScale.y) * 0.5f;
                float projectionScale = distance / depth;
                float x = Vector3.Dot(relative, right) * projectionScale;
                float y = relative.y * projectionScale - verticalOffset;
                float marginX = halfWidth + bounds.extents.magnitude * projectionScale + 0.10f;
                float marginY = halfHeight + bounds.extents.y * projectionScale + 0.05f;
                if (Mathf.Abs(x) < marginX && Mathf.Abs(y) < marginY)
                {
                    float side = x < -0.12f ? 1f : -1f;
                    sideOffset = side * Mathf.Clamp(marginX + side * x, 0f, 1.0f);
                }
            }
        }

        center += right * sideOffset;
        Vector3 facing = Vector3.ProjectOnPlane(center - eye.position, Vector3.up);
        canvas.transform.SetPositionAndRotation(center, Quaternion.LookRotation(facing, Vector3.up));
        return sideOffset;
    }

    public static void EnsureXrEventSystem()
    {
        EventSystem eventSystem = Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (eventSystem == null)
        {
            GameObject root = new("XR UI EventSystem", typeof(EventSystem));
            eventSystem = root.GetComponent<EventSystem>();
        }

        XRUIInputModule xrInputModule = eventSystem.GetComponent<XRUIInputModule>();
        if (xrInputModule == null)
            xrInputModule = eventSystem.gameObject.AddComponent<XRUIInputModule>();

        // History UI is world-space/wrist-mounted and must receive XR pointer events.
        xrInputModule.enableXRInput = true;
    }

    public static Canvas CreateWorldCanvas(string name, Vector2 size, float scale, int sortingOrder)
    {
        GameObject root = new(
            name,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(TrackedDeviceGraphicRaycaster));
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        root.transform.localScale = Vector3.one * scale;

        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;
        root.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 12f;
        return canvas;
    }

    public static Image CreatePanel(Transform parent, string name, Vector2 size)
    {
        GameObject panelObject = new(name, typeof(RectTransform), typeof(Image));
        panelObject.transform.SetParent(parent, false);
        RectTransform rect = panelObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        Image surface = panelObject.GetComponent<Image>();
        surface.color = PanelColor;
        surface.raycastTarget = false;

        GameObject backgroundObject = new("Panel Background", typeof(RectTransform), typeof(Image));
        backgroundObject.transform.SetParent(panelObject.transform, false);
        RectTransform backgroundRect = backgroundObject.GetComponent<RectTransform>();
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;
        backgroundObject.GetComponent<Image>().raycastTarget = false;
        backgroundObject.transform.SetAsFirstSibling();

        WorkshopFlexiblePanel flexiblePanel = panelObject.AddComponent<WorkshopFlexiblePanel>();
        flexiblePanel.Configure(size.x, false);
        return surface;
    }

    public static TMP_Text CreateText(
        Transform parent,
        string name,
        string value,
        float fontSize,
        Vector2 position,
        Vector2 size)
    {
        GameObject textObject = new(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.text = value;
        text.fontSize = fontSize;
        text.color = Gold;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = true;
        text.raycastTarget = false;
        return text;
    }

    public static Button CreateButton(
        Transform parent,
        string name,
        string label,
        Vector2 position,
        Vector2 size,
        UnityAction action)
    {
        GameObject buttonObject = new(name, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image image = buttonObject.GetComponent<Image>();
        image.color = ButtonColor;
        image.raycastTarget = true;

        Button button = buttonObject.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = ButtonColor;
        colors.highlightedColor = HighlightColor;
        colors.selectedColor = HighlightColor;
        button.colors = colors;
        button.targetGraphic = image;
        if (action != null)
            button.onClick.AddListener(action);

        TMP_Text text = CreateText(buttonObject.transform, "Label", label, 27f, Vector2.zero, size - new Vector2(30f, 14f));
        text.fontStyle = FontStyles.Bold;
        return button;
    }
}
