using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>Shared, scene-authored world-space settings layout for Tutorial and Workshop.</summary>
public static class MariSoleSettingsLayout
{
    public static readonly Color Background = new(0.15f, 0.075f, 0.04f, 1f);
    public static readonly Color ButtonColor = new(0.29f, 0.16f, 0.10f, 1f);
    public static readonly Color Ink = new(1f, 0.95f, 0.84f, 1f);
    public static readonly Color Accent = new(0.88f, 0.70f, 0.43f, 1f);
    private static readonly Color Muted = new(0.79f, 0.72f, 0.62f, 1f);

    public static WorkshopSettingsCanvas CreateCanvas(Transform parent = null)
    {
        var canvas = new GameObject("MariSole Settings Canvas", typeof(RectTransform), typeof(Canvas),
            typeof(TrackedDeviceGraphicRaycaster), typeof(WorkshopSettingsCanvas));
        if (parent != null) canvas.transform.SetParent(parent, false);
        var view = canvas.GetComponent<WorkshopSettingsCanvas>();
        Build(view);
        return view;
    }

    public static void Build(WorkshopSettingsCanvas view)
    {
        // Replace only the old/new generated UI surface; preserve authored station poses and floor references.
        for (int i = view.transform.childCount - 1; i >= 0; i--)
        {
            var child = view.transform.GetChild(i);
            if (child.name != "Leather Panel" && child.name != "Settings Surface") continue;
            child.gameObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(child.gameObject);
            else Object.DestroyImmediate(child.gameObject);
        }
        view.name = "MariSole Settings Canvas";
        var root = (RectTransform)view.transform;
        root.sizeDelta = new Vector2(1200, 800);
        root.localScale = Vector3.one * 0.00125f;
        var canvas = view.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 200;
        if (view.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
            view.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();

        var surface = ImageAt(root, "Settings Surface", Vector2.zero, root.sizeDelta, Background, true).rectTransform;
        ImageAt(surface, "Gold accent", new Vector2(-524, 350), new Vector2(64, 5), Accent, false);
        TextAt(surface, "Brand", "MARISOLE  /  VR", 25, new Vector2(-247, 350), new Vector2(450, 40), Muted);
        TextAt(surface, "Title", "Settings", 43, new Vector2(-100, 295), new Vector2(910, 65), Ink);
        view.status = TextAt(surface, "Status", view.gameObject.scene.name == "Tutorial Module" ? "TUTORIAL  /  PAUSED" : "WORKSHOP  /  PAUSED",
            22, new Vector2(404, 349), new Vector2(305, 42), Accent, TextAlignmentOptions.MidlineRight);
        ImageAt(surface, "Header divider", new Vector2(0, 250), new Vector2(1112, 2), ButtonColor, false);
        ImageAt(surface, "Category divider", new Vector2(-286, -10), new Vector2(2, 480), ButtonColor, false);
        ImageAt(surface, "Footer divider", new Vector2(0, -285), new Vector2(1112, 2), ButtonColor, false);

        string[] names = { "Audio", "Control Guide", "Credits", "Help" };
        view.categoryButtons = new Button[4];
        for (int i = 0; i < 4; i++)
            view.categoryButtons[i] = MakeButton(surface, names[i], new Vector2(-438, 190 - i * 94), new Vector2(236, 72));
        TextAt(surface, "Sidebar hint", "YOUR PREFERENCES\nSaved automatically", 21,
            new Vector2(-436, -216), new Vector2(238, 65), Muted);
        view.home = RectAt(surface, "Category content", new Vector2(145, -15), new Vector2(790, 500));
        view.categoryPages = new RectTransform[4];
        for (int i = 0; i < 4; i++)
            view.categoryPages[i] = RectAt(view.home, names[i] + " Page", Vector2.zero, view.home.sizeDelta);
        BuildAudio(view);
        BuildGuide(view);
        var credits = view.categoryPages[2];
        PageHeading(credits, "Credits", "The people and resources behind MariSole.");
        view.creditsBody = TextAt(credits, "Credits body", view.credits, 24,
            new Vector2(0, -48), new Vector2(748, 360), Ink, TextAlignmentOptions.TopLeft);
        var help = view.categoryPages[3];
        PageHeading(help, "Help", "A little guidance, whenever you need it.");
        view.helpBody = TextAt(help, "Help body", "Follow the instructions at your current station. Open Control Guide to review the VR controls.",
            27, new Vector2(0, 45), new Vector2(748, 210), Ink, TextAlignmentOptions.TopLeft);
        view.resetHeightButton = MakeButton(help, "Reset View", new Vector2(-191, -105), new Vector2(366, 64));
        view.returnButton = MakeButton(help, "Return to Station", new Vector2(191, -105), new Vector2(366, 64));
        view.scoringButton = MakeButton(help, "Scoring Mechanics", new Vector2(-191, -199), new Vector2(366, 64));
        view.restartButton = MakeButton(help, "Restart Workshop", new Vector2(191, -199), new Vector2(366, 64));

        view.detail = RectAt(surface, "Confirmation and information", view.home.anchoredPosition, view.home.sizeDelta);
        view.detailTitle = TextAt(view.detail, "Detail title", "Exit to Main Menu?", 39,
            new Vector2(0, 202), new Vector2(748, 65), Accent);
        view.detailBody = TextAt(view.detail, "Detail body", view.exitMessage, 29,
            new Vector2(0, -3), new Vector2(748, 300), Ink, TextAlignmentOptions.TopLeft);
        view.detailBody.enableAutoSizing = true;
        view.detailBody.fontSizeMin = 22f;
        view.detailBody.fontSizeMax = 29f;
        view.backButton = MakeButton(view.detail, "Cancel", new Vector2(-191, -199), new Vector2(366, 64));
        view.confirmButton = MakeButton(view.detail, "Confirm", new Vector2(191, -199), new Vector2(366, 64), true);
        view.detail.gameObject.SetActive(false);

        view.resumeButton = MakeButton(surface, "Resume", new Vector2(-345, -338), new Vector2(422, 70), true);
        view.exitButton = MakeButton(surface, "Exit to Main Menu", new Vector2(300, -338), new Vector2(512, 70));
        TextAt(surface, "Close shortcut", "Y / Esc to resume    •    Point and press Trigger to select", 20,
            new Vector2(0, -387), new Vector2(1112, 25), Muted, TextAlignmentOptions.Center);
        view.layoutVersion = WorkshopSettingsCanvas.CurrentLayoutVersion;
        PreviewCategory(view, 0);
    }

    public static void ConfigureModule(WorkshopSettingsCanvas view, bool tutorial)
    {
        view.returnButton.gameObject.SetActive(!tutorial);
        view.scoringButton.gameObject.SetActive(!tutorial);
        view.restartButton.GetComponentInChildren<TMP_Text>(true).text = tutorial ? "Restart Tutorial" : "Restart Workshop";
        view.helpBody.text = tutorial
            ? "Follow the markers and instructions. Use Grip to pick up two tools.\n\nPut down tools before opening Settings. Select Resume to continue."
            : "Follow the wrist and station instructions.\n\nSettings pauses your timer. Put down tools before opening Settings.";
        if (tutorial)
        {
            ((RectTransform)view.resetHeightButton.transform).anchoredPosition = new Vector2(-191, -155);
            ((RectTransform)view.restartButton.transform).anchoredPosition = new Vector2(191, -155);
        }
    }

    public static void PreviewCategory(WorkshopSettingsCanvas view, int selected)
    {
        view.detail.gameObject.SetActive(false);
        for (int i = 0; i < 4; i++)
        {
            view.categoryPages[i].gameObject.SetActive(i == selected);
            view.categoryButtons[i].GetComponent<Image>().color = i == selected ? Accent : ButtonColor;
            view.categoryButtons[i].GetComponentInChildren<TMP_Text>(true).color = i == selected ? Background : Ink;
        }
    }

    private static void BuildAudio(WorkshopSettingsCanvas view)
    {
        var page = view.categoryPages[0];
        PageHeading(page, "Audio", "Changes apply to Tutorial and Workshop.");
        view.masterSlider = AudioRow(page, "Master Volume", 92, out view.masterLabel);
        view.musicSlider = AudioRow(page, "Background Music", -8, out view.musicLabel);
        view.effectsSlider = AudioRow(page, "Sound Effects", -108, out view.effectsLabel);
        view.voiceSlider = AudioRow(page, "Instruction Voice", -208, out view.voiceLabel);
    }

    private static void BuildGuide(WorkshopSettingsCanvas view)
    {
        var page = view.categoryPages[1];
        view.guideTitle = TextAt(page, "Guide title", "Move", 39,
            new Vector2(0, 210), new Vector2(748, 62), Accent);
        view.guideBody = TextAt(page, "Guide instructions",
            "<b>LEFT THUMBSTICK</b>\n\nUse the left thumbstick to move.",
            29, new Vector2(-231, 0), new Vector2(282, 330), Ink, TextAlignmentOptions.MidlineLeft);
        var graphic = RectAt(page, "Tutorial Controller Picture", new Vector2(150, 0), new Vector2(440, 370)).gameObject.AddComponent<RawImage>();
        graphic.texture = view.controllerPictures != null && view.controllerPictures.Length > 0 ? view.controllerPictures[0] : null;
        graphic.uvRect = new Rect(0.14f, 0.16f, 0.728f, 0.675f);
        graphic.raycastTarget = false;
        view.guideImage = graphic;
        view.previousGuideButton = MakeButton(page, "Previous", new Vector2(-260, -214), new Vector2(228, 62));
        view.nextGuideButton = MakeButton(page, "Next", new Vector2(260, -214), new Vector2(228, 62));
        view.guideCounter = TextAt(page, "Guide counter", "1 / 4", 27,
            new Vector2(0, -214), new Vector2(150, 62), Muted, TextAlignmentOptions.Center);
    }

    private static void PageHeading(RectTransform page, string title, string subtitle)
    {
        TextAt(page, "Page title", title, 39, new Vector2(0, 211), new Vector2(748, 62), Accent);
        TextAt(page, "Page subtitle", subtitle, 23, new Vector2(0, 159), new Vector2(748, 42), Muted);
    }

    private static Slider AudioRow(RectTransform parent, string title, float y, out TMP_Text label)
    {
        label = TextAt(parent, title + " label", title + "  100%", 29,
            new Vector2(0, y + 14), new Vector2(748, 40), Ink);
        var track = ImageAt(parent, title + " slider", new Vector2(0, y - 27), new Vector2(724, 46),
            new Color(ButtonColor.r, ButtonColor.g, ButtonColor.b, 0.35f), true);
        var slider = track.gameObject.AddComponent<Slider>();
        var fillArea = RectAt(track.rectTransform, "Fill area", Vector2.zero, new Vector2(684, 10));
        var fill = ImageAt(fillArea, "Fill", Vector2.zero, Vector2.zero, Accent, false);
        var handleArea = RectAt(track.rectTransform, "Handle area", Vector2.zero, new Vector2(684, 46));
        var handle = ImageAt(handleArea, "Handle", Vector2.zero, new Vector2(28, 0), Ink, true);
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;
        var navigation = slider.navigation;
        navigation.mode = Navigation.Mode.None;
        slider.navigation = navigation;
        return slider;
    }

    private static Button MakeButton(RectTransform parent, string label, Vector2 position, Vector2 size, bool primary = false)
    {
        var image = ImageAt(parent, label, position, size, primary ? Accent : ButtonColor, true);
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color(1.15f, 1.12f, 1.06f, 1f);
        colors.pressedColor = new Color(0.72f, 0.65f, 0.53f, 1f);
        colors.selectedColor = Color.white;
        button.colors = colors;
        var navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;
        TextAt(image.rectTransform, "Label", label, 28, Vector2.zero, size - new Vector2(24, 8),
            primary ? Background : Ink, TextAlignmentOptions.Center);
        return button;
    }

    private static RectTransform RectAt(RectTransform parent, string name, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image ImageAt(RectTransform parent, string name, Vector2 position, Vector2 size, Color color, bool hit)
    {
        var image = RectAt(parent, name, position, size).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = hit;
        return image;
    }

    private static TMP_Text TextAt(RectTransform parent, string name, string value, float size, Vector2 position,
        Vector2 bounds, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
    {
        var label = RectAt(parent, name, position, bounds).gameObject.AddComponent<TextMeshProUGUI>();
        var view = parent.GetComponentInParent<WorkshopSettingsCanvas>(true);
        if (view != null && view.uiFont != null) label.font = view.uiFont;
        label.text = MariSolePanelCopy.Clean(value);
        label.fontSize = size;
        label.enableAutoSizing = false;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        MariSoleTypography.Apply(label);
        return label;
    }
}
