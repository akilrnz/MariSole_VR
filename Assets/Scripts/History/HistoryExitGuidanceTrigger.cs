using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Hides the optional post-tour simulation entrance marker after the player
/// reaches the marked stair area.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class HistoryExitGuidanceTrigger : MonoBehaviour
{
    [SerializeField] private GameObject guidanceToHide;

    public void Configure(GameObject guidance) => guidanceToHide = guidance;

    private void Reset()
    {
        Collider trigger = GetComponent<Collider>();
        if (trigger != null)
            trigger.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsPlayer(other))
            return;

        if (guidanceToHide != null)
            guidanceToHide.SetActive(false);
    }

    private static bool IsPlayer(Collider other) =>
        other.GetComponentInParent<XROrigin>() != null ||
        other.GetComponentInParent<Camera>() != null ||
        other.CompareTag("Player");
}
