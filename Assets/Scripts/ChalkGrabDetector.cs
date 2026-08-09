using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ChalkGrabDetector : MonoBehaviour
{
    public GameObject tracePointsParent;

    [Header("Workflow")]
    [SerializeField] private LeatherWorkflow leatherWorkflow;

    [Header("Dropped Chalk Respawn")]
    [SerializeField, Min(0.1f)] private float respawnDelay = 1.5f;
    [SerializeField] private Transform tracingTable;
    [SerializeField, Min(0.1f)] private float tableCheckDistance = 2f;

    private XRGrabInteractable grab;
    private Rigidbody rigidBody;
    private Transform spawnParent;
    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private Coroutine respawnRoutine;
    private bool started;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        rigidBody = GetComponent<Rigidbody>();
        leatherWorkflow ??= FindFirstObjectByType<LeatherWorkflow>(
            FindObjectsInactive.Include
        );
        tracingTable ??= GameObject.Find("Tracing Table")?.transform;

        spawnParent = transform.parent;
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;

        if (tracePointsParent != null &&
            FindFirstObjectByType<PatternManager>(FindObjectsInactive.Include) == null)
            tracePointsParent.SetActive(false);
    }

    private void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrab);
        grab.selectExited.AddListener(OnRelease);
    }

    private void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrab);
        grab.selectExited.RemoveListener(OnRelease);

        if (respawnRoutine != null)
        {
            StopCoroutine(respawnRoutine);
            respawnRoutine = null;
        }
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        if (respawnRoutine != null)
        {
            StopCoroutine(respawnRoutine);
            respawnRoutine = null;
        }

        if (started)
            return;

        if (leatherWorkflow == null || !leatherWorkflow.ConfirmLeather())
            return;

        started = true;

        if (tracePointsParent != null &&
            FindFirstObjectByType<PatternManager>(FindObjectsInactive.Include) == null)
            tracePointsParent.SetActive(true);

        Debug.Log("Tracing Started!");
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        if (respawnRoutine != null)
            StopCoroutine(respawnRoutine);

        respawnRoutine = StartCoroutine(RespawnIfOutsideTable());
    }

    private IEnumerator RespawnIfOutsideTable()
    {
        yield return new WaitForSeconds(respawnDelay);
        respawnRoutine = null;

        if (!grab.isSelected && !IsAboveTracingTable())
            RespawnAtStart();
    }

    private bool IsAboveTracingTable()
    {
        if (tracingTable == null)
            return false;

        Vector3 origin = transform.position + Vector3.up * 0.05f;
        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            Vector3.down,
            tableCheckDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == tracingTable || hit.transform.IsChildOf(tracingTable))
                return true;
        }

        return false;
    }

    private void RespawnAtStart()
    {
        transform.SetParent(spawnParent, true);

        if (rigidBody != null)
        {
            rigidBody.linearVelocity = Vector3.zero;
            rigidBody.angularVelocity = Vector3.zero;
            rigidBody.position = spawnPosition;
            rigidBody.rotation = spawnRotation;
            rigidBody.Sleep();
        }
        else
        {
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        }

        Debug.Log("Chalk respawned at its starting position.");
    }
}
