using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MariSoleUITheme : MonoBehaviour
{
    private static readonly Color Wood = new(0.105f, 0.058f, 0.032f, 0.96f);
    private static readonly Color RaisedWood = new(0.19f, 0.105f, 0.055f, 0.98f);
    private static readonly Color HoverWood = new(0.31f, 0.18f, 0.075f, 1f);
    private static readonly Color Cream = new(0.96f, 0.90f, 0.76f, 1f);
    private static readonly Color StartButton = new(0.90f, 0.78f, 0.55f, 1f);
    private static readonly Color StartButtonHover = new(0.98f, 0.88f, 0.66f, 1f);
    private static readonly Color Gold = new(0.78f, 0.58f, 0.27f, 1f);
    private static readonly Color SoftGold = new(0.78f, 0.58f, 0.27f, 0.72f);
    private const float RescanInterval = 0.75f;

    private float nextScanTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<MariSoleUITheme>() != null) return;
        GameObject host = new("MariSole Universal UI Theme");
        DontDestroyOnLoad(host);
        host.AddComponent<MariSoleUITheme>();
    }

    private void OnEnable()
    {
        nextScanTime = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextScanTime) return;
        nextScanTime = Time.unscaledTime + RescanInterval;
        foreach (TMP_Text label in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            MariSoleTypography.Apply(label);
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (canvas != null && IsMariSoleCanvas(canvas)) Apply(canvas);
        }
    }

    public static void Apply(Canvas canvas)
    {
        if (canvas == null) return;
        MariSoleTypography.Apply(canvas);
        // This board is curated directly in the scene. Do not replace its
        // colors, card surfaces, or text styling at runtime.
        if (canvas.GetComponent<ShoeSelectionPanel>() != null || canvas.GetComponent<WorkshopSettingsCanvas>() != null) return;
        // Flexible workshop cards own their surface and readable text colors.
        if (canvas.GetComponent<WorkshopFlexiblePanel>() != null) return;
        bool isStartMenu = IsStartMenuCanvas(canvas);
        foreach (Image image in canvas.GetComponentsInChildren<Image>(true))
        {
            if (image == null || image.GetComponent<MariSoleThemedElement>() != null) continue;
            string elementName = image.name;
            if (IsProtectedArtwork(elementName)) continue;

            if (IsMariSoleSkinSprite(image.sprite))
            {
                image.color = Color.white;
                image.gameObject.AddComponent<MariSoleThemedElement>();
                continue;
            }

            if (IsInteractive(image.gameObject))
            {
                Color normalButton = isStartMenu ? StartButton : RaisedWood;
                Color hoverButton = isStartMenu ? StartButtonHover : HoverWood;
                Color normalLabel = isStartMenu ? Wood : Cream;
                Color hoverLabel = isStartMenu ? Wood : Gold;
                image.color = normalButton;
                AddOutline(image.gameObject, Gold, new Vector2(2f, -2f));
                MenuButtonHover hover = image.GetComponent<MenuButtonHover>();
                if (hover != null) hover.SetThemeColors(normalButton, hoverButton, normalLabel, hoverLabel);
                image.gameObject.AddComponent<MariSoleThemedElement>();
            }
            else if (IsPanelSurface(elementName, image.rectTransform, canvas.transform as RectTransform))
            {
                image.color = Wood;
                AddOutline(image.gameObject, SoftGold, new Vector2(2f, -2f));
                image.gameObject.AddComponent<MariSoleThemedElement>();
            }
        }

        foreach (TMP_Text text in canvas.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text == null || text.GetComponent<MariSoleThemedElement>() != null) continue;
            bool heading = ContainsAny(text.name, "title", "header", "module");
            bool startButtonLabel = isStartMenu && IsInsideInteractive(text.transform, canvas.transform);
            bool onParchment = IsInsidePanelSkin(text.transform, canvas.transform);
            text.color = startButtonLabel ? Wood : onParchment ? Wood : heading ? Gold : Cream;
            if (heading) text.fontStyle |= FontStyles.Bold;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            text.gameObject.AddComponent<MariSoleThemedElement>();
        }
    }

    private static bool IsMariSoleCanvas(Canvas canvas)
    {
        if (canvas.GetComponentInChildren<StartMenuController>(true) != null ||
            canvas.GetComponentInChildren<ShoeSelectionPanel>(true) != null ||
            canvas.GetComponentInChildren<TracingAssessmentPanel>(true) != null ||
            canvas.GetComponentInChildren<CuttingAssessmentPanel>(true) != null)
            return true;

        return ContainsAny(canvas.name,
            "marisole", "menu", "tutorial", "objective", "selection",
            "assessment", "guidance", "assistant", "confirmation", "workshop", "quiz");
    }

    private static bool IsStartMenuCanvas(Canvas canvas)
    {
        if (canvas.GetComponentInChildren<StartMenuController>(true) != null ||
            canvas.GetComponentInParent<StartMenuController>(true) != null)
            return true;

        StartMenuController controller = FindFirstObjectByType<StartMenuController>(FindObjectsInactive.Include);
        return controller != null && controller.gameObject.scene == canvas.gameObject.scene;
    }

    private static bool IsInsideInteractive(Transform item, Transform canvasRoot)
    {
        for (Transform current = item.parent; current != null && current != canvasRoot; current = current.parent)
            if (IsInteractive(current.gameObject)) return true;
        return false;
    }

    private static bool IsInsidePanelSkin(Transform item, Transform canvasRoot)
    {
        for (Transform current = item.parent; current != null; current = current.parent)
        {
            Image image = current.GetComponent<Image>();
            if (image != null && image.sprite != null &&
                image.sprite.name.StartsWith("MariSole_PanelFrame", StringComparison.OrdinalIgnoreCase))
                return true;
            if (current == canvasRoot) break;
        }
        return false;
    }

    private static bool IsMariSoleSkinSprite(Sprite sprite)
    {
        return sprite != null && sprite.name.StartsWith("MariSole_", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInteractive(GameObject target)
    {
        if (target.GetComponent<Button>() != null || target.GetComponent<Selectable>() != null) return true;
        foreach (Component component in target.GetComponents<Component>())
        {
            if (component != null && component.GetType().Name.Contains("Interactable", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return target.name.Contains("Button", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPanelSurface(string elementName, RectTransform element, RectTransform canvas)
    {
        if (ContainsAny(elementName, "panel", "background", "container", "window", "card")) return true;
        if (element == null || canvas == null) return false;
        float canvasArea = Mathf.Abs(canvas.rect.width * canvas.rect.height);
        float elementArea = Mathf.Abs(element.rect.width * element.rect.height);
        return canvasArea > 1f && elementArea / canvasArea >= 0.42f;
    }

    private static bool IsProtectedArtwork(string elementName)
    {
        return ContainsAny(elementName,
            "picture", "preview", "thumbnail", "photo", "sprite", "logo",
            "icon", "checkmark", "fill", "progress", "controller", "shoe");
    }

    private static void AddOutline(GameObject target, Color color, Vector2 distance)
    {
        Outline outline = target.GetComponent<Outline>() ?? target.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = distance;
        outline.useGraphicAlpha = true;
    }

    private static bool ContainsAny(string value, params string[] tokens)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (string token in tokens)
            if (value.Contains(token, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

[DisallowMultipleComponent]
public sealed class MariSoleThemedElement : MonoBehaviour
{
}
