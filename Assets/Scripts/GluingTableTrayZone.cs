using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class GluingTableTrayZone : MonoBehaviour
{
    public event Action<PatternTray> CompleteTrayPlaced;

    [SerializeField] private Transform snapPoint;
    [SerializeField] private Renderer greenGuide;

    private PatternTray trayInside;
    private bool completed;

    private void Awake()
    {
        Collider zone = GetComponent<Collider>();
        zone.isTrigger = true;
        EnsureSnapPoint(zone);
        greenGuide ??= GetComponent<Renderer>();
        ConfigureGreenGuide();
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
        PatternTray tray = other.GetComponentInParent<PatternTray>();
        if (tray == trayInside)
        {
            trayInside.Released -= OnTrayReleased;
            trayInside = null;
        }
    }

    public void SetReady(bool ready)
    {
        if (greenGuide != null)
            greenGuide.enabled = ready;
    }

    public void TryComplete()
    {
        if (completed || trayInside == null || !trayInside.AllCollected ||
            !trayInside.HasBeenPickedUpForDelivery || trayInside.IsHeld)
            return;

        completed = true;
        trayInside.Released -= OnTrayReleased;
        trayInside.SnapTo(snapPoint);
        SetReady(false);
        CompleteTrayPlaced?.Invoke(trayInside);
    }

    private void OnTrayReleased(PatternTray tray)
    {
        if (tray == trayInside)
            TryComplete();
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
        if (greenGuide == null)
            return;

        Material material = greenGuide.material;
        Color green = new(0.10f, 1f, 0.28f, 0.45f);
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

    private void OnDestroy()
    {
        if (trayInside != null)
            trayInside.Released -= OnTrayReleased;
    }
}
