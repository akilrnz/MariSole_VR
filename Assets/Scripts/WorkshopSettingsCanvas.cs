using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public sealed class WorkshopSettingsCanvas : MonoBehaviour
{
    [Header("Play Mode placement")]
    [Min(0.25f)] public float viewDistance = 1.2f;
    public float heightOffset = -0.05f;

    [Header("Optional station poses (position on the floor, blue Z axis towards the work area)")]
    public Transform shoeSelectionReturn, tracingAndCuttingReturn, bondingReturn;
    public Transform stitchingReturn, lastingReturn, finishingReturn;

    [Header("View height")]
    [Tooltip("Optional. If assigned, Reset View will only align to these walkable floor colliders.")]
    public Collider[] viewHeightFloors;
    public string viewHeightUnavailableMessage = "No clear floor here. Step onto an open part of the floor and try again.";

    [Header("Runtime copy")]
    public string pausedMessage = "Workshop paused";
    public string returnUnavailableMessage = "No clear return spot at this station.";
    public string restartTitle = "Restart Workshop?";
    [TextArea] public string restartMessage = "This clears your current run and scores, then returns to Shoe Selection in the same mode.";
    public string exitTitle = "Exit to Main Menu?";
    [TextArea] public string exitMessage = "This ends the current run. Unfinished progress and scores will not be kept.";
    public string scoringTitle = "Scoring Mechanics";
    [TextArea(2, 6)] public string guidedScoring =
        "Guided is untimed. Follow the wrist instructions and tool guides to complete each stage. Open the assessments for the breakdown.";
    [TextArea(4, 10)] public string unguidedScoring =
        "Unguided stage scores use 50 workflow points and 50 time points. Passing is 50%.\n\n" +
        "Full time: 2:00 through Stitching; Lasting 3:30 (active work); Finishing & Boxing 3:00.\n" +
        "After target: up to 10 time points lost per extra 30 seconds.\n\n" +
        "Error deductions and retry/skip availability depend on the stage. See each stage assessment for its breakdown.";

    [Header("Scene UI bindings")]
    public RectTransform home, detail;
    public TMP_Text status, detailTitle, detailBody, musicLabel, effectsLabel;
    public Button resumeButton, returnButton, scoringButton, restartButton, exitButton, backButton, confirmButton;
    public Button resetHeightButton;
    public Slider musicSlider, effectsSlider;

    internal bool IsWired => home != null && detail != null && status != null && detailTitle != null &&
        detailBody != null && musicLabel != null && effectsLabel != null && resumeButton != null &&
        returnButton != null && scoringButton != null && restartButton != null && exitButton != null &&
        backButton != null && confirmButton != null && musicSlider != null && effectsSlider != null;

    internal Transform GetReturnPose(WorkshopProcess process) => process switch
    {
        WorkshopProcess.ShoeSelection => shoeSelectionReturn,
        WorkshopProcess.PatternMaking or WorkshopProcess.Cutting => tracingAndCuttingReturn,
        WorkshopProcess.BondingAndGluing => bondingReturn,
        WorkshopProcess.Stitching => stitchingReturn,
        WorkshopProcess.Lasting => lastingReturn,
        WorkshopProcess.FinishingAndBoxing or WorkshopProcess.Completed => finishingReturn,
        _ => null
    };
}

#if UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
internal static class WorkshopSettingsCanvasAuthoring
{
    static WorkshopSettingsCanvasAuthoring()
    {
        UnityEditor.EditorApplication.delayCall += () => EnsureInOpenScenes();
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += (_, _) => EnsureInOpenScenes();
        UnityEditor.EditorApplication.playModeStateChanged += state =>
        {
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode) EnsureInOpenScenes();
        };
    }

    [UnityEditor.MenuItem("MariSole/Workshop/Create or Select Settings Canvas")]
    private static void SelectCanvas()
    {
        var view = EnsureInOpenScenes();
        if (view != null)
        {
            UnityEditor.Selection.activeGameObject = view.gameObject;
            UnityEditor.SceneView.lastActiveSceneView?.FrameSelected();
        }
        else
            Debug.Log("Open Workshop Module in Edit Mode to author its Workshop Settings Canvas.");
    }

    private static WorkshopSettingsCanvas EnsureInOpenScenes()
    {
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode ||
            UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() != null) return null;
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!scene.isLoaded || scene.path != "Assets/Scenes/Workshop Module.unity") continue;
            foreach (var root in scene.GetRootGameObjects())
            {
                var existing = root.GetComponentInChildren<WorkshopSettingsCanvas>(true);
                if (existing != null)
                {
                    if (existing.IsWired && existing.resetHeightButton == null)
                    {
                        var resume = (RectTransform)existing.resumeButton.transform;
                        var resumeLabel = resume.Find("Label") as RectTransform;
                        UnityEditor.Undo.RecordObjects(new Object[] { existing, resume }, "Add Reset View");
                        if (resumeLabel != null) UnityEditor.Undo.RecordObject(resumeLabel, "Add Reset View");
                        var added = WorkshopSettingsMenu.EnsureHeightButton(existing);
                        UnityEditor.Undo.RegisterCreatedObjectUndo(added.gameObject, "Add Reset View");
                        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                    }
                    else if (existing.resetHeightButton != null)
                    {
                        var button = existing.resetHeightButton;
                        var label = button.transform.Find("Label")?.GetComponent<TMP_Text>();
                        if (button.name == "Reset View Height" || (label != null && label.text == "Reset View Height"))
                        {
                            UnityEditor.Undo.RecordObject(button.gameObject, "Rename Reset View");
                            if (label != null) UnityEditor.Undo.RecordObject(label, "Rename Reset View");
                            WorkshopSettingsMenu.EnsureHeightButton(existing);
                            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                        }
                    }
                    return existing;
                }
            }

            var view = WorkshopSettingsMenu.CreateCanvas();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(view.gameObject, scene);
            var board = WorkshopStationReturn.Find(scene, "Shoe Selection Canvas", "ShoeSelectionBoard");
            if (board != null)
            {
                var forward = Vector3.ProjectOnPlane(board.forward, Vector3.up).normalized;
                if (forward == Vector3.zero) forward = Vector3.forward;
                view.transform.SetPositionAndRotation(board.position - forward * 0.12f + Vector3.up * 0.96f,
                    Quaternion.LookRotation(forward));
            }
            UnityEditor.Undo.RegisterCreatedObjectUndo(view.gameObject, "Create Workshop Settings Canvas");
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            return view;
        }
        return null;
    }
}
#endif
