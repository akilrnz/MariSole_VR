using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class LastingTrayPlacement : MonoBehaviour
{
    [SerializeField] private Transform snapPoint;
    [SerializeField] private Renderer greenGuide;

    private readonly List<Renderer> guideRenderers = new();
    private PatternTray trayInside;
    private readonly HashSet<Collider> trayColliders = new();
    private int requiredStitchedUpperCount = 2;
    private bool ready;
    private bool completed;

    private void Awake()
    {
        Collider zone = GetComponent<Collider>();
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
        snapPoint.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    public void SetRequiredStitchedUpperCount(int requiredCount) =>
        requiredStitchedUpperCount = Mathf.Max(1, requiredCount);

    public void SetReady(bool value)
    {
        ready = value;
        if (value)
            completed = false;
        WorkshopArrowUtility.SetChildrenVisible(transform, value);
        foreach (Renderer guide in guideRenderers)
            if (guide != null)
                guide.enabled = value;
    }

    private void OnTriggerEnter(Collider other)
    {
        PatternTray tray = other.GetComponentInParent<PatternTray>();
        if (tray == null)
            return;
        if (trayInside != null && trayInside != tray)
        {
            trayInside.Released -= OnTrayReleased;
            trayColliders.Clear();
        }
        trayInside = tray;
        trayColliders.Add(other);
        trayInside.Released -= OnTrayReleased;
        trayInside.Released += OnTrayReleased;
        TryComplete();
    }

    private void OnTriggerExit(Collider other)
    {
        PatternTray tray = other.GetComponentInParent<PatternTray>();
        if (tray == null || tray != trayInside)
            return;
        trayColliders.Remove(other);
        if (trayColliders.Count > 0) return;
        trayInside.Released -= OnTrayReleased;
        trayInside = null;
    }

    private void OnTrayReleased(PatternTray tray)
    {
        if (tray == trayInside)
            TryComplete();
    }

    private void TryComplete()
    {
        WorkshopSessionManager session = WorkshopSessionManager.Instance;
        if (session == null || session.CurrentProcess != WorkshopProcess.Stitching ||
            !ready || completed || trayInside == null || trayInside.IsHeld ||
            !trayInside.HasBeenPickedUpForDelivery ||
            trayInside.CountItems(WorkshopTrayItemStage.StitchedUpper) <
                requiredStitchedUpperCount)
        {
            return;
        }

        completed = true;
        trayInside.Released -= OnTrayReleased;
        trayInside.SnapTo(snapPoint, FindSurface(trayInside));
        SetReady(false);
        session.RecordEvent(
            "LastingTrayDelivered",
            "Both stitched uppers were returned to GreenGuide (1), ready for lasting.");
        if (session != null && session.CurrentProcess == WorkshopProcess.Stitching)
        {
            session.TryCompleteCurrentProcess(
                true,
                "Both stitched uppers were returned to the tray at GreenGuide (1); lasting is unlocked.");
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

    private void OnDestroy()
    {
        if (trayInside != null)
            trayInside.Released -= OnTrayReleased;
    }
}
