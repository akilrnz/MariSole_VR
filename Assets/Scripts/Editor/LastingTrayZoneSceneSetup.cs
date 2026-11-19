#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Refits the assigned guide without moving or deleting authored objects.</summary>
public static class LastingTrayZoneSceneSetup
{
    [MenuItem("MariSole/Workshop/Fit Lasting Handoff To Assigned Guide")]
    private static void ConfigureOpenWorkshopScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        foreach (LastingTrayPlacement placement in Object.FindObjectsByType<LastingTrayPlacement>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!placement.gameObject.scene.IsValid()) continue;
            Undo.RecordObject(placement.transform, "Fit lasting handoff");
            Undo.RecordObject(placement.GetComponent<BoxCollider>(), "Fit lasting handoff");
            placement.ConfigureGuideArea();
            EditorUtility.SetDirty(placement);
            EditorSceneManager.MarkSceneDirty(placement.gameObject.scene);
        }
    }
}
#endif
