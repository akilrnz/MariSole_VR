using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Reports player arrival at an information stand to the central tour system.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class HistoryNarrationTrigger : MonoBehaviour
{
    [SerializeField] private HistoryTourSystem tourSystem;
    [SerializeField] private HistoryTourStop tourStop;

    private Collider triggerCollider;

    public void Configure(
        HistoryTourSystem system,
        HistoryTourStop stop)
    {
        tourSystem = system;
        tourStop = stop;
        ConfigureCollider();
    }

    private void Awake()
    {
        tourSystem ??= FindFirstObjectByType<HistoryTourSystem>();
        tourStop ??= GetComponentInParent<HistoryTourStop>();
        ConfigureCollider();
    }

    private void Reset() => ConfigureCollider();

    private void OnValidate() => ConfigureCollider();

    private void ConfigureCollider()
    {
        triggerCollider ??= GetComponent<Collider>();
        if (triggerCollider != null)
            triggerCollider.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsPlayer(other) || tourSystem == null)
            return;

        if (tourStop != null)
            tourSystem.ReachStop(tourStop);
    }

    private static bool IsPlayer(Collider other)
    {
        return other.GetComponentInParent<XROrigin>() != null ||
               other.GetComponentInParent<CharacterController>() != null ||
               other.GetComponentInParent<Camera>() != null ||
               other.CompareTag("Player");
    }
}
