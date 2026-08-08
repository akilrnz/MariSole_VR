using UnityEngine;

public class TracePoint : MonoBehaviour
{
    private bool traced;
    private bool canBeTraced;

    private PatternCompletionManager manager;
    private AudioSource audioSource;

    private void Awake()
    {
        manager = GetComponentInParent<PatternCompletionManager>();
        audioSource = GetComponent<AudioSource>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (traced || !canBeTraced)
            return;

        if (!other.CompareTag("ChalkTip"))
            return;

        if (manager == null || !manager.TryCompletePoint(this))
            return;

        traced = true;
        canBeTraced = false;

        if (audioSource != null)
        {
            AudioSource.PlayClipAtPoint(
                audioSource.clip,
                transform.position
            );
        }

        gameObject.SetActive(false);
    }

    public void ResetPoint(bool canTraceImmediately)
    {
        traced = false;
        canBeTraced = canTraceImmediately;
        gameObject.SetActive(true);
    }

    public void UnlockForTracing()
    {
        if (!traced)
        {
            canBeTraced = true;
        }
    }

    public void LockForTracing()
    {
        canBeTraced = false;
    }
}
