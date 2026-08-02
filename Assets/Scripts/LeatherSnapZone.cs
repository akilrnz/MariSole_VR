using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class LeatherSnapZone : MonoBehaviour
{
    public Transform snapPoint;
    public GameObject greenGuide;

    private void OnTriggerStay(Collider other)
    {
        if (!other.CompareTag("Leather"))
            return;

        LeatherRespawn respawn = other.GetComponent<LeatherRespawn>();

        if (respawn == null)
            return;

        // Huwag magsnap habang hawak pa
        if (respawn.IsHeld())
            return;

        // Huwag ulitin kapag naka-place na
        if (respawn.isPlaced)
            return;

        Rigidbody rb = other.GetComponent<Rigidbody>();

        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;

            rb.isKinematic = true;
            rb.useGravity = false;
        }

        other.transform.SetPositionAndRotation(
            snapPoint.position,
            snapPoint.rotation
        );

        respawn.isPlaced = true;

        XRGrabInteractable grab = other.GetComponent<XRGrabInteractable>();

        if (grab != null)
        {
            grab.enabled = false;
        }

        if (greenGuide != null)
        {
            greenGuide.SetActive(false);
        }

        Debug.Log("Leather Snapped!");
    }
}