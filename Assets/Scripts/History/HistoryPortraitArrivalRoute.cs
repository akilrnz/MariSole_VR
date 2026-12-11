using System;
using System.Linq;
using UnityEngine;

/// <summary>Shows a route and advances the history flow when the player arrives.</summary>
[DisallowMultipleComponent]
public sealed class HistoryPortraitArrivalRoute : MonoBehaviour
{
    [SerializeField] private HistoryActivityFlowController activityFlow;
    [SerializeField] private Transform playerHead;
    [SerializeField] private GameObject arrows;
    [SerializeField] private GameObject playerChevronPrefab;
    [SerializeField] private Transform arrivalZone;
    [SerializeField] private Vector3 arrivalSize = new(2.2f, 3f, 1.8f);
    [SerializeField] private HistoryActivityId destinationActivity = HistoryActivityId.PortraitMatching;
    [SerializeField] private bool guidanceOnly;
    [SerializeField] private HistoryMarisoleWelcomeHost welcomeHost;
    [SerializeField] private Transform hostFlight;

    private bool guiding;
    private bool arrived;
    private Transform playerChevron;
    private Vector3[] pathPoints;
    private readonly RaycastHit[] routeHits = new RaycastHit[24];
    private Vector3 directionTarget;
    private float nextDirectionCheck;
    private int furthestSegment;
    private HistoryMarisoleWelcomeHost portalGuide;

    public void BeginPortalGuidance(HistoryMarisoleWelcomeHost host)
    {
        if (guiding || arrived)
            return;

        portalGuide = host;
        BeginGuidance();
    }

    public void PausePortalGuidance(bool resetProgress = false)
    {
        if (!guidanceOnly)
            return;

        guiding = false;
        arrived = false;
        portalGuide?.EndPortalGuidance();
        if (arrows != null)
            arrows.SetActive(false);
        if (resetProgress)
            furthestSegment = 0;
    }

    public void BeginGuidance()
    {
        if (guiding || arrived || !isActiveAndEnabled)
            return;

        if (activityFlow == null || playerHead == null || arrows == null || arrivalZone == null)
        {
            Debug.LogError("The history station route has missing scene references.", this);
            return;
        }

        PrepareGuidanceVisuals();
        guiding = true;
        arrows.SetActive(true);
        welcomeHost?.BeginStationTravel(hostFlight);
        UpdatePlayerChevron(true);
    }

    private void Update()
    {
        if (!guiding || !playerHead.gameObject.activeInHierarchy)
            return;

        Vector3 position = arrivalZone.InverseTransformPoint(playerHead.position);
        Vector3 halfSize = arrivalSize * 0.5f;
        if (Mathf.Abs(position.x) > halfSize.x ||
            Mathf.Abs(position.y) > halfSize.y ||
            Mathf.Abs(position.z) > halfSize.z)
        {
            UpdatePlayerChevron(false);
            return;
        }

        if (hostFlight != null && welcomeHost != null && welcomeHost.isActiveAndEnabled &&
            !welcomeHost.IsFacingAtStation())
            return;

        guiding = false;
        arrived = true;
        arrows.SetActive(false);
        portalGuide?.EndPortalGuidance();
        if (guidanceOnly)
            return;

        activityFlow.BeginActivity(destinationActivity);
    }

    private void PrepareGuidanceVisuals()
    {
        if (pathPoints != null)
            return;

        Transform pointer = arrows.transform.Find("Green Arrival Pointer");
        if (pointer != null)
        {
            FloatingArrowAnimation bob = pointer.GetComponent<FloatingArrowAnimation>() ??
                                         pointer.gameObject.AddComponent<FloatingArrowAnimation>();
            bob.Configure(0.13f, 1.65f);
        }

        Transform[] waypoints = arrows.transform.Cast<Transform>()
            .Where(child => child.name.StartsWith("Route Waypoint ", StringComparison.Ordinal))
            .OrderBy(child => child.name, StringComparer.Ordinal)
            .ToArray();
        if (waypoints.Length == 0 || playerChevronPrefab == null)
        {
            Debug.LogError("The history route is missing its waypoints or moving arrow prefab.", this);
            return;
        }

        pathPoints = new Vector3[waypoints.Length + 1];
        for (int i = 0; i < waypoints.Length; i++)
            pathPoints[i] = waypoints[i].position;
        Vector3 end = arrivalZone.position;
        end.y = pathPoints[waypoints.Length - 1].y;
        pathPoints[waypoints.Length] = end;

        playerChevron = Instantiate(playerChevronPrefab, arrows.transform).transform;
        playerChevron.name = "Player Route Chevron";
        playerChevron.localScale *= 0.83f;
    }

    private void UpdatePlayerChevron(bool snap)
    {
        if (playerChevron == null)
            return;

        Vector3 head = playerHead.position;
        if (snap || Time.unscaledTime >= nextDirectionCheck)
        {
            directionTarget = FindDirectionTarget(head);
            nextDirectionCheck = Time.unscaledTime + 0.12f;
        }

        Vector3 direction = directionTarget - head;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;
        direction.Normalize();

        Vector3 target = head + direction * 0.82f - Vector3.up * 0.60f;
        Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
        float blend = snap || (playerChevron.position - target).sqrMagnitude > 4f
            ? 1f
            : 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
        playerChevron.SetPositionAndRotation(
            Vector3.Lerp(playerChevron.position, target, blend),
            Quaternion.Slerp(playerChevron.rotation, rotation, blend));
        portalGuide?.FollowPortalCue(target + direction * 0.35f, direction);
    }

    private Vector3 FindDirectionTarget(Vector3 head)
    {
        bool grounded = TryFindFloor(head - Vector3.up * 0.45f, 1.9f, out float floor);
        Vector3 probe = head - Vector3.up * 0.95f;
        if (grounded)
            probe.y = floor + 0.39f;

        int closest = furthestSegment;
        float bestDistance = float.PositiveInfinity;
        for (int i = furthestSegment; i < pathPoints.Length - 1; i++)
        {
            Vector3 start = pathPoints[i];
            Vector3 delta = pathPoints[i + 1] - start;
            float along = Mathf.Clamp01(Vector3.Dot(probe - start, delta) /
                                       Mathf.Max(0.001f, delta.sqrMagnitude));
            float distance = (start + delta * along - probe).sqrMagnitude;
            if (distance >= bestDistance)
                continue;

            closest = i;
            bestDistance = distance;
        }

        if (bestDistance < 1.1f * 1.1f)
            furthestSegment = closest;

        int next = closest + 1;
        // Get back onto the route if the player approached well before its first corner.
        if (closest == 0 && (pathPoints[0] - probe).sqrMagnitude > 1.8f * 1.8f &&
            Vector3.Dot(probe - pathPoints[0], pathPoints[1] - pathPoints[0]) < 0f)
            next = 0;

        if (grounded)
        {
            for (int i = pathPoints.Length - 1; i >= next; i--)
                if (HasClearWalk(probe, floor, pathPoints[i]))
                    return pathPoints[i];
        }

        return pathPoints[next];
    }

    private bool HasClearWalk(Vector3 from, float floor, Vector3 target)
    {
        if (Mathf.Abs(target.y - 0.39f - floor) > 0.32f)
            return false; // Keep the stair and landing cues between floors.

        Vector3 delta = target - from;
        delta.y = 0f;
        float length = delta.magnitude;
        if (length < 0.36f || length > 9f)
            return false;

        Vector3 direction = delta / length;
        Vector3 start = new(from.x, floor + 0.80f, from.z);
        int hits = Physics.SphereCastNonAlloc(start, 0.18f, direction, routeHits, length,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (hits == routeHits.Length)
            return false;
        for (int i = 0; i < hits; i++)
            if (!routeHits[i].collider.transform.IsChildOf(playerHead.root))
                return false;

        int samples = Mathf.CeilToInt(length / 0.85f);
        for (int i = 1; i <= samples; i++)
        {
            Vector3 sample = Vector3.Lerp(start, start + delta, (float)i / samples);
            sample.y = floor + 0.38f;
            if (!TryFindFloor(sample, 0.74f, out float support) || Mathf.Abs(support - floor) > 0.29f)
                return false;
        }

        return true;
    }

    private bool TryFindFloor(Vector3 origin, float distance, out float floor)
    {
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, routeHits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float closest = float.PositiveInfinity;
        floor = 0f;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = routeHits[i];
            if (hit.distance >= closest || hit.normal.y < 0.65f ||
                hit.collider.transform.IsChildOf(playerHead.root))
                continue;

            closest = hit.distance;
            floor = hit.point.y;
        }

        return closest < float.PositiveInfinity;
    }

    private void OnDisable()
    {
        guiding = false;
        portalGuide?.EndPortalGuidance();
        if (arrows != null)
            arrows.SetActive(false);
    }

    private void OnDrawGizmosSelected()
    {
        if (arrivalZone == null)
            return;

        Gizmos.matrix = arrivalZone.localToWorldMatrix;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(Vector3.zero, arrivalSize);
        Gizmos.matrix = Matrix4x4.identity;
    }
}
