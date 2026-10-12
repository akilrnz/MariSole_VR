using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Repositions a pool of arrow children along the current walkable route from
/// the player to an active History Tour destination.
/// </summary>
[DisallowMultipleComponent]
public sealed class DynamicDirectionPath : MonoBehaviour
{
    [SerializeField] private Transform destination;
    [SerializeField, Min(0.25f)] private float arrowSpacing = 0.9f;
    [SerializeField, Min(0f)] private float startClearance = 0.75f;
    [SerializeField, Min(0f)] private float destinationClearance = 0.45f;
    [SerializeField, Min(0f)] private float arrowHeight = 0.04f;
    [SerializeField, Min(0.05f)] private float refreshSeconds = 0.25f;
    [SerializeField, Min(0.1f)] private float navMeshSampleRadius = 2.5f;
    [SerializeField, Range(2, 60)] private int maximumArrows = 40;
    [SerializeField] private bool useNavMesh = true;
    [SerializeField] private bool useRotationOverride;
    [SerializeField] private Vector3 arrowRotationOffsetEuler;
    [SerializeField] private bool useWorldScaleOverride;
    [SerializeField] private Vector3 arrowWorldScale = Vector3.one;

    private readonly List<GameObject> arrowPool = new();
    private readonly List<Vector3> routePoints = new();
    private Transform player;
    private GameObject arrowTemplate;
    private Quaternion arrowRotationOffset = Quaternion.identity;
    private float nextRefreshTime;

    public Transform Destination => destination;

    public void Configure(Transform destinationTransform) => destination = destinationTransform;

    public bool TryBuildWorldRoute(Vector3 source, List<Vector3> results)
    {
        results.Clear();
        if (destination == null)
            return false;

        BuildRoute(source, destination.position);
        results.AddRange(routePoints);
        return results.Count >= 2;
    }

    private void Awake()
    {
        CacheArrowPoolAndOrientation();
        ResolvePlayer();
    }

    private void OnEnable()
    {
        nextRefreshTime = 0f;
        if (arrowTemplate == null)
            CacheArrowPoolAndOrientation();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefreshTime)
            return;

        nextRefreshTime = Time.unscaledTime + refreshSeconds;
        RefreshPath();
    }

    private void CacheArrowPoolAndOrientation()
    {
        arrowPool.Clear();
        for (int i = 0; i < transform.childCount; i++)
            arrowPool.Add(transform.GetChild(i).gameObject);

        if (arrowPool.Count == 0)
            return;

        arrowTemplate = arrowPool[0];
        if (useRotationOverride)
        {
            arrowRotationOffset = Quaternion.Euler(arrowRotationOffsetEuler);
            return;
        }

        Vector3 initialDirection = arrowPool.Count > 1
            ? Vector3.ProjectOnPlane(
                arrowPool[^1].transform.position - arrowPool[0].transform.position,
                Vector3.up).normalized
            : arrowTemplate.transform.forward;
        if (initialDirection.sqrMagnitude > 0.01f)
        {
            arrowRotationOffset = Quaternion.Inverse(
                Quaternion.LookRotation(initialDirection, Vector3.up)) *
                arrowTemplate.transform.rotation;
        }
    }

    private void ResolvePlayer()
    {
        Camera playerCamera = Camera.main;
        if (playerCamera != null)
            player = playerCamera.transform;
    }

    private void RefreshPath()
    {
        if (destination == null || arrowTemplate == null)
        {
            SetVisibleArrowCount(0);
            return;
        }

        if (player == null)
            ResolvePlayer();
        if (player == null)
        {
            SetVisibleArrowCount(0);
            return;
        }

        BuildRoute(player.position, destination.position);
        float routeLength = GetRouteLength();
        float usableLength = routeLength - startClearance - destinationClearance;
        if (routePoints.Count < 2 || usableLength <= 0f)
        {
            SetVisibleArrowCount(0);
            return;
        }

        int requiredCount = Mathf.Clamp(
            Mathf.FloorToInt(usableLength / arrowSpacing) + 1,
            1,
            maximumArrows);
        EnsurePoolSize(requiredCount);

        for (int i = 0; i < arrowPool.Count; i++)
        {
            bool visible = i < requiredCount;
            GameObject arrow = arrowPool[i];
            arrow.SetActive(visible);
            if (!visible)
                continue;

            float distance = Mathf.Min(
                startClearance + i * arrowSpacing,
                routeLength - destinationClearance);
            SampleRoute(distance, out Vector3 position, out Vector3 direction);
            arrow.transform.SetPositionAndRotation(
                position + Vector3.up * arrowHeight,
                Quaternion.LookRotation(direction, Vector3.up) * arrowRotationOffset);
            if (useWorldScaleOverride)
                SetWorldScale(arrow.transform, arrowWorldScale);
        }
    }

    private static void SetWorldScale(Transform target, Vector3 worldScale)
    {
        Vector3 parentScale = target.parent != null
            ? target.parent.lossyScale
            : Vector3.one;
        target.localScale = new Vector3(
            SafeDivide(worldScale.x, parentScale.x),
            SafeDivide(worldScale.y, parentScale.y),
            SafeDivide(worldScale.z, parentScale.z));
    }

    private static float SafeDivide(float value, float divisor) =>
        Mathf.Abs(divisor) > 0.0001f ? value / Mathf.Abs(divisor) : value;

    private void BuildRoute(Vector3 source, Vector3 target)
    {
        routePoints.Clear();
        bool hasSource = NavMesh.SamplePosition(
            source,
            out NavMeshHit sourceHit,
            navMeshSampleRadius,
            NavMesh.AllAreas);
        bool hasTarget = NavMesh.SamplePosition(
            target,
            out NavMeshHit targetHit,
            navMeshSampleRadius,
            NavMesh.AllAreas);

        if (useNavMesh && hasSource && hasTarget)
        {
            NavMeshPath path = new();
            if (NavMesh.CalculatePath(
                    sourceHit.position,
                    targetHit.position,
                    NavMesh.AllAreas,
                    path) &&
                path.status == NavMeshPathStatus.PathComplete &&
                path.corners.Length >= 2)
            {
                routePoints.AddRange(path.corners);
                return;
            }
        }

        // A direct route must stay on the player's current floor. Using the
        // elevated destination marker here can place every arrow above head level.
        float fallbackY = !useNavMesh && hasSource
            ? sourceHit.position.y
            : hasTarget
                ? targetHit.position.y
                : target.y;
        routePoints.Add(new Vector3(source.x, fallbackY, source.z));
        routePoints.Add(new Vector3(target.x, fallbackY, target.z));
    }

    private float GetRouteLength()
    {
        float length = 0f;
        for (int i = 1; i < routePoints.Count; i++)
            length += Vector3.Distance(routePoints[i - 1], routePoints[i]);
        return length;
    }

    private void SampleRoute(
        float distance,
        out Vector3 position,
        out Vector3 direction)
    {
        float traversed = 0f;
        for (int i = 1; i < routePoints.Count; i++)
        {
            Vector3 from = routePoints[i - 1];
            Vector3 to = routePoints[i];
            float segmentLength = Vector3.Distance(from, to);
            if (traversed + segmentLength >= distance)
            {
                float t = segmentLength > 0.001f
                    ? (distance - traversed) / segmentLength
                    : 0f;
                position = Vector3.Lerp(from, to, t);
                direction = Vector3.ProjectOnPlane(to - from, Vector3.up).normalized;
                if (direction.sqrMagnitude < 0.01f)
                    direction = Vector3.forward;
                return;
            }

            traversed += segmentLength;
        }

        position = routePoints[^1];
        direction = Vector3.ProjectOnPlane(
            routePoints[^1] - routePoints[^2],
            Vector3.up).normalized;
        if (direction.sqrMagnitude < 0.01f)
            direction = Vector3.forward;
    }

    private void EnsurePoolSize(int requiredCount)
    {
        while (arrowPool.Count < requiredCount)
        {
            GameObject arrow = Instantiate(arrowTemplate, transform);
            arrow.name = $"Dynamic Direction Path Arrow ({arrowPool.Count})";
            arrowPool.Add(arrow);
        }
    }

    private void SetVisibleArrowCount(int visibleCount)
    {
        for (int i = 0; i < arrowPool.Count; i++)
            arrowPool[i].SetActive(i < visibleCount);
    }
}
