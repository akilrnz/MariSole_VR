using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class LeatherRespawn : MonoBehaviour
{
    public Transform respawnPoint;
    public float respawnDelay = 5f;

    private XRGrabInteractable grabInteractable;

    private bool isHeld = false;
    public bool isPlaced = false;

    private float dropTime;

    void Start()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();

        if (grabInteractable != null)
        {
            grabInteractable.selectEntered.AddListener(OnGrab);
            grabInteractable.selectExited.AddListener(OnRelease);
        }
    }

    void Update()
    {
        if (!isHeld && !isPlaced)
        {
            if (Time.time - dropTime >= respawnDelay)
            {
                Respawn();
            }
        }
    }

    public bool IsHeld()
    {
        return isHeld;
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        isHeld = true;
    }

    void OnRelease(SelectExitEventArgs args)
    {
        isHeld = false;
        dropTime = Time.time;
    }

    public void Respawn()
{
    transform.position = respawnPoint.position;
    transform.rotation = respawnPoint.rotation;

    Rigidbody rb = GetComponent<Rigidbody>();

    if (rb != null)
    {
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        rb.isKinematic = false;
        rb.useGravity = true;
    }

    XRGrabInteractable grab = GetComponent<XRGrabInteractable>();

    if (grab != null)
    {
        grab.enabled = true;
    }

    isHeld = false;
    isPlaced = false;

    Debug.Log("Leather Respawned");
}

    private void OnDestroy()
    {
        if (grabInteractable != null)
        {
            grabInteractable.selectEntered.RemoveListener(OnGrab);
            grabInteractable.selectExited.RemoveListener(OnRelease);
        }
    }
}