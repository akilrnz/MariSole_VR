using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class StitchingTableTrayZone : MonoBehaviour
{
    public event Action<PatternTray> CompleteTrayPlaced;

    [SerializeField] private Transform snapPoint;
    [SerializeField] private Renderer greenGuide;

    private readonly List<Renderer> guideRenderers = new();
    private PatternTray trayInside;
    private bool ready;
    private bool completed;
    private int requiredGluedUpperCount = 1;

    private void Awake()
    {
        Collider zone = GetComponent<Collider>();
        zone.isTrigger = true;
        EnsureSnapPoint(zone);
        CacheGuideRenderers();
        ConfigureGreenGuide();
        WorkshopArrowUtility.ConfigureChildren(transform);
        SetReady(false);
    }

    public void SetReady(bool value)
    {
        ready = value;
        if (value)
            completed = false;

        WorkshopArrowUtility.SetChildrenVisible(transform, value);
        foreach (Renderer guideRenderer in guideRenderers)
            if (guideRenderer != null)
            {
                guideRenderer.enabled = value;
                WorkshopUnguidedAssist.SetGuide(guideRenderer, value);
            }
    }

    public void SetRequiredGluedUpperCount(int requiredCount)
    {
        requiredGluedUpperCount = Mathf.Max(1, requiredCount);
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
        if (other == null || trayInside == null)
            return;
        PatternTray tray = other.GetComponentInParent<PatternTray>();
        if (tray == null || tray != trayInside)
            return;

        trayInside.Released -= OnTrayReleased;
        trayInside = null;
    }

    private void OnTrayReleased(PatternTray tray)
    {
        if (tray == trayInside)
        {
            if (ready && !completed && tray.CountItems(WorkshopTrayItemStage.GluedUpper) < requiredGluedUpperCount)
                WorkshopUnguidedAssist.RejectedRelease(tray.transform, transform.position);
            TryComplete();
        }
    }

    private void TryComplete()
    {
        if (!ready || completed || trayInside == null || trayInside.IsHeld ||
            !trayInside.HasBeenPickedUpForDelivery ||
            trayInside.CountItems(WorkshopTrayItemStage.GluedUpper) <
                requiredGluedUpperCount)
        {
            return;
        }

        completed = true;
        trayInside.Released -= OnTrayReleased;
        SnapDeliveredTray(trayInside);

        WorkshopSessionManager session = WorkshopSessionManager.Instance;
        session?.RecordEvent(
            "StitchingTrayDelivered",
            "The PatternTray carrying the glued upper reached the Stitching Table.");
        session?.RecordEvent(
            "BondingFlowCompleted",
            "The glued upper was transferred from Bonding to Stitching using the PatternTray.");
        if (session != null &&
            session.CurrentProcess == WorkshopProcess.BondingAndGluing)
        {
            session.TryCompleteCurrentProcess(
                true,
                "The glued upper was placed in the PatternTray and delivered to the Stitching Table.");
        }

        CompleteTrayPlaced?.Invoke(trayInside);
    }

    internal void SnapDeliveredTray(PatternTray tray)
    {
        if (tray == null)
            return;
        EnsureSnapPoint(GetComponent<Collider>());
        tray.SnapTo(snapPoint, FindPhysicalTableSurface(tray));
        SetReady(false);
    }

    private Vector3 FindPhysicalTableSurface(PatternTray tray)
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
                (tray != null &&
                 (hit.transform == tray.transform ||
                  hit.transform.IsChildOf(tray.transform))))
            {
                continue;
            }

            return hit.point + hit.normal * 0.003f;
        }

        Collider zone = GetComponent<Collider>();
        return zone != null ? zone.bounds.center : center;
    }

    private void EnsureSnapPoint(Collider zone)
    {
        if (snapPoint != null)
            return;

        snapPoint = transform.Find("Tray Snap Point");
        if (snapPoint != null)
            return;

        GameObject point = new("Tray Snap Point");
        snapPoint = point.transform;
        snapPoint.SetParent(transform, false);
        if (zone is BoxCollider box)
        {
            snapPoint.localPosition = box.center +
                Vector3.up * (box.size.y * 0.5f + 0.01f);
        }
        else
        {
            snapPoint.position = new Vector3(
                zone.bounds.center.x,
                zone.bounds.max.y + 0.01f,
                zone.bounds.center.z);
        }
        snapPoint.localRotation = Quaternion.identity;
    }

    private void CacheGuideRenderers()
    {
        guideRenderers.Clear();
        if (greenGuide != null)
            guideRenderers.Add(greenGuide);
        foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
            if (candidate != null && !guideRenderers.Contains(candidate))
                guideRenderers.Add(candidate);
    }

    private void ConfigureGreenGuide()
    {
        Color green = new(0.10f, 1f, 0.28f, 0.45f);
        foreach (Renderer guideRenderer in guideRenderers)
        {
            if (guideRenderer == null)
                continue;
            GluingPatternSlot.SetGuideColor(guideRenderer, green);
        }
    }

    private void OnDestroy()
    {
        if (trayInside != null)
            trayInside.Released -= OnTrayReleased;
    }
}
