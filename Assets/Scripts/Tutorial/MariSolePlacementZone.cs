using UnityEngine;

[DisallowMultipleComponent]
public sealed class MariSolePlacementZone : MonoBehaviour
{
    [SerializeField] private Transform target;
    public bool ContainsTarget { get; private set; }
    public void Configure(Transform targetObject) => target = targetObject;
    private void OnTriggerStay(Collider other)
    {
        if (target != null && (other.transform == target || other.transform.IsChildOf(target)))
            ContainsTarget = true;
    }
    private void OnTriggerExit(Collider other)
    {
        if (target != null && (other.transform == target || other.transform.IsChildOf(target)))
            ContainsTarget = false;
    }
}
