using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class GluingTableTrayZone : MonoBehaviour
{
    public event Action<PatternTray> CompleteTrayPlaced;

    [SerializeField] private Transform snapPoint;
    [SerializeField] private Renderer greenGuide;

    private readonly List<Renderer> guideRenderers = new();

    private PatternTray trayInside;
    private bool completed;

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
        if (tray != null && tray == trayInside)
        {
            trayInside.Released -= OnTrayReleased;
            trayInside = null;
        }
    }

    public void SetReady(bool ready)
    {
        WorkshopArrowUtility.SetChildrenVisible(transform, ready);
        foreach (Renderer guideRenderer in guideRenderers)
        {
            if (guideRenderer != null)
            {
                guideRenderer.enabled = ready;
                WorkshopUnguidedAssist.SetGuide(guideRenderer, ready);
            }
        }
    }

    public void TryComplete()
    {
        if (completed || trayInside == null || !trayInside.AllCollected ||
            !trayInside.HasBeenPickedUpForDelivery || trayInside.IsHeld)
            return;

        completed = true;
        trayInside.Released -= OnTrayReleased;
        trayInside.SnapTo(snapPoint, FindPhysicalTableSurface(trayInside));
        SetReady(false);
        CompleteTrayPlaced?.Invoke(trayInside);
    }

#if UNITY_EDITOR
    internal bool SnapPreparedTestTray(PatternTray tray)
    {
        if (tray == null || !tray.AllCollected || tray.IsHeld) return false;
        EnsureSnapPoint(GetComponent<Collider>());
        trayInside = tray;
        completed = true;
        trayInside.Released -= OnTrayReleased;
        trayInside.SnapTo(snapPoint, FindPhysicalTableSurface(trayInside));
        SetReady(false);
        return true;
    }
#endif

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
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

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

    private void OnTrayReleased(PatternTray tray)
    {
        if (tray == trayInside)
        {
            if (!completed && !tray.AllCollected)
                WorkshopUnguidedAssist.RejectedRelease(tray.transform, transform.position, greenGuide);
            TryComplete();
        }
    }

    private void EnsureSnapPoint(Collider zone)
    {
        if (snapPoint != null)
            return;

        Transform existing = transform.Find("Tray Snap Point");
        if (existing != null)
        {
            snapPoint = existing;
            return;
        }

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
                zone.bounds.center.z
            );
        }
        snapPoint.localRotation = Quaternion.identity;
    }

    private void ConfigureGreenGuide()
    {
        Color green = new(0.10f, 1f, 0.28f, 0.45f);
        foreach (Renderer guideRenderer in guideRenderers)
        {
            if (guideRenderer == null)
                continue;

            Material material = guideRenderer.material;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", green);
            else if (material.HasProperty("_Color"))
                material.SetColor("_Color", green);

            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }

    private void CacheGuideRenderers()
    {
        guideRenderers.Clear();

        if (greenGuide != null)
            guideRenderers.Add(greenGuide);

        foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
        {
            if (candidate != null && !guideRenderers.Contains(candidate))
                guideRenderers.Add(candidate);
        }
    }

    private void OnDestroy()
    {
        if (trayInside != null)
            trayInside.Released -= OnTrayReleased;
    }
}
