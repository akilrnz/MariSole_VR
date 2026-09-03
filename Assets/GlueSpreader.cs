using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public sealed class GlueSpreader : MonoBehaviour
{
    private static readonly HashSet<GlueSpreader> activeBrushes = new();

    [Header("Brush Visuals")]
    public GameObject wetTip;
    [Tooltip("Kept for compatibility with the original brush prefab. " +
             "GluePoints now provide the coverage visual.")]
    public GameObject rugbyPatchPrefab;
    [SerializeField] private Transform brushTip;

    [Header("Gluing Settings")]
    public bool hasGlue;
    [Min(1)] public int maxSpreads = 12;
    [SerializeField, Min(0.02f)] private float pointCheckInterval = 0.05f;

    private int currentSpreads;
    private float nextPointCheckTime;
    private XRGrabInteractable grab;

    public static bool AnyBrushLoaded
    {
        get
        {
            foreach (GlueSpreader brush in activeBrushes)
            {
                if (brush != null && brush.hasGlue)
                    return true;
            }
            return false;
        }
    }

    private void Awake()
    {
        brushTip ??= wetTip != null ? wetTip.transform : transform;
        grab = GetComponentInParent<XRGrabInteractable>();
        currentSpreads = hasGlue ? Mathf.Max(12, maxSpreads) : 0;
        SetWetVisual(hasGlue);
    }

    private void OnEnable() => activeBrushes.Add(this);

    private void OnDisable() => activeBrushes.Remove(this);

    private void Update()
    {
        if (!hasGlue || PatternGlueZone.ActiveZone == null ||
            Time.time < nextPointCheckTime)
        {
            return;
        }

        // A brush resting on the table must never paint by itself.
        grab ??= GetComponentInParent<XRGrabInteractable>();
        if (grab != null && !grab.isSelected)
            return;

        nextPointCheckTime = Time.time + pointCheckInterval;
        int newlyCovered = PatternGlueZone.ActiveZone.TryApplyGlue(
            brushTip != null ? brushTip.position : transform.position);
        if (newlyCovered <= 0)
            return;

        currentSpreads -= newlyCovered;
        if (currentSpreads <= 0)
            EmptyBrush();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (IsRugbySource(other))
            LoadBrush();
    }

    public void LoadBrush()
    {
        hasGlue = true;
        // The original prefab was configured for only five patches. Give a
        // full dip enough capacity to complete the current nine-point zone.
        currentSpreads = Mathf.Max(12, maxSpreads);
        SetWetVisual(true);
        Debug.Log("Glue Brush loaded with Rugby.", this);
    }

    private void EmptyBrush()
    {
        hasGlue = false;
        currentSpreads = 0;
        SetWetVisual(false);
    }

    private void SetWetVisual(bool visible)
    {
        if (wetTip != null)
            wetTip.SetActive(visible);
    }

    private static bool IsRugbySource(Collider other)
    {
        if (other == null)
            return false;
        if (other.CompareTag("GlueJar"))
            return true;

        string objectName = other.gameObject.name;
        return objectName.Contains("Rugby", System.StringComparison.OrdinalIgnoreCase) ||
               objectName.Contains("GlueTrigger", System.StringComparison.OrdinalIgnoreCase);
    }
}
