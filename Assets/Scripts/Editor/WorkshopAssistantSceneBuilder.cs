using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class WorkshopAssistantSceneBuilder
{
    static WorkshopAssistantSceneBuilder()
    {
        EditorApplication.delayCall += BuildWhenReady;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += BuildWhenReady;
    }

    [MenuItem("MariSole/Workshop/Create or Select Assistant UI")]
    private static void BuildWhenReady()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() ||
            (scene.name != "Demo Testing" && scene.name != "Workshop Module"))
        {
            return;
        }

        WorkshopAssistantAnchor existing =
            Object.FindFirstObjectByType<WorkshopAssistantAnchor>(
                FindObjectsInactive.Include);
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            return;
        }

        if (Object.FindFirstObjectByType<LeatherWorkflow>(
                FindObjectsInactive.Include) == null)
        {
            return;
        }

        GameObject root = new("Workshop Assistant UI");
        Undo.RegisterCreatedObjectUndo(root, "Create Workshop Assistant UI");
        WorkshopAssistantAnchor anchor =
            Undo.AddComponent<WorkshopAssistantAnchor>(root);
        Undo.AddComponent<AudioSource>(root);
        Undo.AddComponent<WorkshopGuidanceManager>(root);

        Transform panelMount = anchor.PanelMount;
        panelMount.localPosition = new Vector3(0.65f, -0.10f, 1.10f);

        TracingAssessmentPanel tracingPanel =
            Object.FindFirstObjectByType<TracingAssessmentPanel>(
                FindObjectsInactive.Include);
        if (tracingPanel != null)
        {
            Undo.SetTransformParent(
                tracingPanel.transform,
                panelMount,
                "Attach tracing panel to assistant");
            tracingPanel.transform.localPosition = Vector3.zero;
            tracingPanel.transform.localRotation = Quaternion.identity;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);

        Debug.Log(
            "Created Workshop Assistant UI. Adjust Panel Mount local position " +
            "to customize where the assistant appears beside the user. " +
            "The dedicated ShoeSelectionBoard remains separate.");
    }
}
