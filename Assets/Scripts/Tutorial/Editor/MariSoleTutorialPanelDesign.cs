using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Restyles the authored tutorial cards without rebuilding the tutorial or its bindings.</summary>
public static class MariSoleTutorialPanelDesign
{
    private static readonly Color Brown = new(0.19f, 0.105f, 0.065f, 1f);
    private static readonly Color Cream = new(1f, 0.95f, 0.84f, 1f);
    private static readonly Color Gold = new(0.88f, 0.70f, 0.43f, 1f);
    private static readonly Color Muted = new(0.78f, 0.71f, 0.60f, 1f);

    [MenuItem("MariSole/Tutorial/Refresh Panel Design")]
    public static void Apply()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before styling tutorial panels.");
        var manager = UnityEngine.Object.FindFirstObjectByType<MariSoleTutorialManager>();
        if (manager == null || manager.gameObject.scene.name != "Tutorial Module")
            throw new InvalidOperationException("Open the Tutorial Module scene first.");
        var data = new SerializedObject(manager);
        var panels = data.FindProperty("panels");
        var anchor = (Transform)data.FindProperty("mainPanelAnchor").objectReferenceValue;
        Undo.RegisterFullObjectHierarchyUndo(anchor.gameObject, "Refresh tutorial panel design");
        ((RectTransform)anchor).sizeDelta = new Vector2(880f, 640f);

        string[] titles = { "Welcome, shoemaker!", "Move to the marker", "Look around", "Move to the next marker", "Pick up a tool", "You're ready!" };
        string[] steps = { "GETTING STARTED", "LESSON 01 / 04", "LESSON 02 / 04", "LESSON 03 / 04", "LESSON 04 / 04", "TUTORIAL COMPLETE" };
        string[] hints = { "Listen to the voice guide to begin", "LEFT THUMBSTICK", "RIGHT THUMBSTICK", "LEFT THUMBSTICK", "GRIP ON EITHER CONTROLLER", "INDEX TRIGGER" };
        string[] guides = { null, "Left Thumbstick", "Right Thumbstick", "Left Thumbstick", "Grip", "Trigger" };
        string[] guideInstructions =
        {
            null,
            "Use the <b>left thumbstick</b> to move toward the highlighted area.",
            "Hold the <b>right thumbstick</b> briefly to the left or right to look around.",
            "Use the <b>left thumbstick</b> to reach the next highlighted area.",
            "Press the <b>grip button</b> on either controller to pick up a tool.",
            "Point either controller at <b>Exit Tutorial</b>, then press the <b>index trigger</b>."
        };
        for (int i = 0; i < panels.arraySize; i++)
        {
            var panel = (GameObject)panels.GetArrayElementAtIndex(i).objectReferenceValue;
            if (panel == null) continue;
            var root = (RectTransform)panel.transform;
            root.sizeDelta = new Vector2(860f, 620f);
            var background = panel.GetComponent<Image>();
            background.sprite = null;
            background.color = Brown;
            background.raycastTarget = false;
            foreach (Transform child in root)
                if (child.name.EndsWith("Leather Border")) child.gameObject.SetActive(false);
            var outline = panel.GetComponent<Outline>() ?? panel.AddComponent<Outline>();
            outline.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.6f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            Bar(root, "Gold Accent", new Vector2(-351f, 278f), new Vector2(66f, 4f), Gold);
            Label(root, "Brand", "MARISOLE  /  VR BASICS", new Vector2(-75f, 266f), new Vector2(480f, 36f), 23f, Muted);
            Label(root, "Step Label", steps[i], new Vector2(0f, 211f), new Vector2(768f, 34f), 23f, Gold);
            var title = root.Find("Title").GetComponent<TMP_Text>();
            StyleText(title, 46f, Gold, TextAlignmentOptions.MidlineLeft);
            title.text = MariSolePanelCopy.Clean(titles[i]);
            Rect(title.rectTransform, new Vector2(0f, 150f), new Vector2(768f, 80f));
            Bar(root, "Title Divider", new Vector2(0f, 96f), new Vector2(768f, 1.5f), new Color(Gold.r, Gold.g, Gold.b, 0.3f));
            var body = root.Find("Instructions").GetComponent<TMP_Text>();
            StyleText(body, 35f, Cream, TextAlignmentOptions.MidlineLeft);
            body.lineSpacing = 6f;
            body.paragraphSpacing = 4f;
            Rect(body.rectTransform, new Vector2(0f, -32f), new Vector2(768f, 220f));
            if (i == 0) body.text = "Learn to move, turn, select buttons, and grab tools.";
            if (i == 5)
            {
                body.text = "<b>Great job, shoemaker!</b>\nYou're ready for the History and Workshop Modules.\n\nPoint at <b>EXIT TUTORIAL</b>, then press the <b>TRIGGER</b>.";
                body.fontSize = 31f;
                Rect(body.rectTransform, new Vector2(0f, -16f), new Vector2(768f, 200f));
            }
            Bar(root, "Control Hint Surface", new Vector2(0f, -191f), new Vector2(768f, 58f), new Color(0.29f, 0.18f, 0.12f, 1f));
            Label(root, "Control Hint", hints[i], new Vector2(0f, -191f), new Vector2(726f, 50f), 24f, Cream);
            for (int n = 0; n < 4; n++)
                Bar(root, "Lesson Progress " + n, new Vector2(-345f + n * 32f, -266f), new Vector2(22f, 4f),
                    n < i ? Gold : new Color(0.39f, 0.29f, 0.21f, 1f));
            if (i == 5)
            {
                root.Find("Control Hint Surface").gameObject.SetActive(false);
                root.Find("Control Hint").gameObject.SetActive(false);
                var button = data.FindProperty("enterWorkshopButton").objectReferenceValue as Component;
                var buttonRect = (RectTransform)button.transform;
                Rect(buttonRect, new Vector2(0f, -201f), new Vector2(768f, 78f));
                button.GetComponent<Image>().color = Gold;
                button.GetComponent<BoxCollider>().size = new Vector3(768f, 78f, 12f);
                var label = button.GetComponentInChildren<TMP_Text>(true);
                StyleText(label, 30f, Brown, TextAlignmentOptions.Center);
                Rect(label.rectTransform, Vector2.zero, new Vector2(730f, 70f));
                Label(root, "Exit Hint", "Point at the button, then press the trigger", new Vector2(87f, -266f), new Vector2(590f, 34f), 22f, Muted);
            }
            if (guides[i] != null)
                AddControllerGuide(root, guides[i], guideInstructions[i], hints[i], body);
        }
        var countdown = data.FindProperty("countdownText").objectReferenceValue as TMP_Text;
        if (countdown != null)
        {
            StyleText(countdown, 25f, Gold, TextAlignmentOptions.MidlineRight);
            Rect(countdown.rectTransform, new Vector2(132f, -266f), new Vector2(500f, 40f));
            countdown.transform.SetAsLastSibling();
        }
        ConfigureBackgroundMusic(manager);
        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        EditorSceneManager.SaveScene(manager.gameObject.scene);
        Debug.Log("Updated all six tutorial panels and exit button; existing tutorial bindings preserved.");
    }

    public static bool ConfigureBackgroundMusic(MariSoleTutorialManager manager)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Tutorial Audio/Happy Alley.mp3");
        if (clip == null) return false;

        const string name = "Tutorial Background Music";
        var existing = manager.transform.Find(name);
        var musicObject = existing != null ? existing.gameObject : new GameObject(name);
        if (existing == null)
        {
            Undo.RegisterCreatedObjectUndo(musicObject, "Add tutorial background music");
            musicObject.transform.SetParent(manager.transform, false);
        }
        var audio = musicObject.GetComponent<AudioSource>();
        if (audio == null) audio = Undo.AddComponent<AudioSource>(musicObject);
        Undo.RecordObject(audio, "Configure tutorial background music");
        audio.clip = clip;
        audio.loop = true;
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;
        audio.volume = 0.06f;

        var data = new SerializedObject(manager);
        data.FindProperty("backgroundMusic").objectReferenceValue = audio;
        data.ApplyModifiedProperties();
        var welcome = (GameObject)data.FindProperty("panels").GetArrayElementAtIndex(0).objectReferenceValue;
        Undo.RegisterFullObjectHierarchyUndo(welcome, "Add tutorial music credit");
        Label(welcome.transform, "Music Credit",
            "Happy Alley by Kevin MacLeod (incompetech.com)  •  CC BY 4.0  •  creativecommons.org/licenses/by/4.0",
            new Vector2(0f, -292f), new Vector2(768f, 26f), 16f, Muted);
        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        return true;
    }

    private static void AddControllerGuide(RectTransform root, string guide, string instructions, string hint, TMP_Text body)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/TutorialSystem/Controller Guides/{guide}.png");
        if (texture == null)
            throw new InvalidOperationException($"Missing tutorial controller guide: {guide}.png");

        var graphic = Child(root, "Controller Guide", typeof(RawImage)).GetComponent<RawImage>();
        graphic.texture = texture;
        // Frame the callout inside the card while preserving the original Canva file.
        graphic.uvRect = new Rect(0.14f, 0.16f, 0.728f, 0.675f);
        graphic.raycastTarget = false;
        Rect(graphic.rectTransform, new Vector2(193f, -91f), new Vector2(382f, 354f));

        body.text = MariSolePanelCopy.Clean(instructions);
        Rect(body.rectTransform, new Vector2(-204f, -11f), new Vector2(360f, 185f));
        var exitHint = root.Find("Exit Hint");
        if (exitHint != null)
        {
            exitHint.gameObject.SetActive(false);
            var exitButton = root.Find("EXIT TUTORIAL Button");
            Rect((RectTransform)exitButton, new Vector2(-204f, -174f), new Vector2(360f, 78f));
            exitButton.GetComponent<BoxCollider>().size = new Vector3(360f, 78f, 12f);
            Rect(exitButton.GetComponentInChildren<TMP_Text>(true).rectTransform, Vector2.zero, new Vector2(330f, 70f));
            return;
        }
        Bar(root, "Control Hint Surface", new Vector2(-204f, -191f), new Vector2(360f, 58f), new Color(0.29f, 0.18f, 0.12f, 1f));
        Label(root, "Control Hint", hint, new Vector2(-204f, -191f), new Vector2(320f, 50f), 21f, Cream);
    }

    private static void StyleText(TMP_Text text, float size, Color color, TextAlignmentOptions alignment)
    {
        text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/MariSole/Fonts/Fredoka/Fredoka-Regular SDF.asset") ?? text.font;
        text.fontSize = size;
        text.fontStyle = text.name == "Title" ? FontStyles.Bold : FontStyles.Normal;
        text.color = color;
        text.alignment = alignment;
        text.enableAutoSizing = false;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        text.margin = Vector4.zero;
        text.raycastTarget = false;
    }

    private static void Rect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition3D = new Vector3(position.x, position.y, 0f);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        rect.sizeDelta = size;
    }

    private static GameObject Child(Transform parent, string name, Type component)
    {
        var child = parent.Find(name);
        if (child != null) return child.gameObject;
        var go = new GameObject(name, typeof(RectTransform), component);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void Bar(Transform parent, string name, Vector2 position, Vector2 size, Color color)
    {
        var go = Child(parent, name, typeof(Image));
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        Rect((RectTransform)go.transform, position, size);
    }

    private static void Label(Transform parent, string name, string value, Vector2 position, Vector2 size, float fontSize, Color color)
    {
        var go = Child(parent, name, typeof(TextMeshProUGUI));
        var text = go.GetComponent<TMP_Text>();
        text.text = MariSolePanelCopy.Clean(value);
        StyleText(text, fontSize, color, TextAlignmentOptions.MidlineLeft);
        Rect(text.rectTransform, position, size);
    }

    [MenuItem("MariSole/Tutorial/Render Panel Design Preview")]
    public static void RenderPreview()
    {
        var manager = UnityEngine.Object.FindFirstObjectByType<MariSoleTutorialManager>();
        var data = new SerializedObject(manager);
        var panels = data.FindProperty("panels");
        var anchor = (Transform)data.FindProperty("mainPanelAnchor").objectReferenceValue;
        var canvas = anchor.GetComponent<Canvas>();
        var previousCamera = canvas.worldCamera;
        var cameraObject = new GameObject("Temporary Tutorial Preview Camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.065f, 0.045f, 0.035f, 1f);
        camera.cullingMask = 1 << 31;
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 10f;
        camera.orthographicSize = 350f * anchor.lossyScale.y;
        camera.transform.SetPositionAndRotation(anchor.position - anchor.forward * 3f, anchor.rotation);
        var target = new RenderTexture(940, 700, 24);
        var previousTarget = RenderTexture.active;
        var sheet = new Texture2D(2820, 1400, TextureFormat.RGB24, false);
        var objects = anchor.GetComponentsInChildren<Transform>(true);
        var layers = new int[objects.Length];
        var active = new bool[panels.arraySize];
        var timer = (TMP_Text)data.FindProperty("countdownText").objectReferenceValue;
        bool timerActive = timer.gameObject.activeSelf;
        try
        {
            for (int n = 0; n < objects.Length; n++) { layers[n] = objects[n].gameObject.layer; objects[n].gameObject.layer = 31; }
            for (int n = 0; n < panels.arraySize; n++) active[n] = ((GameObject)panels.GetArrayElementAtIndex(n).objectReferenceValue).activeSelf;
            timer.gameObject.SetActive(false);
            canvas.worldCamera = camera;
            camera.targetTexture = target;
            for (int i = 0; i < panels.arraySize; i++)
            {
                for (int n = 0; n < panels.arraySize; n++) ((GameObject)panels.GetArrayElementAtIndex(n).objectReferenceValue).SetActive(n == i);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                var tile = new Texture2D(940, 700, TextureFormat.RGB24, false);
                tile.ReadPixels(new Rect(0, 0, 940, 700), 0, 0);
                tile.Apply();
                sheet.SetPixels((i % 3) * 940, (1 - i / 3) * 700, 940, 700, tile.GetPixels());
                UnityEngine.Object.DestroyImmediate(tile);
            }
            sheet.Apply();
            const string path = "Assets/TutorialSystem/Previews/MariSole_Tutorial_Panel_Design.png";
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Debug.Log("Tutorial panel preview saved to " + path);
        }
        finally
        {
            for (int n = 0; n < panels.arraySize; n++) ((GameObject)panels.GetArrayElementAtIndex(n).objectReferenceValue).SetActive(active[n]);
            for (int n = 0; n < objects.Length; n++) objects[n].gameObject.layer = layers[n];
            timer.gameObject.SetActive(timerActive);
            canvas.worldCamera = previousCamera;
            RenderTexture.active = previousTarget;
            camera.targetTexture = null;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(sheet);
            UnityEngine.Object.DestroyImmediate(cameraObject);
        }
        AssetDatabase.Refresh();
    }
}
