using UnityEngine;

public class NailBehavior : MonoBehaviour
{
    [Header("Nail Settings")]
    public float sinkDistance = 0.005f;
    public int hitsRequired = 3;

    private int currentHits = 0;

    private void OnCollisionEnter(Collision collision)
    {
        if (!collision.gameObject.CompareTag("HammerHead"))
            return;

        if (currentHits >= hitsRequired)
            return;

        transform.position += Vector3.down * sinkDistance;

        currentHits++;

        Debug.Log($"Nail Hit! {currentHits}/{hitsRequired}");

        if (currentHits >= hitsRequired)
        {
            Debug.Log("Nail Fully Inserted!");

            Rigidbody rb = GetComponent<Rigidbody>();

            if (rb != null)
            {
                rb.isKinematic = true;
            }
        }
    }
}