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
    [SerializeField] private List<Transform> additionalValidSurfaces = new();
    [SerializeField] private List<Transform> preferredHomeSurfaces = new();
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
    private bool parkAtSpawn;
    private bool rememberValidDropAsSpawn;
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
        float checkDistance = 2f,
        bool keepStableAtSpawn = false,
        bool rememberValidDrop = false)
    {
        if (workSurface != null)
            validSurface = workSurface;
        recoveryDelay = Mathf.Max(0.1f, delay);
        surfaceCheckDistance = Mathf.Max(0.1f, checkDistance);
        parkAtSpawn = keepStableAtSpawn;
        rememberValidDropAsSpawn = rememberValidDrop;
        if (parkAtSpawn)
            ParkAtCurrentPose();
    }

    public void AddValidSurface(Transform surface)
    {
        if (surface != null && surface != validSurface &&
            !additionalValidSurfaces.Contains(surface))
        {
            additionalValidSurfaces.Add(surface);
        }
    }

    /// <summary>
    /// Marks a workstation where a valid drop may become the tool's new home.
    /// Ordinary valid surfaces such as PatternTray never become respawn homes.
    /// </summary>
    public void AddHomeSurface(Transform surface)
    {
        AddValidSurface(surface);
        if (surface != null && !preferredHomeSurfaces.Contains(surface))
            preferredHomeSurfaces.Add(surface);
    }

    /// <summary>
    /// Permanently hands this instance over to a workflow that has locked it
    /// into an authored pose. Any pending delayed respawn is cancelled, while
    /// replacement tools left at the original spawn remain recoverable.
    /// </summary>
    public void CommitToWorkflowPose()
    {
        CancelPendingRecovery();
        enabled = false;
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
        if (parkAtSpawn && body != null)
        {
            body.isKinematic = spawnIsKinematic;
            body.useGravity = spawnUseGravity;
            body.detectCollisions = true;
        }
        CancelPendingRecovery();
        recoveryRoutine = StartCoroutine(RecoverIfInvalidDrop());
    }

    private IEnumerator RecoverIfInvalidDrop()
    {
        yield return new WaitForSeconds(recoveryDelay);
        recoveryRoutine = null;

        if (grab == null || grab.isSelected)
            yield break;

        if (IsValidDrop())
        {
            if (rememberValidDropAsSpawn && IsOnPreferredHomeSurface())
                RememberCurrentPoseAsSpawn();
            if (parkAtSpawn)
                ParkAtCurrentPose();
            yield break;
        }

        RestoreAtSpawn();
    }

    private bool IsOnPreferredHomeSurface()
    {
        // Preserve the original behavior for tools that do not distinguish
        // between valid resting surfaces and workstation homes.
        if (preferredHomeSurfaces.Count == 0)
            return true;

        foreach (Transform surface in preferredHomeSurfaces)
        {
            if (surface != null && IsInsideSurfaceFootprint(surface))
                return true;
        }

        Vector3 origin = transform.position + Vector3.up * 0.05f;
        foreach (RaycastHit hit in Physics.RaycastAll(
                     origin,
                     Vector3.down,
                     surfaceCheckDistance,
                     Physics.DefaultRaycastLayers,
                     QueryTriggerInteraction.Ignore))
        {
            foreach (Transform surface in preferredHomeSurfaces)
                if (IsSameSurfaceHierarchy(hit.transform, surface))
                    return true;
        }
        return false;
    }

    private void RememberCurrentPoseAsSpawn()
    {
        spawnParent = transform.parent;
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
    }

    private bool IsValidDrop()
    {
        bool hasConfiguredSurface = validSurface != null;
        foreach (Transform surface in additionalValidSurfaces)
        {
            if (surface != null)
            {
                hasConfiguredSurface = true;
                break;
            }
        }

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

        if (IsInsideConfiguredSurfaceFootprint())
            return true;

        if (hasConfiguredSurface)
            return false;

        Vector3 displacement = transform.position - spawnPosition;
        float horizontalDistance = new Vector2(displacement.x, displacement.z).magnitude;
        return horizontalDistance <= maximumHorizontalDistance &&
               transform.position.y >= spawnPosition.y - maximumFallDistance;
    }

    private bool IsInsideConfiguredSurfaceFootprint()
    {
        if (IsInsideSurfaceFootprint(validSurface))
            return true;

        foreach (Transform surface in additionalValidSurfaces)
        {
            if (IsInsideSurfaceFootprint(surface))
                return true;
        }
        return false;
    }

    private bool IsInsideSurfaceFootprint(Transform surface)
    {
        if (surface == null)
            return false;

        bool foundBounds = false;
        Bounds combined = default;
        foreach (Collider surfaceCollider in
                 surface.GetComponentsInChildren<Collider>(true))
        {
            if (surfaceCollider == null || !surfaceCollider.enabled ||
                surfaceCollider.transform == transform ||
                surfaceCollider.transform.IsChildOf(transform))
            {
                continue;
            }

            if (!foundBounds)
            {
                combined = surfaceCollider.bounds;
                foundBounds = true;
            }
            else
            {
                combined.Encapsulate(surfaceCollider.bounds);
            }
        }

        if (!foundBounds)
        {
            foreach (Renderer surfaceRenderer in
                     surface.GetComponentsInChildren<Renderer>(true))
            {
                if (surfaceRenderer == null)
                    continue;
                if (!foundBounds)
                {
                    combined = surfaceRenderer.bounds;
                    foundBounds = true;
                }
                else
                {
                    combined.Encapsulate(surfaceRenderer.bounds);
                }
            }
        }

        if (!foundBounds)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(
                transform.position - surface.position,
                Vector3.up);
            return horizontal.magnitude <= maximumHorizontalDistance &&
                   Mathf.Abs(transform.position.y - surface.position.y) <= 1f;
        }

        const float horizontalPadding = 0.25f;
        Vector3 point = transform.position;
        return point.x >= combined.min.x - horizontalPadding &&
               point.x <= combined.max.x + horizontalPadding &&
               point.z >= combined.min.z - horizontalPadding &&
               point.z <= combined.max.z + horizontalPadding &&
               point.y >= combined.min.y - 0.15f &&
               point.y <= combined.max.y + 0.75f;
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
        if (IsSameSurfaceHierarchy(candidate, validSurface))
            return true;

        foreach (Transform surface in additionalValidSurfaces)
        {
            if (IsSameSurfaceHierarchy(candidate, surface))
                return true;
        }
        return false;
    }

    private static bool IsSameSurfaceHierarchy(
        Transform candidate,
        Transform surface)
    {
        return candidate != null && surface != null &&
               (candidate == surface ||
                candidate.IsChildOf(surface) ||
                surface.IsChildOf(candidate));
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
        body.isKinematic = parkAtSpawn ? true : spawnIsKinematic;
        body.useGravity = parkAtSpawn ? false : spawnUseGravity;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.Sleep();
        }

        grab.enabled = restoreGrab;
        Debug.Log($"{name} recovered at its workshop spawn point.", this);
    }

    private void ParkAtCurrentPose()
    {
        if (body == null)
            return;

        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.isKinematic = true;
        body.useGravity = false;
        body.detectCollisions = true;
        body.Sleep();
    }

    private void CancelPendingRecovery()
    {
        if (recoveryRoutine == null)
            return;

        StopCoroutine(recoveryRoutine);
        recoveryRoutine = null;
    }
}
