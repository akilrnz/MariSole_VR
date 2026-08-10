using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ScissorsCutPointSetupEditor
{
    private const string MenuPath = "MariSole/Scissors/Create or Select CutPoint";

    [MenuItem(MenuPath)]
    private static void CreateOrSelectCutPoint()
    {
        Transform scissors = FindSelectedScissorsRoot();
        if (scissors == null)
        {
            EditorUtility.DisplayDialog(
                "Scissors CutPoint",
                "Select MM_scissors or one of its children first.",
                "OK");
            return;
        }

        Transform cutPoint = scissors.Find("CutPoint");
        if (cutPoint == null)
        {
            GameObject pointObject = new("CutPoint");
            Undo.RegisterCreatedObjectUndo(pointObject, "Create Scissors CutPoint");
            cutPoint = pointObject.transform;
            cutPoint.SetParent(scissors, false);
            cutPoint.position = EstimateBladePosition(scissors);
        }

        if (cutPoint.GetComponent<ScissorsCutPointGizmo>() == null)
            Undo.AddComponent<ScissorsCutPointGizmo>(cutPoint.gameObject);

        Selection.activeGameObject = cutPoint.gameObject;
        EditorGUIUtility.PingObject(cutPoint.gameObject);
        EditorSceneManager.MarkSceneDirty(cutPoint.gameObject.scene);
        SceneView.lastActiveSceneView?.FrameSelected();
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateCreateOrSelectCutPoint()
    {
        return FindSelectedScissorsRoot() != null;
    }

    private static Transform FindSelectedScissorsRoot()
    {
        Transform candidate = Selection.activeTransform;
        while (candidate != null)
        {
            if (candidate.name.IndexOf("scissor", StringComparison.OrdinalIgnoreCase) >= 0)
                return candidate;

            candidate = candidate.parent;
        }

        return null;
    }

    private static Vector3 EstimateBladePosition(Transform scissors)
    {
        Renderer[] renderers = scissors.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return scissors.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        Transform grabPoint = scissors.Find("GrabPoint");
        Vector3 origin = grabPoint != null ? grabPoint.position : scissors.position;
        Vector3 direction = bounds.center - origin;
        if (direction.sqrMagnitude <= Mathf.Epsilon)
            return bounds.center;

        direction.Normalize();
        Vector3 extents = bounds.extents;
        float projectedExtent =
            Mathf.Abs(direction.x) * extents.x +
            Mathf.Abs(direction.y) * extents.y +
            Mathf.Abs(direction.z) * extents.z;
        return bounds.center + direction * projectedExtent * 0.65f;
    }
}
