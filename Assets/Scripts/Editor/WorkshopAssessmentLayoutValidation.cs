#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Checks native TMP layout on temporary copies, without changing the open scene.</summary>
[InitializeOnLoad]
public static class WorkshopAssessmentLayoutValidation
{
    static WorkshopAssessmentLayoutValidation()
    {
        EditorApplication.delayCall += ValidateWhenReady;
        EditorApplication.delayCall += ValidateLastingTargets;
        EditorSceneManager.sceneOpened += (_, __) => EditorApplication.delayCall += ValidateWhenReady;
    }

    [MenuItem("MariSole/UI/Validate Assessment Layout")]
    public static void ValidateWhenReady()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || active.name != "Workshop Module") return;
        GameObject root = GameObject.Find("Workshop UI Authoring");
        Transform stage = root != null ? root.transform.Find("Stage Assessment Panel") : null;
        Transform overall = root != null ? root.transform.Find("Overall Assessment Panel") : null;
        if (stage == null || overall == null) return;
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            CheckCopy(stage.gameObject, preview, true);
            CheckCopy(stage.gameObject, preview, false);
            CheckCopy(overall.gameObject, preview, false);
            Debug.Log("[MariSole] Assessment overlap checks passed (3 native TMP layouts).");
        }
        catch (Exception error)
        {
            Debug.LogError("[MariSole] Assessment overlap check failed: " + error.Message);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    [MenuItem("MariSole/Workshop/Validate Stretch Targets")]
    public static void ValidateLastingTargets()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || active.name != "Workshop Module") return;
        Transform shoe = null;
        foreach (Transform item in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (item.gameObject.scene == active && item.name == "OxfordLastingLeft") { shoe = item; break; }
        if (shoe == null) return;
        try
        {
            Transform starts = null, targets = null;
            foreach (Transform item in shoe.GetComponentsInChildren<Transform>(true))
            {
                if (item.name == "UnstretchPoints") starts = item;
                if (item.name == "StretchPointsFinished") targets = item;
            }
            if (starts == null || targets == null) throw new InvalidOperationException("Stretch containers are missing.");
            var byIndex = new Dictionary<int, Transform>();
            foreach (Transform target in targets)
            {
                var number = System.Text.RegularExpressions.Regex.Match(target.name, @"(\d+)$");
                if (number.Success) byIndex[int.Parse(number.Value)] = target;
            }
            int count = 0;
            foreach (Transform start in starts)
            {
                var number = System.Text.RegularExpressions.Regex.Match(start.name, @"(\d+)$");
                if (!number.Success) continue;
                if (!byIndex.TryGetValue(int.Parse(number.Value), out Transform target))
                    throw new InvalidOperationException("Missing target for " + start.name);
                if (start.GetComponentInChildren<MeshFilter>(true) == null || target.GetComponentInChildren<MeshFilter>(true) == null)
                    throw new InvalidOperationException("Missing stretch geometry for " + start.name);
                Bounds from = LastingWorkflowManager.GetStretchBounds(start);
                Bounds to = LastingWorkflowManager.GetStretchBounds(target);
                if (from.size.sqrMagnitude <= 0f || to.size.sqrMagnitude <= 0f)
                    throw new InvalidOperationException("Empty stretch geometry for " + start.name);
                count++;
            }
            if (count == 0) throw new InvalidOperationException("No matching stretch pairs.");
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject parent = new("Inactive Stretch Bounds Probe");
                SceneManager.MoveGameObjectToScene(parent, preview);
                parent.transform.SetPositionAndRotation(new Vector3(10f, 2f, -3f), Quaternion.Euler(0f, 50f, 0f));
                parent.transform.localScale = new Vector3(2f, 1f, 0.5f);
                parent.SetActive(false);
                GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mesh.transform.SetParent(parent.transform, false);
                mesh.transform.localPosition = new Vector3(1f, 0.1f, -0.5f);
                mesh.transform.localScale = new Vector3(0.03f, 0.02f, 0.06f);
                Bounds hidden = LastingWorkflowManager.GetStretchBounds(parent.transform);
                Vector3 expected = mesh.transform.TransformPoint(mesh.GetComponent<MeshFilter>().sharedMesh.bounds.center);
                if (Vector3.Distance(hidden.center, expected) > 0.0001f || hidden.size.sqrMagnitude <= 0f)
                    throw new InvalidOperationException("Inactive, offset stretch geometry returned the wrong bounds.");
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
            Debug.Log($"[MariSole] Stretch target checks passed: {count} matched pairs; inactive geometry bounds verified.");
        }
        catch (Exception error) { Debug.LogError("[MariSole] Stretch target check failed: " + error.Message); }
    }

    private static void CheckCopy(GameObject source, Scene preview, bool bothButtons)
    {
        GameObject copy = WorkshopPanelCloneUtility.CloneDisplay(source, null, "Assessment Layout Validation Copy");
        copy.SetActive(false);
        SceneManager.MoveGameObjectToScene(copy, preview);
        copy.hideFlags = HideFlags.HideAndDontSave;
        foreach (TMP_Text text in copy.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name == "Assessment Results" || text.name == "Stage Scores")
                text.text = "Overall Score: <b>100.0%</b>\nPath Accuracy: 100.0%\nOutline Coverage: 100.0%\n" +
                    "Within Tolerance: 100.0%\nAverage Deviation: 0.0 mm\nSequence Violations: 0\n\n" +
                    "All required shoe-making operations have been completed in the correct sequence. " +
                    "This longer feedback checks wrapping and spacing before the buttons.";
            if (text.name == "Assessment Feedback" || text.name == "Overall Footer")
                text.text = "Stage complete. Review the results, then continue when ready. " +
                    "Retries apply only to the current cutting attempt and preserve earlier completed modules.";
        }
        foreach (Button button in copy.GetComponentsInChildren<Button>(true))
            button.gameObject.SetActive(bothButtons || button.name.Contains("Retry"));
        WorkshopEditablePanels.RebuildAssessmentLayout(copy);
        RectTransform panel = (RectTransform)copy.transform;
        var controls = new List<RectTransform>();
        foreach (Transform child in copy.transform)
        {
            if (!child.gameObject.activeSelf) continue;
            TMP_Text text = child.GetComponent<TMP_Text>();
            if (text == null && child.GetComponent<Button>() == null) continue;
            RectTransform rect = (RectTransform)child;
            controls.Add(rect);
            if (text != null && text.GetPreferredValues(text.text, rect.rect.width, Mathf.Infinity).y > rect.rect.height + 1f)
                throw new InvalidOperationException(source.name + ": text exceeds its row: " + text.name);
        }
        for (int i = 0; i < controls.Count; i++)
        {
            Rect first = InPanel(controls[i], panel);
            if (first.xMin < panel.rect.xMin - 1f || first.xMax > panel.rect.xMax + 1f ||
                first.yMin < panel.rect.yMin - 1f || first.yMax > panel.rect.yMax + 1f)
                throw new InvalidOperationException(source.name + ": control extends outside panel: " + controls[i].name);
            for (int j = i + 1; j < controls.Count; j++)
                if (first.Overlaps(InPanel(controls[j], panel)))
                    throw new InvalidOperationException(source.name + ": overlapping " + controls[i].name + " and " + controls[j].name);
        }
        UnityEngine.Object.DestroyImmediate(copy);
    }

    private static Rect InPanel(RectTransform rect, RectTransform panel)
    {
        Vector3[] corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector3 min = panel.InverseTransformPoint(corners[0]);
        Vector3 max = min;
        foreach (Vector3 world in corners)
        {
            Vector3 point = panel.InverseTransformPoint(world);
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }
}
#endif
