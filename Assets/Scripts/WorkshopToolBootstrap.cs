using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Makes the models placed under a "Tools" object grabbable at runtime.
/// Scissors are also supported when they are placed directly in the scene.
/// </summary>
public static class WorkshopToolBootstrap
{
    private static bool subscribed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        if (subscribed)
            SceneManager.sceneLoaded -= OnSceneLoaded;

        subscribed = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        ConfigureSceneTools();

        if (subscribed)
            return;

        SceneManager.sceneLoaded += OnSceneLoaded;
        subscribed = true;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ConfigureSceneTools();
    }

    private static void ConfigureSceneTools()
    {
        Transform[] transforms = UnityEngine.Object.FindObjectsByType<Transform>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        var toolRoots = new HashSet<GameObject>();

        foreach (Transform candidate in transforms)
        {
            if (candidate == null)
                continue;

            if (candidate.name.Equals("Tools", StringComparison.OrdinalIgnoreCase) ||
                candidate.name.Equals("ToolsGrabbingTable", StringComparison.OrdinalIgnoreCase))
            {
                for (int childIndex = 0; childIndex < candidate.childCount; childIndex++)
                {
                    Transform child = candidate.GetChild(childIndex);
                    if (!IsHistoryExhibit(child))
                        toolRoots.Add(child.gameObject);
                }
            }

            if (IsHistoryExhibit(candidate))
                continue;

            if (IsScissors(candidate.name) || IsGlueBrush(candidate.name) ||
                IsRugby(candidate.name) || IsLastingPlier(candidate.name))
                toolRoots.Add(ResolveToolRoot(candidate));
        }

        foreach (GameObject toolRoot in toolRoots)
            ConfigureTool(toolRoot);

        ConfigureSecondLastingTableCollision(transforms);
        ConfigureHammerAndNails(transforms);
    }

    private static void ConfigureSecondLastingTableCollision(Transform[] transforms)
    {
        foreach (Transform table in transforms)
        {
            if (table == null || (table.name != "LastingTable2" && table.name != "LastingTable (2)"))
                continue;
            Transform surface = table.Find("Object_4");
            if (surface == null || !TryGetLocalRendererBounds(surface, out Bounds meshBounds))
                continue;
            surface.TryGetComponent(out MeshCollider original);

            Vector3 scale = surface.lossyScale;
            float yScale = Mathf.Max(0.001f, Mathf.Abs(scale.y));
            float thickness = 0.04f / yScale;
            // GetComponent can return a Unity null object that CLR's ?? does not catch.
            if (!surface.TryGetComponent(out BoxCollider top) || top == null)
                top = surface.gameObject.AddComponent<BoxCollider>();
            top.center = new Vector3(meshBounds.center.x, meshBounds.max.y - thickness / 2f, meshBounds.center.z);
            top.size = new Vector3(meshBounds.size.x, thickness, meshBounds.size.z);
            top.isTrigger = false;
            top.enabled = true;
            if (original != null) original.enabled = false;

            // Keep the tabletop solid for tools while letting the locomotion
            // capsule reach past the overhang to the narrower cabinet body.
            foreach (var origin in UnityEngine.Object.FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var locomotionBody in origin.GetComponentsInChildren<CharacterController>())
                    if (locomotionBody.enabled)
                        Physics.IgnoreCollision(top, locomotionBody);

            float bodyHeight = meshBounds.size.y - 0.12f / yScale;
            if (bodyHeight <= 0f) continue;
            const string bodyName = "Lasting Table 2 Cabinet Collision";
            Transform body = surface.Find(bodyName);
            if (body == null)
            {
                body = new GameObject(bodyName).transform;
                body.SetParent(surface, false);
            }
            if (!body.TryGetComponent(out BoxCollider cabinet) || cabinet == null)
                cabinet = body.gameObject.AddComponent<BoxCollider>();
            cabinet.center = new Vector3(meshBounds.center.x, meshBounds.min.y + bodyHeight / 2f, meshBounds.center.z);
            cabinet.size = new Vector3(
                Mathf.Max(meshBounds.size.x * 0.5f, meshBounds.size.x - 0.24f / Mathf.Max(0.001f, Mathf.Abs(scale.x))),
                bodyHeight,
                Mathf.Max(meshBounds.size.z * 0.5f, meshBounds.size.z - 0.24f / Mathf.Max(0.001f, Mathf.Abs(scale.z))));
        }
    }

    private static void ConfigureHammerAndNails(Transform[] transforms)
    {
        Transform hammer = null;
        Transform nailBox = null;
        foreach (Transform candidate in transforms)
        {
            if (candidate == null)
                continue;
            if (candidate.name.Equals("Hammer", StringComparison.OrdinalIgnoreCase))
                hammer = candidate;
            else if (candidate.name.Equals("NailBox", StringComparison.OrdinalIgnoreCase))
                nailBox = candidate;
        }

        if (hammer != null)
        {
            ConfigureHammerIndicator(hammer, "HammerHead");
            ConfigureHammerIndicator(hammer, "HammerClaw");
            ConfigureHammerIndicator(hammer, "Sphere");
            XRGrabInteractable hammerGrab = ConfigureSimplePickup(hammer.gameObject, true);
            hammerGrab.selectMode = InteractableSelectMode.Single;
            WorkshopDetachOnGrab detach = hammer.GetComponent<WorkshopDetachOnGrab>() ??
                                          hammer.gameObject.AddComponent<WorkshopDetachOnGrab>();
            detach.Configure(hammerGrab);
            WorkshopHammerController hammerController =
                hammer.GetComponent<WorkshopHammerController>() ??
                hammer.gameObject.AddComponent<WorkshopHammerController>();
            hammerController.Configure(hammerGrab);
            Debug.Log("Configured Hammer as a grabbable lasting tool.", hammer);
        }
        if (nailBox == null)
            return;

        foreach (Transform nail in nailBox)
        {
            if (!nail.name.StartsWith("Nail", StringComparison.OrdinalIgnoreCase))
                continue;
            XRGrabInteractable grab = ConfigureSimplePickup(nail.gameObject, false);
            EnsureMinimumGrabSize(nail.gameObject, 0.03f);
            WorkshopNailPickup pickup = nail.GetComponent<WorkshopNailPickup>() ??
                                        nail.gameObject.AddComponent<WorkshopNailPickup>();
            pickup.Configure(grab);
        }
        Debug.Log($"Configured {nailBox.childCount} NailBox child objects for pickup.", nailBox);
    }

    private static void ConfigureHammerIndicator(Transform hammer, string indicatorName)
    {
        Transform indicator = null;
        foreach (Transform candidate in hammer.GetComponentsInChildren<Transform>(true))
        {
            if (!candidate.name.Equals(indicatorName, StringComparison.OrdinalIgnoreCase))
                continue;
            indicator = candidate;
            break;
        }
        if (indicator == null)
            return;

        foreach (Renderer renderer in indicator.GetComponentsInChildren<Renderer>(true))
            renderer.enabled = false;
        foreach (Collider indicatorCollider in indicator.GetComponentsInChildren<Collider>(true))
        {
            indicatorCollider.enabled = true;
            indicatorCollider.isTrigger = true;
        }
    }

    private static XRGrabInteractable ConfigureSimplePickup(
        GameObject target,
        bool useGravity)
    {
        Rigidbody body = target.GetComponent<Rigidbody>() ?? target.AddComponent<Rigidbody>();
        body.useGravity = useGravity;
        body.isKinematic = !useGravity;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = useGravity
            ? CollisionDetectionMode.ContinuousDynamic
            : CollisionDetectionMode.ContinuousSpeculative;

        BoxCollider collider = target.GetComponent<BoxCollider>() ?? AddBoundsCollider(target);
        if (collider != null)
        {
            collider.enabled = true;
            collider.isTrigger = false;
        }

        XRGrabInteractable grab = target.GetComponent<XRGrabInteractable>() ??
                                  target.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        if (collider != null)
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

        WorkshopToolRecovery recovery = target.GetComponent<WorkshopToolRecovery>() ??
                                        target.AddComponent<WorkshopToolRecovery>();
        recovery.Configure(null, 1.5f, 2f, true, false);
        return grab;
    }

    private static void EnsureMinimumGrabSize(GameObject target, float minimumWorldSize)
    {
        BoxCollider collider = target.GetComponent<BoxCollider>();
        if (collider == null)
            return;
        Vector3 scale = target.transform.lossyScale;
        collider.size = new Vector3(
            Mathf.Max(collider.size.x, minimumWorldSize / Mathf.Max(0.0001f, Mathf.Abs(scale.x))),
            Mathf.Max(collider.size.y, minimumWorldSize / Mathf.Max(0.0001f, Mathf.Abs(scale.y))),
            Mathf.Max(collider.size.z, minimumWorldSize / Mathf.Max(0.0001f, Mathf.Abs(scale.z))));
    }

    private static bool IsScissors(string objectName)
    {
        return !IsDecorativeToolObject(objectName) &&
               objectName.IndexOf("scissor", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsGlueBrush(string objectName)
    {
        return !IsDecorativeToolObject(objectName) &&
               (objectName.IndexOf("paintbrush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("gluebrush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("glue brush", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    private static bool IsRugby(string objectName)
    {
        return !IsDecorativeToolObject(objectName) &&
               objectName.IndexOf("rugby", StringComparison.OrdinalIgnoreCase) >= 0 &&
               objectName.IndexOf("liquid", StringComparison.OrdinalIgnoreCase) < 0 &&
               objectName.IndexOf("trigger", StringComparison.OrdinalIgnoreCase) < 0 &&
               objectName.IndexOf("patch", StringComparison.OrdinalIgnoreCase) < 0;
    }

    private static bool IsLastingPlier(string objectName)
    {
        if (IsDecorativeToolObject(objectName))
            return false;
        // Accept Unity duplicate/clone suffixes but not the authored UI panel
        // "LASTING PLIER NOT FOUND", or other labels mentioning the plier.
        int suffix = objectName.IndexOf('(');
        string name = suffix >= 0 ? objectName.Substring(0, suffix) : objectName;
        string normalized = name.Replace(" ", string.Empty).Replace("_", string.Empty);
        return normalized.Equals("lastingplier", StringComparison.OrdinalIgnoreCase) ||
               normalized.Equals("lastingpier", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDecorativeToolObject(string objectName)
    {
        return objectName.IndexOf("label", StringComparison.OrdinalIgnoreCase) >= 0 ||
               objectName.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0 ||
               objectName.IndexOf("guide", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// History exhibits can live below an environment object named "TOOLS" and
    /// can contain names such as Rugby. They are fixed museum displays, not
    /// workshop pickup tools, so never add runtime physics or grab components.
    /// </summary>
    private static bool IsHistoryExhibit(Transform candidate)
    {
        if (candidate == null)
            return false;

        return candidate.GetComponentInParent<HistoryTourStop>(true) != null ||
               candidate.GetComponentInChildren<HistoryTourStop>(true) != null;
    }

    /// <summary>
    /// Imported tools often use a named mesh below a separate Rigidbody root
    /// (for example GlueBrush/PaintBrush3v2). Configuring both objects creates
    /// nested rigidbodies, allowing the visible mesh to separate and fall away
    /// as soon as Play Mode begins. Always configure the existing physics root.
    /// </summary>
    private static GameObject ResolveToolRoot(Transform candidate)
    {
        Rigidbody parentBody = candidate.GetComponentInParent<Rigidbody>();
        if (parentBody != null)
            return parentBody.gameObject;

        Transform root = candidate;
        while (root.parent != null &&
               (IsScissors(root.parent.name) || IsGlueBrush(root.parent.name) ||
                IsLastingPlier(root.parent.name)))
        {
            root = root.parent;
        }

        return root.gameObject;
    }

    private static void ConfigureTool(GameObject toolRoot)
    {
        if (toolRoot == null)
            return;

        bool isScissors = IsScissors(toolRoot.name);
        bool isBrush = IsGlueBrush(toolRoot.name);
        bool isRugby = IsRugby(toolRoot.name);
        bool isLastingPlier = IsLastingPlier(toolRoot.name);

        if (isLastingPlier)
        {
            Transform jawPoint = FindDescendant(toolRoot.transform, "JawPoint");
            if (jawPoint != null)
            {
                foreach (Collider jawCollider in jawPoint.GetComponents<Collider>())
                    jawCollider.isTrigger = true;
            }
        }

        Rigidbody body = toolRoot.GetComponent<Rigidbody>();
        if (body == null)
            body = toolRoot.AddComponent<Rigidbody>();

        body.useGravity = true;
        if (isScissors || isBrush || isRugby || isLastingPlier)
            body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        if (!HasSolidCollider(toolRoot))
            AddBoundsCollider(toolRoot);

        XRGrabInteractable grabInteractable = toolRoot.GetComponent<XRGrabInteractable>();
        if (grabInteractable == null)
            grabInteractable = toolRoot.AddComponent<XRGrabInteractable>();

        // XRGrabInteractable does not always repopulate its collider list when
        // it is added at runtime. Register the active solid tool colliders
        // explicitly so controller hover/select can find the brush.
        if (grabInteractable.colliders.Count == 0)
        {
            foreach (Collider toolCollider in
                     toolRoot.GetComponentsInChildren<Collider>(true))
            {
                if (IsUsableGrabCollider(toolCollider))
                    grabInteractable.colliders.Add(toolCollider);
            }
        }

        WorkshopToolRecovery recovery =
            toolRoot.GetComponent<WorkshopToolRecovery>();
        if (recovery == null)
            recovery = toolRoot.AddComponent<WorkshopToolRecovery>();
        recovery.Configure();

        if (isBrush)
            ConfigureBrushGrab(toolRoot, grabInteractable);

        if (isBrush || isRugby)
        {
            ConfigureGluingToolRecovery(recovery);
            WorkshopTrayAccessory accessory =
                toolRoot.GetComponent<WorkshopTrayAccessory>() ??
                toolRoot.AddComponent<WorkshopTrayAccessory>();
            accessory.Configure(grabInteractable);
        }


        if (isLastingPlier)
        {
            ConfigureLastingPlier(toolRoot, grabInteractable, recovery);
            return;
        }

        if (!isScissors)
            return;

        // The scissors now travel from the MaterialTray to the tracing/cutting
        // table. Both surfaces are valid resting places; park the tool at its
        // authored tray pose until the user picks it up.
        Transform tracingTable = GameObject.Find("Tracing Table")?.transform;
        Transform materialTray = GameObject.Find("MaterialTray")?.transform;
        recovery.Configure(tracingTable, 1.5f, 2f, true, true);
        recovery.AddValidSurface(materialTray);

        Transform grabPoint = FindDescendant(toolRoot.transform, "GrabPoint");
        if (grabPoint != null)
        {
            grabInteractable.attachTransform = grabPoint;
            grabInteractable.useDynamicAttach = false;
        }
        else
        {
            Debug.LogWarning(
                "Scissors: no child named GrabPoint was found; using the model origin.",
                toolRoot);
        }

        ScissorsPrimaryButton scissors = toolRoot.GetComponent<ScissorsPrimaryButton>();
        if (scissors == null)
            scissors = toolRoot.AddComponent<ScissorsPrimaryButton>();

        scissors.Configure(grabInteractable);
    }

    private static void ConfigureLastingPlier(
        GameObject toolRoot,
        XRGrabInteractable grabInteractable,
        WorkshopToolRecovery recovery)
    {
        Transform grabPoint = FindDescendant(toolRoot.transform, "GrabPoint");
        Transform jawPoint = FindDescendant(toolRoot.transform, "JawPoint");
        if (grabPoint != null)
        {
            Transform attachPose = grabPoint.Find("Lasting Plier Attach Pose");
            if (attachPose == null)
            {
                attachPose = new GameObject("Lasting Plier Attach Pose").transform;
                attachPose.SetParent(grabPoint, false);
            }
            attachPose.localPosition = Vector3.zero;
            if (jawPoint != null)
            {
                Vector3 forward = jawPoint.position - grabPoint.position;
                if (forward.sqrMagnitude > 0.000001f)
                {
                    Vector3 up = toolRoot.transform.up;
                    if (Mathf.Abs(Vector3.Dot(forward.normalized, up.normalized)) > 0.95f)
                        up = toolRoot.transform.right;
                    attachPose.rotation = Quaternion.LookRotation(forward.normalized, up);
                }
            }
            grabInteractable.attachTransform = attachPose;
            // Preserve the user's natural wrist orientation in either hand.
            // A fixed attach rotation made the plier flip when transferred to the right hand.
            grabInteractable.useDynamicAttach = true;
            grabInteractable.matchAttachPosition = true;
            grabInteractable.matchAttachRotation = false;
            grabInteractable.reinitializeDynamicAttachEverySingleGrab = true;
            grabInteractable.snapToColliderVolume = false;
            grabInteractable.throwOnDetach = false;
        }
        else
        {
            Debug.LogWarning(
                "LastingPlier: no GrabPoint was found; using the model origin.",
                toolRoot);
        }

        // JawPoint is only a contact reference. Register one stable collider
        // around the complete tool so XR cannot select the plier from its jaw.
        BoxCollider bodyCollider = toolRoot.GetComponent<BoxCollider>();
        if (bodyCollider == null)
            bodyCollider = AddBoundsCollider(toolRoot);
        if (bodyCollider != null)
        {
            bodyCollider.enabled = true;
            bodyCollider.isTrigger = false;
            grabInteractable.colliders.Clear();
            grabInteractable.colliders.Add(bodyCollider);
        }

        Transform lastingTable = GameObject.Find("LastingTable")?.transform ??
                                 GameObject.Find("LastingTable2")?.transform;
        Transform lastingSurface = lastingTable != null
            ? FindDescendant(lastingTable, "Object_4")
            : null;
        recovery.Configure(lastingSurface ?? lastingTable, 1.5f, 2f, true, true);

        LastingPlierController controller =
            toolRoot.GetComponent<LastingPlierController>() ??
            toolRoot.AddComponent<LastingPlierController>();
        controller.Configure(grabInteractable);
    }

    private static void ConfigureBrushGrab(
        GameObject toolRoot,
        XRGrabInteractable grabInteractable)
    {
        Transform grabPoint = FindDescendant(
            toolRoot.transform,
            "GripPoint");
        grabPoint ??= FindDescendant(
            toolRoot.transform,
            "BrushGrabPoint");
        if (grabPoint == null)
            grabPoint = FindDescendant(toolRoot.transform, "GrabPoint");
        if (grabPoint == null)
            grabPoint = CreateAutomaticBrushGrabPoint(toolRoot.transform);

        if (grabPoint == null)
            return;

        // An authored GripPoint is the scene artist's exact pen-like hand
        // pose. Do not replace its rotation at runtime; that previously made
        // the WetTip flip or the handle sit sideways in the controller.
        grabInteractable.attachTransform = grabPoint;
        grabInteractable.useDynamicAttach = false;
        grabInteractable.matchAttachPosition = true;
        grabInteractable.matchAttachRotation = true;
        grabInteractable.snapToColliderVolume = false;
        grabInteractable.throwOnDetach = false;
    }

    private static Transform CreateReversedBrushAttachPose(Transform gripPoint)
    {
        const string attachName = "Brush Attach Pose (WetTip Down)";
        Transform attach = gripPoint.Find(attachName);
        if (attach == null)
        {
            attach = new GameObject(attachName).transform;
            attach.SetParent(gripPoint, false);
        }

        attach.localPosition = Vector3.zero;
        attach.localRotation = Quaternion.Euler(180f, 0f, 0f);
        attach.localScale = Vector3.one;
        return attach;
    }

    private static void ConfigureGluingToolRecovery(
        WorkshopToolRecovery recovery)
    {
        Transform workSurface = GameObject.Find("Gluing Work Surface")?.transform;
        Transform gluingTable = GameObject.Find("GluingTable")?.transform;
        Transform materialTray = GameObject.Find("MaterialTray")?.transform;
        Transform lastingTable = GameObject.Find("LastingTable")?.transform;
        Transform lastingTableTwo = GameObject.Find("LastingTable2")?.transform;
        PatternTray patternTray = UnityEngine.Object.FindFirstObjectByType<PatternTray>(
            FindObjectsInactive.Include);

        recovery.Configure(workSurface ?? gluingTable, 1.5f, 2f, true, true);
        recovery.AddValidSurface(gluingTable);
        recovery.AddValidSurface(materialTray);
        recovery.AddValidSurface(lastingTable);
        recovery.AddValidSurface(lastingTableTwo);
        recovery.AddHomeSurface(workSurface ?? gluingTable);
        recovery.AddHomeSurface(lastingTable);
        recovery.AddHomeSurface(lastingTableTwo);
        if (patternTray != null)
            recovery.AddValidSurface(patternTray.transform);
    }

    private static Transform CreateAutomaticBrushGrabPoint(Transform root)
    {
        if (!TryGetLocalRendererBounds(root, out Bounds bounds))
            return null;

        Transform tip = FindDescendant(root, "WetTip") ??
                        FindDescendant(root, "BrushTip");
        Vector3 tipLocal = tip != null
            ? root.InverseTransformPoint(tip.position)
            : bounds.center + Vector3.forward * bounds.extents.z;

        Vector3 fromCenter = tipLocal - bounds.center;
        int longAxis = LargestAxis(bounds.size);
        Vector3 axis = longAxis switch
        {
            0 => Vector3.right,
            1 => Vector3.up,
            _ => Vector3.forward
        };
        if (Vector3.Dot(fromCenter, axis) < 0f)
            axis = -axis;

        float length = longAxis == 0
            ? bounds.size.x
            : longAxis == 1 ? bounds.size.y : bounds.size.z;

        GameObject pointObject = new("BrushGrabPoint");
        Transform point = pointObject.transform;
        point.SetParent(root, false);

        // Hold the handle about one quarter of the brush length from its end,
        // while the local forward axis points toward the bristles/WetTip.
        point.localPosition = bounds.center - axis * (length * 0.25f);
        Vector3 up = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f
            ? Vector3.forward
            : Vector3.up;
        point.localRotation = Quaternion.LookRotation(axis, up);
        point.localScale = Vector3.one;
        return point;
    }

    private static bool TryGetLocalRendererBounds(
        Transform root,
        out Bounds result)
    {
        result = default;
        bool initialized = false;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null)
                continue;

            Bounds worldBounds = renderer.bounds;
            Vector3 center = worldBounds.center;
            Vector3 extents = worldBounds.extents;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 worldCorner = center + Vector3.Scale(
                    extents,
                    new Vector3(x, y, z));
                Vector3 localCorner = root.InverseTransformPoint(worldCorner);
                if (!initialized)
                {
                    result = new Bounds(localCorner, Vector3.zero);
                    initialized = true;
                }
                else
                {
                    result.Encapsulate(localCorner);
                }
            }
        }

        return initialized;
    }

    private static int LargestAxis(Vector3 size)
    {
        if (size.x >= size.y && size.x >= size.z)
            return 0;
        return size.y >= size.z ? 1 : 2;
    }

    private static Transform FindDescendant(Transform root, string objectName)
    {
        Transform[] descendants = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform descendant in descendants)
        {
            if (descendant != root &&
                descendant.name.Equals(objectName, StringComparison.OrdinalIgnoreCase))
            {
                return descendant;
            }
        }

        return null;
    }

    private static BoxCollider AddBoundsCollider(GameObject toolRoot)
    {
        Renderer[] renderers = toolRoot.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return null;

        Transform root = toolRoot.transform;
        bool hasBounds = false;
        Bounds localBounds = default;

        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                continue;

            Bounds worldBounds = renderer.bounds;
            Vector3 center = worldBounds.center;
            Vector3 extents = worldBounds.extents;

            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 worldCorner = center + Vector3.Scale(extents, new Vector3(x, y, z));
                Vector3 localCorner = root.InverseTransformPoint(worldCorner);

                if (!hasBounds)
                {
                    localBounds = new Bounds(localCorner, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(localCorner);
                }
            }
        }

        if (!hasBounds)
            return null;

        BoxCollider collider = toolRoot.AddComponent<BoxCollider>();
        collider.center = localBounds.center;
        collider.size = localBounds.size;
        return collider;
    }

    private static bool HasSolidCollider(GameObject toolRoot)
    {
        foreach (Collider toolCollider in
                 toolRoot.GetComponentsInChildren<Collider>(true))
        {
            if (IsUsableGrabCollider(toolCollider))
                return true;
        }
        return false;
    }

    private static bool IsUsableGrabCollider(Collider toolCollider)
    {
        return toolCollider != null &&
               toolCollider.enabled &&
               toolCollider.gameObject.activeInHierarchy &&
               !toolCollider.isTrigger;
    }
}

/// <summary>
/// Holds the lasting plier with Grip and operates its jaws with the index
/// trigger. The authored TopPivot and BottomPivot poses are treated as open;
/// both rotate around their local Y axes toward the closed pose.
/// </summary>
[DisallowMultipleComponent]
public sealed class LastingPlierController : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float animationSpeed = 7f;
    [SerializeField] private Vector3 topOpenPosition = Vector3.zero;
    [SerializeField] private Vector3 topOpenEuler = Vector3.zero;
    [SerializeField] private Vector3 bottomOpenPosition = Vector3.zero;
    [SerializeField] private Vector3 bottomOpenEuler = Vector3.zero;
    [SerializeField] private Vector3 boltOpenPosition =
        new(0.00337607f, -0.001200687f, 0.0003333597f);
    [SerializeField] private Vector3 topClosedPosition =
        new(-0.00012f, 0f, 0.00024f);
    [SerializeField] private Vector3 topClosedEuler = new(0f, -0.339f, 0f);
    [SerializeField] private Vector3 bottomClosedPosition =
        new(0f, 0f, -0.00001f);
    [SerializeField] private Vector3 bottomClosedEuler = new(0f, -6.549f, 0f);
    [SerializeField] private Vector3 boltClosedPosition =
        new(0.0033f, -0.001200687f, 0.00075f);

    public event Action<LastingPlierController> Closed;
    public event Action<LastingPlierController> Opened;

    private XRGrabInteractable grabInteractable;
    private Transform topPivot;
    private Transform bottomPivot;
    private Transform bolt;
    private Vector3 topOpenLocalPosition;
    private Vector3 bottomOpenLocalPosition;
    private Vector3 boltOpenLocalPosition;
    private Vector3 topClosedLocalPosition;
    private Vector3 bottomClosedLocalPosition;
    private Vector3 boltClosedLocalPosition;
    private Quaternion topOpenRotation;
    private Quaternion bottomOpenRotation;
    private Quaternion topClosedRotation;
    private Quaternion bottomClosedRotation;
    private InputDevice heldController;
    private XRNode heldNode;
    private bool isHeld;
    private bool isTriggerPressed;
    private bool activationHeld;
    private bool closeEventSent;
    private float closeAmount;

    public bool IsHeld => isHeld;
    public bool IsClosed => isHeld && isTriggerPressed && closeAmount >= 0.82f;
    public Transform JawPoint { get; private set; }

    public void Configure(XRGrabInteractable interactable)
    {
        if (grabInteractable != interactable)
        {
            Unsubscribe();
            grabInteractable = interactable;
            Subscribe();
        }
        ResolveAuthoredParts();
        ApplyPose();
    }

    public void SendHapticImpulse(float amplitude, float duration)
    {
        if (!isHeld || !heldController.isValid)
            return;
        if (heldController.TryGetHapticCapabilities(out HapticCapabilities capabilities) &&
            capabilities.supportsImpulse)
        {
            heldController.SendHapticImpulse(
                0u,
                Mathf.Clamp01(amplitude),
                Mathf.Max(0f, duration));
        }
    }

    private void OnEnable()
    {
        grabInteractable ??= GetComponent<XRGrabInteractable>();
        ResolveAuthoredParts();
        Subscribe();
        ApplyPose();
    }

    private void OnDisable()
    {
        Unsubscribe();
        isHeld = false;
        isTriggerPressed = false;
        activationHeld = false;
        closeEventSent = false;
        heldController = default;
    }

    private void Update()
    {
        bool triggerNow = isHeld && ReadIndexTrigger();
        if (!triggerNow && isTriggerPressed)
        {
            closeEventSent = false;
            Opened?.Invoke(this);
        }
        isTriggerPressed = triggerNow;

        float target = isTriggerPressed ? 1f : 0f;
        closeAmount = Mathf.MoveTowards(
            closeAmount,
            target,
            animationSpeed * Time.deltaTime);
        ApplyPose();

        if (isTriggerPressed && closeAmount >= 0.82f && !closeEventSent)
        {
            closeEventSent = true;
            Closed?.Invoke(this);
        }
    }

    private void ResolveAuthoredParts()
    {
        if (topPivot != null && bottomPivot != null && bolt != null && JawPoint != null)
            return;

        topPivot = FindChild("TopPivot");
        bottomPivot = FindChild("BottomPivot");
        bolt = FindChild("bolt");
        JawPoint = FindChild("JawPoint");
        if (topPivot == null || bottomPivot == null || bolt == null || JawPoint == null)
        {
            Debug.LogError(
                "LastingPlier needs TopPivot, BottomPivot, bolt, and JawPoint children.",
                this);
            enabled = false;
            return;
        }

        topOpenLocalPosition = topOpenPosition;
        bottomOpenLocalPosition = bottomOpenPosition;
        boltOpenLocalPosition = boltOpenPosition;
        topClosedLocalPosition = topClosedPosition;
        bottomClosedLocalPosition = bottomClosedPosition;
        boltClosedLocalPosition = boltClosedPosition;
        topOpenRotation = Quaternion.Euler(topOpenEuler);
        topClosedRotation = Quaternion.Euler(topClosedEuler);
        bottomOpenRotation = Quaternion.Euler(bottomOpenEuler);
        bottomClosedRotation = Quaternion.Euler(bottomClosedEuler);
    }

    private Transform FindChild(string childName)
    {
        foreach (Transform candidate in GetComponentsInChildren<Transform>(true))
        {
            if (candidate != transform &&
                candidate.name.Equals(childName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    private void ApplyPose()
    {
        if (topPivot == null || bottomPivot == null)
            return;
        topPivot.localPosition = Vector3.Lerp(
            topOpenLocalPosition,
            topClosedLocalPosition,
            closeAmount);
        bottomPivot.localPosition = Vector3.Lerp(
            bottomOpenLocalPosition,
            bottomClosedLocalPosition,
            closeAmount);
        if (bolt != null)
        {
            bolt.localPosition = Vector3.Lerp(
                boltOpenLocalPosition,
                boltClosedLocalPosition,
                closeAmount);
        }
        topPivot.localRotation = Quaternion.Slerp(
            topOpenRotation,
            topClosedRotation,
            closeAmount);
        bottomPivot.localRotation = Quaternion.Slerp(
            bottomOpenRotation,
            bottomClosedRotation,
            closeAmount);
    }

    private void Subscribe()
    {
        if (grabInteractable == null)
            return;
        grabInteractable.selectEntered.RemoveListener(OnGrabbed);
        grabInteractable.selectExited.RemoveListener(OnReleased);
        grabInteractable.selectEntered.AddListener(OnGrabbed);
        grabInteractable.selectExited.AddListener(OnReleased);
        grabInteractable.activated.RemoveListener(OnActivated);
        grabInteractable.deactivated.RemoveListener(OnDeactivated);
        grabInteractable.activated.AddListener(OnActivated);
        grabInteractable.deactivated.AddListener(OnDeactivated);
    }

    private void Unsubscribe()
    {
        if (grabInteractable == null)
            return;
        grabInteractable.activated.RemoveListener(OnActivated);
        grabInteractable.deactivated.RemoveListener(OnDeactivated);
        grabInteractable.selectEntered.RemoveListener(OnGrabbed);
        grabInteractable.selectExited.RemoveListener(OnReleased);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        isHeld = true;
        heldNode = args.interactorObject.handedness == InteractorHandedness.Left
            ? XRNode.LeftHand
            : XRNode.RightHand;
        heldController = InputDevices.GetDeviceAtXRNode(heldNode);
        isTriggerPressed = false;
        activationHeld = false;
        closeEventSent = false;
        closeAmount = 0f;
        ApplyPose();
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        bool wasClosed = isTriggerPressed || closeAmount > 0.1f;
        isHeld = false;
        isTriggerPressed = false;
        activationHeld = false;
        closeEventSent = false;
        heldController = default;
        if (wasClosed)
            Opened?.Invoke(this);
    }

    private void OnActivated(ActivateEventArgs args) => activationHeld = true;
    private void OnDeactivated(DeactivateEventArgs args) => activationHeld = false;

    private bool ReadIndexTrigger()
    {
        if (!heldController.isValid)
            heldController = InputDevices.GetDeviceAtXRNode(heldNode);
        bool digital = heldController.TryGetFeatureValue(CommonUsages.triggerButton, out bool pressed) && pressed;
        bool analog = heldController.TryGetFeatureValue(CommonUsages.trigger, out float value) && value >= 0.55f;
        return activationHeld || digital || analog;
    }
}

/// <summary>
/// Makes each displayed Nail in NailBox an independent pickup and leaves an
/// identical replacement at its authored slot, so testing never exhausts the
/// box.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkshopNailPickup : MonoBehaviour
{
    public static event Action<WorkshopNailPickup> PickedUpAny;
    public static event Action<WorkshopNailPickup> ReleasedAny;

    private XRGrabInteractable grab;
    private Transform spawnParent;
    private Vector3 spawnLocalPosition;
    private Quaternion spawnLocalRotation;
    private Vector3 spawnLocalScale;
    private bool hasSpawnPose;
    private bool replacementCreated;

    public bool IsHeld => grab != null && grab.isSelected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        PickedUpAny = null;
        ReleasedAny = null;
    }

    private void OnEnable()
    {
        XRGrabInteractable interactable = GetComponent<XRGrabInteractable>();
        if (interactable != null)
            Configure(interactable);
    }

    public void Configure(XRGrabInteractable interactable)
    {
        grab = interactable;
        if (!hasSpawnPose)
        {
            spawnParent = transform.parent;
            spawnLocalPosition = transform.localPosition;
            spawnLocalRotation = transform.localRotation;
            spawnLocalScale = transform.localScale;
            hasSpawnPose = true;
        }
        if (grab == null)
            return;
        grab.selectEntered.RemoveListener(OnSelected);
        grab.selectExited.RemoveListener(OnReleased);
        grab.selectEntered.AddListener(OnSelected);
        grab.selectExited.AddListener(OnReleased);
    }

    private void OnDestroy()
    {
        if (grab == null)
            return;
        grab.selectEntered.RemoveListener(OnSelected);
        grab.selectExited.RemoveListener(OnReleased);
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        if (!replacementCreated && spawnParent != null)
        {
            replacementCreated = true;
            GameObject replacement = Instantiate(gameObject, spawnParent);
            replacement.name = gameObject.name;
            replacement.transform.localPosition = spawnLocalPosition;
            replacement.transform.localRotation = spawnLocalRotation;
            replacement.transform.localScale = spawnLocalScale;
            WorkshopNailPickup replacementPickup =
                replacement.GetComponent<WorkshopNailPickup>();
            replacementPickup.replacementCreated = false;
            replacementPickup.hasSpawnPose = false;
            XRGrabInteractable replacementGrab =
                replacement.GetComponent<XRGrabInteractable>();
            replacementPickup.Configure(replacementGrab);
        }

        transform.SetParent(null, true);
        PickedUpAny?.Invoke(this);
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.useGravity = false;
            body.isKinematic = true;
        }
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
            return;
        body.useGravity = true;
        body.isKinematic = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        ReleasedAny?.Invoke(this);
    }

    public void SnapTo(Transform newParent, Vector3 position, Quaternion rotation)
    {
        WorkshopToolRecovery recovery = GetComponent<WorkshopToolRecovery>();
        if (recovery != null)
            recovery.CommitToWorkflowPose();
        if (grab != null)
            grab.enabled = false;
        transform.SetParent(newParent, true);
        transform.SetPositionAndRotation(position, rotation);
        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
            return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = true;
        Debug.Log(
            $"{name} locked to lasting pose. World: {transform.position.ToString("F6")}; " +
            $"Local: {transform.localPosition.ToString("F6")}",
            this);
    }

    public void ConsumeForWorkflow()
    {
        WorkshopToolRecovery recovery = GetComponent<WorkshopToolRecovery>();
        if (recovery != null)
            recovery.CommitToWorkflowPose();
        if (grab != null)
            grab.enabled = false;
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
        }
        gameObject.SetActive(false);
    }
}

[DisallowMultipleComponent]
public sealed class WorkshopHammerController : MonoBehaviour
{
    private XRGrabInteractable grab;
    private Vector3 lastPosition;
    private Vector3 lastHeadPosition;
    private Vector3 lastClawPosition;
    private Vector3 headLocalPoint;
    private Vector3 clawLocalPoint;
    private Transform authoredHammerHead;
    private Transform authoredHammerClaw;
    private AudioSource impactAudio;

    public bool IsHeld => grab != null && grab.isSelected;
    public float Speed { get; private set; }
    public Vector3 HeadPosition => transform.TransformPoint(headLocalPoint);
    public Vector3 HeadVelocity { get; private set; }
    public Vector3 ClawPosition => transform.TransformPoint(clawLocalPoint);
    public Vector3 ClawVelocity { get; private set; }

    public void Configure(XRGrabInteractable interactable)
    {
        if (grab != interactable)
        {
            Unsubscribe();
            grab = interactable;
        }
        Subscribe();
        impactAudio = GetComponent<AudioSource>();
        RecalculateHeadPoint();
        lastPosition = transform.position;
        lastHeadPosition = HeadPosition;
        lastClawPosition = ClawPosition;
    }

    private void OnEnable()
    {
        grab ??= GetComponent<XRGrabInteractable>();
        Subscribe();
        impactAudio = GetComponent<AudioSource>();
        RecalculateHeadPoint();
        lastPosition = transform.position;
        lastHeadPosition = HeadPosition;
        lastClawPosition = ClawPosition;
    }

    private void OnDisable()
    {
        Unsubscribe();
        Speed = 0f;
        HeadVelocity = Vector3.zero;
        ClawVelocity = Vector3.zero;
    }

    private void Update()
    {
        float delta = Mathf.Max(0.0001f, Time.deltaTime);
        Speed = Vector3.Distance(transform.position, lastPosition) / delta;
        Vector3 headPosition = HeadPosition;
        Vector3 clawPosition = ClawPosition;
        HeadVelocity = (headPosition - lastHeadPosition) / delta;
        ClawVelocity = (clawPosition - lastClawPosition) / delta;
        lastPosition = transform.position;
        lastHeadPosition = headPosition;
        lastClawPosition = clawPosition;
    }

    public float GetApproachSpeed(Vector3 target)
    {
        Vector3 toTarget = target - HeadPosition;
        if (toTarget.sqrMagnitude < 0.000001f)
            return HeadVelocity.magnitude;
        return Mathf.Max(0f, Vector3.Dot(HeadVelocity, toTarget.normalized));
    }

    public void SendHapticImpulse(float amplitude, float duration)
    {
        if (!IsHeld)
            return;
        var holder = grab.interactorsSelecting.Count > 0 ? grab.interactorsSelecting[0] : null;
        float strength = Mathf.Clamp01(amplitude);
        float seconds = Mathf.Max(0f, duration);
        if (holder is XRBaseInputInteractor input && input.SendHapticImpulse(strength, seconds))
            return;
        if (holder == null || holder.handedness == InteractorHandedness.None)
            return;
        var node = holder.handedness == InteractorHandedness.Left ? XRNode.LeftHand : XRNode.RightHand;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (device.isValid && device.TryGetHapticCapabilities(out HapticCapabilities capabilities) &&
            capabilities.supportsImpulse)
            device.SendHapticImpulse(0u, strength, seconds);
    }

    public void PlayImpactFeedback(float amplitude, float duration, float pitch)
    {
        SendHapticImpulse(amplitude, duration);
        impactAudio ??= GetComponent<AudioSource>();
        if (impactAudio == null || impactAudio.clip == null)
            return;
        impactAudio.pitch = Mathf.Clamp(pitch, 0.7f, 1.2f);
        impactAudio.PlayOneShot(impactAudio.clip, WorkshopSettingsMenu.EffectGain);
    }

    private void Subscribe()
    {
        if (grab == null)
            return;
        grab.selectEntered.RemoveListener(OnGrabbed);
        grab.selectExited.RemoveListener(OnReleased);
        grab.selectEntered.AddListener(OnGrabbed);
        grab.selectExited.AddListener(OnReleased);
    }

    private void Unsubscribe()
    {
        if (grab == null)
            return;
        grab.selectEntered.RemoveListener(OnGrabbed);
        grab.selectExited.RemoveListener(OnReleased);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        lastPosition = transform.position;
        lastHeadPosition = HeadPosition;
        lastClawPosition = ClawPosition;
        HeadVelocity = Vector3.zero;
        ClawVelocity = Vector3.zero;
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        if (IsHeld) return;
        Speed = 0f;
        HeadVelocity = Vector3.zero;
        ClawVelocity = Vector3.zero;
    }

    private void RecalculateHeadPoint()
    {
        authoredHammerHead = null;
        authoredHammerClaw = null;
        foreach (Transform candidate in GetComponentsInChildren<Transform>(true))
        {
            if (candidate.name.Equals("HammerHead", StringComparison.OrdinalIgnoreCase))
                authoredHammerHead = candidate;
            else if (candidate.name.Equals("HammerClaw", StringComparison.OrdinalIgnoreCase) ||
                     candidate.name.Equals("Sphere", StringComparison.OrdinalIgnoreCase))
                authoredHammerClaw = candidate;
        }

        if (authoredHammerHead != null)
            headLocalPoint = transform.InverseTransformPoint(authoredHammerHead.position);
        if (authoredHammerClaw != null)
            clawLocalPoint = transform.InverseTransformPoint(authoredHammerClaw.position);
        else
            clawLocalPoint = -headLocalPoint;
        if (authoredHammerHead != null)
            return;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            headLocalPoint = Vector3.forward * 0.1f;
            return;
        }

        Bounds localBounds = new(transform.InverseTransformPoint(renderers[0].bounds.center), Vector3.zero);
        foreach (Renderer renderer in renderers)
        {
            Bounds world = renderer.bounds;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                localBounds.Encapsulate(transform.InverseTransformPoint(
                    world.center + Vector3.Scale(world.extents, new Vector3(x, y, z))));
        }

        Vector3 origin = grab != null && grab.attachTransform != null
            ? transform.InverseTransformPoint(grab.attachTransform.position)
            : Vector3.zero;
        Vector3 center = localBounds.center;
        Vector3 extents = localBounds.extents;
        Vector3[] faceCenters =
        {
            center + Vector3.right * extents.x,
            center - Vector3.right * extents.x,
            center + Vector3.up * extents.y,
            center - Vector3.up * extents.y,
            center + Vector3.forward * extents.z,
            center - Vector3.forward * extents.z
        };
        headLocalPoint = faceCenters[0];
        float farthest = (headLocalPoint - origin).sqrMagnitude;
        for (int i = 1; i < faceCenters.Length; i++)
        {
            float distance = (faceCenters[i] - origin).sqrMagnitude;
            if (distance <= farthest)
                continue;
            farthest = distance;
            headLocalPoint = faceCenters[i];
        }
    }
}

[DisallowMultipleComponent]
public sealed class WorkshopDetachOnGrab : MonoBehaviour
{
    private XRGrabInteractable grab;

    public void Configure(XRGrabInteractable interactable)
    {
        grab = interactable;
        if (grab == null)
            return;
        grab.selectEntered.RemoveListener(OnSelected);
        grab.selectExited.RemoveListener(OnReleased);
        grab.selectEntered.AddListener(OnSelected);
        grab.selectExited.AddListener(OnReleased);
    }

    private void OnDestroy()
    {
        if (grab != null)
        {
            grab.selectEntered.RemoveListener(OnSelected);
            grab.selectExited.RemoveListener(OnReleased);
        }
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        transform.SetParent(null, true);
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.useGravity = false;
            body.isKinematic = true;
        }
    }


    private void OnReleased(SelectExitEventArgs args)
    {
        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
            return;
        body.useGravity = true;
        body.isKinematic = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }
}

/// <summary>
/// Opens the imported 1_high and 2_high scissors blades when grabbed, then
/// closes them while the holding controller's index trigger is pressed.
/// </summary>
[DisallowMultipleComponent]
public sealed class ScissorsPrimaryButton : MonoBehaviour
{
    public const float DefaultBladeEdgeStartX = 0.70f;
    public const float DefaultBladeEdgeEndX = 2.77f;
    private const string ControllerResourceName = "ScissorsController";
    private const string UpperBladeState = "1_high|Scene";
    private const string LowerBladeState = "2_high|Scene";
    private const float ClosedAnimationAmount = 1f;
    private const float OpenAnimationAmount = 0f;
    // Imported clips contain a whole cycle. Sample only the open-to-closed
    // portion so pressing the trigger never opens the scissors again mid-snip.
    private const float OpenClipTime = 0.75f;
    private const float ClosedClipTime = 0f;

    [SerializeField, Min(0.1f)] private float animationSpeed = 5f;
    [SerializeField, Min(0.1f)] private float closeAnimationSpeed = 12f;
    [Tooltip("Also recognize contact on the visible blade tip when the edit-mode markers stop short of it.")]
    [SerializeField] private bool includeVisibleTip = true;

    private XRGrabInteractable grabInteractable;
    private Animator scissorsAnimator;
    private InputDevice heldController;
    private XRNode heldNode;
    private bool isHeld;
    private bool isTriggerPressed;
    private float animationAmount;
    private Transform upperBlade;
    private Transform lowerBlade;
    private Transform bladeEdgeStart;
    private Transform bladeEdgeEnd;
    private Vector3 closedEdgeStart, closedEdgeEnd;
    private Matrix4x4 closedUpperBlade, closedLowerBlade;
    private bool closedEdgeReady;

    public bool IsHeld => isHeld;
    public bool IsTriggerPressed => isTriggerPressed;
    public bool IsBladeClosed => animationAmount >= 0.99f;
    public bool HasCuttingBlade => (bladeEdgeStart != null && bladeEdgeEnd != null) ||
                                   (upperBlade != null && lowerBlade != null);

    public bool TryGetCuttingBlade(out Vector3 start, out Vector3 end)
    {
        if (bladeEdgeStart != null && bladeEdgeEnd != null)
        {
            start = bladeEdgeStart.position;
            end = bladeEdgeEnd.position;
            if (includeVisibleTip && upperBlade != null && lowerBlade != null)
            {
                Vector3 visibleStart = PairedBladePoint(DefaultBladeEdgeStartX);
                Vector3 visibleTip = PairedBladePoint(DefaultBladeEdgeEndX);
                Vector3 axis = (visibleTip - visibleStart).normalized;
                Vector3 toTip = visibleTip - end;
                // Only add the real forward cutting edge, not space beyond
                // the blade or a diagonal reach defined by an off-blade marker.
                if (Vector3.Dot((end - start).normalized, axis) >= 0.92f &&
                    Vector3.Dot(toTip, axis) > 0.002f &&
                    Vector3.ProjectOnPlane(toTip, axis).sqrMagnitude <= 0.000144f)
                    end = visibleTip;
            }
        }
        else if (upperBlade != null && lowerBlade != null)
        {
            // In the MM_scissors mesh coordinates +X runs from the
            // hinge to the tip (roughly 2.79). Exclude the hinge and handles.
            start = PairedBladePoint(DefaultBladeEdgeStartX);
            end = PairedBladePoint(DefaultBladeEdgeEndX);
        }
        else
        {
            start = end = default;
            return false;
        }
        return (end - start).sqrMagnitude > 0.000001f;
    }

    private Vector3 PairedBladePoint(float along)
    {
        Vector3 local = new(along, 0f, 0f);
        return (upperBlade.TransformPoint(local) + lowerBlade.TransformPoint(local)) * 0.5f;
    }

    public void SendHapticImpulse(float amplitude, float duration)
    {
        if (!isHeld || !heldController.isValid)
            return;

        if (!heldController.TryGetHapticCapabilities(out HapticCapabilities capabilities) ||
            !capabilities.supportsImpulse)
        {
            return;
        }

        heldController.SendHapticImpulse(
            0u,
            Mathf.Clamp01(amplitude),
            Mathf.Max(0f, duration));
    }

    public void Configure(XRGrabInteractable interactable)
    {
        if (grabInteractable != interactable)
        {
            Unsubscribe();
            grabInteractable = interactable;
            Subscribe();
        }

        SetupAnimator();
        SetupBladeGeometry();
        CacheClosedEdge();
    }

    private void OnEnable()
    {
        if (grabInteractable == null)
            grabInteractable = GetComponent<XRGrabInteractable>();

        Subscribe();
        SetupAnimator();
        SetupBladeGeometry();
    }

    private void OnDisable()
    {
        Unsubscribe();
        isHeld = false;
        isTriggerPressed = false;
        heldController = default;
    }

    private void Update()
    {
        if (!isHeld)
            return;

        isTriggerPressed = ReadIndexTrigger();
        float targetAmount = isTriggerPressed
            ? ClosedAnimationAmount
            : OpenAnimationAmount;
        float nextAmount = Mathf.MoveTowards(
            animationAmount,
            targetAmount,
            (isTriggerPressed ? closeAnimationSpeed : animationSpeed) * Time.deltaTime);

        if (Mathf.Approximately(nextAmount, animationAmount))
            return;

        animationAmount = nextAmount;
        ApplyAnimation();
    }

    private void Subscribe()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.RemoveListener(OnGrabbed);
        grabInteractable.selectExited.RemoveListener(OnReleased);
        grabInteractable.selectEntered.AddListener(OnGrabbed);
        grabInteractable.selectExited.AddListener(OnReleased);
    }

    private void Unsubscribe()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.RemoveListener(OnGrabbed);
        grabInteractable.selectExited.RemoveListener(OnReleased);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        isHeld = true;
        heldNode = args.interactorObject.handedness == InteractorHandedness.Left
            ? XRNode.LeftHand
            : XRNode.RightHand;
        heldController = InputDevices.GetDeviceAtXRNode(heldNode);

        // Start opening as soon as the grip picks up the scissors.
        animationAmount = OpenAnimationAmount;
        CacheClosedEdge();
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        isHeld = false;
        isTriggerPressed = false;
        heldController = default;
    }

    private bool ReadIndexTrigger()
    {
        if (!heldController.isValid)
            heldController = InputDevices.GetDeviceAtXRNode(heldNode);

        return heldController.TryGetFeatureValue(
            CommonUsages.triggerButton,
            out bool triggerPressed) && triggerPressed;
    }

    private void SetupAnimator()
    {
        scissorsAnimator = GetComponent<Animator>();
        if (scissorsAnimator == null)
            scissorsAnimator = gameObject.AddComponent<Animator>();

        if (scissorsAnimator.runtimeAnimatorController == null)
        {
            scissorsAnimator.runtimeAnimatorController =
                Resources.Load<RuntimeAnimatorController>(ControllerResourceName);
        }

        if (scissorsAnimator.runtimeAnimatorController == null)
        {
            Debug.LogError(
                "Scissors: Resources/ScissorsController could not be loaded.",
                this);
            return;
        }

        scissorsAnimator.applyRootMotion = false;
        scissorsAnimator.speed = 0f;
    }

    private void SetupBladeGeometry()
    {
        bladeEdgeStart = transform.Find("BladeEdgeStart");
        bladeEdgeEnd = transform.Find("BladeEdgeEnd");
        upperBlade = transform.Find("UpperBlade") ?? transform.Find("1_high");
        lowerBlade = transform.Find("LowerBlade") ?? transform.Find("2_high");
    }

    private void CacheClosedEdge()
    {
        float saved = animationAmount;
        animationAmount = ClosedAnimationAmount;
        ApplyAnimation();
        closedEdgeReady = false;
        if (upperBlade != null && lowerBlade != null &&
            TryGetCuttingBlade(out Vector3 start, out Vector3 end))
        {
            closedEdgeReady = true;
            closedEdgeStart = transform.InverseTransformPoint(start);
            closedEdgeEnd = transform.InverseTransformPoint(end);
            closedUpperBlade = transform.worldToLocalMatrix * upperBlade.localToWorldMatrix;
            closedLowerBlade = transform.worldToLocalMatrix * lowerBlade.localToWorldMatrix;
        }
        animationAmount = saved;
        ApplyAnimation();
    }

    internal bool TryGetClosedEdge(out Vector3 start, out Vector3 end,
        out Matrix4x4 upper, out Matrix4x4 lower)
    {
        start = closedEdgeStart;
        end = closedEdgeEnd;
        upper = closedUpperBlade;
        lower = closedLowerBlade;
        return closedEdgeReady;
    }

    private void ApplyAnimation()
    {
        if (scissorsAnimator == null || scissorsAnimator.runtimeAnimatorController == null)
            return;

        float clipTime = Mathf.Lerp(OpenClipTime, ClosedClipTime, animationAmount);
        scissorsAnimator.Play(UpperBladeState, 0, clipTime);

        if (scissorsAnimator.layerCount > 1)
            scissorsAnimator.Play(LowerBladeState, 1, clipTime);

        scissorsAnimator.Update(0f);
    }
}
