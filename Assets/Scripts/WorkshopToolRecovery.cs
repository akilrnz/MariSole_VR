using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Restores a dropped workshop tool to its original scene pose when it falls
/// away from its work surface. The component never enables a tool at startup;
/// it only restores interaction after that tool has actually been released.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public sealed class WorkshopToolRecovery : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float recoveryDelay = 1.5f;
    [SerializeField] private Transform validSurface;
    [SerializeField, Min(0.1f)] private float surfaceCheckDistance = 2f;
    [SerializeField, Min(0.1f)] private float maximumHorizontalDistance = 1.5f;
    [SerializeField, Min(0.1f)] private float maximumFallDistance = 0.35f;

    private readonly List<Collider> colliders = new();
    private readonly List<bool> initialColliderStates = new();
    private XRGrabInteractable grab;
    private Rigidbody body;
    private Transform spawnParent;
    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private bool spawnUseGravity;
    private bool spawnIsKinematic;
    private bool spawnDetectCollisions;
    private Coroutine recoveryRoutine;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        body = GetComponent<Rigidbody>();
        CaptureSpawnState();
    }

    private void Start()
    {
        if (validSurface == null)
            validSurface = FindSurfaceBelowSpawn();
    }

    private void OnEnable()
    {
        if (grab == null)
            grab = GetComponent<XRGrabInteractable>();

        grab.selectEntered.RemoveListener(OnGrabbed);
        grab.selectExited.RemoveListener(OnReleased);
        grab.selectEntered.AddListener(OnGrabbed);
        grab.selectExited.AddListener(OnReleased);
    }

    private void OnDisable()
    {
        if (grab != null)
        {
            grab.selectEntered.RemoveListener(OnGrabbed);
            grab.selectExited.RemoveListener(OnReleased);
        }

        CancelPendingRecovery();
    }

    public void Configure(
        Transform workSurface = null,
        float delay = 1.5f,
        float checkDistance = 2f)
    {
        if (workSurface != null)
            validSurface = workSurface;
        recoveryDelay = Mathf.Max(0.1f, delay);
        surfaceCheckDistance = Mathf.Max(0.1f, checkDistance);
    }

    private void CaptureSpawnState()
    {
        spawnParent = transform.parent;
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        spawnUseGravity = body.useGravity;
        spawnIsKinematic = body.isKinematic;
        spawnDetectCollisions = body.detectCollisions;

        colliders.Clear();
        initialColliderStates.Clear();
        foreach (Collider toolCollider in GetComponentsInChildren<Collider>(true))
        {
            colliders.Add(toolCollider);
            initialColliderStates.Add(toolCollider.enabled);
        }
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        CancelPendingRecovery();
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        CancelPendingRecovery();
        recoveryRoutine = StartCoroutine(RecoverIfInvalidDrop());
    }

    private IEnumerator RecoverIfInvalidDrop()
    {
        yield return new WaitForSeconds(recoveryDelay);
        recoveryRoutine = null;

        if (grab == null || grab.isSelected || IsValidDrop())
            yield break;

        RestoreAtSpawn();
    }

    private bool IsValidDrop()
    {
        Vector3 displacement = transform.position - spawnPosition;
        float horizontalDistance = new Vector2(displacement.x, displacement.z).magnitude;
        if (horizontalDistance > maximumHorizontalDistance ||
            transform.position.y < spawnPosition.y - maximumFallDistance)
        {
            return false;
        }

        if (validSurface == null)
            return true;

        Vector3 origin = transform.position + Vector3.up * 0.05f;
        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            Vector3.down,
            surfaceCheckDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;

            if (IsPartOfValidSurface(hit.transform))
                return true;
        }

        return false;
    }

    private Transform FindSurfaceBelowSpawn()
    {
        Vector3 origin = spawnPosition + Vector3.up * 0.05f;
        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            Vector3.down,
            surfaceCheckDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;

            return hit.transform;
        }

        return null;
    }

    private bool IsPartOfValidSurface(Transform candidate)
    {
        return candidate == validSurface ||
               candidate.IsChildOf(validSurface) ||
               validSurface.IsChildOf(candidate);
    }

    private void RestoreAtSpawn()
    {
        bool restoreGrab = grab.enabled;
        grab.enabled = false;

        body.detectCollisions = false;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.isKinematic = true;
        body.useGravity = false;

        transform.SetParent(spawnParent, true);
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        Physics.SyncTransforms();

        for (int i = 0; i < colliders.Count; i++)
        {
            if (colliders[i] != null)
                colliders[i].enabled = initialColliderStates[i];
        }

        body.detectCollisions = spawnDetectCollisions;
        body.isKinematic = spawnIsKinematic;
        body.useGravity = spawnUseGravity;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.Sleep();
        }

        grab.enabled = restoreGrab;
        Debug.Log($"{name} recovered at its workshop spawn point.", this);
    }

    private void CancelPendingRecovery()
    {
        if (recoveryRoutine == null)
            return;

        StopCoroutine(recoveryRoutine);
        recoveryRoutine = null;
    }
}
