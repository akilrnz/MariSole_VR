using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class PatternGlueZone : MonoBehaviour
{
    public event Action<PatternGlueZone, int, int> CoverageChanged;
    public event Action<PatternGlueZone> Completed;

    [SerializeField, Range(0.25f, 1f)]
    private float requiredCoverage = 0.75f;
    [SerializeField, Min(0.003f)]
    private float brushDetectionRadius = 0.03f;

    private readonly List<Transform> points = new();
    private readonly List<Renderer> pointRenderers = new();
    private readonly HashSet<int> coveredPoints = new();
    private MaterialPropertyBlock propertyBlock;
    private bool active;

    public static PatternGlueZone ActiveZone { get; private set; }
    public string ZoneId => gameObject.name;
    public int PointCount => points.Count;
    public int CoveredCount => coveredPoints.Count;
    public int RequiredPointCount => Mathf.CeilToInt(PointCount * requiredCoverage);
    public float CoveragePercent => PointCount == 0
        ? 0f
        : CoveredCount * 100f / PointCount;
    public bool IsComplete => PointCount > 0 &&
        CoveredCount >= RequiredPointCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BootstrapSceneZones();
    }

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();
        RefreshPoints();
        SetPointVisualsVisible(false);
        DisablePointColliders();
    }

    private void OnDestroy()
    {
        if (ActiveZone == this)
            ActiveZone = null;
    }

    public void Activate(float requiredCoverageOverride = -1f)
    {
        if (ActiveZone != null && ActiveZone != this)
            ActiveZone.Deactivate();

        if (requiredCoverageOverride > 0f)
            requiredCoverage = Mathf.Clamp(requiredCoverageOverride, 0.25f, 1f);
        RefreshPoints();
        coveredPoints.Clear();
        active = true;
        ActiveZone = this;
        SetPointVisualsVisible(true);
        RefreshPointColors();
        CoverageChanged?.Invoke(this, 0, PointCount);
    }

    public void Deactivate()
    {
        active = false;
        if (ActiveZone == this)
            ActiveZone = null;
        SetPointVisualsVisible(false);
    }

    public int TryApplyGlue(Vector3 brushTipPosition) =>
        TryApplyGlue(new Bounds(brushTipPosition, Vector3.zero));

    public int TryApplyGlue(Bounds brushContactBounds)
    {
        if (!active || IsComplete)
            return 0;

        int newlyCovered = 0;
        float radiusSquared = brushDetectionRadius * brushDetectionRadius;
        for (int i = 0; i < points.Count; i++)
        {
            if (coveredPoints.Contains(i) || points[i] == null ||
                brushContactBounds.SqrDistance(points[i].position) > radiusSquared)
            {
                continue;
            }

            coveredPoints.Add(i);
            newlyCovered++;
            SetPointColor(i, new Color(1f, 0.72f, 0.12f, 1f));
        }

        if (newlyCovered == 0)
            return 0;

        CoverageChanged?.Invoke(this, CoveredCount, PointCount);
        if (IsComplete)
        {
            for (int i = 0; i < points.Count; i++)
                SetPointColor(i, new Color(0.10f, 1f, 0.28f, 1f));
            Completed?.Invoke(this);
        }
        return newlyCovered;
    }

    public static List<PatternGlueZone> EnsureForPiece(CutPatternPiece piece)
    {
        List<PatternGlueZone> result = new();
        if (piece == null)
            return result;

        foreach (Transform candidate in piece.GetComponentsInChildren<Transform>(true))
        {
            if (!candidate.name.Equals("GlueZone", StringComparison.OrdinalIgnoreCase))
                continue;
            AddZonesUnderContainer(candidate, result);
        }
        return result;
    }

    public static bool IsGlueMarker(Transform candidate)
    {
        for (Transform current = candidate;
             current != null;
             current = current.parent)
        {
            if (current.GetComponent<PatternGlueZone>() != null ||
                current.name.Equals("GlueZone", StringComparison.OrdinalIgnoreCase) ||
                IsGluePoint(current))
            {
                return true;
            }
        }
        return false;
    }

    private static void BootstrapSceneZones()
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None))
        {
            if (candidate.name.Equals("GlueZone", StringComparison.OrdinalIgnoreCase))
                AddZonesUnderContainer(candidate, null);
        }
    }

    private static void AddZonesUnderContainer(
        Transform container,
        List<PatternGlueZone> result)
    {
        if (HasDirectGluePoints(container))
        {
            PatternGlueZone directZone = EnsureComponent(container);
            result?.Add(directZone);
            return;
        }

        foreach (Transform child in container)
        {
            if (!HasDirectGluePoints(child))
                continue;
            PatternGlueZone zone = EnsureComponent(child);
            result?.Add(zone);
        }
    }

    private static PatternGlueZone EnsureComponent(Transform zoneRoot)
    {
        PatternGlueZone zone = zoneRoot.GetComponent<PatternGlueZone>();
        if (zone == null)
            zone = zoneRoot.gameObject.AddComponent<PatternGlueZone>();
        zone.RefreshPoints();
        zone.SetPointVisualsVisible(false);
        zone.DisablePointColliders();
        return zone;
    }

    private static bool HasDirectGluePoints(Transform parent)
    {
        foreach (Transform child in parent)
        {
            if (IsGluePoint(child))
                return true;
        }
        return false;
    }

    private void RefreshPoints()
    {
        points.Clear();
        pointRenderers.Clear();
        foreach (Transform child in transform)
        {
            if (!IsGluePoint(child))
                continue;
            points.Add(child);
            pointRenderers.Add(child.GetComponentInChildren<Renderer>(true));
        }
    }

    private void DisablePointColliders()
    {
        foreach (Transform point in points)
        {
            if (point == null)
                continue;
            foreach (Collider pointCollider in point.GetComponentsInChildren<Collider>(true))
                pointCollider.enabled = false;
        }
    }

    private void SetPointVisualsVisible(bool visible)
    {
        foreach (Renderer pointRenderer in pointRenderers)
        {
            if (pointRenderer != null)
                pointRenderer.enabled = visible;
        }
    }

    private void RefreshPointColors()
    {
        for (int i = 0; i < pointRenderers.Count; i++)
        {
            SetPointColor(
                i,
                coveredPoints.Contains(i)
                    ? new Color(1f, 0.72f, 0.12f, 1f)
                    : new Color(0.10f, 0.75f, 1f, 1f));
        }
    }

    private void SetPointColor(int index, Color color)
    {
        if (index < 0 || index >= pointRenderers.Count ||
            pointRenderers[index] == null)
        {
            return;
        }

        Renderer pointRenderer = pointRenderers[index];
        propertyBlock ??= new MaterialPropertyBlock();
        pointRenderer.GetPropertyBlock(propertyBlock);
        if (pointRenderer.sharedMaterial != null &&
            pointRenderer.sharedMaterial.HasProperty("_BaseColor"))
        {
            propertyBlock.SetColor("_BaseColor", color);
        }
        propertyBlock.SetColor("_Color", color);
        pointRenderer.SetPropertyBlock(propertyBlock);
    }

    private static bool IsGluePoint(Transform candidate) =>
        candidate != null &&
        candidate.name.StartsWith("GluePoint", StringComparison.OrdinalIgnoreCase);
}
