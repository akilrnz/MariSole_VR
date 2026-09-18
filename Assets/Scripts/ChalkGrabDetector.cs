using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ChalkGrabDetector : MonoBehaviour
{
    public GameObject tracePointsParent;

    [Header("Workflow")]
    [SerializeField] private LeatherWorkflow leatherWorkflow;

    [Header("Dropped Chalk Respawn")]
    [SerializeField, Min(0.1f)] private float respawnDelay = 1.5f;
    [SerializeField] private Transform tracingTable;
    [SerializeField] private Transform materialTray;
    [SerializeField, Min(0.1f)] private float tableCheckDistance = 2f;

    private XRGrabInteractable grab;
    private bool started;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        leatherWorkflow ??= FindFirstObjectByType<LeatherWorkflow>(
            FindObjectsInactive.Include
        );
        tracingTable ??= GameObject.Find("Tracing Table")?.transform;
        materialTray ??= GameObject.Find("MaterialTray")?.transform;

        if (grab != null)
        {
            grab.throwOnDetach = false;
            if (grab.colliders.Count == 0)
            {
                foreach (Collider chalkCollider in
                         GetComponentsInChildren<Collider>(true))
                {
                    if (chalkCollider != null && !chalkCollider.isTrigger &&
                        chalkCollider.enabled)
                    {
                        grab.colliders.Add(chalkCollider);
                    }
                }
            }
        }

        WorkshopToolRecovery recovery =
            GetComponent<WorkshopToolRecovery>() ??
            gameObject.AddComponent<WorkshopToolRecovery>();
        recovery.Configure(
            tracingTable,
            respawnDelay,
            tableCheckDistance,
            true,
            true);
        recovery.AddValidSurface(materialTray);

        if (tracePointsParent != null &&
            FindFirstObjectByType<PatternManager>(FindObjectsInactive.Include) == null)
            tracePointsParent.SetActive(false);
    }

    private void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrab);
    }

    private void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrab);
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        if (started)
            return;

        if (leatherWorkflow == null || !leatherWorkflow.ConfirmLeather())
            return;

        started = true;

        if (tracePointsParent != null &&
            FindFirstObjectByType<PatternManager>(FindObjectsInactive.Include) == null)
            tracePointsParent.SetActive(true);

        Debug.Log("Tracing Started!");
    }

}
