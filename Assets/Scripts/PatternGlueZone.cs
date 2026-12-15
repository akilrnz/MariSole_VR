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

    [Header("Glue Point Sound")]
    [Tooltip("Optional override. Defaults to a soft brush stroke sound.")]
    [SerializeField] private AudioClip gluePointSound;
    [SerializeField, Range(0f, 1f)] private float gluePointSoundVolume = 0.16f;

    private readonly List<Transform> points = new();
    private readonly List<Renderer> pointRenderers = new();
    private readonly HashSet<int> coveredPoints = new();
    private MaterialPropertyBlock propertyBlock;
    private AudioSource glueAudioSource;
    private bool active;
    private bool freeBonding;
    private bool freeBondingPaused;
    private readonly Dictionary<Renderer, Material> originalFreePointMaterials = new();
    private static readonly Color UngluedFreePoint = new(1f, 0.94f, 0.79f);
    private static readonly Color GluedFreePoint = new(1f, 0.53f, 0.10f);
    private static readonly List<PatternGlueZone> freeBondingZones = new();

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
        glueAudioSource = GetComponent<AudioSource>();
        if (glueAudioSource == null)
            glueAudioSource = gameObject.AddComponent<AudioSource>();
        glueAudioSource.playOnAwake = false;
        glueAudioSource.loop = false;
        glueAudioSource.spatialBlend = 1f;
        glueAudioSource.minDistance = 0.15f;
        glueAudioSource.maxDistance = 3f;
        RefreshPoints();
        SetPointVisualsVisible(false);
        DisablePointColliders();
    }

    private void OnDestroy()
    {
        freeBondingZones.Remove(this);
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
        freeBonding = false;
        active = true;
        ActiveZone = this;
        SetPointVisualsVisible(true);
        RefreshPointColors();
        CoverageChanged?.Invoke(this, 0, PointCount);
    }

    public void Deactivate()
    {
        freeBondingZones.Remove(this);
        active = false;
        freeBonding = false;
        freeBondingPaused = false;
        foreach (var entry in originalFreePointMaterials)
            if (entry.Key != null)
                entry.Key.sharedMaterial = entry.Value;
        originalFreePointMaterials.Clear();
        if (ActiveZone == this)
            ActiveZone = null;
        SetPointVisualsVisible(false);
    }

    internal void ActivateForFreeBonding(float coverage)
    {
        requiredCoverage = Mathf.Clamp(coverage, 0.25f, 1f);
        coveredPoints.Clear();
        active = true;
        freeBonding = true;
        SetPointVisualsVisible(false);
        if (!freeBondingZones.Contains(this))
            freeBondingZones.Add(this);
    }

    internal void RevealFreeBondingPoints(Material markerMaterial, bool guided = false)
    {
        if (!active || !freeBonding || IsComplete)
            return;
        for (int i = 0; i < pointRenderers.Count; i++)
        {
            Renderer marker = pointRenderers[i];
            if (marker == null)
                continue;
            if (markerMaterial != null && !originalFreePointMaterials.ContainsKey(marker))
            {
                originalFreePointMaterials.Add(marker, marker.sharedMaterial);
                marker.sharedMaterial = markerMaterial;
            }
            Color availableColor = guided ? new Color(0.24f, 1f, 0.38f) : UngluedFreePoint;
            SetPointColor(i, coveredPoints.Contains(i) ? GluedFreePoint : availableColor);
            marker.enabled = true;
        }
    }

    internal void HideFreeBondingPoints()
    {
        if (freeBonding)
            SetPointVisualsVisible(false);
    }

    internal static bool HasBrushTarget => ActiveZone != null || freeBondingZones.Count != 0;

    internal void SetFreeBondingPaused(bool paused) => freeBondingPaused = paused;

    internal static int ApplyBrushContact(Bounds bounds)
    {
        if (ActiveZone != null)
            return ActiveZone.TryApplyGlue(bounds);

        // Only coat the nearest reachable surface in a single pass, so
        // adjacent/stacked pieces don't both receive credit through the leather.
        PatternGlueZone nearest = null;
        float best = float.PositiveInfinity;
        foreach (PatternGlueZone zone in freeBondingZones)
        {
            if (zone == null || !zone.isActiveAndEnabled || zone.freeBondingPaused || zone.IsComplete)
                continue;
            float limit = zone.brushDetectionRadius * zone.brushDetectionRadius;
            foreach (Transform point in zone.points)
            {
                if (point == null || bounds.SqrDistance(point.position) > limit)
                    continue;
                float distance = (point.position - bounds.center).sqrMagnitude;
                if (distance >= best)
                    continue;
                best = distance;
                nearest = zone;
            }
        }
        return nearest != null ? nearest.TryApplyGlue(bounds) : 0;
    }

    public int TryApplyGlue(Vector3 brushTipPosition) =>
        TryApplyGlue(new Bounds(brushTipPosition, Vector3.zero));

    public int TryApplyGlue(Bounds brushContactBounds)
    {
        if (WorkshopSettingsMenu.IsOpen) return 0;
        if (!active || IsComplete)
            return 0;

        int newlyCovered = 0;
        List<Vector3> newlyCoveredPositions = null;
        float radiusSquared = brushDetectionRadius * brushDetectionRadius;
        for (int i = 0; i < points.Count; i++)
        {
            if (coveredPoints.Contains(i) || points[i] == null ||
                brushContactBounds.SqrDistance(points[i].position) > radiusSquared)
            {
                continue;
            }

            coveredPoints.Add(i);
            newlyCoveredPositions ??= new List<Vector3>();
            newlyCoveredPositions.Add(points[i].position);
            newlyCovered++;
            SetPointColor(i, freeBonding ? GluedFreePoint : new Color(1f, 0.72f, 0.12f, 1f));
        }

        if (newlyCovered == 0)
            return 0;

        PlayGluePointSounds(newlyCoveredPositions);
        CoverageChanged?.Invoke(this, CoveredCount, PointCount);
        if (IsComplete)
        {
            if (freeBonding)
                SetPointVisualsVisible(false);
            else
                for (int i = 0; i < points.Count; i++)
                    SetPointColor(i, new Color(0.10f, 1f, 0.28f, 1f));
            Completed?.Invoke(this);
        }
        return newlyCovered;
    }

    private void PlayGluePointSounds(List<Vector3> positions)
    {
        if (gluePointSoundVolume <= 0f || positions == null || positions.Count == 0)
            return;

        if (gluePointSound == null)
            gluePointSound = Resources.Load<AudioClip>("Audio/ShoeBrushBristles");
        if (gluePointSound == null || glueAudioSource == null)
            return;

        // One quiet stroke per interaction is more natural than triggering a
        // separate dab for every GluePoint crossed in the same frame.
        glueAudioSource.pitch = UnityEngine.Random.Range(0.92f, 1.06f);
        glueAudioSource.PlayOneShot(gluePointSound, gluePointSoundVolume * WorkshopSettingsMenu.EffectGain);
    }

    public static List<PatternGlueZone> EnsureForPiece(CutPatternPiece piece) =>
        EnsureOn(piece != null ? piece.transform : null);

    internal static List<PatternGlueZone> EnsureOn(Transform piece)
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
        if (!zone.freeBonding)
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

/// <summary>
/// Builds the two lasting glue stages from the authored StretchedPoint# meshes.
/// The generated points are runtime guides, so adding another finished stretch
/// point automatically extends both glue zones without scene-specific setup.
/// </summary>
public static class LastingGluePointBootstrap
{
    private const string FinishedPointsName = "StretchPointsFinished";
    private const string GlueContainerName = "GlueZone";
    private const string LastingMarginZoneName = "LastingMarginGlue";
    private const string SoleBondZoneName = "SoleBondGlue";
    private const float GluePointWorldSize = 0.018f;
    private const float SurfaceOffset = 0.004f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeLoadedScene() => BuildSceneGluePoints();

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) =>
        BuildSceneGluePoints();

    private static void BuildSceneGluePoints()
    {
        foreach (Transform candidate in UnityEngine.Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate == null || !candidate.name.Equals(
                    FinishedPointsName,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Transform lastingRoot = candidate.parent != null
                ? candidate.parent
                : candidate;
            EnsureForRoot(lastingRoot);
        }
    }

    public static void EnsureForRoot(Transform lastingRoot)
    {
        if (lastingRoot == null)
            return;

        Transform finishedContainer = null;
        foreach (Transform candidate in lastingRoot.GetComponentsInChildren<Transform>(true))
        {
            if (candidate.name.Equals(FinishedPointsName, StringComparison.OrdinalIgnoreCase))
            {
                finishedContainer = candidate;
                break;
            }
        }
        if (finishedContainer == null)
            return;

        List<(int index, Transform point)> finishedPoints =
            CollectFinishedPoints(finishedContainer);
        if (finishedPoints.Count == 0)
            return;

        Transform glueContainer = FindOrCreateChild(lastingRoot, GlueContainerName);
        CreateOrRefreshZone(
            glueContainer,
            LastingMarginZoneName,
            finishedPoints,
            lastingRoot.up);
        CreateOrRefreshZone(
            glueContainer,
            SoleBondZoneName,
            finishedPoints,
            lastingRoot.up);

        Debug.Log(
            $"Created lasting glue guides from {finishedPoints.Count} " +
            $"finished stretch point(s) under {lastingRoot.name}. " +
            $"Prime stretch indices require {LastingPointRules.CountPrimeIndices(finishedPoints.Count)} nail(s).",
            lastingRoot);
    }

    private static List<(int index, Transform point)> CollectFinishedPoints(
        Transform container)
    {
        List<(int index, Transform point)> result = new();
        foreach (Transform child in container)
        {
            if (TryReadTrailingNumber(child.name, out int index))
                result.Add((index, child));
        }
        result.Sort((a, b) => a.index.CompareTo(b.index));
        return result;
    }

    private static void CreateOrRefreshZone(
        Transform glueContainer,
        string zoneName,
        List<(int index, Transform point)> finishedPoints,
        Vector3 lastingUp)
    {
        Transform zone = FindOrCreateChild(glueContainer, zoneName);
        foreach ((int index, Transform source) in finishedPoints)
        {
            string pointName = $"GluePoint{index:00}";
            Transform gluePoint = zone.Find(pointName);
            if (gluePoint == null)
                gluePoint = CreateGluePoint(zone, pointName);

            gluePoint.position = ResolveMarginPosition(source, lastingUp);
            SetWorldScale(gluePoint, Vector3.one * GluePointWorldSize);
        }

        PatternGlueZone glueZone = zone.GetComponent<PatternGlueZone>();
        if (glueZone == null)
            glueZone = zone.gameObject.AddComponent<PatternGlueZone>();
        glueZone.Deactivate();
    }

    private static Transform CreateGluePoint(Transform parent, string pointName)
    {
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = pointName;
        marker.transform.SetParent(parent, true);

        Collider markerCollider = marker.GetComponent<Collider>();
        if (markerCollider != null)
        {
            markerCollider.enabled = false;
            UnityEngine.Object.Destroy(markerCollider);
        }

        Renderer markerRenderer = marker.GetComponent<Renderer>();
        if (markerRenderer != null)
            GluingPatternSlot.SetGuideColor(
                markerRenderer,
                new Color(0.10f, 0.75f, 1f, 1f));

        return marker.transform;
    }

    private static Vector3 ResolveMarginPosition(
        Transform finishedPoint,
        Vector3 lastingUp)
    {
        if (!TryGetRendererBounds(finishedPoint, out Bounds bounds))
            return finishedPoint.position;

        Vector3 up = lastingUp.sqrMagnitude > 0.0001f
            ? lastingUp.normalized
            : Vector3.up;
        Vector3 extents = bounds.extents;
        float projectedRadius =
            Mathf.Abs(up.x) * extents.x +
            Mathf.Abs(up.y) * extents.y +
            Mathf.Abs(up.z) * extents.z;
        return bounds.center - up * projectedRadius + up * SurfaceOffset;
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null)
                continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        return found;
    }

    private static Transform FindOrCreateChild(Transform parent, string childName)
    {
        Transform existing = null;
        foreach (Transform child in parent)
        {
            if (child.name.Equals(childName, StringComparison.OrdinalIgnoreCase))
            {
                existing = child;
                break;
            }
        }
        if (existing != null)
            return existing;

        Transform created = new GameObject(childName).transform;
        created.SetParent(parent, false);
        return created;
    }

    private static bool TryReadTrailingNumber(string objectName, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(objectName))
            return false;

        int start = objectName.Length;
        while (start > 0 && char.IsDigit(objectName[start - 1]))
            start--;
        return start < objectName.Length &&
               int.TryParse(objectName[start..], out number) &&
               number > 0;
    }

    private static void SetWorldScale(Transform target, Vector3 worldScale)
    {
        Vector3 parentScale = target.parent != null
            ? target.parent.lossyScale
            : Vector3.one;
        target.localScale = new Vector3(
            worldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            worldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
            worldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
    }
}

/// <summary>
/// Shared lasting rules. Prime-numbered stretch points are the authored nail
/// milestones, allowing the nail count to scale with the number of points.
/// </summary>
public static class LastingPointRules
{
    public static bool RequiresNail(int stretchPointIndex)
    {
        if (stretchPointIndex < 2)
            return false;
        for (int divisor = 2; divisor * divisor <= stretchPointIndex; divisor++)
            if (stretchPointIndex % divisor == 0)
                return false;
        return true;
    }

    public static int CountPrimeIndices(int stretchPointCount)
    {
        int count = 0;
        for (int index = 1; index <= stretchPointCount; index++)
            if (RequiresNail(index))
                count++;
        return count;
    }
}
