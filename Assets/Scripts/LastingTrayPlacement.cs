using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class LastingTrayPlacement : MonoBehaviour
{
    [SerializeField] private Transform snapPoint;
    [SerializeField] private Renderer greenGuide;
    [SerializeField] private float trayYawOffset = 90f;

    private readonly List<Renderer> guideRenderers = new();
    private PatternTray deliveryTray;
    private Collider trayBody;
    private Collider placementZone;
    private int requiredStitchedUpperCount = 2;
    private bool ready;
    private bool completed;

    public static LastingTrayPlacement FindLastingStation()
    {
        LastingTrayPlacement fallback = null;
        foreach (var zone in FindObjectsByType<LastingTrayPlacement>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            for (Transform parent = zone.transform; parent != null; parent = parent.parent)
            {
                if (string.Equals(parent.name, "FinishingTableTrayZone", StringComparison.OrdinalIgnoreCase))
                    break;
                if (string.Equals(parent.name, "LastingTableTrayZone", StringComparison.OrdinalIgnoreCase))
                    return zone;
                if (parent.parent == null && fallback == null) fallback = zone;
            }
        }
        return fallback;
    }

    private void Awake()
    {
        Collider zone = GetComponent<Collider>();
        placementZone = zone;
        zone.isTrigger = true;
        ConfigureGuideArea();
        EnsureSnapPoint(zone);
        CacheGuides();
        WorkshopArrowUtility.ConfigureChildren(transform);
        if (Application.isPlaying)
        {
            foreach (Renderer guide in guideRenderers)
                if (guide != null)
                    GluingPatternSlot.SetGuideColor(
                        guide,
                        new Color(0.10f, 1f, 0.28f, 0.45f));
        }
        SetReady(false);
    }

    // The authored rectangle owns the target, so moving it moves the handoff too.
    public void ConfigureGuideArea()
    {
        BoxCollider zone = GetComponent<BoxCollider>();
        if (zone == null) return;
        Bounds area = default;
        bool found = false;
        foreach (Transform child in transform)
        {
            if (!child.name.StartsWith("GreenGuide")) continue;
            Renderer outline = child.GetComponent<Renderer>();
            if (outline == null) continue;
            if (greenGuide == null) greenGuide = outline;
            Bounds mesh = outline.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mesh.center + Vector3.Scale(mesh.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f,
                        (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 point = transform.InverseTransformPoint(outline.transform.TransformPoint(corner));
                if (!found) { area = new Bounds(point, Vector3.zero); found = true; }
                else area.Encapsulate(point);
            }
        }
        if (!found) return;
        Vector3 lift = transform.InverseTransformVector(Vector3.up * 0.06f);
        zone.center = area.center + lift;
        zone.size = area.size + new Vector3(Mathf.Abs(lift.x), Mathf.Abs(lift.y), Mathf.Abs(lift.z)) * 2f;
        zone.isTrigger = true;
        EnsureSnapPoint(zone);
        snapPoint.position = transform.TransformPoint(area.center);
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.ProjectOnPlane(transform.right, Vector3.up);
        snapPoint.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up) *
                             Quaternion.Euler(0f, trayYawOffset, 0f);
    }

    public void ArmForDelivery(PatternTray tray, int requiredCount)
    {
        StopTrackingTray();
        deliveryTray = tray;
        requiredStitchedUpperCount = Mathf.Max(1, requiredCount);
        if (tray == null)
        {
            SetReady(false);
            return;
        }

        // Use the tray body, not the colliders of the uppers carried inside it.
        foreach (Collider candidate in tray.GetComponents<Collider>())
        {
            if (!candidate.enabled || candidate.isTrigger) continue;
            trayBody = candidate;
            if (candidate is BoxCollider) break;
        }
        tray.Released += OnTrayReleased;
        SetReady(true);
    }

    public void SetReady(bool value)
    {
        ready = value;
        if (value)
            completed = false;
        WorkshopArrowUtility.SetChildrenVisible(transform, value);
        foreach (Renderer guide in guideRenderers)
            if (guide != null)
            {
                guide.enabled = value;
                WorkshopUnguidedAssist.SetGuide(guide, value);
            }
    }

    private void OnTrayReleased(PatternTray tray)
    {
        if (tray == deliveryTray)
        {
            if (ready && !completed && IsOverPlacement(tray) &&
                tray.CountItems(WorkshopTrayItemStage.StitchedUpper) < requiredStitchedUpperCount)
                WorkshopUnguidedAssist.RejectedRelease(tray.transform, placementZone.bounds.center);
            TryComplete();
        }
    }

    // XR release and the kinematic tray update don't always happen on the same tick.
    private void FixedUpdate()
    {
        if (ready) TryComplete();
    }

    private bool IsOverPlacement(PatternTray tray)
    {
        if (placementZone == null || snapPoint == null) return false;

        Bounds zoneBounds = placementZone.bounds;
        Bounds trayBounds = trayBody != null ? trayBody.bounds :
            new Bounds(tray.transform.position, Vector3.zero);
        Vector3 center = trayBounds.center;
        const float horizontalGrace = 0.04f;
        float height = trayBounds.min.y - snapPoint.position.y;
        return center.x >= zoneBounds.min.x - horizontalGrace &&
               center.x <= zoneBounds.max.x + horizontalGrace &&
               center.z >= zoneBounds.min.z - horizontalGrace &&
               center.z <= zoneBounds.max.z + horizontalGrace &&
               height >= -0.12f && height <= 0.22f;
    }

    private void TryComplete()
    {
        WorkshopSessionManager session = WorkshopSessionManager.Instance;
        PatternTray tray = deliveryTray;
        if (session == null || session.CurrentProcess != WorkshopProcess.Stitching ||
            !ready || completed || tray == null || tray.IsHeld ||
            !tray.HasBeenPickedUpForDelivery || !IsOverPlacement(tray) ||
            tray.CountItems(WorkshopTrayItemStage.StitchedUpper) <
                requiredStitchedUpperCount)
        {
            return;
        }

        if (string.Equals(session.SelectedShoe?.ShoeId, "derby", StringComparison.OrdinalIgnoreCase) &&
            (!tray.ContainsItem(WorkshopTrayItemStage.StitchedUpper, WorkshopShoeSide.Left, "derby") ||
             !tray.ContainsItem(WorkshopTrayItemStage.StitchedUpper, WorkshopShoeSide.Right, "derby")))
            return;

        completed = true;
        StopTrackingTray();
        tray.SnapTo(snapPoint, FindSurface(tray), unlockStitchedUppers: true);
        LabelDeliveredUppers(tray);
        SetReady(false);
        session.RecordEvent(
            "LastingTrayDelivered",
            "The Pattern Tray with stitched uppers was delivered to the Lasting Table.");
        if (session != null && session.CurrentProcess == WorkshopProcess.Stitching)
        {
            session.TryCompleteCurrentProcess(
                true,
                "The Pattern Tray was delivered to the Lasting Table; lasting is unlocked.");
        }
    }

    private static void LabelDeliveredUppers(PatternTray tray)
    {
        foreach (WorkshopTrayItemIdentity item in tray.GetComponentsInChildren<WorkshopTrayItemIdentity>(true))
        {
            if (item.Stage != WorkshopTrayItemStage.StitchedUpper ||
                !item.TryGetComponent(out WorkshopTrayAccessory accessory) || !accessory.IsInTray)
                continue;

            string label = item.ShoeSide switch
            {
                WorkshopShoeSide.Left => "Left Stitched Upper",
                WorkshopShoeSide.Right => "Right Stitched Upper",
                _ => null
            };
            if (label == null) continue;
            item.gameObject.name = label;
            if (item.TryGetComponent(out WorkshopItemHoverLabel hover))
                hover.SetDisplayName(label);
        }
    }

    private Vector3 FindSurface(PatternTray tray)
    {
        Vector3 up = snapPoint != null ? snapPoint.up : transform.up;
        Vector3 center = snapPoint != null ? snapPoint.position : transform.position;
        RaycastHit[] hits = Physics.RaycastAll(
            center + up * 0.75f,
            -up,
            2f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform) ||
                hit.transform == tray.transform || hit.transform.IsChildOf(tray.transform))
                continue;
            return hit.point + hit.normal * 0.003f;
        }
        return center;
    }

#if UNITY_EDITOR
    internal void StageDeliveredTrayForTest(PatternTray tray)
    {
        tray.SnapTo(snapPoint, FindSurface(tray), unlockStitchedUppers: true);
        LabelDeliveredUppers(tray);
        SetReady(false);
    }
#endif

    private void EnsureSnapPoint(Collider zone)
    {
        snapPoint = snapPoint != null ? snapPoint : transform.Find("Tray Snap Point");
        if (snapPoint != null)
            return;
        GameObject point = new("Tray Snap Point");
        snapPoint = point.transform;
        snapPoint.SetParent(transform, false);
        if (zone is BoxCollider box)
            snapPoint.localPosition = box.center + Vector3.up * (box.size.y * 0.5f + 0.01f);
        snapPoint.localRotation = Quaternion.identity;
    }

    private void CacheGuides()
    {
        guideRenderers.Clear();
        if (greenGuide != null)
            guideRenderers.Add(greenGuide);
        foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
            if (candidate != null && !guideRenderers.Contains(candidate))
                guideRenderers.Add(candidate);
    }

    private void StopTrackingTray()
    {
        if (deliveryTray != null)
            deliveryTray.Released -= OnTrayReleased;
        deliveryTray = null;
        trayBody = null;
    }

    private void OnDestroy() => StopTrackingTray();
}
