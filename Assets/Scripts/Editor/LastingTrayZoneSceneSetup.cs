#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class LastingTrayZoneSceneSetup
{
    [InitializeOnLoadMethod]
    private static void Schedule() =>
        EditorApplication.delayCall += ConfigureOpenWorkshopScene;

    private static void ConfigureOpenWorkshopScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != "Workshop Module")
            return;
        if (GameObject.Find("LastingTableTrayZone") != null)
            return;

        GameObject table = GameObject.Find("LastingTable");
        if (table == null)
            return;
        Renderer surface = FindSurfaceRenderer(table.transform);
        if (surface == null)
            return;

        GameObject zone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        zone.name = "LastingTableTrayZone";
        Undo.RegisterCreatedObjectUndo(zone, "Create Lasting Table Tray Zone");
        Bounds bounds = surface.bounds;
        zone.transform.position = new Vector3(
            bounds.center.x,
            bounds.max.y + 0.025f,
            bounds.center.z);
        zone.transform.rotation = Quaternion.Euler(0f, table.transform.eulerAngles.y, 0f);
        zone.transform.localScale = new Vector3(0.65f, 0.05f, 0.50f);
        zone.transform.SetParent(table.transform, true);
        BoxCollider collider = zone.GetComponent<BoxCollider>();
        collider.isTrigger = true;
        Renderer guide = zone.GetComponent<Renderer>();
        GameObject stitchingZone = GameObject.Find("StitchingTableTrayZone");
        Renderer existingGuide = stitchingZone != null
            ? stitchingZone.GetComponent<Renderer>()
            : null;
        if (existingGuide != null)
            guide.sharedMaterial = existingGuide.sharedMaterial;
        zone.AddComponent<LastingTableTrayZone>();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = zone;
        Debug.Log("Created editable LastingTableTrayZone on LastingTable.");
    }

    private static Renderer FindSurfaceRenderer(Transform root)
    {
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            if (renderer.name.Equals("Object_4", System.StringComparison.OrdinalIgnoreCase))
                return renderer;
        return root.GetComponentInChildren<Renderer>(true);
    }
}
#endif
