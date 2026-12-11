using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ScissorsCutPointSetupEditor
{
    private const string MenuPath = "MariSole/Scissors/Create or Select Blade Edge Markers";

    [MenuItem(MenuPath)]
    private static void CreateOrSelectBladeEdgeMarkers()
    {
        Transform scissors = FindSelectedScissorsRoot();
        if (scissors == null) return;
        bool creating = scissors.Find("BladeEdgeStart") == null || scissors.Find("BladeEdgeEnd") == null;
        Transform start = FindOrCreateMarker(scissors, "BladeEdgeStart", ScissorsPrimaryButton.DefaultBladeEdgeStartX);
        Transform end = FindOrCreateMarker(scissors, "BladeEdgeEnd", ScissorsPrimaryButton.DefaultBladeEdgeEndX);
        Selection.objects = new Object[] { start.gameObject, end.gameObject };
        EditorGUIUtility.PingObject(end.gameObject);
        if (creating) EditorSceneManager.MarkSceneDirty(scissors.gameObject.scene);
    }

    [MenuItem(MenuPath, true)]
    private static bool CanEditBladeEdgeMarkers() =>
        !EditorApplication.isPlayingOrWillChangePlaymode && FindSelectedScissorsRoot() != null;

    private static Transform FindSelectedScissorsRoot()
    {
        for (Transform candidate = Selection.activeTransform; candidate != null; candidate = candidate.parent)
            if (candidate.gameObject.scene.IsValid() &&
                candidate.Find("UpperBlade") != null && candidate.Find("LowerBlade") != null)
                return candidate;
        return null;
    }

    private static Transform FindOrCreateMarker(Transform scissors, string name, float along)
    {
        Transform existing = scissors.Find(name);
        if (existing != null) return existing;
        GameObject marker = new(name);
        Undo.RegisterCreatedObjectUndo(marker, "Create scissors blade edge marker");
        Undo.SetTransformParent(marker.transform, scissors, "Parent blade edge marker");
        Vector3 local = Vector3.right * along;
        marker.transform.position = (scissors.Find("UpperBlade").TransformPoint(local) +
                                     scissors.Find("LowerBlade").TransformPoint(local)) * 0.5f;
        marker.transform.localRotation = Quaternion.identity;
        Undo.AddComponent<ScissorsCutPointGizmo>(marker);
        return marker.transform;
    }
}
