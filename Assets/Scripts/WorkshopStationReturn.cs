using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class WorkshopStationReturn
{
    internal static bool TryMove(Scene scene, WorkshopProcess process, WorkshopSettingsCanvas view)
    {
        var head = Camera.main;
        var origin = head != null ? head.GetComponentInParent<XROrigin>() : null;
        if (origin == null || origin.Camera == null) return false;
        head = origin.Camera;
        var rig = origin.Origin != null ? origin.Origin.transform : origin.transform;
        var controller = rig.GetComponentInChildren<CharacterController>();
        float clearance = controller != null ? Mathf.Max(0.20f, controller.radius) : 0.23f;

        // Keep the user's real headset height, including a seated or crouched pose.
        float trackedHeight = head.transform.position.y - rig.position.y;
        float eyeAboveFloor = trackedHeight >= 0.35f && trackedHeight <= 2.5f ? trackedHeight : 1.55f;
        float currentFloor = head.transform.position.y - eyeAboveFloor;
        // Probe near the estimated feet, not from above a workbench the player might be leaning over.
        var groundProbe = new Vector3(head.transform.position.x, currentFloor + 0.30f, head.transform.position.z);
        if (FindFloor(groundProbe, rig, 0.65f, out float actualFloor))
        {
            currentFloor = actualFloor;
            eyeAboveFloor = Mathf.Clamp(head.transform.position.y - currentFloor, 0.35f, 2.5f);
        }

        Transform pose = view.GetReturnPose(process);
        if (pose != null && TryFindClearEye(pose.position, pose.position.y, eyeAboveFloor, clearance, rig, out var authoredEye))
            return Move(origin, controller, authoredEye, pose.forward);

        if (!TryGetWorkArea(scene, process, out var center, out var firstSide, out float distance)) return false;

        firstSide = Vector3.ProjectOnPlane(firstSide, Vector3.up).normalized;
        if (firstSide == Vector3.zero) firstSide = Vector3.right;
        // Prefer the normal work side, but do not drop the player into a table or wall.
        foreach (float angle in new[] { 0f, 32f, -32f, 70f, -70f, 105f, -105f, 180f })
        {
            Vector3 side = Quaternion.AngleAxis(angle, Vector3.up) * firstSide;
            for (int step = 0; step < 3; step++)
            {
                Vector3 candidate = center + side * (distance + 0.30f * step);
                if (TryFindClearEye(candidate, currentFloor, eyeAboveFloor, clearance, rig, out var eye))
                    return Move(origin, controller, eye, center - eye);
            }
        }
        return false;
    }

    private static bool TryGetWorkArea(Scene scene, WorkshopProcess process,
        out Vector3 center, out Vector3 side, out float distance)
    {
        Transform target;
        side = Vector3.left;
        distance = 0.95f;
        switch (process)
        {
            case WorkshopProcess.ShoeSelection:
                target = Find(scene, "Shoe Selection Canvas", "ShoeSelectionBoard");
                if (target != null) side = -target.forward; // The front of a world-space Canvas.
                distance = 1.65f;
                break;
            case WorkshopProcess.PatternMaking:
            case WorkshopProcess.Cutting:
                target = Find(scene, "LeatherSnapZone", "TracingTable");
                if (target != null) side = -target.forward;
                distance = 0.95f;
                break;
            case WorkshopProcess.BondingAndGluing:
                target = Find(scene, "Gluing Work Surface", "BondingZone", "GluingTableTrayZone");
                if (target != null) side = target.right;
                if (target != null && target.name == "Gluing Work Surface")
                {
                    center = target.TransformPoint(new Vector3(0.20f, 0f, 0.20f));
                    return true;
                }
                break;
            case WorkshopProcess.Stitching:
                target = Find(scene, "SewingMat", "SewingMarkPlane", "StitchingTableTrayZone");
                if (target != null)
                {
                    var mark = Find(scene, "SewingMarkPlane");
                    Vector3 markedSide = mark != null
                        ? Vector3.ProjectOnPlane(mark.position - target.position, Vector3.up) : Vector3.zero;
                    if (markedSide.sqrMagnitude > 0.09f) side = markedSide;
                    else side = -target.forward;
                }
                break;
            case WorkshopProcess.Lasting:
                target = Find(scene, "LastingTable2", "LastingTable", "LastingTableTrayZone");
                if (target != null)
                {
                    var surface = FindChild(target, "object_4");
                    var midsole = Find(scene, "MidsoleContainer", "Midsole Container");
                    var renderer = (surface != null ? surface : target).GetComponentInChildren<Renderer>();
                    center = renderer != null ? renderer.bounds.center : target.position;
                    side = midsole != null ? midsole.position - center : -target.forward;
                    if (midsole != null)
                    {
                        Vector3 toMidsole = Vector3.ProjectOnPlane(side, Vector3.up);
                        if (toMidsole.sqrMagnitude > 0.01f && toMidsole.sqrMagnitude < 4f)
                            distance = toMidsole.magnitude + 0.75f;
                    }
                    return true;
                }
                break;
            case WorkshopProcess.FinishingAndBoxing:
            case WorkshopProcess.Completed:
                target = Find(scene, "OxfordFinishingShoeLeft Placement", "FinishingTableTrayZone");
                break;
            default:
                target = null;
                break;
        }
        center = target != null ? target.position : default;
        return target != null;
    }

    private static bool TryFindClearEye(Vector3 candidate, float floorHeight, float eyeAboveFloor,
        float clearance, Transform rig, out Vector3 eye)
    {
        candidate.y = floorHeight + 0.40f;
        if (!FindFloor(candidate, rig, 0.85f, out float floor))
        {
            eye = default;
            return false;
        }
        eye = new Vector3(candidate.x, floor + eyeAboveFloor, candidate.z);
        var feet = new Vector3(candidate.x, floor + clearance + 0.06f, candidate.z);
        var top = feet + Vector3.up * Mathf.Max(0.25f, eyeAboveFloor - clearance);
        foreach (Collider hit in Physics.OverlapCapsule(feet, top, clearance, ~0, QueryTriggerInteraction.Ignore))
            if (!hit.transform.IsChildOf(rig))
                return false;
        return true;
    }

    private static bool FindFloor(Vector3 start, Transform rig, float depth, out float height)
    {
        float closest = float.PositiveInfinity;
        height = default;
        foreach (RaycastHit hit in Physics.RaycastAll(start, Vector3.down, depth, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(rig) || hit.distance >= closest) continue;
            closest = hit.distance;
            height = hit.point.y;
            if (hit.normal.y < 0.65f) height = float.NaN;
        }
        return !float.IsPositiveInfinity(closest) && !float.IsNaN(height);
    }

    private static bool Move(XROrigin origin, CharacterController controller, Vector3 eye, Vector3 direction)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (direction.sqrMagnitude < 0.01f) return false;
        bool reenable = controller != null && controller.enabled;
        if (reenable) controller.enabled = false;
        try
        {
            return origin.MatchOriginUpCameraForward(Vector3.up, direction.normalized) &&
                origin.MoveCameraToWorldLocation(eye);
        }
        finally
        {
            if (reenable) controller.enabled = true;
        }
    }

    private static Transform FindChild(Transform within, string name)
    {
        if (within == null) return null;
        foreach (Transform child in within.GetComponentsInChildren<Transform>(true))
            if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase)) return child;
        return null;
    }

    internal static Transform Find(Scene scene, params string[] names)
    {
        var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (string name in names)
        {
            Transform inactive = null;
            foreach (Transform candidate in all)
            {
                if (candidate.gameObject.scene != scene || !string.Equals(candidate.name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (candidate.gameObject.activeInHierarchy) return candidate;
                if (inactive == null) inactive = candidate;
            }
            if (inactive != null) return inactive;
        }
        return null;
    }
}
