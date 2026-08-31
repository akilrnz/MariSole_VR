using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class LeatherRespawn : MonoBehaviour
{
    public event Action LeatherGrabbed;
    public event Action LeatherPlaced;

    public Transform respawnPoint;
    public float respawnDelay = 5f;

    private LeatherSwitcher switcher;
    private LeatherSnapZone snapZone;
    private XRGrabInteractable grabInteractable;
    private Rigidbody rigidBody;

    private bool isHeld;
    private bool hasBeenGrabbed;
    private bool waitingForRespawn;
    private bool isConfirmed;
    private float dropTime;
    private bool interactionAllowed = true;

    [SerializeField] private bool isPlaced;

    public bool IsHeld => isHeld;
    public bool IsPlaced => isPlaced;
    public bool IsConfirmed => isConfirmed;

    private void Start()
    {
        switcher = GetComponent<LeatherSwitcher>();
        grabInteractable = GetComponent<XRGrabInteractable>();
        rigidBody = GetComponent<Rigidbody>();
        snapZone = FindFirstObjectByType<LeatherSnapZone>();

        grabInteractable.selectEntered.AddListener(OnGrab);
        grabInteractable.selectExited.AddListener(OnRelease);

        ResetToMaterialTable(true);
    }

    private void Update()
    {
        if (!waitingForRespawn || isHeld || isPlaced || isConfirmed)
            return;

        if (Time.time - dropTime >= respawnDelay)
            ResetToMaterialTable(true);
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        if (isPlaced || isConfirmed)
            return;

        isHeld = true;
        hasBeenGrabbed = true;
        waitingForRespawn = false;

        switcher?.SetHanging();
        snapZone?.SetGuideVisible(true);
        LeatherGrabbed?.Invoke();
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        isHeld = false;

        if (isPlaced || isConfirmed)
            return;

        dropTime = Time.time;
        waitingForRespawn = true;
        SetDroppedPhysics();
    }

    public bool TrySnapTo(Transform snapPoint)
    {
        if (snapPoint == null || !hasBeenGrabbed || isHeld || isPlaced || isConfirmed)
            return false;

        waitingForRespawn = false;
        isPlaced = true;

        SetRestingPhysics();
        transform.SetPositionAndRotation(snapPoint.position, snapPoint.rotation);
        switcher?.SetStatic();
        snapZone?.SetGuideVisible(false);
        grabInteractable.enabled = false;

        Debug.Log("Leather Snapped!");
        LeatherPlaced?.Invoke();
        return true;
    }

    public bool MarkConfirmed()
    {
        if (!isPlaced)
            return false;

        isConfirmed = true;
        waitingForRespawn = false;
        grabInteractable.enabled = false;
        SetRestingPhysics();
        snapZone?.SetGuideVisible(false);
        return true;
    }

    public void Respawn()
    {
        if (isHeld || isPlaced || isConfirmed)
            return;

        ResetToMaterialTable(true);
    }

    public void SetInteractionEnabled(bool isEnabled)
    {
        interactionAllowed = isEnabled;

        if (grabInteractable != null && !isPlaced && !isConfirmed)
            grabInteractable.enabled = isEnabled;
    }

    public void HideExcessAfterCutting()
    {
        waitingForRespawn = false;
        isHeld = false;
        interactionAllowed = false;
        grabInteractable.enabled = false;
        SetRestingPhysics();
        switcher?.HideAll();
        snapZone?.SetGuideVisible(false);
    }

    private void ResetToMaterialTable(bool moveToRespawnPoint)
    {
        waitingForRespawn = false;
        isHeld = false;
        hasBeenGrabbed = false;
        isPlaced = false;
        isConfirmed = false;

        SetRestingPhysics();

        if (moveToRespawnPoint && respawnPoint != null)
        {
            transform.SetPositionAndRotation(
                respawnPoint.position,
                respawnPoint.rotation
            );
        }

        switcher?.SetStatic();
        snapZone?.SetGuideVisible(false);
        grabInteractable.enabled = interactionAllowed;
    }

    private void SetRestingPhysics()
    {
        rigidBody.linearVelocity = Vector3.zero;
        rigidBody.angularVelocity = Vector3.zero;
        rigidBody.useGravity = false;
        rigidBody.isKinematic = true;
    }

    private void SetDroppedPhysics()
    {
        rigidBody.isKinematic = false;
        rigidBody.useGravity = true;
    }

    private void OnDestroy()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.RemoveListener(OnGrab);
        grabInteractable.selectExited.RemoveListener(OnRelease);
    }
}
