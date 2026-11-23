using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DerbyPatternSceneRecovery
{
    private const string MenuPath =
        "MariSole/Patterns/Restore Derby Patterns Under DB";

    private static readonly string[] AssetPaths =
    {
        "Assets/Prefabs/Models/ShoePattern/Derby/dervyleft.fbx",
        "Assets/Prefabs/Models/ShoePattern/Derby/dervyright.fbx",
        "Assets/Prefabs/Models/ShoePattern/Derby/dervyface.fbx",
        "Assets/Prefabs/Models/ShoePattern/Derby/dervycenter.fbx"
    };

    private static readonly string[] PatternNames =
    {
        "dervyleft",
        "dervyright",
        "dervyface",
        "dervycenter"
    };

    [MenuItem(MenuPath)]
    public static void Restore()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning(
                "Stop Play Mode before restoring Derby patterns."
            );
            return;
        }

        Transform database = FindTransform("ShoePatterns_DB");
        if (database == null)
        {
            Debug.LogError("ShoePatterns_DB was not found in the open scene.");
            return;
        }

        Transform existing = database.Find("DerbyShoes");
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("DerbyShoes already exists under ShoePatterns_DB.");
            return;
        }

        GameObject rootObject = new("DerbyShoes");
        Undo.RegisterCreatedObjectUndo(rootObject, "Restore Derby patterns");
        Transform root = rootObject.transform;
        Undo.SetTransformParent(root, database, "Parent Derby patterns");

        Transform oxfordRoot = database.Find("OxfordShoes");
        if (oxfordRoot != null)
        {
            root.localPosition = oxfordRoot.localPosition;
            root.localRotation = oxfordRoot.localRotation;
            root.localScale = oxfordRoot.localScale;
        }
        else
        {
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;
        }

        for (int i = 0; i < AssetPaths.Length; i++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                AssetPaths[i]
            );
            if (prefab == null)
            {
                Debug.LogError($"Missing Derby pattern: {AssetPaths[i]}");
                continue;
            }

            GameObject instance = PrefabUtility.InstantiatePrefab(
                prefab,
                rootObject.scene
            ) as GameObject;
            if (instance == null)
                continue;

            Undo.RegisterCreatedObjectUndo(instance, "Restore Derby pattern");
            Undo.SetTransformParent(instance.transform, root, "Parent Derby pattern");
            instance.name = PatternNames[i];
            instance.transform.localPosition = new Vector3(
                (i - 1.5f) * 1.8f,
                0f,
                0f
            );
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            NormalizeToWorldSize(instance.transform, 0.30f);
        }

        rootObject.SetActive(true);
        EditorUtility.SetDirty(rootObject);
        EditorSceneManager.MarkSceneDirty(rootObject.scene);
        Selection.activeGameObject = rootObject;
        Debug.Log(
            "Restored four persistent Derby patterns under " +
            "ShoePatterns_DB/DerbyShoes. Review their placement, then save the scene."
        );
    }

    private static Transform FindTransform(string objectName)
    {
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate.name == objectName)
                return candidate;
        }
        return null;
    }

    private static void NormalizeToWorldSize(Transform target, float desiredSize)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        float largest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        if (largest <= 0.000001f)
            return;

        target.localScale *= desiredSize / largest;
    }
}
