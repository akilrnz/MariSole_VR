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
        int nailGuides = 0;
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
                ConfigureHammerAudio(candidate.gameObject);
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

        nailGuides = EnsureAuthoredNailGuides();

        Scene scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log(
            $"LASTING EDIT-MODE SETUP SAVED: {tables} table surface(s), " +
            $"{hammers} Hammer, {nails} Nails, and {nailGuides} authored Nail Guides configured in {scene.name}.");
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

    private static void ConfigureHammerAudio(GameObject hammer)
    {
        const string clipPath =
            "Assets/ASSETS IN MAIN MENU/Audio/History Audio/HAMMERNAIL.mp3";
        AudioSource source = EnsureComponent<AudioSource>(hammer);
        source.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
        source.playOnAwake = false;
        source.loop = false;
        source.volume = 0.9f;
        source.spatialBlend = 1f;
        source.minDistance = 0.2f;
        source.maxDistance = 8f;
        EditorUtility.SetDirty(source);
    }

    private static int EnsureAuthoredNailGuides()
    {
        Transform placement = null;
        foreach (Transform candidate in UnityEngine.Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (!NormalizeName(candidate.name).Equals("nailplacement", StringComparison.Ordinal))
                continue;
            placement = candidate;
            break;
        }
        if (placement == null)
            return 0;

        var poses = new System.Collections.Generic.List<Transform>();
        foreach (Transform child in placement)
        {
            if (child.name.StartsWith("NailGuide", StringComparison.OrdinalIgnoreCase) ||
                child.GetComponentInChildren<Renderer>(true) == null)
                continue;
            poses.Add(child);
        }

        int configured = 0;
        foreach (Transform pose in poses)
        {
            if (!TryReadTrailingNumber(pose.name, out int number))
                continue;
            string guideName = $"NailGuide{number}";
            Transform guide = placement.Find(guideName);
            if (guide == null)
            {
                GameObject guideObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                guideObject.name = guideName;
                Undo.RegisterCreatedObjectUndo(guideObject, $"Create {guideName}");
                Collider collider = guideObject.GetComponent<Collider>();
                if (collider != null)
                    UnityEngine.Object.DestroyImmediate(collider);
                guideObject.transform.SetPositionAndRotation(
                    pose.position + pose.up * 0.018f,
                    pose.rotation);
                guideObject.transform.localScale = new Vector3(0.048f, 0.007f, 0.048f);
                guideObject.transform.SetParent(placement, true);
                guide = guideObject.transform;
            }

            Renderer renderer = guide.GetComponent<Renderer>();
            if (renderer != null)
                GluingPatternSlot.SetGuideColor(renderer, new Color(0.1f, 1f, 0.28f, 0.48f));
            guide.gameObject.SetActive(true);
            EditorUtility.SetDirty(guide.gameObject);
            configured++;
        }
        return configured;
    }

    private static string NormalizeName(string value)
    {
        var builder = new System.Text.StringBuilder();
        foreach (char character in value)
            if (char.IsLetterOrDigit(character))
                builder.Append(char.ToLowerInvariant(character));
        return builder.ToString();
    }

    private static bool TryReadTrailingNumber(string value, out int number)
    {
        number = 0;
        int start = value.Length;
        while (start > 0 && char.IsDigit(value[start - 1]))
            start--;
        return start < value.Length &&
               int.TryParse(value.Substring(start), out number) &&
               number > 0;
    }

    private static T EnsureComponent<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }
}
#endif
