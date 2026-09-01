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

    public void Configure(string stablePatternId, Material leatherMaterial)
    {
        patternId = stablePatternId;

        ApplyMaterial(leatherMaterial);

        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();

        body.useGravity = false;
        body.isKinematic = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        Bounds visualBounds = CalculateLocalVisualBounds();
        Collider pieceCollider = CreateOrUpdateGrabCollider(visualBounds);
        Transform grabPoint = CreateOrUpdateGrabPoint(visualBounds);

        grab = GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = gameObject.AddComponent<XRGrabInteractable>();

        grab.selectExited.RemoveListener(OnReleased);
        grab.selectExited.AddListener(OnReleased);
        grab.colliders.Clear();
        grab.colliders.Add(pieceCollider);
        grab.attachTransform = grabPoint;
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = false;
        grab.enabled = true;
        IsInTray = false;
    }

    public void PlaceInTray(Transform tray, Vector3 localSlotPosition)
    {
        if (IsInTray || tray == null)
            return;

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
        }

        LayFlatOnTray(tray, localSlotPosition);
        transform.SetParent(tray, true);
    }

    private void LayFlatOnTray(Transform tray, Vector3 localSlotPosition)
    {
        Bounds localBounds = CalculateLocalVisualBounds();
        Vector3 size = localBounds.size;
        int thinAxis = size.x <= size.y && size.x <= size.z
            ? 0
            : size.y <= size.z ? 1 : 2;
        int longAxis = size.x >= size.y && size.x >= size.z
            ? 0
            : size.y >= size.z ? 1 : 2;

        Vector3 localNormal = Axis(thinAxis);
        Vector3 localLong = Axis(longAxis);
        Vector3 worldNormal = transform.TransformDirection(localNormal).normalized;
        transform.rotation =
            Quaternion.FromToRotation(worldNormal, tray.up) * transform.rotation;

        Vector3 worldLong = Vector3.ProjectOnPlane(
            transform.TransformDirection(localLong),
            tray.up
        ).normalized;
        if (worldLong.sqrMagnitude > 0.0001f)
        {
            float angle = Vector3.SignedAngle(worldLong, tray.right, tray.up);
            transform.rotation =
                Quaternion.AngleAxis(angle, tray.up) * transform.rotation;
        }

        transform.position = tray.TransformPoint(localSlotPosition);
        float desiredBottom = Vector3.Dot(transform.position, tray.up);
        float actualBottom = GetMinimumVisualProjection(tray.up);
        transform.position += tray.up * (desiredBottom - actualBottom + 0.003f);
    }

    private void OnReleased(UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs args)
    {
        Released?.Invoke(this);
    }

    private void OnDestroy()
    {
        if (grab != null)
            grab.selectExited.RemoveListener(OnReleased);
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

    private static bool IsPatternRenderer(Renderer renderer) =>
        renderer is not LineRenderer &&
        renderer.GetComponentInParent<TracePoint>(true) == null;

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
            if (renderer is LineRenderer ||
                renderer.GetComponentInParent<TracePoint>(true) != null)
            {
                continue;
            }

            renderer.sharedMaterial = material;
        }
    }

    private Collider CreateOrUpdateGrabCollider(Bounds visualBounds)
    {
        SphereCollider grabCollider = GetComponent<SphereCollider>();
        if (grabCollider == null)
            grabCollider = gameObject.AddComponent<SphereCollider>();

        grabCollider.center = visualBounds.center;
        grabCollider.radius = Mathf.Max(
            0.02f,
            Mathf.Max(visualBounds.extents.x, visualBounds.extents.z)
        );
        grabCollider.isTrigger = false;
        grabCollider.enabled = true;

        // The source pattern may contain non-convex or negatively-scaled
        // colliders. They are no longer needed after cutting and can make XR
        // ClosestPoint selection unreliable, so only use the generated sphere.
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
