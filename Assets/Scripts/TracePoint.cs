using UnityEngine;

public class TracePoint : MonoBehaviour
{
    private bool traced = false;

    private PatternCompletionManager manager;

    private void Start()
    {
        manager = GetComponentInParent<PatternCompletionManager>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (traced)
            return;

        if (!other.CompareTag("ChalkTip"))
            return;

        traced = true;

        manager?.PointCompleted();

        gameObject.SetActive(false);
    }
}