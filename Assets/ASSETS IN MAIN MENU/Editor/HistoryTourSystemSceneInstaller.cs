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
    private const string TutorialScenePath = "Assets/Scenes/Tutorial Module.unity";
    private const string SystemObjectName = "History Tour System";
    private const string WelcomePanelObjectName = "History Welcome Panel";
    private const string HistoryWelcomeNarrationText =
        "As you look around, it’s hard to imagine that long before becoming the country's footwear capital, Marikina was once just a quiet town of vast rice fields. Join us as we step back in time to explore the remarkable story of Marikina shoes from its founding father, Don Laureano \"Kapitan Moy\" Guevarra, and his dedicated pioneer predecessors, to the continuous evolution of world-class craftsmanship that defines the city today.";
    private static bool isInstalling;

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
        if (EditorApplication.isPlayingOrWillChangePlaymode || isInstalling)
            return false;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != HistoryScenePath)
            return false;

        isInstalling = true;
        try
        {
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
                    ConfigureWelcomePresentation(existing, scene);
                    ConfigureBackgroundMusic(existing, scene);
                    ConfigureCompletionPresentation(existing, scene);
                    ConfigureSimulationEntranceGuidance(existing, scene);
                    ConfigureHistoryTeleporter(scene);
                    ConfigureSceneSeats(scene);
                    ConfigureHistoryModuleMenu(existing, scene);
                    ConfigureInfoStandObstacleColliders(existing, scene);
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
            ConfigureWelcomePresentation(system, scene);
            ConfigureBackgroundMusic(system, scene);
            ConfigureCompletionPresentation(system, scene);
            ConfigureSimulationEntranceGuidance(system, scene);
            ConfigureHistoryTeleporter(scene);
            ConfigureSceneSeats(scene);
            ConfigureHistoryModuleMenu(system, scene);
            ConfigureInfoStandObstacleColliders(system, scene);
            return true;
        }
        finally
        {
            isInstalling = false;
        }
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
        bool hasSharedRotation = TryGetKnownGoodArrowRotation(
            scene,
            out Vector3 sharedRotationOffsetEuler);
        bool hasSharedScale = TryGetKnownGoodArrowWorldScale(
            scene,
            out Vector3 sharedArrowWorldScale);
        GameObject marcosStand = FindGameObjectInScene(scene, "INFOSTAND9");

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
            SerializedProperty spacingProperty = serializedPath.FindProperty("arrowSpacing");
            if (!Mathf.Approximately(spacingProperty.floatValue, 0.9f))
            {
                spacingProperty.floatValue = 0.9f;
                changed = true;
            }
            SerializedProperty destinationProperty = serializedPath.FindProperty("destination");
            if (destinationProperty.objectReferenceValue != destinationObject.transform)
            {
                destinationProperty.objectReferenceValue = destinationObject.transform;
                changed = true;
            }

            if (hasSharedScale)
            {
                SerializedProperty scaleOverrideProperty =
                    serializedPath.FindProperty("useWorldScaleOverride");
                SerializedProperty scaleProperty =
                    serializedPath.FindProperty("arrowWorldScale");
                if (!scaleOverrideProperty.boolValue)
                {
                    scaleOverrideProperty.boolValue = true;
                    changed = true;
                }
                if ((scaleProperty.vector3Value - sharedArrowWorldScale).sqrMagnitude > 0.0001f)
                {
                    scaleProperty.vector3Value = sharedArrowWorldScale;
                    changed = true;
                }
            }

            if (hasSharedRotation)
            {
                SerializedProperty overrideProperty =
                    serializedPath.FindProperty("useRotationOverride");
                SerializedProperty rotationProperty =
                    serializedPath.FindProperty("arrowRotationOffsetEuler");
                if (!overrideProperty.boolValue)
                {
                    overrideProperty.boolValue = true;
                    changed = true;
                }
                if ((rotationProperty.vector3Value - sharedRotationOffsetEuler).sqrMagnitude >
                    0.0001f)
                {
                    rotationProperty.vector3Value = sharedRotationOffsetEuler;
                    changed = true;
                }
            }

            bool isMarcosRoute = marcosStand != null &&
                                 pathObject.transform.IsChildOf(marcosStand.transform);
            SerializedProperty useNavMeshProperty = serializedPath.FindProperty("useNavMesh");
            bool shouldUseNavMesh = !isMarcosRoute;
            if (useNavMeshProperty.boolValue != shouldUseNavMesh)
            {
                useNavMeshProperty.boolValue = shouldUseNavMesh;
                changed = true;
            }

            serializedPath.ApplyModifiedPropertiesWithoutUndo();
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

    private static bool TryGetKnownGoodArrowRotation(
        Scene scene,
        out Vector3 rotationOffsetEuler)
    {
        rotationOffsetEuler = Vector3.zero;
        GameObject standOne = FindGameObjectInScene(scene, "INFOSTAND1");
        HistoryTourGuidance guidance = standOne != null
            ? standOne.GetComponentInChildren<HistoryTourGuidance>(true)
            : null;
        if (guidance == null)
            return false;

        SerializedObject serializedGuidance = new(guidance);
        GameObject path = serializedGuidance.FindProperty("directionPath")
            .objectReferenceValue as GameObject;
        if (path == null || path.transform.childCount < 2)
            return false;

        Transform firstArrow = path.transform.GetChild(0);
        Transform lastArrow = path.transform.GetChild(path.transform.childCount - 1);
        Vector3 initialDirection = Vector3.ProjectOnPlane(
            lastArrow.position - firstArrow.position,
            Vector3.up).normalized;
        if (initialDirection.sqrMagnitude < 0.01f)
            return false;

        Quaternion offset = Quaternion.Inverse(
            Quaternion.LookRotation(initialDirection, Vector3.up)) *
            firstArrow.rotation;
        rotationOffsetEuler = offset.eulerAngles;
        return true;
    }

    private static bool TryGetKnownGoodArrowWorldScale(
        Scene scene,
        out Vector3 worldScale)
    {
        worldScale = Vector3.one;
        GameObject standOne = FindGameObjectInScene(scene, "INFOSTAND1");
        HistoryTourGuidance guidance = standOne != null
            ? standOne.GetComponentInChildren<HistoryTourGuidance>(true)
            : null;
        if (guidance == null)
            return false;

        SerializedObject serializedGuidance = new(guidance);
        GameObject path = serializedGuidance.FindProperty("directionPath")
            .objectReferenceValue as GameObject;
        if (path == null || path.transform.childCount == 0)
            return false;

        worldScale = path.transform.GetChild(0).lossyScale;
        return worldScale.x > 0.0001f &&
               worldScale.y > 0.0001f &&
               worldScale.z > 0.0001f;
    }

    private static void ConfigureWelcomePresentation(HistoryTourSystem system, Scene historyScene)
    {
        bool changed = false;
        Transform welcomeRoot = system.transform.Find(WelcomePanelObjectName);
        GameObject welcomeObject = welcomeRoot != null ? welcomeRoot.gameObject : null;

        if (welcomeObject == null)
        {
            Scene tutorialScene = SceneManager.GetSceneByPath(TutorialScenePath);
            bool closeTutorialAfterClone = !tutorialScene.IsValid() || !tutorialScene.isLoaded;

            try
            {
                if (closeTutorialAfterClone)
                    tutorialScene = EditorSceneManager.OpenScene(TutorialScenePath, OpenSceneMode.Additive);

                GameObject sourcePanel = FindGameObjectInScene(tutorialScene, "WelcomePanel");
                if (sourcePanel == null)
                {
                    Debug.LogWarning(
                        "The Tutorial Module WelcomePanel could not be found, so the History welcome panel was not created.",
                        system);
                    return;
                }

                welcomeObject = new GameObject(
                    WelcomePanelObjectName,
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler));
                Undo.RegisterCreatedObjectUndo(welcomeObject, "Create History Welcome Panel");
                SceneManager.MoveGameObjectToScene(welcomeObject, historyScene);
                welcomeObject.transform.SetParent(system.transform, false);

                Canvas canvas = welcomeObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 100;

                RectTransform canvasRect = welcomeObject.GetComponent<RectTransform>();
                canvasRect.sizeDelta = new Vector2(820f, 610f);
                canvasRect.localScale = Vector3.one * 0.0018f;

                CanvasScaler scaler = welcomeObject.GetComponent<CanvasScaler>();
                scaler.dynamicPixelsPerUnit = 12f;

                GameObject panelClone = Object.Instantiate(sourcePanel);
                panelClone.name = "WelcomePanel";
                SceneManager.MoveGameObjectToScene(panelClone, historyScene);
                panelClone.transform.SetParent(welcomeObject.transform, false);
                panelClone.SetActive(true);

                RectTransform panelRect = panelClone.GetComponent<RectTransform>();
                if (panelRect != null)
                {
                    panelRect.anchorMin = new Vector2(0.5f, 0.5f);
                    panelRect.anchorMax = new Vector2(0.5f, 0.5f);
                    panelRect.anchoredPosition = Vector2.zero;
                    panelRect.sizeDelta = new Vector2(800f, 590f);
                    panelRect.localScale = Vector3.one;
                }

                SetTextByName(
                    panelClone,
                    "Title",
                    "WELCOME TO THE HISTORY MODULE");
                SetTextByName(
                    panelClone,
                    "Instructions",
                    HistoryWelcomeNarrationText);
                ConfigureWelcomeBodyText(panelClone);

                welcomeObject.SetActive(false);
                changed = true;
            }
            finally
            {
                SceneManager.SetActiveScene(historyScene);
                if (closeTutorialAfterClone && tutorialScene.IsValid() && tutorialScene.isLoaded)
                    EditorSceneManager.CloseScene(tutorialScene, true);
            }
        }
        else
        {
            SetTextByName(
                welcomeObject,
                "Title",
                "WELCOME TO THE HISTORY MODULE");
            SetTextByName(
                welcomeObject,
                "Instructions",
                HistoryWelcomeNarrationText);
            ConfigureWelcomeBodyText(welcomeObject);
        }

        if (welcomeObject == null)
            return;

        Transform narrationPanel = welcomeObject.transform.Find("Welcome Narration Panel");
        if (narrationPanel == null)
        {
            narrationPanel = welcomeObject.transform.Find("WelcomePanel");
            if (narrationPanel != null)
            {
                narrationPanel.name = "Welcome Narration Panel";
                changed = true;
            }
        }

        Transform introPanel = welcomeObject.transform.Find("Welcome Intro Panel");
        if (introPanel == null && narrationPanel != null)
        {
            GameObject introObject = Object.Instantiate(
                narrationPanel.gameObject,
                welcomeObject.transform);
            introObject.name = "Welcome Intro Panel";
            Undo.RegisterCreatedObjectUndo(introObject, "Create History Welcome Intro Panel");
            introPanel = introObject.transform;
            changed = true;
        }

        if (introPanel != null)
        {
            SetTextByName(introPanel.gameObject, "Title", "WELCOME");
            SetTextByName(
                introPanel.gameObject,
                "Instructions",
                "<b>MARIKINA SHOE\nHISTORY MODULE</b>");
            ConfigureWelcomeIntroText(introPanel.gameObject);
            introPanel.gameObject.SetActive(true);
        }
        if (narrationPanel != null)
        {
            SetTextByName(
                narrationPanel.gameObject,
                "Title",
                "THE STORY OF MARIKINA SHOES");
            SetTextByName(
                narrationPanel.gameObject,
                "Instructions",
                HistoryWelcomeNarrationText);
            ConfigureWelcomeBodyText(narrationPanel.gameObject);
            narrationPanel.gameObject.SetActive(false);
        }

        RectTransform welcomeRect = welcomeObject.GetComponent<RectTransform>();
        if (welcomeRect != null && welcomeRect.localScale != Vector3.one * 0.0018f)
        {
            welcomeRect.localScale = Vector3.one * 0.0018f;
            changed = true;
        }

        Camera scenePlayerCamera = FindPlayerCameraInScene(historyScene);
        if (scenePlayerCamera != null)
        {
            Transform cameraTransform = scenePlayerCamera.transform;
            Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.1f)
                forward = Vector3.forward;

            Vector3 previewPosition = cameraTransform.position +
                                      forward * 2.25f +
                                      Vector3.up * -0.05f;
            Quaternion previewRotation = Quaternion.LookRotation(forward, Vector3.up);
            if (Vector3.Distance(welcomeObject.transform.position, previewPosition) > 0.001f ||
                Quaternion.Angle(welcomeObject.transform.rotation, previewRotation) > 0.1f)
            {
                welcomeObject.transform.SetPositionAndRotation(previewPosition, previewRotation);
                changed = true;
            }
        }

        AudioClip welcomeNarration = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/Audio/History Audio/WELCOMING.mp3");
        SerializedObject serializedSystem = new(system);
        SerializedProperty panelProperty = serializedSystem.FindProperty("welcomePanel");
        SerializedProperty introPanelProperty =
            serializedSystem.FindProperty("welcomeIntroPanel");
        SerializedProperty narrationPanelProperty =
            serializedSystem.FindProperty("welcomeNarrationPanel");
        SerializedProperty narrationProperty = serializedSystem.FindProperty("welcomeNarration");
        SerializedProperty delayProperty = serializedSystem.FindProperty("welcomeSpawnDelay");
        SerializedProperty introSecondsProperty =
            serializedSystem.FindProperty("welcomeIntroSeconds");
        SerializedProperty postDelayProperty = serializedSystem.FindProperty("welcomePostNarrationDelay");

        if (panelProperty.objectReferenceValue != welcomeObject)
        {
            panelProperty.objectReferenceValue = welcomeObject;
            changed = true;
        }
        if (introPanelProperty.objectReferenceValue != introPanel?.gameObject)
        {
            introPanelProperty.objectReferenceValue = introPanel?.gameObject;
            changed = true;
        }
        if (narrationPanelProperty.objectReferenceValue != narrationPanel?.gameObject)
        {
            narrationPanelProperty.objectReferenceValue = narrationPanel?.gameObject;
            changed = true;
        }
        if (narrationProperty.objectReferenceValue != welcomeNarration)
        {
            narrationProperty.objectReferenceValue = welcomeNarration;
            changed = true;
        }
        if (!Mathf.Approximately(delayProperty.floatValue, 2.5f))
        {
            delayProperty.floatValue = 2.5f;
            changed = true;
        }
        if (!Mathf.Approximately(introSecondsProperty.floatValue, 4f))
        {
            introSecondsProperty.floatValue = 4f;
            changed = true;
        }
        if (!Mathf.Approximately(postDelayProperty.floatValue, 0f))
        {
            postDelayProperty.floatValue = 0f;
            changed = true;
        }
        serializedSystem.ApplyModifiedPropertiesWithoutUndo();

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(historyScene);
        EditorSceneManager.SaveScene(historyScene);
        Debug.Log(
            "Cloned the Tutorial welcome panel for History, assigned WELCOMING.mp3, and set its spawn delay to 2.5 seconds.",
            welcomeObject);
    }

    private static GameObject FindGameObjectInScene(Scene scene, string objectName)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform match = FindDescendantByName(root.transform, objectName);
            if (match != null)
                return match.gameObject;
        }

        return null;
    }

    private static Camera FindPlayerCameraInScene(Scene scene)
    {
        Camera fallback = null;
        foreach (Camera camera in Object.FindObjectsByType<Camera>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (camera == null || camera.gameObject.scene != scene)
                continue;

            fallback ??= camera;
            if (camera.CompareTag("MainCamera") || camera.name == "Main Camera")
                return camera;
        }

        return fallback;
    }

    private static Transform FindDescendantByName(Transform root, string objectName)
    {
        if (root.name == objectName)
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform match = FindDescendantByName(root.GetChild(i), objectName);
            if (match != null)
                return match;
        }

        return null;
    }

    private static void SetTextByName(GameObject root, string objectName, string text)
    {
        Transform target = FindDescendantByName(root.transform, objectName);
        TextMeshProUGUI label = target != null ? target.GetComponent<TextMeshProUGUI>() : null;
        if (label != null && label.text != text)
            label.text = text;
    }

    private static void ConfigureWelcomeBodyText(GameObject root)
    {
        Transform target = FindDescendantByName(root.transform, "Instructions");
        TextMeshProUGUI label = target != null ? target.GetComponent<TextMeshProUGUI>() : null;
        if (label == null)
            return;

        label.enableAutoSizing = true;
        label.fontSizeMin = 18f;
        label.fontSizeMax = 30f;
        label.alignment = TextAlignmentOptions.Center;
        label.overflowMode = TextOverflowModes.Overflow;
    }

    private static void ConfigureWelcomeIntroText(GameObject root)
    {
        Transform target = FindDescendantByName(root.transform, "Instructions");
        TextMeshProUGUI label = target != null ? target.GetComponent<TextMeshProUGUI>() : null;
        if (label == null)
            return;

        label.enableAutoSizing = false;
        label.fontSize = 46f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
    }

    private static void ConfigureBackgroundMusic(HistoryTourSystem system, Scene scene)
    {
        bool changed = false;
        SerializedObject serializedSystem = new(system);
        AudioSource narrationSource = serializedSystem.FindProperty("narrationSource")
            .objectReferenceValue as AudioSource;
        SerializedProperty musicSourceProperty =
            serializedSystem.FindProperty("backgroundMusicSource");
        AudioSource musicSource = musicSourceProperty.objectReferenceValue as AudioSource;

        if (musicSource == null || musicSource == narrationSource)
        {
            foreach (AudioSource candidate in system.GetComponents<AudioSource>())
            {
                if (candidate != narrationSource)
                {
                    musicSource = candidate;
                    break;
                }
            }

            if (musicSource == null)
                musicSource = Undo.AddComponent<AudioSource>(system.gameObject);

            musicSourceProperty.objectReferenceValue = musicSource;
            changed = true;
        }

        AudioClip musicClip = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/Audio/History Audio/Tony Ann - ICARUS Orchestral Version feat. ARKAI (Official Visualizer).mp3");
        SerializedProperty musicClipProperty = serializedSystem.FindProperty("backgroundMusic");
        SerializedProperty volumeProperty =
            serializedSystem.FindProperty("backgroundMusicVolume");
        SerializedProperty fadeProperty =
            serializedSystem.FindProperty("backgroundMusicFadeSeconds");

        if (musicClipProperty.objectReferenceValue != musicClip)
        {
            musicClipProperty.objectReferenceValue = musicClip;
            changed = true;
        }
        if (!Mathf.Approximately(volumeProperty.floatValue, 0.2f))
        {
            volumeProperty.floatValue = 0.2f;
            changed = true;
        }
        if (!Mathf.Approximately(fadeProperty.floatValue, 1.25f))
        {
            fadeProperty.floatValue = 1.25f;
            changed = true;
        }

        if (musicSource != null)
        {
            if (musicSource.playOnAwake || !musicSource.loop ||
                !Mathf.Approximately(musicSource.spatialBlend, 0f) ||
                !Mathf.Approximately(musicSource.volume, 0.2f))
            {
                musicSource.playOnAwake = false;
                musicSource.loop = true;
                musicSource.spatialBlend = 0f;
                musicSource.volume = 0.2f;
                changed = true;
            }
        }

        serializedSystem.ApplyModifiedPropertiesWithoutUndo();
        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log(
            "Configured low-volume ICARUS background music with narration ducking.",
            system);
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

    private static void ConfigureSimulationEntranceGuidance(
        HistoryTourSystem system,
        Scene scene)
    {
        const string guidanceName = "Simulation Module Entrance Guidance";
        bool changed = false;
        Transform guidanceTransform = system.transform.Find(guidanceName);
        GameObject guidanceObject = guidanceTransform != null
            ? guidanceTransform.gameObject
            : null;
        GameObject teleporter = FindGameObjectInScene(scene, "TELEPORTER ") ??
                                FindGameObjectInScene(scene, "TELEPORTER");
        GameObject arrowTemplate = FindDestinationArrowTemplate(scene);

        if (guidanceObject == null)
        {
            if (teleporter == null || arrowTemplate == null)
            {
                Debug.LogWarning(
                    "Could not create the simulation entrance marker because TELEPORTER or a destination arrow template is missing.",
                    system);
                return;
            }

            guidanceObject = new GameObject(guidanceName);
            Undo.RegisterCreatedObjectUndo(
                guidanceObject,
                "Create Simulation Entrance Guidance");
            guidanceObject.transform.SetParent(system.transform, false);

            guidanceObject.transform.position = GetTeleporterGuidancePosition(teleporter);

            GameObject arrow = Object.Instantiate(arrowTemplate, guidanceObject.transform);
            arrow.name = "Simulation Entrance Arrow Point";
            arrow.transform.localPosition = Vector3.zero;
            arrow.SetActive(true);
            Undo.RegisterCreatedObjectUndo(arrow, "Create Simulation Entrance Arrow");
            if (arrow.GetComponent<FloatingArrowAnimation>() == null)
                Undo.AddComponent<FloatingArrowAnimation>(arrow);

            BoxCollider trigger = guidanceObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, -0.8f, 0f);
            trigger.size = new Vector3(3f, 3.5f, 3f);

            HistoryExitGuidanceTrigger hideTrigger =
                guidanceObject.AddComponent<HistoryExitGuidanceTrigger>();
            hideTrigger.Configure(guidanceObject);

            guidanceObject.SetActive(false);
            changed = true;
        }

        Transform destinationArrowTransform =
            guidanceObject.transform.Find("Simulation Entrance Arrow Point");
        GameObject destinationArrow = destinationArrowTransform != null
            ? destinationArrowTransform.gameObject
            : null;
        if (destinationArrow == null && arrowTemplate != null)
        {
            destinationArrow = Object.Instantiate(arrowTemplate, guidanceObject.transform);
            destinationArrow.name = "Simulation Entrance Arrow Point";
            destinationArrow.transform.localPosition = Vector3.zero;
            destinationArrow.SetActive(true);
            Undo.RegisterCreatedObjectUndo(
                destinationArrow,
                "Create Simulation Entrance Arrow");
            if (destinationArrow.GetComponent<FloatingArrowAnimation>() == null)
                Undo.AddComponent<FloatingArrowAnimation>(destinationArrow);
            changed = true;
        }

        Transform pathTransform = guidanceObject.transform.Find("Direction Path");
        if (pathTransform == null && destinationArrow != null)
        {
            // This also migrates the original single back-stairs marker to the
            // requested endpoint beside the TELEPORTER. It runs only once.
            if (teleporter != null)
                guidanceObject.transform.position = GetTeleporterGuidancePosition(teleporter);

            GameObject directionArrowTemplate = FindDirectionArrowTemplate(scene);
            if (directionArrowTemplate != null)
            {
                GameObject pathObject = new("Direction Path");
                Undo.RegisterCreatedObjectUndo(
                    pathObject,
                    "Create Simulation Entrance Direction Path");
                pathObject.transform.SetParent(guidanceObject.transform, false);
                pathTransform = pathObject.transform;

                GameObject firstArrow = Object.Instantiate(
                    directionArrowTemplate,
                    pathObject.transform);
                firstArrow.name = "Direction Path Arrow";
                firstArrow.SetActive(true);
                Undo.RegisterCreatedObjectUndo(
                    firstArrow,
                    "Create Simulation Entrance Path Arrow");

                DynamicDirectionPath dynamicPath =
                    Undo.AddComponent<DynamicDirectionPath>(pathObject);
                SerializedObject serializedPath = new(dynamicPath);
                serializedPath.FindProperty("destination").objectReferenceValue =
                    destinationArrow.transform;
                serializedPath.FindProperty("useNavMesh").boolValue = true;
                if (TryGetKnownGoodArrowRotation(scene, out Vector3 sharedRotation))
                {
                    serializedPath.FindProperty("useRotationOverride").boolValue = true;
                    serializedPath.FindProperty("arrowRotationOffsetEuler").vector3Value =
                        sharedRotation;
                }
                serializedPath.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }
        }

        if (pathTransform != null && destinationArrow != null)
        {
            DynamicDirectionPath dynamicPath =
                pathTransform.GetComponent<DynamicDirectionPath>();
            if (dynamicPath != null)
            {
                SerializedObject serializedPath = new(dynamicPath);
                SerializedProperty destinationProperty =
                    serializedPath.FindProperty("destination");
                SerializedProperty spacingProperty =
                    serializedPath.FindProperty("arrowSpacing");
                if (destinationProperty.objectReferenceValue != destinationArrow.transform)
                {
                    destinationProperty.objectReferenceValue = destinationArrow.transform;
                    changed = true;
                }
                if (!Mathf.Approximately(spacingProperty.floatValue, 0.9f))
                {
                    spacingProperty.floatValue = 0.9f;
                    changed = true;
                }
                if (TryGetKnownGoodArrowRotation(scene, out Vector3 sharedRotation))
                {
                    SerializedProperty rotationOverride =
                        serializedPath.FindProperty("useRotationOverride");
                    SerializedProperty rotationOffset =
                        serializedPath.FindProperty("arrowRotationOffsetEuler");
                    if (!rotationOverride.boolValue ||
                        (rotationOffset.vector3Value - sharedRotation).sqrMagnitude > 0.0001f)
                    {
                        rotationOverride.boolValue = true;
                        rotationOffset.vector3Value = sharedRotation;
                        changed = true;
                    }
                }
                if (TryGetKnownGoodArrowWorldScale(scene, out Vector3 sharedScale))
                {
                    SerializedProperty scaleOverride =
                        serializedPath.FindProperty("useWorldScaleOverride");
                    SerializedProperty worldScale = serializedPath.FindProperty("arrowWorldScale");
                    if (!scaleOverride.boolValue ||
                        (worldScale.vector3Value - sharedScale).sqrMagnitude > 0.0001f)
                    {
                        scaleOverride.boolValue = true;
                        worldScale.vector3Value = sharedScale;
                        changed = true;
                    }
                }
                serializedPath.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        HistoryExitGuidanceTrigger existingTrigger =
            guidanceObject.GetComponent<HistoryExitGuidanceTrigger>();
        if (existingTrigger == null)
        {
            existingTrigger = Undo.AddComponent<HistoryExitGuidanceTrigger>(guidanceObject);
            changed = true;
        }
        existingTrigger.Configure(guidanceObject);

        Collider existingCollider = guidanceObject.GetComponent<Collider>();
        if (existingCollider != null && !existingCollider.isTrigger)
        {
            existingCollider.isTrigger = true;
            changed = true;
        }

        SerializedObject serializedSystem = new(system);
        SerializedProperty guidanceProperty =
            serializedSystem.FindProperty("simulationEntranceGuidance");
        if (guidanceProperty.objectReferenceValue != guidanceObject)
        {
            guidanceProperty.objectReferenceValue = guidanceObject;
            changed = true;
        }
        serializedSystem.ApplyModifiedPropertiesWithoutUndo();

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log(
            "Added the completion-only floor-arrow pathway and destination marker beside TELEPORTER.",
            guidanceObject);
    }

    private static void ConfigureHistoryTeleporter(Scene scene)
    {
        GameObject teleporter = FindGameObjectInScene(scene, "TELEPORTER ") ??
                                FindGameObjectInScene(scene, "TELEPORTER");
        SceneTeleport sceneTeleport = teleporter != null
            ? teleporter.GetComponent<SceneTeleport>()
            : null;
        if (sceneTeleport == null)
            return;

        SerializedObject serializedTeleporter = new(sceneTeleport);
        SerializedProperty sceneNameProperty = serializedTeleporter.FindProperty("sceneName");
        if (sceneNameProperty.stringValue == "Workshop Module")
            return;

        sceneNameProperty.stringValue = "Workshop Module";
        serializedTeleporter.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Updated the History TELEPORTER destination to Workshop Module.", teleporter);
    }

    private static Vector3 GetTeleporterGuidancePosition(GameObject teleporter) =>
        teleporter.transform.position +
        teleporter.transform.right * 1.35f +
        Vector3.up * 1.2f;

    private static GameObject FindDirectionArrowTemplate(Scene scene)
    {
        GameObject standOne = FindGameObjectInScene(scene, "INFOSTAND1");
        HistoryTourGuidance guidance = standOne != null
            ? standOne.GetComponentInChildren<HistoryTourGuidance>(true)
            : null;
        if (guidance == null)
            return null;

        SerializedObject serializedGuidance = new(guidance);
        GameObject path = serializedGuidance.FindProperty("directionPath")
            .objectReferenceValue as GameObject;
        return path != null && path.transform.childCount > 0
            ? path.transform.GetChild(0).gameObject
            : null;
    }

    private static GameObject FindDestinationArrowTemplate(Scene scene)
    {
        GameObject standFourteen = FindGameObjectInScene(scene, "INFOSTAND14");
        HistoryTourGuidance preferredGuidance = standFourteen != null
            ? standFourteen.GetComponentInChildren<HistoryTourGuidance>(true)
            : null;
        GameObject preferredArrow = GetDestinationArrow(preferredGuidance);
        if (preferredArrow != null)
            return preferredArrow;

        foreach (HistoryTourGuidance guidance in Object.FindObjectsByType<HistoryTourGuidance>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (guidance != null && guidance.gameObject.scene == scene)
            {
                GameObject arrow = GetDestinationArrow(guidance);
                if (arrow != null)
                    return arrow;
            }
        }

        return null;
    }

    private static void ConfigureSceneSeats(Scene scene)
    {
        bool changed = false;
        int configuredCount = 0;
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate == null || candidate.gameObject.scene != scene ||
                !IsSeatObjectName(candidate.name) || HasNamedSeatAncestor(candidate.parent))
            {
                continue;
            }

            configuredCount++;
            changed |= ConfigureSeatObject(candidate.gameObject);
        }

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log(
            $"Configured {configuredCount} History chair/sofa object(s) with reusable VR sit/stand interaction.");
    }

    private static bool ConfigureSeatObject(GameObject seatObject)
    {
        bool changed = false;
        Transform anchor = seatObject.transform.Find("Seat Anchor");
        if (anchor == null)
        {
            GameObject anchorObject = new("Seat Anchor");
            Undo.RegisterCreatedObjectUndo(anchorObject, "Create VR Seat Anchor");
            anchorObject.transform.SetParent(seatObject.transform, false);
            anchor = anchorObject.transform;

            Bounds bounds = GetRendererBounds(seatObject);
            anchor.position = new Vector3(
                bounds.center.x,
                bounds.min.y + 1.15f,
                bounds.center.z);
            anchor.rotation = seatObject.transform.rotation;
            changed = true;
        }

        VRSeat seat = seatObject.GetComponent<VRSeat>();
        if (seat == null)
        {
            seat = Undo.AddComponent<VRSeat>(seatObject);
            changed = true;
        }

        SerializedObject serializedSeat = new(seat);
        SerializedProperty anchorProperty = serializedSeat.FindProperty("seatAnchor");
        if (anchorProperty.objectReferenceValue != anchor)
        {
            anchorProperty.objectReferenceValue = anchor;
            changed = true;
        }
        serializedSeat.ApplyModifiedPropertiesWithoutUndo();
        return changed;
    }

    private static bool IsSeatObjectName(string objectName)
    {
        string normalized = objectName.Trim().ToLowerInvariant();
        return normalized == "chair" ||
               normalized.StartsWith("chair ") ||
               normalized.StartsWith("chair_") ||
               normalized.StartsWith("chair(") ||
               normalized.StartsWith("chair (") ||
               normalized.Contains("armchair") ||
               normalized == "sofa" ||
               normalized.StartsWith("sofa ") ||
               normalized.StartsWith("sofa_") ||
               normalized.StartsWith("sofa(") ||
               normalized.StartsWith("sofa (") ||
               normalized == "couch" ||
               normalized.StartsWith("couch ") ||
               normalized.StartsWith("couch_") ||
               normalized.StartsWith("couch(") ||
               normalized.StartsWith("couch (");
    }

    private static bool HasNamedSeatAncestor(Transform ancestor)
    {
        while (ancestor != null)
        {
            if (IsSeatObjectName(ancestor.name))
                return true;
            ancestor = ancestor.parent;
        }

        return false;
    }

    private static Bounds GetRendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return new Bounds(root.transform.position, Vector3.one);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static void ConfigureHistoryModuleMenu(HistoryTourSystem system, Scene scene)
    {
        const string menuName = "History Module Menu System";
        GameObject menuObject = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == menuName)
            {
                menuObject = root;
                break;
            }
        }

        if (menuObject == null)
        {
            menuObject = new GameObject(menuName);
            SceneManager.MoveGameObjectToScene(menuObject, scene);
            Undo.RegisterCreatedObjectUndo(menuObject, "Add History Module Menu System");
        }

        System.Type menuType = System.Type.GetType("HistoryModuleMenu, Assembly-CSharp");
        if (menuType == null)
        {
            Debug.LogWarning("HistoryModuleMenu is not available yet. Unity will configure it after the runtime scripts finish importing.");
            return;
        }

        Component menu = menuObject.GetComponent(menuType);
        bool createdComponent = menu == null;
        if (menu == null)
            menu = Undo.AddComponent(menuObject, menuType);

        SerializedObject serializedMenu = new(menu);
        serializedMenu.FindProperty("tourSystem").objectReferenceValue = system;
        SerializedProperty exitProperty = serializedMenu.FindProperty("exitSceneName");
        if (string.IsNullOrWhiteSpace(exitProperty.stringValue))
            exitProperty.stringValue = "Start Scene";
        if (createdComponent)
        {
            serializedMenu.FindProperty("initialMusicVolume").floatValue = 0.2f;
            serializedMenu.FindProperty("initialNarrationVolume").floatValue = 1f;
        }
        serializedMenu.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(menu);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void ConfigureInfoStandObstacleColliders(HistoryTourSystem system, Scene scene)
    {
        SerializedObject serializedSystem = new(system);
        SerializedProperty stops = serializedSystem.FindProperty("tourStops");
        bool changed = false;

        for (int i = 0; i < stops.arraySize; i++)
        {
            HistoryTourStop stop = stops.GetArrayElementAtIndex(i).objectReferenceValue as HistoryTourStop;
            if (stop == null || stop.gameObject.scene != scene || HasSolidCollider(stop.gameObject))
                continue;

            if (!TryGetLocalVisualBounds(stop.transform, out Bounds localBounds))
                continue;

            BoxCollider collider = Undo.AddComponent<BoxCollider>(stop.gameObject);
            collider.center = localBounds.center;
            collider.size = new Vector3(
                Mathf.Max(0.05f, localBounds.size.x),
                Mathf.Max(0.05f, localBounds.size.y),
                Mathf.Max(0.05f, localBounds.size.z));
            collider.isTrigger = false;
            EditorUtility.SetDirty(collider);
            changed = true;
        }

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Added fitted obstacle colliders to History information stands that had no physical collider.", system);
    }

    private static bool HasSolidCollider(GameObject root)
    {
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
        {
            if (collider != null && collider.enabled && !collider.isTrigger)
                return true;
        }

        return false;
    }

    private static bool TryGetLocalVisualBounds(Transform root, out Bounds localBounds)
    {
        localBounds = default;
        bool found = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled ||
                renderer is LineRenderer || IsGuidanceVisual(renderer.transform))
            {
                continue;
            }

            Bounds worldBounds = renderer.bounds;
            Vector3 min = worldBounds.min;
            Vector3 max = worldBounds.max;
            for (int x = 0; x <= 1; x++)
            for (int y = 0; y <= 1; y++)
            for (int z = 0; z <= 1; z++)
            {
                Vector3 worldCorner = new(
                    x == 0 ? min.x : max.x,
                    y == 0 ? min.y : max.y,
                    z == 0 ? min.z : max.z);
                Vector3 localCorner = root.InverseTransformPoint(worldCorner);
                if (!found)
                {
                    localBounds = new Bounds(localCorner, Vector3.zero);
                    found = true;
                }
                else
                {
                    localBounds.Encapsulate(localCorner);
                }
            }
        }

        return found;
    }

    private static bool IsGuidanceVisual(Transform candidate)
    {
        for (Transform current = candidate; current != null; current = current.parent)
        {
            string normalized = current.name.ToLowerInvariant();
            if (normalized.Contains("arrow") ||
                normalized.Contains("guidance") ||
                normalized.Contains("direction path"))
            {
                return true;
            }
        }

        return false;
    }

    private static GameObject GetDestinationArrow(HistoryTourGuidance guidance)
    {
        if (guidance == null)
            return null;

        SerializedObject serializedGuidance = new(guidance);
        return serializedGuidance.FindProperty("destinationArrowPoint")
            .objectReferenceValue as GameObject;
    }

}
#endif
