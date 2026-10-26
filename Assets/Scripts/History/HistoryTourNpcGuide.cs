using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Moves the History Module guide smoothly between the ordered tour stops and
/// adds a continuous, gentle hovering motion without requiring an Animator.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryTourNpcGuide : MonoBehaviour
{
    [Header("Travel")]
    [SerializeField, Min(0.05f)] private float moveSpeed = 1.35f;
    [SerializeField, Min(0f)] private float turnSpeed = 7f;
    [SerializeField, Min(0.001f)] private float arrivalDistance = 0.025f;
    [SerializeField] private float destinationVerticalOffset;
    [SerializeField] private bool faceTravelDirection = true;
    [SerializeField] private float modelYawOffset;

    [Header("Free Exploration Follow")]
    [SerializeField, Min(0.5f)] private float followDistance = 1.35f;
    [SerializeField, Min(0.05f)] private float followPositionTolerance = 0.2f;
    [SerializeField, Min(0.02f)] private float followDirectionUpdateDistance = 0.12f;

    [Header("Floating Animation")]
    [SerializeField, Min(0f)] private float bobHeight = 0.1f;
    [SerializeField, Min(0f)] private float bobCyclesPerSecond = 0.65f;
    [SerializeField] private float bobPhaseOffset;

    private Vector3 welcomePosition;
    private Quaternion welcomeRotation;
    private Vector3 basePosition;
    private Vector3 targetPosition;
    private Transform conversationTarget;
    private Transform followTarget;
    private float followVerticalOffset;
    private Vector3 followDirection;
    private Vector3 followDirectionAnchorPosition;
    private readonly List<Vector3> route = new();
    private readonly List<Vector3> routeScratch = new();
    private int routeIndex;
    private float bobPhase;
    private bool initialized;
    private bool travelling;

    public bool IsTravelling => travelling;
    public bool IsFollowing => followTarget != null;

    private void Awake() => InitializeIfNeeded();

    private void OnEnable()
    {
        InitializeIfNeeded();
        ApplyFloatingPosition();
    }

    private void Update()
    {
        InitializeIfNeeded();

        if (followTarget != null)
            UpdateFollowDestination();

        if (travelling)
        {
            Vector3 toTarget = targetPosition - basePosition;
            float remainingDistance = toTarget.magnitude;
            if (remainingDistance <= arrivalDistance)
            {
                basePosition = targetPosition;
                travelling = AdvanceToNextRoutePoint();
            }
            else
            {
                Vector3 travelDirection = toTarget / remainingDistance;
                basePosition = Vector3.MoveTowards(
                    basePosition,
                    targetPosition,
                    moveSpeed * Time.deltaTime);

                if (faceTravelDirection)
                    RotateTowards(travelDirection);
            }
        }
        else if (conversationTarget != null)
        {
            RotateTowards(conversationTarget.position - basePosition);
        }

        bobPhase += Time.deltaTime * bobCyclesPerSecond * Mathf.PI * 2f;
        ApplyFloatingPosition();
    }

    public void MoveToStop(HistoryTourStop stop)
    {
        if (stop == null)
            return;

        Transform destination = stop.NpcDestination;
        MoveTo(destination != null ? destination.position : stop.transform.position);
    }

    public void MoveTo(Vector3 destination)
    {
        InitializeIfNeeded();
        followTarget = null;
        conversationTarget = null;
        route.Clear();
        routeIndex = 0;
        targetPosition = destination + Vector3.up * destinationVerticalOffset;
        travelling = Vector3.Distance(basePosition, targetPosition) > arrivalDistance;
        if (!travelling)
            basePosition = targetPosition;
    }

    public void ResetToWelcome()
    {
        InitializeIfNeeded();
        travelling = false;
        followTarget = null;
        conversationTarget = null;
        route.Clear();
        basePosition = welcomePosition;
        transform.SetPositionAndRotation(welcomePosition, welcomeRotation);
        bobPhase = bobPhaseOffset;
        ApplyFloatingPosition();
    }

    public void FaceTarget(Transform target)
    {
        InitializeIfNeeded();
        conversationTarget = target;
        if (!travelling && conversationTarget != null)
            RotateTowards(conversationTarget.position - basePosition);
    }

    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }

    public void StopAtCurrentPosition()
    {
        InitializeIfNeeded();
        travelling = false;
        followTarget = null;
        route.Clear();
        basePosition = transform.position - Vector3.up * CurrentBobOffset;
    }

    public void MoveAlongPath(DynamicDirectionPath path, Transform destination)
    {
        followTarget = null;
        Vector3 destinationPosition = destination != null
            ? destination.position
            : path != null && path.Destination != null
                ? path.Destination.position
                : basePosition;

        if (path != null && path.TryBuildWorldRoute(basePosition, routeScratch))
            FollowRoute(routeScratch, destinationPosition);
        else
            MoveTo(destinationPosition);
    }

    public void StartFollowing(Transform target)
    {
        InitializeIfNeeded();
        followTarget = target;
        conversationTarget = target;
        route.Clear();
        routeIndex = 0;
        travelling = false;
        if (followTarget != null)
        {
            followVerticalOffset = basePosition.y - followTarget.position.y;
            followDirectionAnchorPosition = followTarget.position;
            followDirection = Vector3.ProjectOnPlane(
                followTarget.position - basePosition,
                Vector3.up).normalized;
            if (followDirection.sqrMagnitude < 0.01f)
                followDirection = Vector3.ProjectOnPlane(followTarget.forward, Vector3.up).normalized;
            if (followDirection.sqrMagnitude < 0.01f)
                followDirection = Vector3.forward;
        }
    }

    public void StopFollowing()
    {
        followTarget = null;
        conversationTarget = null;
        travelling = false;
        route.Clear();
    }

    private void FollowRoute(List<Vector3> sourceRoute, Vector3 destination)
    {
        InitializeIfNeeded();
        followTarget = null;
        conversationTarget = null;
        route.Clear();
        routeIndex = 0;

        Vector3 finalDestination = destination + Vector3.up * destinationVerticalOffset;
        float heightOffset = sourceRoute.Count > 0
            ? finalDestination.y - sourceRoute[^1].y
            : 0f;
        foreach (Vector3 point in sourceRoute)
            route.Add(point + Vector3.up * heightOffset);

        if (route.Count == 0 || Vector3.Distance(route[^1], finalDestination) > arrivalDistance)
            route.Add(finalDestination);
        else
            route[^1] = finalDestination;

        while (routeIndex < route.Count &&
               Vector3.Distance(basePosition, route[routeIndex]) <= arrivalDistance)
        {
            routeIndex++;
        }

        travelling = routeIndex < route.Count;
        targetPosition = travelling ? route[routeIndex] : finalDestination;
        if (!travelling)
            basePosition = finalDestination;
    }

    private bool AdvanceToNextRoutePoint()
    {
        routeIndex++;
        if (routeIndex >= route.Count)
        {
            route.Clear();
            return false;
        }

        targetPosition = route[routeIndex];
        return true;
    }

    private void UpdateFollowDestination()
    {
        Vector3 movement = Vector3.ProjectOnPlane(
            followTarget.position - followDirectionAnchorPosition,
            Vector3.up);
        if (movement.sqrMagnitude >= followDirectionUpdateDistance * followDirectionUpdateDistance)
        {
            followDirection = movement.normalized;
            followDirectionAnchorPosition = followTarget.position;
        }

        Vector3 desiredPosition = followTarget.position - followDirection * followDistance;
        desiredPosition.y = followTarget.position.y + followVerticalOffset;
        targetPosition = desiredPosition;

        float distance = Vector3.Distance(basePosition, targetPosition);
        travelling = distance > followPositionTolerance;
        if (!travelling)
            conversationTarget = followTarget;
    }

    private void InitializeIfNeeded()
    {
        if (initialized)
            return;

        initialized = true;
        welcomePosition = transform.position;
        welcomeRotation = transform.rotation;
        basePosition = welcomePosition;
        targetPosition = basePosition;
        bobPhase = bobPhaseOffset;
    }

    private void RotateTowards(Vector3 direction)
    {
        Vector3 horizontalDirection = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (horizontalDirection.sqrMagnitude < 0.0001f)
            return;

        Quaternion desiredRotation =
            Quaternion.LookRotation(horizontalDirection.normalized, Vector3.up) *
            Quaternion.Euler(0f, modelYawOffset, 0f);
        float blend = turnSpeed <= 0f
            ? 1f
            : 1f - Mathf.Exp(-turnSpeed * Time.deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, desiredRotation, blend);
    }

    private float CurrentBobOffset =>
        bobHeight <= 0f ? 0f : Mathf.Sin(bobPhase) * bobHeight;

    private void ApplyFloatingPosition() =>
        transform.position = basePosition + Vector3.up * CurrentBobOffset;
}
