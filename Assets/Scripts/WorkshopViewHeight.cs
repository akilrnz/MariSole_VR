using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

internal static class WorkshopViewHeight
{
    internal static bool TryReset(Camera head, Collider[] floors)
    {
        var origin = head != null ? head.GetComponentInParent<XROrigin>() : null;
        if (origin == null || origin.Camera == null) return false;

        Transform rig = origin.Origin != null ? origin.Origin.transform : origin.transform;
        var controller = rig.GetComponentInChildren<CharacterController>();
        Vector3 feet = rig.position;
        if (controller != null && controller.enabled)
        {
            Vector3 capsuleCenter = controller.transform.TransformPoint(controller.center);
            feet.x = capsuleCenter.x;
            feet.z = capsuleCenter.z;
        }

        bool foundFloor = TryFindFloor(feet, rig, floors, out float floorY);
        bool fixedOffset = RestoreTrackingOffset(origin, rig);
        if (!foundFloor) return fixedOffset;

        // Do not recenter the headset or set the camera to a fixed height.
        // Keep both world X/Z and every rotation as-is.
        if (Mathf.Abs(floorY - feet.y) <= 0.015f) return true;
        bool reenable = controller != null && controller.enabled;
        if (reenable) controller.enabled = false;
        try
        {
            Vector3 position = rig.position;
            position.y = floorY;
            rig.position = position;
        }
        finally
        {
            if (reenable) controller.enabled = true;
        }
        return true;
    }

    private static bool RestoreTrackingOffset(XROrigin origin, Transform rig)
    {
        var offset = origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : null;
        if (offset == null || offset == rig || !offset.IsChildOf(rig) || offset.parent == null ||
            !origin.Camera.transform.IsChildOf(offset)) return false;
        // A rotated parent could turn a local Y adjustment into horizontal movement.
        var offsetAxis = offset.parent.TransformVector(Vector3.up).normalized;
        if (Vector3.Dot(offsetAxis, Vector3.up) < 0.999999f) return false;
        float expected;
        switch (origin.CurrentTrackingOriginMode)
        {
            case TrackingOriginModeFlags.Floor:
                expected = 0f;
                break;
            case TrackingOriginModeFlags.Device:
            case TrackingOriginModeFlags.Unbounded:
                expected = origin.CameraYOffset;
                break;
            default:
                return false;
        }
        Vector3 local = offset.localPosition;
        if (Mathf.Abs(local.y - expected) <= 0.015f) return false;
        local.y = expected;
        offset.localPosition = local;
        return true;
    }

    private static bool TryFindFloor(Vector3 feet, Transform rig, Collider[] authored, out float floorY)
    {
        floorY = feet.y;
        bool useAuthored = false;
        if (authored != null)
            foreach (Collider floor in authored)
                if (floor != null && floor.enabled && floor.gameObject.activeInHierarchy && !floor.isTrigger)
                    useAuthored = true;

        const float maxCorrection = 1.8f;
        float bestDistance = float.PositiveInfinity;
        foreach (var hit in Physics.RaycastAll(feet + Vector3.up * (maxCorrection + 0.05f),
                     Vector3.down, 2f * maxCorrection + 0.05f, ~0, QueryTriggerInteraction.Ignore))
        {
            Collider surface = hit.collider;
            if (hit.normal.y < 0.75f || surface.transform.IsChildOf(rig) ||
                (surface.attachedRigidbody != null && !surface.attachedRigidbody.isKinematic)) continue;
            float distance = Mathf.Abs(hit.point.y - feet.y);
            if (distance > maxCorrection || distance >= bestDistance) continue;
            if (useAuthored ? System.Array.IndexOf(authored, surface) < 0 :
                !LooksLikeFloor(surface, hit.point, feet.y)) continue;
            floorY = hit.point.y;
            bestDistance = distance;
        }
        return !float.IsPositiveInfinity(bestDistance);
    }

    private static bool LooksLikeFloor(Collider surface, Vector3 contact, float currentFeetY)
    {
        if (surface.name.Equals("Floor", System.StringComparison.OrdinalIgnoreCase) ||
            surface.name.Equals("Ground", System.StringComparison.OrdinalIgnoreCase)) return true;

        // For unnamed geometry, reject tabletops, trays and other narrow props.
        // Only trust an upward correction on unnamed geometry when already near the surface.
        if (contact.y > currentFeetY + 0.25f) return false;
        return HasMatchingSurface(surface, contact + Vector3.right * 0.62f, contact.y) &&
               HasMatchingSurface(surface, contact - Vector3.right * 0.62f, contact.y) &&
               HasMatchingSurface(surface, contact + Vector3.forward * 0.62f, contact.y) &&
               HasMatchingSurface(surface, contact - Vector3.forward * 0.62f, contact.y);
    }

    private static bool HasMatchingSurface(Collider surface, Vector3 column, float height)
    {
        var ray = new Ray(column + Vector3.up * 0.15f, Vector3.down);
        return surface.Raycast(ray, out var hit, 0.30f) && hit.normal.y >= 0.75f &&
               Mathf.Abs(hit.point.y - height) <= 0.12f;
    }
}
