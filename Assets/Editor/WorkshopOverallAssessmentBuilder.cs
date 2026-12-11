using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>One-time scene authoring: never regenerates or overwrites an edited board.</summary>
public static class WorkshopOverallAssessmentBuilder
{
    private const string MenuPath = "MariSole/Workshop/Create or Select Overall Assessment";
    private const string RootName = "Overall Assessment - Edit Here";
    private const string WorkshopPath = "Assets/Scenes/Workshop Module.unity";
    private static readonly Color Brown = new(0.19f, 0.105f, 0.065f, 1f);
    private static readonly Color Gold = new(0.88f, 0.7f, 0.43f, 1f);
    private static readonly Color Cream = new(0.91f, 0.79f, 0.63f, 1f);
    private static readonly Color RowColor = new(0.255f, 0.15f, 0.09f, 1f);
    private static readonly Color Recess = new(0.135f, 0.073f, 0.043f, 1f);

    [MenuItem(MenuPath, true)]
    private static bool CanBuild() => !EditorApplication.isPlayingOrWillChangePlaymode &&
                                      SceneManager.GetActiveScene().path == WorkshopPath;

    [MenuItem(MenuPath)]
    private static void Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        Transform[] authored = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
        var existing = authored.Select(t => t.GetComponent<WorkshopOverallAssessmentDisplay>()).FirstOrDefault(t => t != null);
        if (existing != null)
        {
            UpgradeReplayButton(existing);
            Selection.activeGameObject = existing.gameObject;
            return;
        }

        Transform oldPanel = authored.FirstOrDefault(t => t.name == "Overall Assessment Panel");
        TMP_Text oldTitle = oldPanel != null ? oldPanel.Find("Overall Title")?.GetComponent<TMP_Text>() : null;
        var heading = oldTitle != null ? oldTitle.font : null;
        var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/MariSole/Fonts/Fredoka/Fredoka-Regular SDF.asset");
        heading ??= AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/MariSole/Fonts/Fredoka/Fredoka-SemiBold SDF.asset");
        body ??= heading;
        Color frameColor = oldTitle != null ? oldTitle.color : Gold;
        Image oldBackground = oldPanel != null ? oldPanel.GetComponentsInChildren<Image>(true)
            .FirstOrDefault(i => i.name.IndexOf("background", StringComparison.OrdinalIgnoreCase) >= 0) : null;
        Color panelColor = oldBackground != null ? oldBackground.color : Brown;

        var root = new GameObject(RootName);
        // Mount on the player side of the finishing checklist's physical board.
        root.transform.SetPositionAndRotation(new Vector3(-11.15f, 2.24f, -18.68f), Quaternion.Euler(0f, 90f, 0f));
        var display = root.AddComponent<WorkshopOverallAssessmentDisplay>();
        var refs = new SerializedObject(display);
        RectTransform board = Rect(root.transform, "Results Board", 0f, 0f, 1720f, 740f);
        board.localScale = Vector3.one * 0.00105f;
        Canvas canvas = board.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 100;
        board.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        Ref(refs, "board", board.gameObject);

        RectTransform banner = Panel(board, "Header", 0f, 330f, 1100f, 75f, panelColor, frameColor);
        Label(banner, "Title", "OVERALL WORKSHOP ASSESSMENT", heading, frameColor, 46f, 0, 0, 1040, 64);
        RectTransform scorePanel = Panel(board, "01 - Scoring Assessment", -600, -46, 500, 642, panelColor, frameColor);
        RectTransform shoePanel = Panel(board, "02 - Floating Shoe Display", 0, -46, 660, 642, panelColor, frameColor);
        RectTransform shopPanel = Panel(board, "03 - Marikina Shoe Shops", 600, -46, 500, 642, panelColor, frameColor);

        SectionTitle(scorePanel, "SCORING ASSESSMENT", heading, frameColor);
        Ref(refs, "overallScore", Label(scorePanel, "Overall Score - Runtime Value", "—", heading, frameColor,
            70, 0, 192, 440, 85));
        Label(scorePanel, "Overall Label", "Overall score • measured stages", body, Cream, 25, 0, 143, 450, 34);

        string[] labels = { "Tracing", "Cutting", "Bonding & Gluing", "Stitching", "Lasting", "Finishing & Boxing" };
        SerializedProperty rows = refs.FindProperty("scoreRows");
        rows.arraySize = labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            RectTransform row = Rect(scorePanel, labels[i], 0, 95 - i * 58, 448, 54);
            Fill(row, "Row Background", RowColor);
            Label(row, "Stage Name", labels[i], heading, Cream, 24, -99, 8, 226, 30, TextAlignmentOptions.MidlineLeft);
            var stageValue = Label(row, "Score - Runtime Value", "—", heading, frameColor, 24,
                143, 8, 138, 30, TextAlignmentOptions.MidlineRight);
            RectTransform track = Rect(row, "Progress Track", -114, -15, 200, 5);
            Fill(track, "Track Background", Recess);
            var fill = Fill(track, "Progress - Runtime Width", frameColor).rectTransform;
            fill.anchorMax = new Vector2(0f, 1f);
            var deductions = Label(row, "Deductions - Runtime Value", string.Empty, body, Cream,
                17, 110, -15, 204, 19, TextAlignmentOptions.MidlineRight);
            SerializedProperty entry = rows.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("process").enumValueIndex = (int)WorkshopProcess.PatternMaking + i;
            entry.FindPropertyRelative("value").objectReferenceValue = stageValue;
            entry.FindPropertyRelative("deductions").objectReferenceValue = deductions;
            entry.FindPropertyRelative("progressFill").objectReferenceValue = fill;
        }
        Label(scorePanel, "Retry Label", "Total retries", body, Cream, 23, -110, -244, 200, 32, TextAlignmentOptions.MidlineLeft);
        Ref(refs, "retryCount", Label(scorePanel, "Retry Count - Runtime Value", "—", heading, frameColor,
            25, 151, -244, 115, 32, TextAlignmentOptions.MidlineRight));
        Label(scorePanel, "Sequential Validation", "Sequence", body, Cream, 20, -174, -283, 100, 30);
        Label(scorePanel, "Rules Validation", "Rules", body, Cream, 20, 61, -283, 90, 30);
        Ref(refs, "sequenceValidation", Label(scorePanel, "Sequence - Runtime Value", "—", heading, frameColor, 23, -63, -283, 105, 30));
        Ref(refs, "ruleValidation", Label(scorePanel, "Rules - Runtime Value", "—", heading, frameColor, 23, 166, -283, 108, 30));

        SectionTitle(shoePanel, "YOUR FINISHED SHOES", heading, frameColor);
        RectTransform stage = Rect(shoePanel, "Preview Backdrop", 0, 17, 592, 360);
        Fill(stage, "Dark Backdrop", Recess);
        RectTransform leftSlot = Rect(shoePanel, "Left 3D Shoe Anchor", -125, 39, 1, 1);
        RectTransform rightSlot = Rect(shoePanel, "Right 3D Shoe Anchor", 125, -9, 1, 1);
        leftSlot.localPosition += Vector3.back * 155f;
        rightSlot.localPosition += Vector3.back * 155f;
        Ref(refs, "leftDisplayPosition", leftSlot);
        Ref(refs, "rightDisplayPosition", rightSlot);
        RectTransform editPreview = Rect(shoePanel, "Sample Shoes - Edit Mode Only", 0, 0, 1, 1);
        Ref(refs, "editModeShoePreview", editPreview.gameObject);
        AddEditPreview(authored, "OxfordFinishingShoeLeft", editPreview, leftSlot.localPosition, false);
        AddEditPreview(authored, "OxfordFinishingShoeRight", editPreview, rightSlot.localPosition, true);
        Ref(refs, "shoeName", Label(shoePanel, "Shoe Name - Runtime Value", "Finished Shoes", heading, frameColor, 45, 0, -215, 592, 60));
        Ref(refs, "leatherLabel", Label(shoePanel, "Leather - Runtime Value", "Selected leather", body, Cream, 27, 0, -269, 590, 40));

        SectionTitle(shopPanel, "MARIKINA SHOE SHOPS", heading, frameColor);
        Label(shopPanel, "Suggestions Subtitle", "Find similar styles in Marikina", body, Cream, 24, 0, 215, 450, 38);
        RectTransform scrollRoot = Rect(shopPanel, "Shops Scroll View", 0, 2, 448, 372);
        var scroll = scrollRoot.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 45f;
        RectTransform viewport = Rect(scrollRoot, "Masked Viewport", -11, 0, 426, 372);
        Fill(viewport, "Viewport Background", Recess, true);
        viewport.gameObject.AddComponent<RectMask2D>();
        RectTransform content = Rect(viewport, "Shop Cards - Add or Edit Here", 0, 0, 0, 0);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1);
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(6, 6, 6, 6);
        layout.spacing = 10;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport;
        scroll.content = content;
        var scrollbar = BuildScrollbar(scrollRoot, frameColor);
        scroll.verticalScrollbar = scrollbar;
        var replay = ButtonAt(shopPanel, "Play Again", "Play Again", 0, heading, frameColor);
        UnityEventTools.AddPersistentListener(replay.onClick, display.PlayAgain);
        Ref(refs, "shopScroll", scroll);
        Ref(refs, "playAgain", replay);
        Label(shopPanel, "Availability Note", "Ask the shop about availability.", body, Cream, 23, 0, -283, 450, 34);
        var shops = refs.FindProperty("shopMatches");
        shops.arraySize = 3;
        AddShop(content, shops.GetArrayElementAtIndex(0), "Bristol Shoes", "Marikina Flagship Store", "Derby shoes", "bristolshoes.ph", heading, body, frameColor, "derby");
        AddShop(content, shops.GetArrayElementAtIndex(1), "Mariqueño PH", "Concepcion Uno", "Oxford shoes", "mariquenoph.com", heading, body, frameColor, "oxford");
        AddShop(content, shops.GetArrayElementAtIndex(2), "Godfather Shoes", "Marikina • Contact first", "Oxford shoes", "godfathershoes.ph", heading, body, frameColor, "oxford");

        refs.ApplyModifiedPropertiesWithoutUndo();
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        scroll.verticalNormalizedPosition = 1f;
        Undo.RegisterCreatedObjectUndo(root, "Create editable Workshop assessment board");
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        Debug.Log("Created the editable three-panel assessment. Save Workshop Module to keep it.", root);
    }

    private static void UpgradeReplayButton(WorkshopOverallAssessmentDisplay display)
    {
        var refs = new SerializedObject(display);
        SerializedProperty replay = refs.FindProperty("playAgain");
        if (replay.objectReferenceValue != null ||
            refs.FindProperty("shopScroll").objectReferenceValue is not ScrollRect scroll) return;
        Transform shopPanel = scroll.transform.parent;
        Button button = (shopPanel.Find("Scroll Down") ?? shopPanel.Find("Play Again"))?.GetComponent<Button>();
        if (button == null) return;
        Undo.RecordObjects(new UnityEngine.Object[] { display, button, button.transform, button.gameObject, scroll },
            "Upgrade Overall Assessment controls");
        Transform oldUp = shopPanel.Find("Scroll Up");
        if (oldUp != null)
        {
            Undo.RecordObject(oldUp.gameObject, "Hide old scroll button");
            oldUp.gameObject.SetActive(false);
            if (oldUp.TryGetComponent(out Button oldUpButton))
            {
                Undo.RecordObject(oldUpButton, "Remove legacy scroll click");
                RemoveOldListener(oldUpButton.onClick, "ScrollShops");
            }
        }

        RemoveOldListener(scroll.onValueChanged, "UpdateScrollButtons");
        RemoveOldListener(button.onClick, "ScrollShops");
        button.gameObject.name = "Play Again";
        if (button.transform is RectTransform rect)
            rect.anchoredPosition = new Vector2(0f, rect.anchoredPosition.y);
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            Undo.RecordObject(label, "Set Play Again label");
            label.text = "Play Again";
        }
        UnityEventTools.AddPersistentListener(button.onClick, display.PlayAgain);
        replay.objectReferenceValue = button;
        refs.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(display.gameObject.scene);
    }

    private static void RemoveOldListener(UnityEngine.Events.UnityEventBase e, string method)
    {
        for (int i = e.GetPersistentEventCount() - 1; i >= 0; i--)
            if (e.GetPersistentMethodName(i) == method)
                UnityEventTools.RemovePersistentListener(e, i);
    }

    private static void AddEditPreview(Transform[] authored, string name, Transform parent, Vector3 pos, bool right)
    {
        Transform source = authored.FirstOrDefault(t => t.name == name);
        if (source == null) return;
        Transform anchor = new GameObject(right ? "Right Sample Pose" : "Left Sample Pose").transform;
        anchor.SetParent(parent, false);
        anchor.localPosition = pos;
        WorkshopOverallAssessmentDisplay.BuildShoePreview(source, anchor, right);
    }

    private static void AddShop(Transform parent, SerializedProperty match, string name, string location, string type,
        string site, TMP_FontAsset heading, TMP_FontAsset body, Color accent, params string[] shoeIds)
    {
        RectTransform card = Rect(parent, name, 0, 0, 412, 140);
        card.gameObject.AddComponent<LayoutElement>().preferredHeight = 140;
        Fill(card, "Card Background", RowColor);
        RectTransform thumb = Rect(card, "Shop Photo - Assign Sprite", -151, 0, 94, 94);
        Image photo = thumb.gameObject.AddComponent<Image>();
        photo.color = Cream;
        photo.preserveAspect = true;
        photo.raycastTarget = false;
        Label(thumb, "Photo Placeholder - Hide when assigned", "PHOTO", body, Brown, 17, 0, 0, 90, 32);
        Label(card, "Shop Name", name, heading, accent, 28, 49, 40, 280, 32, TextAlignmentOptions.MidlineLeft);
        Label(card, "Location", location, body, Cream, 22, 49, 10, 280, 27, TextAlignmentOptions.MidlineLeft);
        Label(card, "Style", type, body, Cream, 21, 49, -17, 280, 25, TextAlignmentOptions.MidlineLeft);
        Label(card, "Website", site, body, accent, 18, 49, -43, 280, 24, TextAlignmentOptions.MidlineLeft);
        match.FindPropertyRelative("card").objectReferenceValue = card;
        SerializedProperty styles = match.FindPropertyRelative("shoeIds");
        styles.arraySize = shoeIds.Length;
        for (int i = 0; i < shoeIds.Length; i++) styles.GetArrayElementAtIndex(i).stringValue = shoeIds[i];
    }

    private static Scrollbar BuildScrollbar(Transform parent, Color accent)
    {
        RectTransform rail = Rect(parent, "Shop Scrollbar", 216, 0, 16, 372);
        Fill(rail, "Track", RowColor, true);
        RectTransform slide = Rect(rail, "Sliding Area", 0, 0, 0, 0);
        Stretch(slide);
        Image handle = Fill(slide, "Scrollbar Handle", accent, true);
        var bar = rail.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.value = 1f;
        return bar;
    }

    private static Button ButtonAt(Transform parent, string name, string label, float x, TMP_FontAsset font, Color accent)
    {
        RectTransform rect = Rect(parent, name, x, -226, 209, 58);
        Image background = rect.gameObject.AddComponent<Image>();
        background.color = Cream;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 0.88f, 0.68f);
        colors.pressedColor = accent;
        colors.disabledColor = new Color(0.6f, 0.5f, 0.4f, 0.7f);
        button.colors = colors;
        Label(rect, "Label", label, font, Brown, 29, 0, 0, 200, 45);
        return button;
    }

    private static RectTransform Panel(Transform parent, string name, float x, float y, float width, float height, Color fill, Color accent)
    {
        RectTransform panel = Rect(parent, name, x, y, width, height);
        Fill(panel, "Gold Border", accent);
        var background = Fill(panel, "Brown Background", fill).rectTransform;
        background.offsetMin = Vector2.one * 2;
        background.offsetMax = -Vector2.one * 2;
        return panel;
    }

    private static void SectionTitle(RectTransform parent, string title, TMP_FontAsset font, Color accent)
    {
        Label(parent, "Section Title", title, font, accent, 39, 0, 273, parent.rect.width - 40, 54);
        Fill(Rect(parent, "Header Divider", 0, 243, parent.rect.width - 44, 2), "Gold Line", accent);
    }

    private static TMP_Text Label(Transform parent, string name, string content, TMP_FontAsset font, Color color,
        float size, float x, float y, float width, float height, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var text = Rect(parent, name, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = content;
        text.color = color;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMax = size;
        text.fontSizeMin = size * 0.68f;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.alignment = align;
        text.raycastTarget = false;
        return text;
    }

    private static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    private static Image Fill(Transform parent, string name, Color color, bool raycast = false)
    {
        RectTransform rect = Rect(parent, name, 0, 0, 0, 0);
        Stretch(rect);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Ref(SerializedObject refs, string name, UnityEngine.Object value) =>
        refs.FindProperty(name).objectReferenceValue = value;
}
