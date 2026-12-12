using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public sealed class CutPatternPiece : MonoBehaviour
{
    public event System.Action<CutPatternPiece> Released;

    [SerializeField] private string patternId;

    public string PatternId => patternId;
    public bool IsInTray { get; private set; }
    public bool IsHeld => grab != null && grab.isSelected;

    private XRGrabInteractable grab;
    private bool removableFromTray;
    private bool hasInitialPoseReference;
    private Vector3 initialFaceNormalLocal;
    private Vector3 initialLongAxisLocal;

    public void Configure(string stablePatternId, Material leatherMaterial)
    {
        patternId = stablePatternId;

        ApplyMaterial(leatherMaterial);

        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();

        body.useGravity = false;
        body.isKinematic = true;
        body.detectCollisions = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        Bounds visualBounds = CalculateLocalVisualBounds();
        CaptureInitialPoseReference(visualBounds);
        Collider pieceCollider = CreateOrUpdateGrabCollider(visualBounds);
        Transform grabPoint = CreateOrUpdateGrabPoint(visualBounds);

        grab = GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = gameObject.AddComponent<XRGrabInteractable>();

        // Each hand can carry its own piece; grabbing an already held piece
        // shouldn't consume the other hand's selection.
        grab.selectMode = InteractableSelectMode.Single;

        grab.selectExited.RemoveListener(OnReleased);
        grab.selectExited.AddListener(OnReleased);
        grab.selectEntered.RemoveListener(OnSelected);
        grab.selectEntered.AddListener(OnSelected);
        grab.colliders.Clear();
        grab.colliders.Add(pieceCollider);
        grab.attachTransform = grabPoint;
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        // Keep the piece at the exact point where the hand/controller touched
        // it. Preserve its current rotation so the controller pose does not
        // unexpectedly flip the thin leather mesh while grabbing.
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = false;
        grab.snapToColliderVolume = true;
        grab.reinitializeDynamicAttachEverySingleGrab = true;
        grab.attachEaseInTime = 0f;
        grab.enabled = true;
        IsInTray = false;
        removableFromTray = false;
    }

    public float PlaceInTray(Transform tray, Vector3 localSlotPosition)
    {
        if (IsInTray || tray == null)
            return 0f;

        IsInTray = true;
        if (grab != null)
            grab.enabled = false;

        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        float placedThickness = LayFlatOnTray(tray, localSlotPosition);
        transform.SetParent(tray, true);
        return placedThickness;
    }

    public void EnableRemovalFromTray()
    {
        removableFromTray = true;
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
            body.detectCollisions = true;
        if (grab != null)
            grab.enabled = true;
    }

    public void SetGluingSelectionEnabled(bool enabled)
    {
        if (grab != null)
            grab.enabled = removableFromTray && enabled;
    }

    public void SetBondingAssemblyEnabled(bool enabled)
    {
        IsInTray = false;
        removableFromTray = enabled;

        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = enabled;
        }

        if (enabled)
            transform.SetParent(null, true);
        if (grab != null)
            grab.enabled = enabled;
    }

    public void SnapToBondingTarget(
        Transform surface,
        Vector3 targetCenter)
    {
        if (surface == null)
            return;

        SetBondingAssemblyEnabled(false);
        PlaceFaceUp(surface, targetCenter);
        transform.SetParent(surface, true);
    }

    internal void FlattenForFreeBonding(Transform surface)
    {
        Vector3 normal = transform.TransformVector(initialFaceNormalLocal).normalized;
        if (normal.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.FromToRotation(normal, surface.up) * transform.rotation;
    }

    internal void ReturnToBondingTrayForRetry(Transform tray, Pose trayPose)
    {
        SetBondingAssemblyEnabled(false);
        PlaceInTray(tray, trayPose.position);
        transform.SetLocalPositionAndRotation(trayPose.position, trayPose.rotation);
        EnableRemovalFromTray();
    }

    public void LockToGluingSlot(Transform slot, Vector3 snapPosition)
    {
        if (slot == null)
            return;

        IsInTray = false;
        removableFromTray = false;
        if (grab != null)
            grab.enabled = false;

        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        PlaceFaceUp(slot, snapPosition);
        transform.SetParent(slot, true);
    }

    private float LayFlatOnTray(Transform tray, Vector3 localSlotPosition)
    {
        return PlaceFaceUp(tray, tray.TransformPoint(localSlotPosition));
    }

    private float PlaceFaceUp(Transform surface, Vector3 targetCenter)
    {
        Bounds localBounds = CalculateLocalVisualBounds();
        if (!hasInitialPoseReference)
            CaptureInitialPoseReference(localBounds);

        transform.rotation = GetFaceUpRotation(surface);
        transform.position = targetCenter;

        // Imported shoe patterns often have an off-center root pivot. Center
        // the actual visible leather mesh over the tray zone, not merely the
        // pattern GameObject's transform position.
        Vector3 visualCenter = transform.TransformPoint(localBounds.center);
        Vector3 centerCorrection = Vector3.ProjectOnPlane(
            targetCenter - visualCenter, surface.up);
        transform.position += centerCorrection;

        float desiredBottom = Vector3.Dot(targetCenter, surface.up);
        float actualBottom = GetMinimumVisualProjection(surface.up);
        transform.position += surface.up * (desiredBottom - actualBottom + 0.003f);

        GetVisualProjectionRange(surface.up, out float minimum, out float maximum);
        return Mathf.Max(0.001f, maximum - minimum);
    }

    internal Matrix4x4 GetGuideProjection(Transform surface)
    {
        Quaternion rotation = Quaternion.Inverse(surface.rotation) * GetFaceUpRotation(surface);
        Vector3 scale = transform.lossyScale;
        Vector3 center = rotation * Vector3.Scale(CalculateLocalVisualBounds().center, scale);
        return Matrix4x4.TRS(-center, rotation, scale) * transform.worldToLocalMatrix;
    }

    private Quaternion GetFaceUpRotation(Transform surface)
    {
        Vector3 worldNormal =
            transform.TransformVector(initialFaceNormalLocal).normalized;
        if (worldNormal.sqrMagnitude < 0.0001f)
            worldNormal = transform.up;
        Quaternion faceUp = Quaternion.FromToRotation(worldNormal, surface.up);
        Quaternion rotation = faceUp * transform.rotation;

        Vector3 worldLong = Vector3.ProjectOnPlane(
            faceUp * transform.TransformVector(initialLongAxisLocal),
            surface.up
        ).normalized;
        if (worldLong.sqrMagnitude > 0.0001f)
        {
            float angle = Vector3.SignedAngle(
                worldLong,
                surface.right,
                surface.up);
            rotation = Quaternion.AngleAxis(angle, surface.up) * rotation;
        }

        return rotation;
    }

    private void CaptureInitialPoseReference(Bounds visualBounds)
    {
        if (hasInitialPoseReference)
            return;

        Vector3 size = visualBounds.size;
        int thinAxis = size.x <= size.y && size.x <= size.z
            ? 0
            : size.y <= size.z ? 1 : 2;
        int longAxis = size.x >= size.y && size.x >= size.z
            ? 0
            : size.y >= size.z ? 1 : 2;

        Vector3 unsignedFaceNormal = Axis(thinAxis);
        Vector3 initialWorldNormal =
            transform.TransformVector(unsignedFaceNormal).normalized;

        // Whichever side faces world-up in the manually arranged spawn pose
        // becomes the permanent visible/front face for this pattern.
        initialFaceNormalLocal = Vector3.Dot(initialWorldNormal, Vector3.up) >= 0f
            ? unsignedFaceNormal
            : -unsignedFaceNormal;
        initialLongAxisLocal = Axis(longAxis);
        hasInitialPoseReference = true;
    }

    private void OnReleased(UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs args)
    {
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
            body.detectCollisions = true;
        Released?.Invoke(this);
    }

    private void OnSelected(UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs args)
    {
        if (!removableFromTray || !IsInTray)
            return;

        IsInTray = false;
        transform.SetParent(null, true);
    }

    private void OnDestroy()
    {
        if (grab != null)
        {
            grab.selectExited.RemoveListener(OnReleased);
            grab.selectEntered.RemoveListener(OnSelected);
        }
    }

    private Bounds CalculateLocalVisualBounds()
    {
        bool initialized = false;
        Bounds result = default;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!IsPatternRenderer(renderer))
                continue;

            Bounds rendererBounds = renderer.localBounds;
            foreach (Vector3 corner in BoundsCorners(rendererBounds))
            {
                Vector3 rootLocal = transform.InverseTransformPoint(
                    renderer.transform.TransformPoint(corner)
                );
                if (!initialized)
                {
                    result = new Bounds(rootLocal, Vector3.zero);
                    initialized = true;
                }
                else
                {
                    result.Encapsulate(rootLocal);
                }
            }
        }

        return initialized ? result : new Bounds(Vector3.zero, Vector3.one * 0.05f);
    }

    private float GetMinimumVisualProjection(Vector3 axis)
    {
        float minimum = float.PositiveInfinity;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!IsPatternRenderer(renderer))
                continue;

            foreach (Vector3 corner in BoundsCorners(renderer.localBounds))
            {
                float projection = Vector3.Dot(
                    renderer.transform.TransformPoint(corner),
                    axis
                );
                minimum = Mathf.Min(minimum, projection);
            }
        }

        return float.IsPositiveInfinity(minimum)
            ? Vector3.Dot(transform.position, axis)
            : minimum;
    }

    private void GetVisualProjectionRange(
        Vector3 axis,
        out float minimum,
        out float maximum)
    {
        minimum = float.PositiveInfinity;
        maximum = float.NegativeInfinity;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!IsPatternRenderer(renderer))
                continue;

            foreach (Vector3 corner in BoundsCorners(renderer.localBounds))
            {
                float projection = Vector3.Dot(
                    renderer.transform.TransformPoint(corner),
                    axis
                );
                minimum = Mathf.Min(minimum, projection);
                maximum = Mathf.Max(maximum, projection);
            }
        }

        if (float.IsPositiveInfinity(minimum) ||
            float.IsNegativeInfinity(maximum))
        {
            minimum = Vector3.Dot(transform.position, axis);
            maximum = minimum + 0.001f;
        }
    }

    private static bool IsPatternRenderer(Renderer renderer) =>
        renderer is not LineRenderer &&
        renderer.GetComponentInParent<TracePoint>(true) == null &&
        !IsGlueMarker(renderer.transform);

    private static bool IsGlueMarker(Transform candidate)
    {
        for (Transform current = candidate;
             current != null;
             current = current.parent)
        {
            if (current.GetComponent<PatternGlueZone>() != null ||
                current.name.Equals(
                    "GlueZone",
                    System.StringComparison.OrdinalIgnoreCase) ||
                current.name.StartsWith(
                    "GluePoint",
                    System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static Vector3 Axis(int index) => index switch
    {
        0 => Vector3.right,
        1 => Vector3.up,
        _ => Vector3.forward
    };

    private static IEnumerable<Vector3> BoundsCorners(Bounds bounds)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        yield return new Vector3(min.x, min.y, min.z);
        yield return new Vector3(min.x, min.y, max.z);
        yield return new Vector3(min.x, max.y, min.z);
        yield return new Vector3(min.x, max.y, max.z);
        yield return new Vector3(max.x, min.y, min.z);
        yield return new Vector3(max.x, min.y, max.z);
        yield return new Vector3(max.x, max.y, min.z);
        yield return new Vector3(max.x, max.y, max.z);
    }

    private void ApplyMaterial(Material material)
    {
        if (material == null)
            return;

        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!IsPatternRenderer(renderer))
                continue;

            // Every submesh came from this leather sheet. Leaving extra slots
            // on imported built-in materials can leave part of the piece pink.
            Material[] slots = renderer.sharedMaterials;
            if (slots.Length == 0)
                slots = new Material[1];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = material;
            renderer.sharedMaterials = slots;
        }
    }

    private Collider CreateOrUpdateGrabCollider(Bounds visualBounds)
    {
        CapsuleCollider grabCollider = GetComponent<CapsuleCollider>();
        if (grabCollider == null)
            grabCollider = gameObject.AddComponent<CapsuleCollider>();

        grabCollider.center = visualBounds.center;
        Vector3 size = visualBounds.size;
        int longAxis = size.x >= size.y && size.x >= size.z
            ? 0
            : size.y >= size.z ? 1 : 2;
        float length = longAxis == 0 ? size.x : longAxis == 1 ? size.y : size.z;
        float crossA = longAxis == 0 ? size.y : size.x;
        float crossB = longAxis == 2 ? size.y : size.z;
        grabCollider.direction = longAxis;
        grabCollider.radius = Mathf.Max(0.004f, Mathf.Max(crossA, crossB) * 0.5f);
        grabCollider.height = Mathf.Max(length, grabCollider.radius * 2f);
        grabCollider.isTrigger = false;
        grabCollider.enabled = true;

        // The source pattern may contain non-convex or negatively-scaled
        // colliders. They are no longer needed after cutting and can make XR
        // ClosestPoint selection unreliable, so only use the fitted capsule.
        foreach (Collider candidate in GetComponentsInChildren<Collider>(true))
        {
            if (candidate == grabCollider)
                continue;

            candidate.enabled = false;
        }

        return grabCollider;
    }

    private Transform CreateOrUpdateGrabPoint(Bounds visualBounds)
    {
        const string grabPointName = "Automatic Cut Piece Grab Point";
        Transform point = transform.Find(grabPointName);
        if (point == null)
        {
            GameObject pointObject = new(grabPointName);
            point = pointObject.transform;
            point.SetParent(transform, false);
        }

        point.localPosition = visualBounds.center;
        point.localRotation = Quaternion.identity;
        point.localScale = Vector3.one;
        return point;
    }
}
