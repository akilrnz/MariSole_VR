using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class ShoeSelectionPanelSceneBuilder
{
    static ShoeSelectionPanelSceneBuilder()
    {
        EditorApplication.delayCall += BuildPanelWhenSceneIsReady;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += BuildPanelWhenSceneIsReady;
    }

    [MenuItem("MariSole/Workshop/Create Shoe Selection Canvas")]
    private static void BuildPanelWhenSceneIsReady()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != "WorkShop SImulation Module")
            return;

        ShoeSelectionPanel existing =
            Object.FindFirstObjectByType<ShoeSelectionPanel>(
                FindObjectsInactive.Include
            );
        if (existing != null)
        {
            GameObject board = GameObject.Find("ShoeSelectionBoard");
            if (board != null && !existing.transform.IsChildOf(board.transform))
            {
                Undo.SetTransformParent(
                    existing.transform,
                    board.transform,
                    "Attach shoe selection canvas to board");
                existing.transform.localPosition = Vector3.zero;
                existing.transform.localRotation = Quaternion.identity;
                EditorSceneManager.MarkSceneDirty(scene);
            }

            Selection.activeGameObject = existing.gameObject;
            return;
        }

        if (Object.FindFirstObjectByType<LeatherWorkflow>(
                FindObjectsInactive.Include
            ) == null)
        {
            return;
        }

        ShoeSelectionPanel panel = ShoeSelectionPanel.Create(null);
        Undo.RegisterCreatedObjectUndo(
            panel.gameObject,
            "Create shoe selection canvas"
        );
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = panel.gameObject;

        Debug.Log(
            "Created an editable Shoe Selection Canvas in WorkShop SImulation Module. " +
            "Save the scene after positioning or redesigning it."
        );
    }
}
