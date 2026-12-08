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

    private bool guiding;
    private bool arrived;
    private Transform playerChevron;
    private Vector3[] pathPoints;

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
        welcomeHost?.BeginPortraitTravel();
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

        if (welcomeHost != null && welcomeHost.isActiveAndEnabled &&
            !welcomeHost.IsReadyToWelcomePlayerAtPortraits())
            return;

        guiding = false;
        arrived = true;
        arrows.SetActive(false);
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
        // Route markers sit below eye height. Compare in 3D to distinguish
        // the two floors at the simulation stairs.
        Vector3 probe = head - Vector3.up * 0.95f;
        int segment = 0;
        Vector3 point = pathPoints[0];
        float closestDistance = float.PositiveInfinity;
        for (int i = 0; i < pathPoints.Length - 1; i++)
        {
            Vector3 start = pathPoints[i];
            Vector3 delta = pathPoints[i + 1] - start;
            float fraction = Mathf.Clamp01(Vector3.Dot(probe - start, delta) /
                                           Mathf.Max(0.001f, delta.sqrMagnitude));
            Vector3 candidate = start + delta * fraction;
            float distance = (candidate - probe).sqrMagnitude;
            if (distance >= closestDistance)
                continue;

            closestDistance = distance;
            point = candidate;
            segment = i;
        }

        float lookAhead = 1.45f;
        for (int i = segment + 1; i < pathPoints.Length; i++)
        {
            Vector3 next = pathPoints[i];
            float distance = Vector3.Distance(point, next);
            point = Vector3.MoveTowards(point, next, lookAhead);
            if (distance >= lookAhead)
                break;
            lookAhead -= distance;
        }

        Vector3 direction = point - head;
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
    }

    private void OnDisable()
    {
        guiding = false;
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
