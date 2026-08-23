using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class MariSoleTutorialSceneBuilder
{
    private const string SceneName = "Tutorial Module";
    private static readonly Color Cream = new(0.94f, 0.87f, 0.72f, 0.98f);
    private static readonly Color Brown = new(0.24f, 0.12f, 0.055f, 1f);
    private static readonly Color Leather = new(0.53f, 0.26f, 0.10f, 1f);

    [MenuItem("MariSole/Tutorial/Build VR Tutorial System")]
    public static void Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != SceneName)
        {
            Debug.LogError("Open the 'Tutorial Module' scene before building the tutorial system.");
            return;
        }

        DeleteExisting("TutorialSystem");
        DeleteExisting("TutorialUI");
        DeleteAllExisting("ObjectivesPanel");

        Camera camera = Camera.main;
        GameObject table = FindExact("ToolsGrabbingTable");
        GameObject marker1 = FindExact("Movement Marker #1");
        GameObject marker2 = FindExact("Movement Marker #2") ?? FindExact("Sphere");
        GameObject marker3 = FindExact("Movement Marker #3") ?? FindExact("Movement marker #3");
        if (camera == null || table == null || marker1 == null || marker2 == null || marker3 == null)
        {
            Debug.LogError("Required existing XR camera, tool table, or movement markers were not found. Nothing was changed outside the generated tutorial roots.");
            return;
        }

        GameObject system = new("TutorialSystem");
        Undo.RegisterCreatedObjectUndo(system, "Build MariSole tutorial");
        var manager = system.AddComponent<MariSoleTutorialManager>();

        GameObject panelsRoot = Child(system.transform, "TutorialPanels");
        GameObject markersRoot = Child(system.transform, "MovementMarkers (References Existing Markers)");
        GameObject grabRoot = Child(system.transform, "GrabTutorial");
        GameObject interactionRoot = Child(system.transform, "InteractionTutorial");

        GameObject uiRoot = new("TutorialUI");
        Canvas mainCanvas = CreateWorldCanvas(uiRoot.transform, "Main Tutorial Canvas", new Vector2(820, 610), 0.0018f);
        var panelObjects = new List<GameObject>
        {
            CreatePanel(mainCanvas.transform, "WelcomePanel", "WELCOME TO MARISOLE", "<b>Welcome, Shoemaker!</b>\n\nWelcome to the MariSole virtual shoemaking workshop.\n\nBefore starting, let's learn the basic VR controls.", "START"),
            CreatePanel(mainCanvas.transform, "LookPanel", "LOOK AROUND", "<b>EXPLORE YOUR SURROUNDINGS</b>\n\nMove your head to look around the workshop.\n\nWhen you're ready, look toward the highlighted arrow.", null),
            CreatePanel(mainCanvas.transform, "ControllerPanel", "KNOW YOUR CONTROLLER", "Your VR controllers let you move and interact.\n\n<b>LEFT CONTROLLER</b>\nThumbstick — move around\n\n<b>RIGHT CONTROLLER</b>\nGrip — grab objects\nTrigger — interact", "CONTINUE"),
            CreatePanel(mainCanvas.transform, "MovementPanel", "MOVEMENT", "<b>MOVE AROUND</b>\n\nUse the LEFT THUMBSTICK.\nPush forward and follow the glowing arrows.\n\nReach Marker 1, Marker 2, then Marker 3 in order.", null),
            CreatePanel(mainCanvas.transform, "GrabPanel", "GRAB", "<b>PICK UP AN OBJECT</b>\n\nLook at the highlighted hammer on the tool table.\n\nHold the GRIP button to pick it up. Try it now!", null),
            CreatePanel(mainCanvas.transform, "ReleasePanel", "RELEASE", "<b>LET GO OF THE OBJECT</b>\n\nRelease the GRIP button and place the hammer inside the glowing placement zone on the workbench.", null),
            CreatePanel(mainCanvas.transform, "InteractPanel", "INTERACT", "<b>USE AN OBJECT</b>\n\nPoint at the highlighted tutorial button.\nPress the TRIGGER button to interact.", null),
            CreatePanel(mainCanvas.transform, "CompletePanel", "TUTORIAL COMPLETE", "<b>GREAT JOB, SHOEMAKER!</b>\n\n✓ Look Around   ✓ Move Around\n✓ Grab   ✓ Release   ✓ Interact\n\nYou are ready to begin the shoemaking experience.", "ENTER WORKSHOP")
        };
        mainCanvas.transform.SetParent(panelsRoot.transform, true);

        Canvas objectives = CreateWorldCanvas(uiRoot.transform, "ObjectivesPanel", new Vector2(455, 610), 0.00086f);
        objectives.transform.SetParent(camera.transform, false);
        objectives.transform.localPosition = new Vector3(-0.78f, -0.18f, 1.8f);
        objectives.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
        Image objectiveBackground = objectives.gameObject.AddComponent<Image>();
        objectiveBackground.color = Cream;
        AddFrame(objectives.transform);
        TMP_Text objectiveTitle = Text(objectives.transform, "Title", "TUTORIAL OBJECTIVES", 35, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(objectiveTitle.rectTransform, new Vector2(0, 230), new Vector2(410, 70));
        TMP_Text objectiveList = Text(objectives.transform, "Objectives", string.Empty, 28, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        objectiveList.richText = true;
        SetRect(objectiveList.rectTransform, new Vector2(16, -10), new Vector2(385, 390));
        TMP_Text progress = Text(objectives.transform, "Progress", "Progress: 0 / 7", 31, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(progress.rectTransform, new Vector2(0, -250), new Vector2(400, 60));

        EnsureEventSystem(uiRoot.transform);

        GameObject arrowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/3D RightArrow.fbx");
        GameObject[] markerObjects = { marker1, marker2, marker3 };
        var markers = new MariSoleMovementMarker[3];
        for (int i = 0; i < markerObjects.Length; i++)
        {
            GameObject markerObject = markerObjects[i];
            markerObject.name = $"Movement Marker #{i + 1}";
            Transform previousArrow = markerObject.transform.Find($"Existing Arrow Asset - Marker {i + 1}");
            if (previousArrow != null) Object.DestroyImmediate(previousArrow.gameObject);
            Collider collider = markerObject.GetComponent<Collider>() ?? markerObject.AddComponent<SphereCollider>();
            collider.isTrigger = true;

            GameObject arrow = arrowPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(arrowPrefab, markerObject.transform)
                : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arrow.name = $"Existing Arrow Asset - Marker {i + 1}";
            arrow.transform.SetParent(markerObject.transform, false);
            arrow.transform.localPosition = new Vector3(0, 8f, 0);
            arrow.transform.localRotation = Quaternion.Euler(0, 0, 90);
            arrow.transform.localScale = Vector3.one * 24f;

            MariSoleMovementMarker previousMarker = markerObject.GetComponent<MariSoleMovementMarker>();
            if (previousMarker != null) Object.DestroyImmediate(previousMarker);
            markers[i] = markerObject.AddComponent<MariSoleMovementMarker>();
            markers[i].Configure(manager, i, arrow);
            GameObject reference = Child(markersRoot.transform, $"Marker {i + 1} → {markerObject.name}");
            reference.transform.position = markerObject.transform.position;
        }

        GameObject lookTarget = Child(system.transform, "Look Target (Marker 1 Arrow)");
        lookTarget.transform.position = marker1.transform.position + Vector3.up * 1.35f;

        GameObject hammer = table.transform.Find("Hammer")?.gameObject;
        if (hammer == null) hammer = table.transform.GetChild(0).gameObject;
        ConfigureAllTableTools(table);
        XRGrabInteractable grab = hammer.GetComponent<XRGrabInteractable>();
        DeleteChildrenNamed(hammer.transform, "GRAB Indicator");
        GameObject grabIndicator = CreateIndicator(hammer.transform, "GRAB Indicator", arrowPrefab, "GRAB");
        MariSoleHighlight previousHighlight = hammer.GetComponent<MariSoleHighlight>();
        if (previousHighlight != null) Object.DestroyImmediate(previousHighlight);
        MariSoleHighlight grabHighlight = hammer.AddComponent<MariSoleHighlight>();
        grabHighlight.Configure(grabIndicator);

        GameObject grabReference = Child(grabRoot.transform, $"Tutorial Grab Target → {hammer.name}");
        grabReference.transform.position = hammer.transform.position;
        GameObject zoneObject = Child(grabRoot.transform, "PlacementZone");
        zoneObject.transform.position = table.transform.position + new Vector3(0f, 0.48f, 0f);
        BoxCollider zoneCollider = zoneObject.AddComponent<BoxCollider>();
        zoneCollider.isTrigger = true;
        zoneCollider.size = new Vector3(2.35f, 0.45f, 1.35f);
        var zone = zoneObject.AddComponent<MariSolePlacementZone>();
        zone.Configure(hammer.transform);
        AddZoneVisual(zoneObject.transform, new Vector3(2.35f, 0.025f, 1.35f));

        GameObject interaction = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        interaction.name = "InteractionTarget";
        interaction.transform.SetParent(interactionRoot.transform, false);
        interaction.transform.position = table.transform.position + new Vector3(0.95f, 0.62f, 0f);
        interaction.transform.localScale = new Vector3(0.22f, 0.08f, 0.22f);
        interaction.GetComponent<Renderer>().sharedMaterial = CreateMaterial("TutorialInteractionLeather", Leather, true);
        XRSimpleInteractable simple = interaction.AddComponent<XRSimpleInteractable>();
        GameObject interactIndicator = CreateIndicator(interaction.transform, "INTERACT Indicator", arrowPrefab, "INTERACT");
        MariSoleHighlight interactHighlight = interaction.AddComponent<MariSoleHighlight>();
        interactHighlight.Configure(interactIndicator);

        SerializedObject serialized = new(manager);
        serialized.FindProperty("playerCamera").objectReferenceValue = camera;
        serialized.FindProperty("mainPanelAnchor").objectReferenceValue = mainCanvas.transform;
        serialized.FindProperty("objectivesCanvas").objectReferenceValue = objectives.gameObject;
        serialized.FindProperty("objectivesText").objectReferenceValue = objectiveList;
        serialized.FindProperty("progressText").objectReferenceValue = progress;
        SerializedProperty panels = serialized.FindProperty("panels");
        panels.arraySize = panelObjects.Count;
        for (int i = 0; i < panelObjects.Count; i++) panels.GetArrayElementAtIndex(i).objectReferenceValue = panelObjects[i];
        serialized.FindProperty("startButton").objectReferenceValue = panelObjects[0].GetComponentInChildren<Button>(true);
        serialized.FindProperty("continueButton").objectReferenceValue = panelObjects[2].GetComponentInChildren<Button>(true);
        serialized.FindProperty("enterWorkshopButton").objectReferenceValue = panelObjects[7].GetComponentInChildren<Button>(true);
        serialized.FindProperty("lookTarget").objectReferenceValue = lookTarget.transform;
        SerializedProperty markerArray = serialized.FindProperty("movementMarkers");
        markerArray.arraySize = 3;
        for (int i = 0; i < 3; i++) markerArray.GetArrayElementAtIndex(i).objectReferenceValue = markers[i];
        serialized.FindProperty("grabTarget").objectReferenceValue = grab;
        serialized.FindProperty("placementZone").objectReferenceValue = zone;
        serialized.FindProperty("interactionTarget").objectReferenceValue = simple;
        serialized.FindProperty("grabHighlight").objectReferenceValue = grabHighlight;
        serialized.FindProperty("interactionHighlight").objectReferenceValue = interactHighlight;
        serialized.FindProperty("nextSceneName").stringValue = "Workshop Module";
        serialized.ApplyModifiedPropertiesWithoutUndo();

        mainCanvas.transform.position = camera.transform.position + camera.transform.forward * 2.25f;
        mainCanvas.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized, Vector3.up);

        EnsureBuildScenes();
        ConfigureHandPokeInteractorsInternal();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = system;
        Debug.Log("MariSole VR Tutorial System built and saved. Existing workshop geometry, lighting, materials, and environment assets were not modified.");
    }

    [MenuItem("MariSole/Tutorial/Configure Hand Poke Interactors")]
    public static void ConfigureHandPokeInteractors()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != SceneName)
        {
            Debug.LogError("Open the 'Tutorial Module' scene before configuring hand poke interaction.");
            return;
        }

        if (!ConfigureHandPokeInteractorsInternal())
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Left and right XR Poke Interactors are aligned to the animated index fingertips and saved.");
    }

    private static bool ConfigureHandPokeInteractorsInternal()
    {
        XRPokeInteractor leftPoke = FindExact("Poke Interactor", "Left Controller")?.GetComponent<XRPokeInteractor>();
        XRPokeInteractor rightPoke = FindExact("Poke Interactor", "Right Controller")?.GetComponent<XRPokeInteractor>();
        Transform leftTip = FindExact("hands:b_l_index_ignore")?.transform;
        Transform rightTip = FindExact("hands:b_r_index_ignore")?.transform;

        if (leftPoke == null || rightPoke == null || leftTip == null || rightTip == null)
        {
            Debug.LogError("Could not find both XR Poke Interactors and animated index fingertip bones.");
            return false;
        }

        ConfigurePoke(leftPoke, leftTip, "Left Hand Index Poke Point");
        ConfigurePoke(rightPoke, rightTip, "Right Hand Index Poke Point");
        return true;
    }

    private static void ConfigurePoke(XRPokeInteractor poke, Transform fingertip, string pointName)
    {
        DeleteChildrenNamed(fingertip, pointName);
        GameObject point = Child(fingertip, pointName);
        point.transform.localPosition = Vector3.zero;
        point.transform.localRotation = Quaternion.identity;
        point.transform.localScale = Vector3.one;

        Undo.RecordObject(poke, "Align XR poke to hand fingertip");
        poke.attachTransform = point.transform;
        poke.pokeDepth = 0.08f;
        poke.pokeWidth = 0.012f;
        poke.pokeSelectWidth = 0.018f;
        poke.pokeHoverRadius = 0.02f;
        poke.pokeInteractionOffset = 0.003f;
        poke.enableUIInteraction = true;
        poke.clickUIOnDown = true;
        EditorUtility.SetDirty(poke);
    }

    private static void ConfigureAllTableTools(GameObject table)
    {
        foreach (Transform child in table.transform)
        {
            GameObject tool = child.gameObject;
            Rigidbody body = tool.GetComponent<Rigidbody>();
            if (body == null)
                body = Undo.AddComponent<Rigidbody>(tool);
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (tool.GetComponentInChildren<Collider>(true) == null)
                AddBoundsCollider(tool);
            if (tool.GetComponent<XRGrabInteractable>() == null)
                Undo.AddComponent<XRGrabInteractable>(tool);

            if (tool.name.ToLowerInvariant().Contains("scissor") && tool.transform.Find("CutPoint") == null)
            {
                GameObject cutPoint = Child(tool.transform, "CutPoint");
                Renderer[] bladeRenderers = tool.GetComponentsInChildren<Renderer>(true);
                if (bladeRenderers.Length > 0)
                {
                    Vector3 center = Vector3.zero;
                    foreach (Renderer bladeRenderer in bladeRenderers) center += bladeRenderer.bounds.center;
                    cutPoint.transform.position = center / bladeRenderers.Length;
                }
            }
        }
    }

    private static void AddBoundsCollider(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return;
        Bounds bounds = new(root.transform.InverseTransformPoint(renderers[0].bounds.center), Vector3.zero);
        foreach (Renderer renderer in renderers)
        {
            Bounds wb = renderer.bounds;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                bounds.Encapsulate(root.transform.InverseTransformPoint(wb.center + Vector3.Scale(wb.extents, new Vector3(x, y, z))));
        }
        BoxCollider collider = root.AddComponent<BoxCollider>();
        collider.center = bounds.center;
        collider.size = bounds.size;
    }

    private static Canvas CreateWorldCanvas(Transform parent, string name, Vector2 size, float scale)
    {
        GameObject go = Child(parent, name, typeof(RectTransform));
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        go.AddComponent<CanvasScaler>();
        go.AddComponent<GraphicRaycaster>();
        go.AddComponent<TrackedDeviceGraphicRaycaster>();
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.localScale = Vector3.one * scale;
        return canvas;
    }

    private static GameObject CreatePanel(Transform parent, string name, string title, string body, string buttonLabel)
    {
        GameObject panel = Child(parent, name, typeof(Image));
        panel.GetComponent<Image>().color = Cream;
        SetRect(panel.GetComponent<RectTransform>(), Vector2.zero, new Vector2(800, 590));
        AddFrame(panel.transform);
        TMP_Text heading = Text(panel.transform, "Title", title, 53, FontStyles.Bold, TextAlignmentOptions.Center);
        heading.color = Brown;
        SetRect(heading.rectTransform, new Vector2(0, 210), new Vector2(720, 90));
        TMP_Text copy = Text(panel.transform, "Instructions", body, 34, FontStyles.Normal, TextAlignmentOptions.Center);
        copy.color = Brown;
        copy.richText = true;
        SetRect(copy.rectTransform, buttonLabel == null ? new Vector2(0, -30) : new Vector2(0, 12), new Vector2(700, buttonLabel == null ? 390 : 315));
        if (buttonLabel != null)
        {
            GameObject buttonObject = Child(panel.transform, buttonLabel + " Button", typeof(Image), typeof(Button));
            Image image = buttonObject.GetComponent<Image>();
            image.color = Leather;
            SetRect(buttonObject.GetComponent<RectTransform>(), new Vector2(0, -220), new Vector2(360, 82));
            TMP_Text label = Text(buttonObject.transform, "Label", buttonLabel, 35, FontStyles.Bold, TextAlignmentOptions.Center);
            label.color = Color.white;
            label.raycastTarget = false;
            SetRect(label.rectTransform, Vector2.zero, new Vector2(340, 70));
        }
        panel.SetActive(false);
        return panel;
    }

    private static TMP_Text Text(Transform parent, string name, string value, float size, FontStyles style, TextAlignmentOptions alignment)
    {
        GameObject go = Child(parent, name, typeof(TextMeshProUGUI));
        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = Brown;
        text.raycastTarget = false;
        return text;
    }

    private static void AddFrame(Transform parent)
    {
        CreateBorder(parent, "Top Leather Border", new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -15), new Vector2(0, 15));
        CreateBorder(parent, "Bottom Leather Border", new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -15), new Vector2(0, 15), true);
        CreateBorder(parent, "Left Leather Border", new Vector2(0, 0), new Vector2(0, 1), new Vector2(-15, 0), new Vector2(15, 0));
        CreateBorder(parent, "Right Leather Border", new Vector2(1, 0), new Vector2(1, 1), new Vector2(-15, 0), new Vector2(15, 0));
    }

    private static void CreateBorder(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax, bool bottom = false)
    {
        GameObject border = Child(parent, name, typeof(Image));
        Image image = border.GetComponent<Image>();
        image.color = Leather;
        image.raycastTarget = false;
        RectTransform rect = border.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(0.5f, 0.5f);
        if (name.StartsWith("Top")) rect.anchoredPosition = new Vector2(0, parent.GetComponent<RectTransform>().rect.height * 0.5f - 15);
        else if (bottom) rect.anchoredPosition = new Vector2(0, -parent.GetComponent<RectTransform>().rect.height * 0.5f + 15);
        else rect.offsetMin = offsetMin;
        if (!name.StartsWith("Top") && !bottom) rect.offsetMax = offsetMax;
        if (name.StartsWith("Top") || bottom) rect.sizeDelta = new Vector2(0, 30);
        else rect.sizeDelta = new Vector2(30, 0);
    }

    private static void AddZoneVisual(Transform parent, Vector3 scale)
    {
        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.name = "Glowing Placement Area";
        visual.transform.SetParent(parent, false);
        visual.transform.localScale = scale;
        visual.GetComponent<Renderer>().sharedMaterial = CreateMaterial("TutorialPlacementGlow", new Color(0.15f, 0.8f, 0.35f, 0.38f), true);
    }

    private static GameObject CreateIndicator(Transform parent, string name, GameObject arrowPrefab, string label)
    {
        GameObject indicator = Child(parent, name);
        indicator.transform.localPosition = Vector3.up * 0.5f;
        GameObject arrow = arrowPrefab != null ? (GameObject)PrefabUtility.InstantiatePrefab(arrowPrefab, indicator.transform) : null;
        if (arrow != null)
        {
            arrow.name = "3D Arrow";
            arrow.transform.localPosition = Vector3.zero;
            arrow.transform.localRotation = Quaternion.Euler(0, 0, 90);
            arrow.transform.localScale = Vector3.one * 10f;
        }
        Canvas labelCanvas = CreateWorldCanvas(indicator.transform, label + " Label", new Vector2(300, 90), 0.0015f);
        labelCanvas.transform.localPosition = Vector3.up * 0.3f;
        TMP_Text text = Text(labelCanvas.transform, "Text", label, 42, FontStyles.Bold, TextAlignmentOptions.Center);
        text.color = new Color(1f, 0.68f, 0.12f);
        SetRect(text.rectTransform, Vector2.zero, new Vector2(300, 90));
        return indicator;
    }

    private static Material CreateMaterial(string name, Color color, bool emission)
    {
        string folder = "Assets/TutorialSystem/Materials";
        if (!AssetDatabase.IsValidFolder("Assets/TutorialSystem")) AssetDatabase.CreateFolder("Assets", "TutorialSystem");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/TutorialSystem", "Materials");
        string path = $"{folder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.color = color;
        if (emission)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 1.6f);
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void EnsureEventSystem(Transform parent)
    {
        EventSystem current = Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (current != null) return;
        GameObject eventSystem = Child(parent, "XR UI EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        eventSystem.GetComponent<XRUIInputModule>().enableXRInput = true;
    }

    private static void EnsureBuildScenes()
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        AddBuildScene(scenes, "Assets/Scenes/Tutorial Module.unity");
        AddBuildScene(scenes, "Assets/Scenes/Workshop Module.unity");
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static void AddBuildScene(List<EditorBuildSettingsScene> scenes, string path)
    {
        int index = scenes.FindIndex(scene => scene.path == path);
        if (index >= 0) scenes[index] = new EditorBuildSettingsScene(path, true);
        else scenes.Add(new EditorBuildSettingsScene(path, true));
    }

    private static GameObject Child(Transform parent, string name, params System.Type[] components)
    {
        GameObject go = components.Length == 0 ? new GameObject(name) : new GameObject(name, components);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void SetRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void DeleteExisting(string name)
    {
        GameObject existing = GameObject.Find(name);
        if (existing != null) Undo.DestroyObjectImmediate(existing);
    }

    private static GameObject FindExact(string name)
    {
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.name == name)
                return candidate.gameObject;
        return null;
    }

    private static GameObject FindExact(string name, string ancestorName)
    {
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (candidate.name != name) continue;
            Transform ancestor = candidate.parent;
            while (ancestor != null)
            {
                if (ancestor.name == ancestorName) return candidate.gameObject;
                ancestor = ancestor.parent;
            }
        }
        return null;
    }

    private static void DeleteAllExisting(string name)
    {
        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Transform candidate in all)
            if (candidate != null && candidate.name == name)
                Object.DestroyImmediate(candidate.gameObject);
    }

    private static void DeleteChildrenNamed(Transform parent, string name)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            if (parent.GetChild(i).name == name)
                Object.DestroyImmediate(parent.GetChild(i).gameObject);
    }
}
