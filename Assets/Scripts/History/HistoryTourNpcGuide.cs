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

    [Header("Floating Animation")]
    [SerializeField, Min(0f)] private float bobHeight = 0.1f;
    [SerializeField, Min(0f)] private float bobCyclesPerSecond = 0.65f;
    [SerializeField] private float bobPhaseOffset;

    private Vector3 welcomePosition;
    private Quaternion welcomeRotation;
    private Vector3 basePosition;
    private Vector3 targetPosition;
    private Transform conversationTarget;
    private float bobPhase;
    private bool initialized;
    private bool travelling;

    public bool IsTravelling => travelling;

    private void Awake() => InitializeIfNeeded();

    private void OnEnable()
    {
        InitializeIfNeeded();
        ApplyFloatingPosition();
    }

    private void Update()
    {
        InitializeIfNeeded();

        if (travelling)
        {
            Vector3 toTarget = targetPosition - basePosition;
            float remainingDistance = toTarget.magnitude;
            if (remainingDistance <= arrivalDistance)
            {
                basePosition = targetPosition;
                travelling = false;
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
        conversationTarget = null;
        targetPosition = destination + Vector3.up * destinationVerticalOffset;
        travelling = Vector3.Distance(basePosition, targetPosition) > arrivalDistance;
        if (!travelling)
            basePosition = targetPosition;
    }

    public void ResetToWelcome()
    {
        InitializeIfNeeded();
        travelling = false;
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
        basePosition = transform.position - Vector3.up * CurrentBobOffset;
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
