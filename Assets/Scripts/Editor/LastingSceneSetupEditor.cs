#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class LastingSceneSetupEditor
{
    [MenuItem("MariSole/Setup Lasting Scene Objects")]
    public static void SetupLastingSceneObjects()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Exit Play Mode before running Lasting Scene Setup.");
            return;
        }

        int tables = 0;
        int hammers = 0;
        int nails = 0;
        foreach (Transform candidate in UnityEngine.Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate == null)
                continue;
            if (candidate.name.IndexOf("LastingTable", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (EnsureTableSurface(candidate))
                    tables++;
            }
            else if (candidate.name.Equals("Hammer", StringComparison.OrdinalIgnoreCase))
            {
                ConfigurePickup(candidate.gameObject, false, 0.04f);
                EnsureComponent<WorkshopDetachOnGrab>(candidate.gameObject);
                EnsureComponent<WorkshopHammerController>(candidate.gameObject);
                hammers++;
            }
            else if (candidate.name.Equals("NailBox", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Transform nail in candidate)
                {
                    if (!nail.name.StartsWith("Nail", StringComparison.OrdinalIgnoreCase))
                        continue;
                    ConfigurePickup(nail.gameObject, true, 0.03f);
                    EnsureComponent<WorkshopNailPickup>(nail.gameObject);
                    nails++;
                }
            }
        }

        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log(
            $"LASTING EDIT-MODE SETUP SAVED: {tables} table surface(s), " +
            $"{hammers} Hammer, and {nails} Nails configured in {scene.name}.");
    }

    private static bool EnsureTableSurface(Transform table)
    {
        const string surfaceName = "Lasting Work Surface Collider";
        Transform existing = table.Find(surfaceName);
        if (existing != null)
        {
            BoxCollider existingCollider = existing.GetComponent<BoxCollider>();
            if (existingCollider != null)
            {
                existingCollider.enabled = true;
                existingCollider.isTrigger = false;
                EditorUtility.SetDirty(existingCollider);
                return true;
            }
        }

        Renderer[] renderers = table.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return false;
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        GameObject surface = existing != null
            ? existing.gameObject
            : new GameObject(surfaceName);
        Undo.RegisterCreatedObjectUndo(surface, "Create Lasting Table Collider");
        surface.transform.SetParent(table, true);
        surface.transform.position = new Vector3(bounds.center.x, bounds.max.y - 0.015f, bounds.center.z);
        surface.transform.rotation = Quaternion.identity;
        Vector3 scale = table.lossyScale;
        surface.transform.localScale = new Vector3(
            1f / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
        BoxCollider collider = surface.GetComponent<BoxCollider>();
        if (collider == null)
            collider = surface.AddComponent<BoxCollider>();
        collider.enabled = true;
        collider.isTrigger = false;
        collider.center = Vector3.zero;
        collider.size = new Vector3(
            Mathf.Max(0.35f, bounds.size.x),
            0.10f,
            Mathf.Max(0.35f, bounds.size.z));
        EditorUtility.SetDirty(surface);
        return true;
    }

    private static void ConfigurePickup(GameObject target, bool nail, float minimumWorldSize)
    {
        Rigidbody body = EnsureComponent<Rigidbody>(target);
        body.useGravity = !nail;
        body.isKinematic = nail;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = nail
            ? CollisionDetectionMode.ContinuousSpeculative
            : CollisionDetectionMode.ContinuousDynamic;

        BoxCollider collider = target.GetComponent<BoxCollider>();
        if (collider == null)
            collider = target.AddComponent<BoxCollider>();
        FitCollider(target.transform, collider, minimumWorldSize);
        collider.enabled = true;
        collider.isTrigger = false;

        XRGrabInteractable grab = EnsureComponent<XRGrabInteractable>(target);
        grab.colliders.Clear();
        grab.colliders.Add(collider);
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = false;
        grab.snapToColliderVolume = true;
        grab.reinitializeDynamicAttachEverySingleGrab = true;
        grab.attachEaseInTime = 0f;
        grab.enabled = true;
        EnsureComponent<WorkshopToolRecovery>(target);

        EditorUtility.SetDirty(target);
        EditorUtility.SetDirty(body);
        EditorUtility.SetDirty(collider);
        EditorUtility.SetDirty(grab);
    }

    private static void FitCollider(Transform root, BoxCollider collider, float minimumWorldSize)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            collider.center = Vector3.zero;
            collider.size = Vector3.one * minimumWorldSize;
            return;
        }
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        collider.center = root.InverseTransformPoint(bounds.center);
        Vector3 scale = root.lossyScale;
        collider.size = new Vector3(
            Mathf.Max(bounds.size.x, minimumWorldSize) / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            Mathf.Max(bounds.size.y, minimumWorldSize) / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
            Mathf.Max(bounds.size.z, minimumWorldSize) / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
    }

    private static T EnsureComponent<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }
}
#endif
