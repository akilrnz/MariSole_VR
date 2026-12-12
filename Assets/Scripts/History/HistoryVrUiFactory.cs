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

    public static void PositionFloatingCanvas(Canvas canvas, Camera camera, float distance,
        float verticalOffset, HistoryMarisoleWelcomeHost marisole)
    {
        Transform eye = camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.Cross(eye.right, Vector3.up);
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 center = eye.position + forward * distance + Vector3.up * verticalOffset;

        if (marisole != null && marisole.TryGetVisualBounds(out Bounds bounds))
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
                    center += right * side * Mathf.Clamp(marginX + side * x, 0f, 1.0f);
                }
            }
        }

        Vector3 facing = Vector3.ProjectOnPlane(center - eye.position, Vector3.up);
        canvas.transform.SetPositionAndRotation(center, Quaternion.LookRotation(facing, Vector3.up));
    }

    internal static void PositionTriviaChoices(RectTransform choices, RectTransform caption, Camera camera, Bounds npcBounds)
    {
        const float depth = 1.35f;
        const float gap = 0.025f;
        Rect view = Rect.MinMaxRect(0.04f, 0.05f, 0.96f, 0.95f);
        Vector3 center = camera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, depth));
        Vector2 viewSize = new(
            2f * Vector3.Distance(center, camera.ViewportToWorldPoint(new Vector3(1f, 0.5f, depth))),
            2f * Vector3.Distance(center, camera.ViewportToWorldPoint(new Vector3(0.5f, 1f, depth))));
        Vector2 choicesSize = GetViewportSize(choices, viewSize);
        Vector2 captionSize = GetViewportSize(caption, viewSize);

        Rect region = view;
        bool sideBySide = false;
        float scale = 0f;
        Rect npc = ProjectBounds(camera, npcBounds);
        if (view.Overlaps(npc))
        {
            Consider(Rect.MinMaxRect(npc.xMax + gap, view.yMin, view.xMax, view.yMax), false);
            Consider(Rect.MinMaxRect(view.xMin, view.yMin, npc.xMin - gap, view.yMax), false);
            Consider(Rect.MinMaxRect(view.xMin, view.yMin, view.xMax, npc.yMin - gap), true);
            Consider(Rect.MinMaxRect(view.xMin, npc.yMax + gap, view.xMax, view.yMax), true);
        }
        if (scale <= 0f)
            Consider(view, false);

        Vector2 choicesCenter = region.center;
        Vector2 captionCenter = region.center;
        if (sideBySide)
        {
            choicesCenter.x -= (captionSize.x * scale + gap) * 0.5f;
            captionCenter.x += (choicesSize.x * scale + gap) * 0.5f;
        }
        else
        {
            choicesCenter.y -= (captionSize.y * scale + gap) * 0.5f;
            captionCenter.y += (choicesSize.y * scale + gap) * 0.5f;
        }

        Place(choices, choicesCenter);
        Place(caption, captionCenter);

        void Consider(Rect candidate, bool row)
        {
            float width = row ? choicesSize.x + captionSize.x : Mathf.Max(choicesSize.x, captionSize.x);
            float height = row ? Mathf.Max(choicesSize.y, captionSize.y) : choicesSize.y + captionSize.y;
            float candidateScale = Mathf.Min(1f, Mathf.Min(
                (candidate.width - (row ? gap : 0f)) / width,
                (candidate.height - (row ? 0f : gap)) / height));
            if (candidateScale <= scale)
                return;

            scale = candidateScale;
            region = candidate;
            sideBySide = row;
        }

        void Place(RectTransform rect, Vector2 point)
        {
            rect.localScale *= scale;
            Vector3 position = camera.ViewportToWorldPoint(new Vector3(point.x, point.y, depth));
            rect.SetPositionAndRotation(position, camera.transform.rotation);
            rect.position += position - rect.TransformPoint(rect.rect.center);
        }
    }

    private static Vector2 GetViewportSize(RectTransform rect, Vector2 viewSize)
    {
        Vector3 scale = rect.lossyScale;
        return new Vector2(rect.rect.width * Mathf.Abs(scale.x) / viewSize.x,
            rect.rect.height * Mathf.Abs(scale.y) / viewSize.y);
    }

    private static Rect ProjectBounds(Camera camera, Bounds bounds)
    {
        if (bounds.size == Vector3.zero)
            return default;

        Vector2 min = Vector2.one * float.PositiveInfinity;
        Vector2 max = Vector2.one * float.NegativeInfinity;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
            Vector3 projected = camera.WorldToViewportPoint(point);
            if (projected.z <= 0f)
                continue;

            min = Vector2.Min(min, projected);
            max = Vector2.Max(max, projected);
        }

        return float.IsInfinity(min.x) ? default : Rect.MinMaxRect(min.x, min.y, max.x, max.y);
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
