using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class TracingAssessmentPanelSceneBuilder
{
    [InitializeOnLoadMethod]
    private static void ScheduleWorkshopCleanup()
    {
        EditorApplication.delayCall += RemoveLegacyPanelFromWorkshopScene;
    }

    private static void RemoveLegacyPanelFromWorkshopScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() ||
            !scene.name.Equals("Workshop Module", System.StringComparison.OrdinalIgnoreCase))
            return;
        TracingAssessmentPanel[] panels = Object.FindObjectsByType<TracingAssessmentPanel>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        if (panels.Length == 0)
            return;
        foreach (TracingAssessmentPanel panel in panels)
            if (panel != null)
                Object.DestroyImmediate(panel.gameObject);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"Removed {panels.Length} legacy Tracing Assessment Canvas object(s) from Workshop Module.");
    }

    [MenuItem("MariSole/UI/Remove Legacy Tracing Assessment Canvas")]
    public static void RemoveLegacyPanel()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
        {
            return;
        }

        TracingAssessmentPanel[] panels = Object.FindObjectsByType<TracingAssessmentPanel>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        foreach (TracingAssessmentPanel panel in panels)
            if (panel != null)
                Undo.DestroyObjectImmediate(panel.gameObject);
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"Removed {panels.Length} legacy Tracing Assessment Canvas object(s). " +
                  "Workshop UI Authoring now owns guidance and assessment display.");
    }
}
