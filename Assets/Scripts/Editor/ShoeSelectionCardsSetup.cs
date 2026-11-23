using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ShoeSelectionCardsSetup
{
    private const string ThumbnailFolder = "Assets/UI/MariSole/ShoeThumbnails/";

    [MenuItem("MariSole/UI/Setup Four Shoe Selection Cards")]
    public static void Setup()
    {
        ShoeSelectionPanel panel = Object.FindFirstObjectByType<ShoeSelectionPanel>(
            FindObjectsInactive.Include
        );
        if (panel == null)
        {
            Debug.LogError("No Shoe Selection Canvas was found in the open scene.");
            return;
        }

        RectTransform background = panel.transform.Find("Panel Background") as RectTransform;
        if (background == null)
        {
            Debug.LogError("The Shoe Selection Canvas has no Panel Background child.");
            return;
        }

        ShoeDefinition oxford = AssetDatabase.LoadAssetAtPath<ShoeDefinition>(
            "Assets/Resources/ShoeDefinitions/Oxford Shoe.asset"
        );
        ShoeDefinition derby = AssetDatabase.LoadAssetAtPath<ShoeDefinition>(
            "Assets/Resources/ShoeDefinitions/Derby Shoe.asset"
        );
        if (oxford == null)
        {
            Debug.LogError("Oxford Shoe Definition was not found.");
            return;
        }

        RemoveOldCards(background);
        ConfigureHeading(background);

        RectTransform cardsRoot = CreateRect(
            background,
            "Shoe Cards - Edit Here",
            Vector2.zero,
            Vector2.zero
        );
        cardsRoot.anchorMin = Vector2.zero;
        cardsRoot.anchorMax = Vector2.one;
        cardsRoot.offsetMin = new Vector2(65f, 155f);
        cardsRoot.offsetMax = new Vector2(-65f, -245f);

        string[] names = { "OXFORD", "DERBY", "PENNY LOAFER", "CLASSIC PUMP" };
        string[] files = { "Oxford.png", "Derby.png", "PennyLoafer.png", "ClassicPump.png" };
        float[] xPositions = { -705f, -235f, 235f, 705f };
        ShoeSelectionButton oxfordButton = null;

        for (int i = 0; i < names.Length; i++)
        {
            bool isAvailable = i <= 1;
            ShoeDefinition definition = i == 0 ? oxford : i == 1 ? derby : null;
            ShoeSelectionButton button = CreateCard(
                cardsRoot,
                names[i],
                files[i],
                new Vector2(xPositions[i], -10f),
                definition,
                isAvailable && definition != null
            );
            if (isAvailable)
                oxfordButton = button;
        }

        TMP_Text feedback = FindOrCreateText(background, "Feedback");
        SetRect(feedback.rectTransform, new Vector2(0f, -620f), new Vector2(1780f, 60f));
        feedback.alignment = TextAlignmentOptions.Center;
        feedback.fontSize = 28f;
        feedback.color = new Color(0.91f, 0.80f, 0.62f, 1f);
        feedback.text = "Point at a shoe card and press the index trigger. Oxford and Derby are available for testing.";

        SerializedObject panelObject = new(panel);
        panelObject.FindProperty("feedbackText").objectReferenceValue = feedback;
        panelObject.FindProperty("buttonContainer").objectReferenceValue = cardsRoot;
        panelObject.FindProperty("buttonTemplate").objectReferenceValue = oxfordButton;
        panelObject.FindProperty("useSceneAuthoredCards").boolValue = true;
        panelObject.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(panel);
        EditorSceneManager.MarkSceneDirty(panel.gameObject.scene);
        Selection.activeGameObject = cardsRoot.gameObject;
        Debug.Log("Created four editable shoe cards. Oxford and Derby are active; Penny Loafer and Classic Pump are Coming Soon.");
    }

    private static void RemoveOldCards(RectTransform background)
    {
        Transform existingRoot = background.Find("Shoe Cards - Edit Here");
        if (existingRoot != null)
            Undo.DestroyObjectImmediate(existingRoot.gameObject);

        ShoeSelectionButton[] oldButtons = background.GetComponentsInChildren<ShoeSelectionButton>(true);
        foreach (ShoeSelectionButton button in oldButtons)
            if (button != null)
                Undo.DestroyObjectImmediate(button.gameObject);
    }

    private static void ConfigureHeading(RectTransform background)
    {
        TMP_Text title = FindOrCreateText(background, "Title");
        title.text = "SELECT YOUR SHOE";
        title.fontSize = 58f;
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(0.94f, 0.70f, 0.30f, 1f);
        title.alignment = TextAlignmentOptions.Left;
        title.textWrappingMode = TextWrappingModes.NoWrap;
        SetTopLeft(title.rectTransform, new Vector2(75f, -92f), new Vector2(1300f, 80f));

        TMP_Text subtitle = FindOrCreateText(background, "Subtitle");
        subtitle.text = "Choose a shoe style to start your shoemaking experience.";
        subtitle.fontSize = 30f;
        subtitle.color = new Color(0.91f, 0.83f, 0.70f, 1f);
        subtitle.alignment = TextAlignmentOptions.Left;
        subtitle.textWrappingMode = TextWrappingModes.NoWrap;
        SetTopLeft(subtitle.rectTransform, new Vector2(75f, -170f), new Vector2(1600f, 55f));
    }

    private static ShoeSelectionButton CreateCard(
        RectTransform parent,
        string displayName,
        string spriteFile,
        Vector2 position,
        ShoeDefinition shoe,
        bool available
    )
    {
        RectTransform cardRect = CreateRect(
            parent,
            displayName + " Shoe Card",
            position,
            new Vector2(420f, 680f)
        );
        Image cardImage = cardRect.gameObject.AddComponent<Image>();
        cardImage.color = new Color(0.16f, 0.075f, 0.035f, 0.96f);
        cardImage.raycastTarget = true;

        Outline outline = cardRect.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.73f, 0.48f, 0.20f, 0.8f);
        outline.effectDistance = new Vector2(3f, -3f);

        Button uiButton = cardRect.gameObject.AddComponent<Button>();
        uiButton.targetGraphic = cardImage;
        ColorBlock colors = uiButton.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.16f, 1.10f, 1.02f, 1f);
        colors.pressedColor = new Color(0.92f, 0.76f, 0.52f, 1f);
        colors.selectedColor = colors.highlightedColor;
        colors.fadeDuration = 0.08f;
        uiButton.colors = colors;

        RectTransform imageFrame = CreateRect(
            cardRect,
            "Thumbnail Frame",
            new Vector2(0f, 65f),
            new Vector2(374f, 470f)
        );
        Image frameImage = imageFrame.gameObject.AddComponent<Image>();
        frameImage.color = new Color(0.075f, 0.035f, 0.02f, 0.72f);
        frameImage.raycastTarget = false;
        Outline frameOutline = imageFrame.gameObject.AddComponent<Outline>();
        frameOutline.effectColor = new Color(0.68f, 0.43f, 0.17f, 0.85f);
        frameOutline.effectDistance = new Vector2(2f, -2f);

        RectTransform thumbnailRect = CreateRect(
            imageFrame,
            "Thumbnail - Replace Sprite Here",
            Vector2.zero,
            new Vector2(350f, 440f)
        );
        Image thumbnail = thumbnailRect.gameObject.AddComponent<Image>();
        thumbnail.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ThumbnailFolder + spriteFile);
        thumbnail.preserveAspect = true;
        thumbnail.raycastTarget = false;

        TMP_Text label = CreateText(cardRect, "Shoe Name - Edit Text Here");
        label.text = displayName;
        label.fontSize = 34f;
        label.fontStyle = FontStyles.Bold;
        label.color = new Color(0.94f, 0.70f, 0.30f, 1f);
        label.alignment = TextAlignmentOptions.Center;
        SetRect(label.rectTransform, new Vector2(0f, -228f), new Vector2(380f, 55f));

        TMP_Text status = CreateText(cardRect, "Availability Label");
        status.text = available ? "AVAILABLE" : "COMING SOON";
        status.fontSize = 23f;
        status.fontStyle = FontStyles.Bold;
        status.color = available
            ? new Color(0.62f, 0.92f, 0.55f, 1f)
            : new Color(0.76f, 0.69f, 0.60f, 1f);
        status.alignment = TextAlignmentOptions.Center;
        SetRect(status.rectTransform, new Vector2(0f, -292f), new Vector2(300f, 42f));

        ShoeSelectionButton selection = cardRect.gameObject.AddComponent<ShoeSelectionButton>();
        selection.Configure(null, shoe);
        selection.ConfigureAvailability(
            available,
            displayName + " is displayed as a preview only. Its complete workflow is coming soon."
        );
        cardRect.gameObject.AddComponent<ShoeSelectionCardHover>();
        return selection;
    }

    private static RectTransform CreateRect(
        Transform parent,
        string objectName,
        Vector2 anchoredPosition,
        Vector2 size
    )
    {
        GameObject child = new(objectName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(child, "Create shoe selection UI");
        RectTransform rect = child.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
        return rect;
    }

    private static TMP_Text FindOrCreateText(Transform parent, string objectName)
    {
        Transform existing = parent.Find(objectName);
        if (existing != null && existing.TryGetComponent(out TMP_Text text))
            return text;
        return CreateText(parent, objectName);
    }

    private static TMP_Text CreateText(Transform parent, string objectName)
    {
        RectTransform rect = CreateRect(parent, objectName, Vector2.zero, new Vector2(500f, 60f));
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.raycastTarget = false;
        return text;
    }

    private static void SetTopLeft(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void SetRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
