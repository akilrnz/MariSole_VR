using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Installs the same editable settings layout in both learning modules.</summary>
public static class MariSoleSettingsInstaller
{
    private static readonly string[] Paths = {
        "Assets/Scenes/Workshop Module.unity", "Assets/Scenes/Tutorial Module.unity"
    };

    [MenuItem("MariSole/Settings/Install in Workshop and Tutorial")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before installing Settings.");
        var previous = SceneManager.GetActiveScene();
        var opened = new List<Scene>();
        try
        {
            foreach (string path in Paths)
            {
                var scene = SceneManager.GetSceneByPath(path);
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    opened.Add(scene);
                }
                var view = InstallInScene(scene);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save Settings in " + path);
                Debug.Log("Installed shared Settings: " + path + " (layout " + view.layoutVersion + ")");
            }
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            foreach (var scene in opened)
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }
    }

    public static WorkshopSettingsCanvas InstallInScene(Scene scene)
    {
        WorkshopSettingsCanvas view = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            view = root.GetComponentInChildren<WorkshopSettingsCanvas>(true);
            if (view != null) break;
        }
        if (view == null)
        {
            var go = new GameObject("MariSole Settings Canvas", typeof(RectTransform), typeof(Canvas), typeof(WorkshopSettingsCanvas));
            SceneManager.MoveGameObjectToScene(go, scene);
            view = go.GetComponent<WorkshopSettingsCanvas>();
            Undo.RegisterCreatedObjectUndo(go, "Add shared Settings");
        }
        else Undo.RegisterFullObjectHierarchyUndo(view.gameObject, "Update shared Settings");
        view.uiFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/MariSole/Fonts/Fredoka/Fredoka-Regular SDF.asset");
        view.controllerPictures = new Texture2D[4];
        string[] pictures = { "Left Thumbstick", "Right Thumbstick", "Grip", "Trigger" };
        for (int i = 0; i < pictures.Length; i++)
        {
            view.controllerPictures[i] = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/TutorialSystem/Controller Guides/" + pictures[i] + ".png");
            if (view.controllerPictures[i] == null) throw new InvalidOperationException("Missing Tutorial controller picture: " + pictures[i]);
        }
        view.viewDistance = 1.45f;
        MariSoleSettingsLayout.Build(view);
        bool tutorial = scene.name == "Tutorial Module";
        MariSoleSettingsLayout.ConfigureModule(view, tutorial);
        // Authored but hidden until the player presses Y / Esc.
        view.gameObject.SetActive(false);
        EditorUtility.SetDirty(view);
        return view;
    }
}
