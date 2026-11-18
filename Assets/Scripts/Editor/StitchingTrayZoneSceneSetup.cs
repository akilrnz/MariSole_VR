#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class StitchingTrayZoneSceneSetup
{
    [InitializeOnLoadMethod]
    private static void ScheduleSetup()
    {
        EditorApplication.delayCall += ConfigureOpenWorkshopScene;
    }

    private static void ConfigureOpenWorkshopScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != "Workshop Module")
            return;

        GameObject zoneObject = GameObject.Find("StitchingTableTrayZone");
        if (zoneObject == null)
            return;

        bool changed = false;
        GluingTableTrayZone oldZone =
            zoneObject.GetComponent<GluingTableTrayZone>();
        if (oldZone != null)
        {
            Object.DestroyImmediate(oldZone, true);
            changed = true;
        }

        StitchingTableTrayZone stitchingZone =
            zoneObject.GetComponent<StitchingTableTrayZone>();
        if (stitchingZone == null)
        {
            stitchingZone = zoneObject.AddComponent<StitchingTableTrayZone>();
            EditorUtility.SetDirty(stitchingZone);
            changed = true;
        }

        if (!changed)
            return;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Configured StitchingTableTrayZone for PatternTray handoff.");
    }
}
#endif
