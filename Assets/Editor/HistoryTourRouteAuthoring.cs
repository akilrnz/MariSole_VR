#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor-only utility that builds one guidance leg between consecutive narrated stands.
/// Generated arrows remain ordinary scene objects and can be repositioned by hand.
/// </summary>
public static class HistoryTourRouteAuthoring
{
    public static bool ConfigureRoute(
        HistoryTourSystem system,
        Scene scene,
        int previousStandNumber,
        int destinationStandNumber)
    {
        GameObject previousStand = GameObject.Find($"INFOSTAND{previousStandNumber}");
        GameObject destinationStand = GameObject.Find($"INFOSTAND{destinationStandNumber}");
        if (system == null || previousStand == null || destinationStand == null ||
            previousStand.scene != scene || destinationStand.scene != scene)
        {
            return false;
        }

        HistoryTourGuidance previousGuidance =
            previousStand.GetComponentInChildren<HistoryTourGuidance>(true);
        HistoryTourStop destinationStop = FindOrCreateStop(
            destinationStand,
            destinationStandNumber);
        if (previousGuidance == null || destinationStop == null)
        {
            Debug.LogWarning(
                $"Could not configure Stand {destinationStandNumber}: previous guidance is missing.",
                destinationStand);
            return false;
        }

        SerializedObject serializedPreviousGuidance = new(previousGuidance);
        GameObject previousPath = serializedPreviousGuidance
            .FindProperty("directionPath")
            .objectReferenceValue as GameObject;
        GameObject previousDestination = serializedPreviousGuidance
            .FindProperty("destinationArrowPoint")
            .objectReferenceValue as GameObject;
        if (previousPath == null || previousPath.transform.childCount == 0 ||
            previousDestination == null)
        {
            Debug.LogWarning(
                $"Stand {previousStandNumber} has no reusable arrow visuals.",
                previousStand);
            return false;
        }

        bool changed = false;
        string guidanceName = $"Guidance To Stand {destinationStandNumber}";
        Transform guidanceTransform = destinationStand.transform.Find(guidanceName);
        GameObject guidanceObject;
        if (guidanceTransform == null)
        {
            guidanceObject = new GameObject(guidanceName);
            Undo.RegisterCreatedObjectUndo(guidanceObject, $"Create {guidanceName}");
            guidanceObject.transform.SetParent(destinationStand.transform, false);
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
            Undo.RegisterCreatedObjectUndo(
                pathObject,
                $"Create Stand {destinationStandNumber} Direction Path");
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
            CreatePathArrows(
                previousStand,
                destinationStand,
                previousPath,
                pathTransform,
                previousStandNumber,
                destinationStandNumber);
            changed = true;
        }

        Transform destinationTransform = guidanceTransform.Find("Destination Arrow Point");
        GameObject destinationObject;
        if (destinationTransform == null)
        {
            destinationObject = Object.Instantiate(previousDestination, guidanceTransform);
            destinationObject.name = "Destination Arrow Point";
            Undo.RegisterCreatedObjectUndo(
                destinationObject,
                $"Create Stand {destinationStandNumber} Destination Arrow");
            destinationTransform = destinationObject.transform;

            Vector3 relativePosition = previousStand.transform.InverseTransformPoint(
                previousDestination.transform.position);
            Quaternion relativeRotation = Quaternion.Inverse(previousStand.transform.rotation) *
                                          previousDestination.transform.rotation;
            destinationTransform.SetPositionAndRotation(
                destinationStand.transform.TransformPoint(relativePosition),
                destinationStand.transform.rotation * relativeRotation);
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

        HistoryTourGuidance destinationGuidance =
            guidanceObject.GetComponent<HistoryTourGuidance>();
        if (destinationGuidance == null)
        {
            destinationGuidance = Undo.AddComponent<HistoryTourGuidance>(guidanceObject);
            changed = true;
        }

        SerializedObject serializedDestinationGuidance = new(destinationGuidance);
        serializedDestinationGuidance.FindProperty("directionPath").objectReferenceValue = pathObject;
        serializedDestinationGuidance.FindProperty("destinationArrowPoint").objectReferenceValue =
            destinationObject;
        serializedDestinationGuidance.ApplyModifiedPropertiesWithoutUndo();

        SerializedObject serializedStop = new(destinationStop);
        serializedStop.FindProperty("guidance").objectReferenceValue = destinationGuidance;
        serializedStop.ApplyModifiedPropertiesWithoutUndo();

        string triggerName = $"Narration Trigger {destinationStandNumber}";
        Transform triggerTransform = destinationStand.transform.Find(triggerName);
        if (triggerTransform == null)
        {
            GameObject triggerObject = new(triggerName);
            Undo.RegisterCreatedObjectUndo(
                triggerObject,
                $"Create Stand {destinationStandNumber} Narration Trigger");
            triggerObject.transform.SetParent(destinationStand.transform, true);
            triggerObject.transform.position = new Vector3(
                destinationTransform.position.x,
                destinationStand.transform.position.y + 1f,
                destinationTransform.position.z);

            BoxCollider triggerCollider = triggerObject.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            triggerCollider.size = new Vector3(1.5f, 2f, 1.5f);

            HistoryNarrationTrigger trigger = triggerObject.AddComponent<HistoryNarrationTrigger>();
            trigger.Configure(system, destinationStop);
            changed = true;
        }

        SerializedObject serializedSystem = new(system);
        SerializedProperty stopsProperty = serializedSystem.FindProperty("tourStops");
        if (stopsProperty.arraySize != 14)
            stopsProperty.arraySize = 14;
        SerializedProperty destinationSlot = stopsProperty.GetArrayElementAtIndex(
            destinationStandNumber - 1);
        if (destinationSlot.objectReferenceValue != destinationStop)
        {
            destinationSlot.objectReferenceValue = destinationStop;
            changed = true;
        }
        serializedSystem.ApplyModifiedPropertiesWithoutUndo();

        if (!changed)
            return true;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = guidanceObject;
        Debug.Log(
            $"Configured the route from Stand {previousStandNumber} to Stand {destinationStandNumber}.",
            guidanceObject);
        return true;
    }

    private static void CreatePathArrows(
        GameObject previousStand,
        GameObject destinationStand,
        GameObject previousPath,
        Transform destinationPath,
        int previousStandNumber,
        int destinationStandNumber)
    {
        Transform templateArrow = previousPath.transform.GetChild(0);
        Transform firstArrow = previousPath.transform.GetChild(0);
        Transform lastArrow = previousPath.transform.GetChild(previousPath.transform.childCount - 1);

        Transform previousTrigger = previousStand.transform.Find(
            $"Narration Trigger {previousStandNumber}");
        Vector3 start = previousTrigger != null
            ? previousTrigger.position
            : previousStand.transform.position;
        Vector3 end = destinationStand.transform.position;
        Vector3 newDirection = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
        Vector3 oldDirection = Vector3.ProjectOnPlane(
            lastArrow.position - firstArrow.position,
            Vector3.up).normalized;
        Quaternion rotationDelta = oldDirection.sqrMagnitude > 0.01f &&
                                   newDirection.sqrMagnitude > 0.01f
            ? Quaternion.FromToRotation(oldDirection, newDirection)
            : Quaternion.identity;

        int arrowCount = Mathf.Max(2, previousPath.transform.childCount);
        for (int i = 0; i < arrowCount; i++)
        {
            GameObject arrow = Object.Instantiate(templateArrow.gameObject, destinationPath);
            arrow.name = i == 0 ? "Direction Path Arrow" : $"Direction Path Arrow ({i})";
            Undo.RegisterCreatedObjectUndo(
                arrow,
                $"Add Stand {destinationStandNumber} Path Arrow");

            float t = (i + 1f) / (arrowCount + 1f);
            Vector3 position = Vector3.Lerp(start, end, t);
            position.y = templateArrow.position.y;
            arrow.transform.SetPositionAndRotation(
                position,
                rotationDelta * templateArrow.rotation);
        }
    }

    private static HistoryTourStop FindOrCreateStop(GameObject standRoot, int displayNumber)
    {
        foreach (HistoryTourStop candidate in standRoot.GetComponentsInChildren<HistoryTourStop>(true))
        {
            SerializedObject serializedCandidate = new(candidate);
            if (serializedCandidate.FindProperty("displayNumber").intValue != displayNumber)
                continue;

            return candidate;
        }

        HistoryTourStop created = Undo.AddComponent<HistoryTourStop>(standRoot);
        SerializedObject serializedStop = new(created);
        serializedStop.FindProperty("displayNumber").intValue = displayNumber;
        serializedStop.ApplyModifiedPropertiesWithoutUndo();
        Debug.LogWarning(
            $"Created History Tour Stop {displayNumber}. Assign its Narration clip in the Inspector.",
            created);
        return created;
    }
}
#endif
