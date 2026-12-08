using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public sealed class HistoryMarisoleNpcController : MonoBehaviour
{
    [SerializeField] private float comfortableSpeed = 1.2f;
    [SerializeField] private float arrivalDistance = 0.35f;
    [SerializeField] private float faceTurnSpeed = 8f;    [SerializeField] private float headLevelBaseOffset = 0.85f;


    private NavMeshAgent agent;
    private HistoryMarisoleExpressionController expressions;
    private Transform faceTarget;

    public bool IsMoving => agent != null && agent.hasPath && !agent.isStopped;
    public bool HasArrived =>
        agent == null || !agent.hasPath ||
        agent.remainingDistance <= Mathf.Max(arrivalDistance, agent.stoppingDistance);

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        expressions = GetComponent<HistoryMarisoleExpressionController>();

        agent.speed = comfortableSpeed;
        agent.stoppingDistance = arrivalDistance;
        agent.baseOffset = headLevelBaseOffset;
        agent.autoBraking = true;
        agent.updateRotation = true;
        agent.updateUpAxis = true;

        if (!agent.isOnNavMesh &&
            NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            agent.Warp(hit.position);
        }
    }

    private void Update()
    {
        if (faceTarget == null || IsMoving)
            return;

        Vector3 direction = faceTarget.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRotation,
            1f - Mathf.Exp(-faceTurnSpeed * Time.deltaTime));
    }

    public void MoveTo(Vector3 destination)
    {
        faceTarget = null;
        expressions?.SetSpeaking(false);

        if (agent == null || !agent.isOnNavMesh)
            return;

        agent.isStopped = false;
        agent.SetDestination(destination);
    }

    public void StopMoving()
    {
        if (agent == null)
            return;

        agent.isStopped = true;
        agent.ResetPath();
    }

    public void StopAndFace(Transform target)
    {
        StopMoving();
        FaceTarget(target);
    }

    public void FaceTarget(Transform target)
    {
        faceTarget = target;
    }

    public void SetSpeaking(bool speaking)
    {
        expressions?.SetSpeaking(speaking);
    }

    public void SetEmotion(HistoryMarisoleEmotion emotion)
    {
        expressions?.SetEmotion(emotion);
    }

    public void SetComfortableSpeed(float speed)
    {
        comfortableSpeed = Mathf.Max(0.05f, speed);
        if (agent != null)
            agent.speed = comfortableSpeed;
    }
}

public enum HistoryMarisoleEmotion
{
    Neutral,
    Happy,
    Worried,
    Amazed,
    Thankful
}
