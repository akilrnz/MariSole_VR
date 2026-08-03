using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ChalkGrabDetector : MonoBehaviour
{
    public GameObject tracePointsParent;

    private XRGrabInteractable grab;
    private bool started = false;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();

        if (tracePointsParent != null)
            tracePointsParent.SetActive(false);
    }

    void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrab);
    }

    void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrab);
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        if (started)
            return;

        started = true;

        if (tracePointsParent != null)
            tracePointsParent.SetActive(true);

        Debug.Log("Tracing Started!");
    }
}