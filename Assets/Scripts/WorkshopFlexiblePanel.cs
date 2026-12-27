using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Content-sized workshop cards. Layout is measured at the readable authored font size.</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
public sealed class WorkshopFlexiblePanel : MonoBehaviour
{
    [SerializeField, Min(280f)] private float panelWidth = 560f;
    [SerializeField, Min(12f)] private float padding = 28f;
    [SerializeField, Min(4f)] private float spacing = 14f;
    [SerializeField] private bool animateOnShow;
    [SerializeField, Range(0.1f, 0.6f)] private float revealDuration = 0.24f;

    private static readonly Color Brown = new(0.19f, 0.105f, 0.065f, 1f);
    private static readonly Color Cream = new(1f, 0.95f, 0.84f, 1f);
    private static readonly Color Gold = new(0.88f, 0.70f, 0.43f, 1f);
    private RectTransform panel;
    private CanvasGroup group;
    private Vector3 restingScale;
    private float revealStarted;
    private float nextCheck;
    private int previousHash;
    private bool revealing;
    private bool hasRestingScale;

    public void Configure(float width, bool animated = false)
    {
        panelWidth = Mathf.Max(280f, width);
        animateOnShow = animated;
        RefreshLayout();
    }

    private void OnEnable()
    {
        panel = (RectTransform)transform;
        if (!hasRestingScale)
        {
            panelWidth = Mathf.Max(280f, panel.rect.width);
            restingScale = transform.localScale;
            hasRestingScale = true;
        }
        RefreshLayout();
        if (Application.isPlaying && animateOnShow)
        {
            group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            revealStarted = Time.unscaledTime;
            revealing = true;
            transform.localScale = restingScale * 0.94f;
        }
    }

    private void OnDisable()
    {
        if (!hasRestingScale) return;
        transform.localScale = restingScale;
        if (group != null)
        {
            group.alpha = 1f;
            group.blocksRaycasts = true;
        }
        revealing = false;
    }

    private void OnValidate() { nextCheck = 0f; previousHash = int.MinValue; }

    private void Update()
    {
        if (revealing)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - revealStarted) / revealDuration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            group.alpha = eased;
            transform.localScale = restingScale * Mathf.Lerp(0.94f, 1f, eased);
            if (t >= 1f) { revealing = false; group.blocksRaycasts = true; }
        }
        if (Application.isPlaying && Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.12f;
        int hash = ComputeHash();
        if (hash != previousHash) RefreshLayout();
    }

    private int ComputeHash()
    {
        unchecked
        {
            int hash = panelWidth.GetHashCode() ^ padding.GetHashCode() ^ spacing.GetHashCode();
            foreach (TMP_Text text in GetComponentsInChildren<TMP_Text>(true))
            {
                hash = hash * 31 + (text.text ?? "").GetHashCode();
                hash = hash * 31 + text.fontSize.GetHashCode();
                hash = hash * 31 + (text.gameObject.activeInHierarchy ? 1 : 0);
            }
            foreach (Transform child in transform)
            {
                hash = hash * 31 + (child.gameObject.activeSelf ? 1 : 0);
                Image image = child.GetComponent<Image>();
                if (image != null) hash = hash * 31 + (image.sprite != null ? image.sprite.GetInstanceID() : 0);
            }
            return hash;
        }
    }

    [ContextMenu("Refresh Flexible Layout")]
    public void RefreshLayout()
    {
        panel = (RectTransform)transform;
        float width = panelWidth - padding * 2f;
        float y = padding + 5f;
        var buttons = new List<RectTransform>();
        foreach (Transform child in transform)
        {
            RectTransform rect = child as RectTransform;
            if (rect == null || child.name == "Panel Background" || child.name == "Simple Gold Accent") continue;
            if (!child.gameObject.activeSelf) continue;
            TMP_Text text = child.GetComponent<TMP_Text>();
            if (text != null)
            {
                if (string.IsNullOrWhiteSpace(text.text)) { Place(rect, padding, y, width, 0f); continue; }
                PrepareText(text);
                float height = Measure(text, width);
                Place(rect, padding, y, width, height);
                y += height + spacing;
            }
            else if (child.GetComponent<Button>() != null)
                buttons.Add(rect);
            else if (child.name.StartsWith("Checklist Step"))
            {
                TMP_Text label = child.GetComponentInChildren<TMP_Text>(true);
                if (label == null) continue;
                PrepareText(label);
                float height = Mathf.Max(44f, Measure(label, width - 58f) + 18f);
                Place(rect, padding, y, width, height);
                Image surface = child.GetComponent<Image>();
                if (surface != null) { surface.sprite = null; surface.color = new Color(1f, 0.90f, 0.70f, 0.055f); surface.raycastTarget = false; }
                Place(label.rectTransform, 46f, 9f, width - 58f, height - 18f);
                Transform state = child.Find("State");
                if (state != null)
                {
                    var image = state.GetComponent<Image>();
                    if (image != null) { image.sprite = null; image.raycastTarget = false; }
                    Place((RectTransform)state, 14f, (height - 18f) / 2f, 18f, 18f);
                }
                y += height + 8f;
            }
            else
            {
                Image image = child.GetComponent<Image>();
                if (image == null) continue;
                image.enabled = image.sprite != null;
                if (image.sprite == null) continue;
                image.preserveAspect = true;
                image.raycastTarget = false;
                // A dedicated row prevents step illustrations from covering the instructions.
                float height = Mathf.Min(180f, width * image.sprite.rect.height / Mathf.Max(1f, image.sprite.rect.width));
                Place(rect, padding, y, width, height);
                y += height + spacing;
            }
        }

        if (buttons.Count > 0)
        {
            float buttonWidth = (width - spacing * (buttons.Count - 1)) / buttons.Count;
            float height = 60f;
            foreach (RectTransform button in buttons)
                foreach (TMP_Text label in button.GetComponentsInChildren<TMP_Text>(true))
                { PrepareText(label); height = Mathf.Max(height, Measure(label, buttonWidth - 24f) + 24f); }
            for (int i = 0; i < buttons.Count; i++)
            {
                RectTransform button = buttons[i];
                Place(button, padding + i * (buttonWidth + spacing), y, buttonWidth, height);
                Image surface = button.GetComponent<Image>();
                if (surface != null) { surface.sprite = null; surface.color = new Color(0.34f, 0.20f, 0.12f, 1f); }
                ThinOutline(button.gameObject);
                foreach (TMP_Text label in button.GetComponentsInChildren<TMP_Text>(true))
                    Place(label.rectTransform, 12f, 12f, buttonWidth - 24f, height - 24f);
            }
            y += height + spacing;
        }

        float panelHeight = Mathf.Max(96f, y - spacing + padding);
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, panelWidth);
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, panelHeight);
        Transform background = transform.Find("Panel Background");
        if (background != null)
        {
            Image image = background.GetComponent<Image>();
            if (image != null) { image.sprite = null; image.color = Brown; image.raycastTarget = false; }
            var rect = (RectTransform)background;
            ResetLayoutTransform(rect);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            ThinOutline(background.gameObject);
            background.SetAsFirstSibling();
        }

        Transform accent = transform.Find("Simple Gold Accent");
        if (accent == null)
        {
            var obj = new GameObject("Simple Gold Accent", typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(transform, false);
            accent = obj.transform;
        }
        Image accentImage = accent.GetComponent<Image>();
        accentImage.color = Gold; accentImage.raycastTarget = false;
        Place((RectTransform)accent, padding, 12f, Mathf.Min(58f, width), 2f);
        previousHash = ComputeHash();
    }

    private static void PrepareText(TMP_Text text)
    {
        MariSoleTypography.Apply(text);
        text.enableAutoSizing = false;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        text.margin = Vector4.zero;
        text.raycastTarget = false;
        bool heading = text.name.Contains("Title");
        text.color = heading ? Gold : Cream;
        text.alignment = TextAlignmentOptions.TopLeft;
        if (heading) text.fontStyle |= FontStyles.Bold;
    }

    private static float Measure(TMP_Text text, float width)
    {
        return Mathf.Ceil(text.GetPreferredValues(text.text, Mathf.Max(1f, width), Mathf.Infinity).y) + 4f;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        ResetLayoutTransform(rect);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
    }

    // Child flips move top-left anchored content outside its card. The board
    // mount owns facing; layout elements share the canvas coordinate system.
    private static void ResetLayoutTransform(RectTransform rect)
    {
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        Vector3 position = rect.localPosition;
        position.z = 0f;
        rect.localPosition = position;
    }

    private static void ThinOutline(GameObject target)
    {
        Outline outline = target.GetComponent<Outline>();
        if (outline == null) outline = target.AddComponent<Outline>();
        outline.effectColor = new Color(0.88f, 0.70f, 0.43f, 0.35f);
        outline.effectDistance = new Vector2(0.7f, -0.7f);
    }
}
