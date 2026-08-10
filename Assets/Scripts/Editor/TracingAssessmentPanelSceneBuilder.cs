using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class TracingAssessmentPanelSceneBuilder
{
    static TracingAssessmentPanelSceneBuilder()
    {
        EditorApplication.delayCall += BuildPanelWhenSceneIsReady;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += BuildPanelWhenSceneIsReady;
    }

    private static void BuildPanelWhenSceneIsReady()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != "WorkShop SImulation Module")
        {
            return;
        }

        if (Object.FindFirstObjectByType<TracingAssessmentPanel>(
                FindObjectsInactive.Include
            ) != null ||
            Object.FindFirstObjectByType<LeatherWorkflow>(
                FindObjectsInactive.Include
            ) == null)
        {
            return;
        }

        GameObject panel = TracingAssessmentPanel.CreateDefaultPanel();
        Undo.RegisterCreatedObjectUndo(panel, "Create tracing assessment panel");
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = panel;

        Debug.Log(
            "Created Tracing Assessment Canvas in WorkShop SImulation Module. " +
            "Save the scene to keep it."
        );
    }
}
