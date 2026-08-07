using UnityEngine;

public class TracePoint : MonoBehaviour
{
    private bool traced = false;

    private PatternCompletionManager manager;
    private AudioSource audioSource;

    private void Start()
    {
        manager = GetComponentInParent<PatternCompletionManager>();
        audioSource = GetComponent<AudioSource>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (traced)
            return;

        if (!other.CompareTag("ChalkTip"))
            return;

        traced = true;

        if (audioSource != null)
        {
            AudioSource.PlayClipAtPoint(
                audioSource.clip,
                transform.position
            );
        }

        manager?.PointCompleted();

        gameObject.SetActive(false);
    }
}