#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

public static class WorkshopUIAuthoringBuilder
{
    private const string RootName = "Workshop UI Authoring";
    private const string PanelSpritePath = "Assets/UI/MariSole/MariSole_PanelFrame.png";
    private const string ButtonSpritePath = "Assets/UI/MariSole/MariSole_Button.png";

    [InitializeOnLoadMethod]
    private static void ScheduleAutomaticCreation()
    {
        EditorApplication.delayCall += TryCreateForOpenWorkshopScene;
    }

    [MenuItem("MariSole/UI/Create Editable Workshop Panels")]
    public static void CreateFromMenu()
    {
        BuildInActiveScene(true);
    }

    [MenuItem("MariSole/UI/Create or Refresh Full Panel Gallery")]
    public static void CreateFullGalleryFromMenu()
    {
        BuildInActiveScene(false);
        GameObject root = GameObject.Find(RootName);
        if (root == null)
            return;
        BuildFullPanelGallery(root.transform);
        Selection.activeGameObject = root.transform.Find("All Guide Panels - Edit Here")?.gameObject;
    }

    private static void TryCreateForOpenWorkshopScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != "Workshop Module")
            return;
        GameObject existing = GameObject.Find(RootName);
        if (existing != null)
        {
            WorkshopStationChecklistSet.EnsureIn(existing.transform);
            return;
        }
        BuildInActiveScene(false);
    }

    private static void BuildInActiveScene(bool selectResult)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != "Workshop Module")
        {
            Debug.LogWarning("Open the Workshop Module scene before creating editable panels.");
            return;
        }

        GameObject existing = GameObject.Find(RootName);
        if (existing != null)
        {
            if (selectResult) Selection.activeGameObject = existing;
            return;
        }

        GameObject root = new(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Create Workshop UI Authoring");
        WorkshopEditablePanels controller = root.AddComponent<WorkshopEditablePanels>();
        EnsureSpriteImport(PanelSpritePath, new Vector4(150f, 145f, 150f, 145f));
        EnsureSpriteImport(ButtonSpritePath, new Vector4(230f, 150f, 230f, 150f));

        Vector3 galleryOrigin = new(-14f, 1.65f, -20f);

        GameObject checklist = CreateCanvasPanel(
            root.transform, "Module Checklist Panel", galleryOrigin, new Vector2(650f, 820f));
        TMP_Text checklistTitle = CreateText(
            checklist.transform, "Checklist Title", "MODULE CHECKLIST", 40f,
            new Vector2(0f, 340f), new Vector2(570f, 80f), TextAlignmentOptions.Center,
            new Color(0.96f, 0.81f, 0.34f));
        WorkshopEditablePanels.ChecklistRow[] rows = new WorkshopEditablePanels.ChecklistRow[10];
        for (int i = 0; i < rows.Length; i++)
        {
            GameObject row = CreateRect(checklist.transform, $"Checklist Step {i + 1}",
                new Vector2(0f, 255f - i * 58f), new Vector2(570f, 50f));
            Image rowBackground = row.AddComponent<Image>();
            rowBackground.color = i % 2 == 0
                ? new Color(0.07f, 0.16f, 0.17f, 0.88f)
                : new Color(0.09f, 0.20f, 0.20f, 0.88f);
            Image checkbox = CreateImage(row.transform, "State", new Vector2(-250f, 0f),
                new Vector2(28f, 28f), new Color(0.35f, 0.40f, 0.42f));
            TMP_Text label = CreateText(row.transform, "Label", "○  Checklist step", 25f,
                new Vector2(20f, 0f), new Vector2(490f, 42f), TextAlignmentOptions.MidlineLeft,
                Color.white);
            rows[i] = new WorkshopEditablePanels.ChecklistRow
            {
                root = row,
                checkbox = checkbox,
                label = label
            };
        }

        GameObject wrist = CreateCanvasPanel(
            root.transform, "Left Wrist Guiding Panel", galleryOrigin + new Vector3(0.85f, 0f, 0f),
            new Vector2(560f, 360f));
        TMP_Text wristTitle = CreateText(wrist.transform, "Guide Title", "CURRENT INSTRUCTION", 34f,
            new Vector2(0f, 125f), new Vector2(500f, 60f), TextAlignmentOptions.Center,
            new Color(0.96f, 0.81f, 0.34f));
        TMP_Text wristStatus = CreateText(wrist.transform, "Guide Status", "Current step status", 24f,
            new Vector2(0f, 40f), new Vector2(500f, 95f), TextAlignmentOptions.Center,
            Color.white);
        TMP_Text wristInstruction = CreateText(wrist.transform, "Tutorial Text", "Short tutorial instruction appears here.", 23f,
            new Vector2(0f, -90f), new Vector2(490f, 130f), TextAlignmentOptions.Center,
            new Color(0.77f, 0.91f, 0.91f));
        Image wristVisual = CreateImage(wrist.transform, "Optional Step Visual",
            new Vector2(0f, -105f), new Vector2(120f, 90f), Color.white);
        wristVisual.preserveAspect = true;
        wristVisual.gameObject.SetActive(false);

        GameObject toast = CreateCanvasPanel(
            root.transform, "Feedback Toast Panel", galleryOrigin + new Vector3(1.60f, 0f, 0f),
            new Vector2(500f, 120f));
        TMP_Text toastText = CreateText(toast.transform, "Feedback Text", "✓ Step completed", 28f,
            Vector2.zero, new Vector2(450f, 80f), TextAlignmentOptions.Center,
            new Color(0.33f, 1f, 0.58f));

        GameObject stage = CreateCanvasPanel(
            root.transform, "Stage Assessment Panel", galleryOrigin + new Vector3(2.45f, 0f, 0f),
            new Vector2(720f, 650f), true);
        TMP_Text stageTitle = CreateText(stage.transform, "Assessment Title", "STAGE ASSESSMENT", 42f,
            new Vector2(0f, 260f), new Vector2(650f, 70f), TextAlignmentOptions.Center,
            new Color(0.96f, 0.81f, 0.34f));
        TMP_Text stageResult = CreateText(stage.transform, "Assessment Results", "Stage scoring details", 27f,
            new Vector2(0f, 55f), new Vector2(620f, 310f), TextAlignmentOptions.TopLeft,
            Color.white);
        TMP_Text stageFeedback = CreateText(stage.transform, "Assessment Feedback", "Feedback appears here.", 24f,
            new Vector2(0f, -150f), new Vector2(620f, 90f), TextAlignmentOptions.Center,
            new Color(0.77f, 0.91f, 0.91f));
        Button retryButton = CreateButton(stage.transform, "Retry Button", "RETRY",
            new Vector2(-165f, -260f), new Color(0.78f, 0.28f, 0.20f));
        Button continueButton = CreateButton(stage.transform, "Continue Button", "CONTINUE",
            new Vector2(165f, -260f), new Color(0.18f, 0.66f, 0.38f));

        GameObject overall = CreateCanvasPanel(
            root.transform, "Overall Assessment Panel", galleryOrigin + new Vector3(3.45f, 0f, 0f),
            new Vector2(820f, 900f));
        TMP_Text overallTitle = CreateText(overall.transform, "Overall Title", "OVERALL WORKSHOP ASSESSMENT", 42f,
            new Vector2(0f, 385f), new Vector2(750f, 80f), TextAlignmentOptions.Center,
            new Color(0.96f, 0.81f, 0.34f));
        TMP_Text overallBody = CreateText(overall.transform, "Stage Scores", "Tracing: 100%\nCutting: 90%\nBonding & Gluing: 80%", 27f,
            new Vector2(0f, 35f), new Vector2(720f, 600f), TextAlignmentOptions.TopLeft,
            Color.white);
        TMP_Text overallFooter = CreateText(overall.transform, "Overall Footer", "Simulation completion message", 24f,
            new Vector2(0f, -365f), new Vector2(720f, 100f), TextAlignmentOptions.Center,
            new Color(0.77f, 0.91f, 0.91f));

        controller.ConfigureEditorReferences(
            checklist, checklistTitle, rows,
            wrist, wristTitle, wristStatus, wristInstruction, wristVisual,
            toast, toastText,
            stage, stageTitle, stageResult, stageFeedback, retryButton, continueButton,
            overall, overallTitle, overallBody, overallFooter);

        WorkshopStationChecklistSet.EnsureIn(root.transform);
        stage.SetActive(false);
        overall.SetActive(false);
        wrist.SetActive(false);
        toast.SetActive(false);
        ApplyMariSoleSkin(root.transform);
        EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (selectResult) Selection.activeGameObject = root;
        Debug.Log("Created editable Workshop UI Authoring panels in the Workshop Module scene.");
    }

    private readonly struct GuideCopy
    {
        public readonly string Match;
        public readonly bool Prefix;
        public readonly string Title;
        public readonly string Status;
        public readonly string Instruction;

        public GuideCopy(string match, bool prefix, string title, string status, string instruction)
        {
            Match = match;
            Prefix = prefix;
            Title = title;
            Status = status;
            Instruction = instruction;
        }
    }

    private static void BuildFullPanelGallery(Transform root)
    {
        EnsureSpriteImport(PanelSpritePath, new Vector4(150f, 145f, 150f, 145f));
        EnsureSpriteImport(ButtonSpritePath, new Vector4(230f, 150f, 230f, 150f));
        const string galleryName = "All Guide Panels - Edit Here";
        Transform previous = root.Find(galleryName);
        if (previous != null)
        {
            bool replace = EditorUtility.DisplayDialog(
                "Refresh Full Panel Gallery",
                "Refreshing rebuilds the gallery and replaces wording edited inside it. Continue?",
                "Refresh", "Cancel");
            if (!replace)
                return;
            Undo.DestroyObjectImmediate(previous.gameObject);
        }

        GameObject gallery = new(galleryName);
        Undo.RegisterCreatedObjectUndo(gallery, "Create Full Panel Gallery");
        gallery.transform.SetParent(root, false);

        List<GuideCopy> copies = ExtractGuideCopy();
        Vector3 origin = new(1000f, 5f, 1000f);
        const int columns = 6;
        for (int i = 0; i < copies.Count; i++)
        {
            GuideCopy copy = copies[i];
            int row = i / columns;
            int column = i % columns;
            Vector3 position = origin + new Vector3(column * 0.72f, -row * 0.48f, 0f);
            GameObject card = CreateCanvasPanel(
                gallery.transform,
                $"{i + 1:000} - {SanitizeName(copy.Match)}",
                position,
                new Vector2(650f, 390f));

            TMP_Text title = CreateText(card.transform, "Title - Edit Me", copy.Title, 30f,
                new Vector2(0f, 145f), new Vector2(570f, 62f), TextAlignmentOptions.Center,
                new Color(0.23f, 0.10f, 0.045f));
            TMP_Text status = CreateText(card.transform, "Status - Edit Me", copy.Status, 21f,
                new Vector2(0f, 55f), new Vector2(560f, 95f), TextAlignmentOptions.Center,
                new Color(0.16f, 0.08f, 0.035f));
            TMP_Text instruction = CreateText(card.transform, "Instruction - Edit Me", copy.Instruction, 20f,
                new Vector2(0f, -76f), new Vector2(550f, 140f), TextAlignmentOptions.Center,
                new Color(0.22f, 0.12f, 0.055f));
            Image visual = CreateImage(card.transform, "Optional Image - Drop Sprite Here",
                new Vector2(0f, -145f), new Vector2(90f, 65f), Color.white);
            visual.sprite = null;
            visual.color = new Color(1f, 1f, 1f, 0.08f);
            visual.preserveAspect = true;

            WorkshopPanelContentEntry entry = card.AddComponent<WorkshopPanelContentEntry>();
            entry.ConfigureEditor(copy.Match, copy.Prefix, title, status, instruction, visual);
            EditorUtility.SetDirty(entry);
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        ApplyMariSoleSkin(root);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log($"Created {copies.Count} editable guide-state previews under '{galleryName}'.");
    }

    private static List<GuideCopy> ExtractGuideCopy()
    {
        List<GuideCopy> result = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        string scriptsRoot = Path.Combine(Application.dataPath, "Scripts");
        foreach (string file in Directory.GetFiles(scriptsRoot, "*.cs", SearchOption.TopDirectoryOnly))
        {
            string source = File.ReadAllText(file);
            foreach (string method in new[] { ".ShowHandoff(", "ShowHandoff(", "Show(" })
            {
                int search = 0;
                while ((search = source.IndexOf(method, search, StringComparison.Ordinal)) >= 0)
                {
                    int open = search + method.Length - 1;
                    if (!TryReadInvocation(source, open, out string invocation, out int end))
                    {
                        search += method.Length;
                        continue;
                    }
                    search = end;
                    List<string> args = SplitArguments(invocation);
                    if (args.Count < 3 || !TryPreviewString(args[0], out string title))
                        continue;

                    string match = PrefixBeforeToken(title, out bool prefix);
                    if (string.IsNullOrWhiteSpace(match) || !seen.Add(match))
                        continue;

                    string status = TryPreviewString(args[1], out string statusText) && !MariSolePanelCopy.IsTemplate(statusText)
                        ? statusText
                        : WorkshopPanelContentEntry.RuntimeValueMarker;
                    string instruction = TryPreviewString(args[2], out string instructionText) && !MariSolePanelCopy.IsTemplate(instructionText)
                        ? instructionText
                        : WorkshopPanelContentEntry.RuntimeValueMarker;
                    result.Add(new GuideCopy(match, prefix, title, status, instruction));
                }
            }
        }
        return result.OrderBy(item => item.Match, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool TryReadInvocation(string source, int openParen, out string content, out int end)
    {
        content = string.Empty;
        end = openParen + 1;
        int depth = 0;
        bool inString = false;
        bool escaped = false;
        for (int i = openParen; i < source.Length; i++)
        {
            char c = source[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; continue; }
            if (c == '(') depth++;
            else if (c == ')' && --depth == 0)
            {
                content = source.Substring(openParen + 1, i - openParen - 1);
                end = i + 1;
                return true;
            }
        }
        return false;
    }

    private static List<string> SplitArguments(string invocation)
    {
        List<string> args = new();
        StringBuilder current = new();
        int round = 0, square = 0, curly = 0;
        bool inString = false, escaped = false;
        foreach (char c in invocation)
        {
            if (inString)
            {
                current.Append(c);
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; current.Append(c); continue; }
            if (c == '(') round++;
            else if (c == ')') round--;
            else if (c == '[') square++;
            else if (c == ']') square--;
            else if (c == '{') curly++;
            else if (c == '}') curly--;
            if (c == ',' && round == 0 && square == 0 && curly == 0)
            {
                args.Add(current.ToString().Trim());
                current.Clear();
            }
            else current.Append(c);
        }
        if (current.Length > 0) args.Add(current.ToString().Trim());
        return args;
    }

    private static bool TryPreviewString(string expression, out string value)
    {
        value = string.Empty;
        string trimmed = expression.Trim();
        if (trimmed.StartsWith("$\"", StringComparison.Ordinal)) trimmed = trimmed.Substring(1);
        if (trimmed.Length < 2 || trimmed[0] != '"' || trimmed[^1] != '"') return false;
        value = trimmed.Substring(1, trimmed.Length - 2)
            .Replace("\\n", "\n").Replace("\\\"", "\"");
        return true;
    }

    private static string PrefixBeforeToken(string title, out bool prefix)
    {
        int token = title.IndexOf('{');
        prefix = token >= 0;
        return (token >= 0 ? title.Substring(0, token) : title).TrimEnd();
    }

    private static string SanitizeName(string value)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '-');
        return value.Length > 48 ? value.Substring(0, 48) : value;
    }

    private static GameObject CreateCanvasPanel(
        Transform parent,
        string name,
        Vector3 worldPosition,
        Vector2 size, bool interactive = false)
    {
        GameObject canvasObject = new(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        if (interactive) canvasObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        canvasObject.transform.SetParent(parent, true);
        canvasObject.transform.position = worldPosition;
        canvasObject.transform.rotation = Quaternion.identity;
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 80;
        RectTransform rect = canvasObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.localScale = Vector3.one * 0.001f;

        Image background = CreateImage(canvasObject.transform, "Panel Background", Vector2.zero, size,
            Color.white);
        Sprite panelSprite = AssetDatabase.LoadAssetAtPath<Sprite>(PanelSpritePath);
        if (panelSprite != null)
        {
            background.sprite = panelSprite;
            background.type = Image.Type.Sliced;
        }
        background.rectTransform.SetAsFirstSibling();
        return canvasObject;
    }

    private static GameObject CreateRect(Transform parent, string name, Vector2 position, Vector2 size)
    {
        GameObject result = new(name, typeof(RectTransform));
        result.transform.SetParent(parent, false);
        RectTransform rect = result.GetComponent<RectTransform>();
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return result;
    }

    private static Image CreateImage(
        Transform parent, string name, Vector2 position, Vector2 size, Color color)
    {
        GameObject result = CreateRect(parent, name, position, size);
        Image image = result.AddComponent<Image>();
        Sprite buttonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonSpritePath);
        if (buttonSprite != null)
        {
            image.sprite = buttonSprite;
            image.type = Image.Type.Sliced;
            image.color = Color.white;
        }
        else image.color = color;
        return image;
    }

    private static TMP_Text CreateText(
        Transform parent,
        string name,
        string value,
        float fontSize,
        Vector2 position,
        Vector2 size,
        TextAlignmentOptions alignment,
        Color color)
    {
        GameObject result = CreateRect(parent, name, position, size);
        TextMeshProUGUI text = result.AddComponent<TextMeshProUGUI>();
        text.text = MariSolePanelCopy.IsTemplate(value) ? value : MariSolePanelCopy.Clean(value);
        MariSoleTypography.Apply(text);
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.enableWordWrapping = true;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateButton(
        Transform parent, string name, string label, Vector2 position, Color color)
    {
        GameObject result = CreateRect(parent, name, position, new Vector2(250f, 72f));
        Image image = result.AddComponent<Image>();
        image.color = color;
        Button button = result.AddComponent<Button>();
        button.targetGraphic = image;
        CreateText(result.transform, "Label", label, 27f, Vector2.zero,
            new Vector2(220f, 58f), TextAlignmentOptions.Center, Color.white);
        return button;
    }

    private static void EnsureSpriteImport(string path, Vector4 border)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
            return;
        bool changed = importer.textureType != TextureImporterType.Sprite ||
                       importer.spriteImportMode != SpriteImportMode.Single ||
                       importer.spriteBorder != border || !importer.alphaIsTransparency;
        if (!changed)
            return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spriteBorder = border;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
    }

    private static void ApplyMariSoleSkin(Transform authoringRoot)
    {
        foreach (Canvas canvas in authoringRoot.GetComponentsInChildren<Canvas>(true))
        {
            WorkshopFlexiblePanel flexible = canvas.GetComponent<WorkshopFlexiblePanel>() ??
                canvas.gameObject.AddComponent<WorkshopFlexiblePanel>();
            flexible.Configure(((RectTransform)canvas.transform).rect.width,
                canvas.name == "Left Wrist Guiding Panel");
            EditorUtility.SetDirty(flexible);
        }
        Transform gallery = authoringRoot.Find("All Guide Panels - Edit Here");
        if (gallery != null)
        {
            gallery.position = new Vector3(1000f, 5f, 1000f);
            float y = 0f;
            for (int first = 0; first < gallery.childCount; first += 6)
            {
                float rowHeight = 0f;
                for (int column = 0; column < 6 && first + column < gallery.childCount; column++)
                {
                    RectTransform card = gallery.GetChild(first + column) as RectTransform;
                    if (card == null) continue;
                    card.pivot = new Vector2(0.5f, 1f);
                    card.localPosition = new Vector3(column * 0.72f, y, 0f);
                    rowHeight = Mathf.Max(rowHeight, card.rect.height * Mathf.Abs(card.lossyScale.y));
                }
                y -= rowHeight + 0.08f;
            }
        }
        EditorUtility.SetDirty(authoringRoot.gameObject);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }


[MenuItem("MariSole/UI/Refresh Flexible Panel Design")]
    public static void RefreshFlexibleDesign()
    {
        GameObject root = GameObject.Find(RootName);
        if (root == null) return;
        Undo.RegisterFullObjectHierarchyUndo(root, "Refresh Flexible Panel Design");
        ApplyMariSoleSkin(root.transform);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
    }
}
#endif
