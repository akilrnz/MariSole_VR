using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class LastingTableTrayZone : MonoBehaviour
{
    [SerializeField] private Transform snapPoint;
    [SerializeField] private Renderer greenGuide;

    private readonly List<Renderer> guideRenderers = new();
    private PatternTray trayInside;
    private int requiredStitchedUpperCount = 2;
    private bool ready;
    private bool completed;

    private void Awake()
    {
        Collider zone = GetComponent<Collider>();
        zone.isTrigger = true;
        EnsureSnapPoint(zone);
        CacheGuides();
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

    public void SetRequiredStitchedUpperCount(int requiredCount) =>
        requiredStitchedUpperCount = Mathf.Max(1, requiredCount);

    public void SetReady(bool value)
    {
        ready = value;
        if (value)
            completed = false;
        foreach (Renderer guide in guideRenderers)
            if (guide != null)
                guide.enabled = value;
    }

    private void OnTriggerEnter(Collider other)
    {
        PatternTray tray = other.GetComponentInParent<PatternTray>();
        if (tray == null)
            return;
        trayInside = tray;
        trayInside.Released -= OnTrayReleased;
        trayInside.Released += OnTrayReleased;
        TryComplete();
    }

    private void OnTriggerExit(Collider other)
    {
        PatternTray tray = other.GetComponentInParent<PatternTray>();
        if (tray != trayInside)
            return;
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
        if (!ready || completed || trayInside == null || trayInside.IsHeld ||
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
        WorkshopSessionManager session = WorkshopSessionManager.Instance;
        session?.RecordEvent(
            "LastingTrayDelivered",
            "Both stitched uppers reached the Lasting Table in the PatternTray.");
        if (session != null && session.CurrentProcess == WorkshopProcess.Stitching)
        {
            session.TryCompleteCurrentProcess(
                true,
                "Both stitched uppers were returned to the tray and delivered to the Lasting Table.");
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
