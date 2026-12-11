using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

/// <summary>Stops the held scissors at the tracing tabletop without snapping it to an outline.</summary>
public sealed class CuttingTableStop : XRBaseGrabTransformer
{
    private XRGrabInteractable grab;
    private Collider tabletop;
    private Transform upper;
    private Transform lower;
    private Pose lastUnclampedPose;
    private float lastPoseTime = float.NegativeInfinity;
    private static readonly Bounds[] UpperHull =
    {
        Box(-1.851f, -0.800f, 0.163f, 1.049f),
        Box(-0.800f, 0.800f, -0.245f, 0.426f),
        Box(0.800f, 2.400f, -0.240f, 0.189f),
        Box(2.400f, 2.797f, -0.151f, 0.036f)
    };
    private static readonly Bounds[] LowerHull =
    {
        Box(-2.270f, -0.800f, -0.478f, 0.240f),
        Box(-0.800f, 0.800f, -0.216f, 0.233f),
        Box(0.800f, 2.400f, -0.191f, 0.228f),
        Box(2.400f, 2.797f, -0.098f, 0.142f)
    };

    // Explicit registration keeps this after the transform that computes the hand pose.
    protected override RegistrationMode registrationMode => RegistrationMode.None;
    internal float LastLift { get; private set; }

    internal void Configure(Collider surface)
    {
        tabletop = surface;
        LastLift = 0f;
        lastPoseTime = float.NegativeInfinity;
        upper = transform.Find("UpperBlade");
        lower = transform.Find("LowerBlade");
        if (grab != null || !TryGetComponent(out grab)) return;
        if (grab.singleGrabTransformersCount == 0)
            grab.AddSingleGrabTransformer(GetComponent<XRGeneralGrabTransformer>() ??
                                          gameObject.AddComponent<XRGeneralGrabTransformer>());
        grab.AddSingleGrabTransformer(this);
    }

    public override void Process(XRGrabInteractable interactable, XRInteractionUpdateOrder.UpdatePhase phase,
        ref Pose targetPose, ref Vector3 localScale)
    {
        lastUnclampedPose = targetPose;
        lastPoseTime = Time.unscaledTime;
        LastLift = tabletop != null && tabletop.enabled
            ? RequiredLift(tabletop.bounds, targetPose) : 0f;
        targetPose.position.y += LastLift;
    }

    internal bool TryPreviewClosedEdge(ScissorsPrimaryButton scissors,
        out Vector3 start, out Vector3 end, out Vector3 up)
    {
        start = end = default;
        up = Vector3.up;
        if (!scissors.TryGetClosedEdge(out Vector3 localStart, out Vector3 localEnd,
            out Matrix4x4 closedUpper, out Matrix4x4 closedLower)) return false;

        // Estimate where the blades will meet, using the controller's raw
        // target and reapplying the table stop for the CLOSED blade geometry.
        // The open blades can be temporarily lifted higher than a real snip.
        bool hasRawPose = grab != null && grab.isSelected && Time.unscaledTime - lastPoseTime <= 0.12f;
        Pose pose = hasRawPose ? lastUnclampedPose : new Pose(transform.position, transform.rotation);
        Matrix4x4 root = Matrix4x4.TRS(pose.position, pose.rotation, transform.lossyScale);
        float lift = tabletop != null && tabletop.enabled
            ? RequiredClosedLift(tabletop.bounds, root * closedUpper, root * closedLower) : 0f;
        start = root.MultiplyPoint3x4(localStart) + Vector3.up * lift;
        end = root.MultiplyPoint3x4(localEnd) + Vector3.up * lift;
        up = pose.rotation * Vector3.up;
        return true;
    }

    private static float RequiredClosedLift(Bounds table, Matrix4x4 upper, Matrix4x4 lower)
    {
        float bottom = float.PositiveInfinity;
        foreach (Bounds box in UpperHull) SampleClosedBox(box, upper, table, ref bottom);
        foreach (Bounds box in LowerHull) SampleClosedBox(box, lower, table, ref bottom);
        return Mathf.Max(0f, table.max.y + 0.0008f - bottom);
    }

    private static void SampleClosedBox(Bounds box, Matrix4x4 model, Bounds table, ref float lowest)
    {
        UpdateLowest(table, model.MultiplyPoint3x4(box.center),
            model.MultiplyVector(Vector3.right * box.extents.x),
            model.MultiplyVector(Vector3.up * box.extents.y),
            model.MultiplyVector(Vector3.forward * box.extents.z), ref lowest);
    }

    internal float RequiredLift(Bounds table, Pose targetPose)
    {
        float lowest = float.PositiveInfinity;
        Quaternion delta = targetPose.rotation * Quaternion.Inverse(transform.rotation);
        if (upper != null && lower != null)
        {
            foreach (Bounds box in UpperHull)
                SampleBox(box, upper, table, targetPose.position, delta, ref lowest);
            foreach (Bounds box in LowerHull)
                SampleBox(box, lower, table, targetPose.position, delta, ref lowest);
        }
        else
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box != null)
                SampleBox(new Bounds(box.center, box.size), transform, table, targetPose.position, delta, ref lowest);
        }
        return Mathf.Max(0f, table.max.y + 0.0008f - lowest);
    }

    private void SampleBox(Bounds localBox, Transform model, Bounds table,
        Vector3 target, Quaternion delta, ref float lowest)
    {
        Vector3 corner = target + delta * (model.TransformPoint(localBox.center) - transform.position);
        Vector3 x = delta * model.TransformVector(Vector3.right * localBox.extents.x);
        Vector3 y = delta * model.TransformVector(Vector3.up * localBox.extents.y);
        Vector3 z = delta * model.TransformVector(Vector3.forward * localBox.extents.z);
        UpdateLowest(table, corner, x, y, z, ref lowest);
    }

    private static void UpdateLowest(Bounds table, Vector3 corner, Vector3 x, Vector3 y, Vector3 z,
        ref float lowest)
    {
        float xExtent = Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x);
        float zExtent = Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z);
        if (corner.x + xExtent < table.min.x || corner.x - xExtent > table.max.x ||
            corner.z + zExtent < table.min.z || corner.z - zExtent > table.max.z) return;
        lowest = Mathf.Min(lowest, corner.y - Mathf.Abs(x.y) - Mathf.Abs(y.y) - Mathf.Abs(z.y));
    }

    private static Bounds Box(float x0, float x1, float y0, float y1) =>
        new(new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f),
            new Vector3(x1 - x0, y1 - y0, 0.207f));
}
