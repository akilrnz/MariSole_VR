#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Adds the Inspector-driven History Tour System to the History Module scene.
/// The automatic pass is idempotent; the menu command is available as a fallback.
/// </summary>
[InitializeOnLoad]
public static class HistoryTourSystemSceneInstaller
{
    private const string HistoryScenePath = "Assets/Scenes/History Module.unity";
    private const string SystemObjectName = "History Tour System";

    static HistoryTourSystemSceneInstaller()
    {
        EditorApplication.delayCall += () => TryInstallInOpenHistoryScene();
        EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
    }

    [MenuItem("MariSole/History/Add History Tour System to Open Scene")]
    private static void InstallFromMenu()
    {
        if (!TryInstallInOpenHistoryScene())
        {
            Debug.LogWarning(
                "Open Assets/Scenes/History Module.unity before adding the History Tour System.");
        }
    }

    private static void OnActiveSceneChanged(Scene previous, Scene current) =>
        TryInstallInOpenHistoryScene();

    private static bool TryInstallInOpenHistoryScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return false;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != HistoryScenePath)
            return false;

        foreach (HistoryTourSystem existing in Object.FindObjectsByType<HistoryTourSystem>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (existing != null && existing.gameObject.scene == scene)
            {
                EnsureInspectorDefaults(existing, scene);
                ConfigureStandOne(existing, scene);
                ConfigureStandTwo(existing, scene);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 2, 3);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 3, 4);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 4, 5);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 5, 6);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 6, 7);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 7, 8);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 8, 9);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 9, 10);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 10, 11);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 11, 12);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 12, 13);
                HistoryTourRouteAuthoring.ConfigureRoute(existing, scene, 13, 14);
                ConfigureDynamicNavigation(existing, scene);
                ConfigureCompletionPresentation(existing, scene);
                return true;
            }
        }

        GameObject systemObject = new(SystemObjectName);
        Undo.RegisterCreatedObjectUndo(systemObject, "Add History Tour System");

        AudioSource narrationSource = systemObject.AddComponent<AudioSource>();
        narrationSource.playOnAwake = false;
        narrationSource.loop = false;
        narrationSource.spatialBlend = 0f;

        HistoryTourSystem system = systemObject.AddComponent<HistoryTourSystem>();
        SerializedObject serializedSystem = new(system);
        serializedSystem.FindProperty("narrationSource").objectReferenceValue = narrationSource;
        serializedSystem.FindProperty("tourStops").arraySize = 14;
        serializedSystem.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = systemObject;
        EditorGUIUtility.PingObject(systemObject);

        Debug.Log("Added History Tour System to the History Module scene.", systemObject);
        ConfigureStandOne(system, scene);
        ConfigureStandTwo(system, scene);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 2, 3);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 3, 4);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 4, 5);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 5, 6);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 6, 7);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 7, 8);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 8, 9);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 9, 10);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 10, 11);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 11, 12);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 12, 13);
        HistoryTourRouteAuthoring.ConfigureRoute(system, scene, 13, 14);
        ConfigureDynamicNavigation(system, scene);
        ConfigureCompletionPresentation(system, scene);
        return true;
    }

    private static void EnsureInspectorDefaults(HistoryTourSystem system, Scene scene)
    {
        bool changed = false;
        AudioSource narrationSource = system.GetComponent<AudioSource>();
        if (narrationSource == null)
        {
            narrationSource = Undo.AddComponent<AudioSource>(system.gameObject);
            narrationSource.playOnAwake = false;
            narrationSource.loop = false;
            narrationSource.spatialBlend = 0f;
            changed = true;
        }

        SerializedObject serializedSystem = new(system);
        SerializedProperty sourceProperty = serializedSystem.FindProperty("narrationSource");
        if (sourceProperty.objectReferenceValue == null)
        {
            sourceProperty.objectReferenceValue = narrationSource;
            changed = true;
        }

        SerializedProperty stopsProperty = serializedSystem.FindProperty("tourStops");
        if (stopsProperty.arraySize < 14)
        {
            stopsProperty.arraySize = 14;
            changed = true;
        }

        if (!changed)
            return;

        serializedSystem.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void ConfigureStandOne(HistoryTourSystem system, Scene scene)
    {
        GameObject standRoot = GameObject.Find("INFOSTAND1");
        if (standRoot == null || standRoot.scene != scene)
            return;

        HistoryTourGuidance guidance = standRoot.GetComponentInChildren<HistoryTourGuidance>(true);
        if (guidance == null)
            return;

        HistoryTourStop selectedStop = null;
        foreach (HistoryTourStop candidate in standRoot.GetComponentsInChildren<HistoryTourStop>(true))
        {
            SerializedObject serializedCandidate = new(candidate);
            int displayNumber = serializedCandidate.FindProperty("displayNumber").intValue;
            AudioClip narration = serializedCandidate.FindProperty("narration").objectReferenceValue as AudioClip;
            if (displayNumber == 1 && narration != null)
            {
                selectedStop = candidate;
                break;
            }
        }

        if (selectedStop == null)
        {
            Debug.LogWarning(
                "Stand 1 guidance was found, but no narrated History Tour Stop was found under INFOSTAND1.",
                standRoot);
            return;
        }

        bool changed = false;
        SerializedObject serializedStop = new(selectedStop);
        SerializedProperty guidanceProperty = serializedStop.FindProperty("guidance");
        if (guidanceProperty.objectReferenceValue != guidance)
        {
            guidanceProperty.objectReferenceValue = guidance;
            serializedStop.ApplyModifiedPropertiesWithoutUndo();
            changed = true;
        }

        SerializedObject serializedSystem = new(system);
        SerializedProperty stopsProperty = serializedSystem.FindProperty("tourStops");
        if (stopsProperty.arraySize != 14)
        {
            stopsProperty.arraySize = 14;
            changed = true;
        }
        if (stopsProperty.GetArrayElementAtIndex(0).objectReferenceValue != selectedStop)
        {
            stopsProperty.GetArrayElementAtIndex(0).objectReferenceValue = selectedStop;
            changed = true;
        }
        if (changed)
            serializedSystem.ApplyModifiedPropertiesWithoutUndo();

        SerializedObject serializedGuidance = new(guidance);
        GameObject destinationArrow = serializedGuidance
            .FindProperty("destinationArrowPoint")
            .objectReferenceValue as GameObject;
        if (destinationArrow != null &&
            destinationArrow.GetComponent<FloatingArrowAnimation>() == null)
        {
            Undo.AddComponent<FloatingArrowAnimation>(destinationArrow);
            changed = true;
        }

        Transform triggerTransform = standRoot.transform.Find("Narration Trigger 1");
        if (triggerTransform == null)
        {
            GameObject triggerObject = new("Narration Trigger 1");
            Undo.RegisterCreatedObjectUndo(triggerObject, "Create Stand 1 Narration Trigger");
            triggerObject.transform.SetParent(standRoot.transform, true);

            Vector3 destination = destinationArrow != null
                ? destinationArrow.transform.position
                : standRoot.transform.position;
            triggerObject.transform.position = new Vector3(
                destination.x,
                standRoot.transform.position.y + 1f,
                destination.z);

            BoxCollider triggerCollider = triggerObject.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            triggerCollider.size = new Vector3(1.5f, 2f, 1.5f);

            HistoryNarrationTrigger trigger = triggerObject.AddComponent<HistoryNarrationTrigger>();
            trigger.Configure(system, selectedStop);
            changed = true;
        }

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Configured Stand 1 guidance, destination animation, trigger, and tour order.", standRoot);
    }

    private static void ConfigureStandTwo(HistoryTourSystem system, Scene scene)
    {
        GameObject standOne = GameObject.Find("INFOSTAND1");
        GameObject standTwo = GameObject.Find("INFOSTAND2");
        if (standOne == null || standTwo == null ||
            standOne.scene != scene || standTwo.scene != scene)
        {
            return;
        }

        HistoryTourGuidance standOneGuidance =
            standOne.GetComponentInChildren<HistoryTourGuidance>(true);
        HistoryTourStop standTwoStop = FindNarratedStop(standTwo, 2);
        if (standOneGuidance == null || standTwoStop == null)
        {
            Debug.LogWarning(
                "Could not configure Stand 2: Stand 1 guidance or Stand 2 narration is missing.",
                standTwo);
            return;
        }

        SerializedObject serializedStandOneGuidance = new(standOneGuidance);
        GameObject standOnePath = serializedStandOneGuidance
            .FindProperty("directionPath")
            .objectReferenceValue as GameObject;
        GameObject standOneDestination = serializedStandOneGuidance
            .FindProperty("destinationArrowPoint")
            .objectReferenceValue as GameObject;
        if (standOnePath == null || standOnePath.transform.childCount == 0 ||
            standOneDestination == null)
        {
            Debug.LogWarning("Stand 1 does not contain reusable path/destination arrow visuals.", standOne);
            return;
        }

        bool changed = false;
        Transform guidanceTransform = standTwo.transform.Find("Guidance To Stand 2");
        GameObject guidanceObject;
        if (guidanceTransform == null)
        {
            guidanceObject = new GameObject("Guidance To Stand 2");
            Undo.RegisterCreatedObjectUndo(guidanceObject, "Create Guidance To Stand 2");
            guidanceObject.transform.SetParent(standTwo.transform, false);
            guidanceTransform = guidanceObject.transform;
            changed = true;
        }
        else
        {
            guidanceObject = guidanceTransform.gameObject;
        }

        Transform pathTransform = guidanceTransform.Find("Direction Path");
        GameObject pathObject;
        if (pathTransform == null)
        {
            pathObject = new GameObject("Direction Path");
            Undo.RegisterCreatedObjectUndo(pathObject, "Create Stand 2 Direction Path");
            pathObject.transform.SetParent(guidanceTransform, false);
            pathTransform = pathObject.transform;
            changed = true;
        }
        else
        {
            pathObject = pathTransform.gameObject;
        }

        if (pathTransform.childCount == 0)
        {
            Transform templateArrow = standOnePath.transform.GetChild(0);
            Transform firstArrow = standOnePath.transform.GetChild(0);
            Transform lastArrow = standOnePath.transform.GetChild(
                standOnePath.transform.childCount - 1);

            Transform standOneTrigger = standOne.transform.Find("Narration Trigger 1");
            Vector3 start = standOneTrigger != null
                ? standOneTrigger.position
                : standOne.transform.position;
            Vector3 end = standTwo.transform.position;
            Vector3 newDirection = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
            Vector3 oldDirection = Vector3.ProjectOnPlane(
                lastArrow.position - firstArrow.position,
                Vector3.up).normalized;
            Quaternion rotationDelta = oldDirection.sqrMagnitude > 0.01f &&
                                       newDirection.sqrMagnitude > 0.01f
                ? Quaternion.FromToRotation(oldDirection, newDirection)
                : Quaternion.identity;

            int arrowCount = Mathf.Max(2, standOnePath.transform.childCount);
            for (int i = 0; i < arrowCount; i++)
            {
                GameObject arrow = Object.Instantiate(templateArrow.gameObject, pathTransform);
                arrow.name = i == 0 ? "Direction Path Arrow" : $"Direction Path Arrow ({i})";
                Undo.RegisterCreatedObjectUndo(arrow, "Add Stand 2 Path Arrow");

                float t = (i + 1f) / (arrowCount + 1f);
                Vector3 position = Vector3.Lerp(start, end, t);
                position.y = templateArrow.position.y;
                arrow.transform.SetPositionAndRotation(
                    position,
                    rotationDelta * templateArrow.rotation);
            }
            changed = true;
        }

        Transform destinationTransform = guidanceTransform.Find("Destination Arrow Point");
        GameObject destinationObject;
        if (destinationTransform == null)
        {
            destinationObject = Object.Instantiate(standOneDestination, guidanceTransform);
            destinationObject.name = "Destination Arrow Point";
            Undo.RegisterCreatedObjectUndo(destinationObject, "Create Stand 2 Destination Arrow");
            destinationTransform = destinationObject.transform;

            Vector3 relativePosition = standOne.transform.InverseTransformPoint(
                standOneDestination.transform.position);
            Quaternion relativeRotation = Quaternion.Inverse(standOne.transform.rotation) *
                                          standOneDestination.transform.rotation;
            destinationTransform.SetPositionAndRotation(
                standTwo.transform.TransformPoint(relativePosition),
                standTwo.transform.rotation * relativeRotation);
            changed = true;
        }
        else
        {
            destinationObject = destinationTransform.gameObject;
        }

        if (destinationObject.GetComponent<FloatingArrowAnimation>() == null)
        {
            Undo.AddComponent<FloatingArrowAnimation>(destinationObject);
            changed = true;
        }

        HistoryTourGuidance standTwoGuidance =
            guidanceObject.GetComponent<HistoryTourGuidance>();
        if (standTwoGuidance == null)
        {
            standTwoGuidance = Undo.AddComponent<HistoryTourGuidance>(guidanceObject);
            changed = true;
        }

        SerializedObject serializedStandTwoGuidance = new(standTwoGuidance);
        serializedStandTwoGuidance.FindProperty("directionPath").objectReferenceValue = pathObject;
        serializedStandTwoGuidance.FindProperty("destinationArrowPoint").objectReferenceValue =
            destinationObject;
        serializedStandTwoGuidance.ApplyModifiedPropertiesWithoutUndo();

        SerializedObject serializedStop = new(standTwoStop);
        serializedStop.FindProperty("guidance").objectReferenceValue = standTwoGuidance;
        serializedStop.ApplyModifiedPropertiesWithoutUndo();

        Transform triggerTransform = standTwo.transform.Find("Narration Trigger 2");
        if (triggerTransform == null)
        {
            GameObject triggerObject = new("Narration Trigger 2");
            Undo.RegisterCreatedObjectUndo(triggerObject, "Create Stand 2 Narration Trigger");
            triggerObject.transform.SetParent(standTwo.transform, true);
            triggerObject.transform.position = new Vector3(
                destinationTransform.position.x,
                standTwo.transform.position.y + 1f,
                destinationTransform.position.z);

            BoxCollider triggerCollider = triggerObject.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            triggerCollider.size = new Vector3(1.5f, 2f, 1.5f);

            HistoryNarrationTrigger trigger = triggerObject.AddComponent<HistoryNarrationTrigger>();
            trigger.Configure(system, standTwoStop);
            changed = true;
        }

        SerializedObject serializedSystem = new(system);
        SerializedProperty stopsProperty = serializedSystem.FindProperty("tourStops");
        if (stopsProperty.arraySize != 14)
            stopsProperty.arraySize = 14;
        stopsProperty.GetArrayElementAtIndex(1).objectReferenceValue = standTwoStop;
        serializedSystem.ApplyModifiedPropertiesWithoutUndo();

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = guidanceObject;
        Debug.Log("Configured the route from Stand 1 to Stand 2.", guidanceObject);
    }

    private static HistoryTourStop FindNarratedStop(GameObject standRoot, int displayNumber)
    {
        foreach (HistoryTourStop candidate in standRoot.GetComponentsInChildren<HistoryTourStop>(true))
        {
            SerializedObject serializedCandidate = new(candidate);
            if (serializedCandidate.FindProperty("displayNumber").intValue != displayNumber)
                continue;

            if (serializedCandidate.FindProperty("narration").objectReferenceValue is AudioClip)
                return candidate;
        }

        return null;
    }

    private static void ConfigureDynamicNavigation(HistoryTourSystem system, Scene scene)
    {
        bool changed = false;
        foreach (HistoryTourGuidance guidance in Object.FindObjectsByType<HistoryTourGuidance>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (guidance == null || guidance.gameObject.scene != scene)
                continue;

            SerializedObject serializedGuidance = new(guidance);
            GameObject pathObject = serializedGuidance
                .FindProperty("directionPath")
                .objectReferenceValue as GameObject;
            GameObject destinationObject = serializedGuidance
                .FindProperty("destinationArrowPoint")
                .objectReferenceValue as GameObject;
            if (pathObject == null || destinationObject == null)
                continue;

            DynamicDirectionPath dynamicPath = pathObject.GetComponent<DynamicDirectionPath>();
            if (dynamicPath == null)
            {
                dynamicPath = Undo.AddComponent<DynamicDirectionPath>(pathObject);
                changed = true;
            }

            SerializedObject serializedPath = new(dynamicPath);
            SerializedProperty destinationProperty = serializedPath.FindProperty("destination");
            if (destinationProperty.objectReferenceValue != destinationObject.transform)
            {
                destinationProperty.objectReferenceValue = destinationObject.transform;
                serializedPath.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }
        }

        NavMeshSurface surface = system.GetComponent<NavMeshSurface>();
        if (surface == null)
        {
            surface = Undo.AddComponent<NavMeshSurface>(system.gameObject);
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            surface.layerMask = ~0;
            changed = true;
        }

        if (surface.navMeshData == null)
        {
            surface.BuildNavMesh();
            if (surface.navMeshData != null)
            {
                const string navMeshFolder = "Assets/Scenes/History Module";
                if (!AssetDatabase.IsValidFolder(navMeshFolder))
                    AssetDatabase.CreateFolder("Assets/Scenes", "History Module");

                const string navMeshAssetPath =
                    "Assets/Scenes/History Module/NavMesh-History Tour System.asset";
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(navMeshAssetPath) == null)
                    AssetDatabase.CreateAsset(surface.navMeshData, navMeshAssetPath);
                AssetDatabase.SaveAssets();
                changed = true;
            }
            else
            {
                Debug.LogWarning("History Tour NavMesh bake produced no data.", system);
            }
        }

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Configured dynamic History Tour arrow paths and baked the NavMesh.", system);
    }

    private static void ConfigureCompletionPresentation(HistoryTourSystem system, Scene scene)
    {
        bool changed = false;
        Transform panelTransform = system.transform.Find("History Tour Complete Panel");
        GameObject panelObject;
        TextMeshProUGUI messageText;

        if (panelTransform == null)
        {
            panelObject = new GameObject(
                "History Tour Complete Panel",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler));
            Undo.RegisterCreatedObjectUndo(panelObject, "Create History Tour Complete Panel");
            panelTransform = panelObject.transform;
            panelTransform.SetParent(system.transform, false);

            Canvas canvas = panelObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;

            RectTransform panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(720f, 360f);
            panelRect.localScale = Vector3.one * 0.0015f;

            CanvasScaler scaler = panelObject.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 12f;

            GameObject backgroundObject = new(
                "Background",
                typeof(RectTransform),
                typeof(Image));
            backgroundObject.transform.SetParent(panelTransform, false);
            RectTransform backgroundRect = backgroundObject.GetComponent<RectTransform>();
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            Image background = backgroundObject.GetComponent<Image>();
            background.color = new Color(0.12f, 0.07f, 0.035f, 0.96f);
            background.raycastTarget = false;

            GameObject textObject = new(
                "Completion Message",
                typeof(RectTransform),
                typeof(TextMeshProUGUI));
            textObject.transform.SetParent(panelTransform, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(45f, 45f);
            textRect.offsetMax = new Vector2(-45f, -45f);

            messageText = textObject.GetComponent<TextMeshProUGUI>();
            messageText.text = "HISTORY TOUR COMPLETE";
            messageText.fontSize = 52f;
            messageText.fontStyle = FontStyles.Bold;
            messageText.alignment = TextAlignmentOptions.Center;
            messageText.color = new Color(1f, 0.78f, 0.28f, 1f);
            messageText.raycastTarget = false;

            panelObject.SetActive(false);
            changed = true;
        }
        else
        {
            panelObject = panelTransform.gameObject;
            messageText = panelObject.GetComponentInChildren<TextMeshProUGUI>(true);
        }

        AudioClip endingNarration = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/Audio/History Audio/ENDING.mp3");
        SerializedObject serializedSystem = new(system);
        SerializedProperty panelProperty = serializedSystem.FindProperty("completionPanel");
        SerializedProperty textProperty = serializedSystem.FindProperty("completionText");
        SerializedProperty narrationProperty = serializedSystem.FindProperty("completionNarration");

        if (panelProperty.objectReferenceValue != panelObject)
        {
            panelProperty.objectReferenceValue = panelObject;
            changed = true;
        }
        if (textProperty.objectReferenceValue != messageText)
        {
            textProperty.objectReferenceValue = messageText;
            changed = true;
        }
        if (narrationProperty.objectReferenceValue != endingNarration)
        {
            narrationProperty.objectReferenceValue = endingNarration;
            changed = true;
        }
        serializedSystem.ApplyModifiedPropertiesWithoutUndo();

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Configured the History Tour completion panel and ending narration.", panelObject);
    }
}
#endif
