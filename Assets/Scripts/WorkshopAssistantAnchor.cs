using UnityEngine;
using Unity.XR.CoreUtils;

/// <summary>
/// Keeps workshop guidance panels beside the user without copying head tilt.
/// Place all reusable assistant canvases below Panel Mount.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkshopAssistantAnchor : MonoBehaviour
{
    [SerializeField] private Transform panelMount;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private bool followUser = true;
    [SerializeField, Min(0f)] private float positionSmoothTime = 0.16f;
    [SerializeField, Min(0f)] private float rotationSpeed = 8f;

    private Vector3 followVelocity;
    private XROrigin targetOrigin;
    private bool hasInitializedPose;

    public Transform PanelMount
    {
        get
        {
            EnsurePanelMount();
            return panelMount;
        }
    }

    private void Awake()
    {
        EnsurePanelMount();
        ResolveTargetCamera();
    }

    private void LateUpdate()
    {
        if (!followUser)
            return;

        ResolveTargetCamera();
        if (targetCamera == null)
            return;

        Vector3 flatForward = Vector3.ProjectOnPlane(
            targetCamera.transform.forward,
            Vector3.up);
        if (flatForward.sqrMagnitude < 0.0001f)
            flatForward = Vector3.ProjectOnPlane(
                targetCamera.transform.up,
                Vector3.up);
        flatForward.Normalize();

        Vector3 targetPosition = targetCamera.transform.position;
        Quaternion targetRotation = Quaternion.LookRotation(flatForward, Vector3.up);

        if (!hasInitializedPose)
        {
            transform.SetPositionAndRotation(targetPosition, targetRotation);
            followVelocity = Vector3.zero;
            hasInitializedPose = true;
            return;
        }

        transform.position = positionSmoothTime <= 0f
            ? targetPosition
            : Vector3.SmoothDamp(
                transform.position,
                targetPosition,
                ref followVelocity,
                positionSmoothTime);
        transform.rotation = rotationSpeed <= 0f
            ? targetRotation
            : Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                1f - Mathf.Exp(-rotationSpeed * Time.deltaTime));
    }

    private void ResolveTargetCamera()
    {
        if (targetOrigin == null || !targetOrigin.isActiveAndEnabled)
        {
            targetOrigin = FindFirstObjectByType<XROrigin>(
                FindObjectsInactive.Exclude
            );
        }

        Camera xrCamera = targetOrigin != null ? targetOrigin.Camera : null;
        Camera resolvedCamera = xrCamera != null && xrCamera.isActiveAndEnabled
            ? xrCamera
            : Camera.main;

        if (resolvedCamera == targetCamera)
            return;

        targetCamera = resolvedCamera;
        hasInitializedPose = false;
    }

    public void AttachPanel(Transform panel)
    {
        if (panel == null)
            return;

        panel.SetParent(PanelMount, false);
        panel.localPosition = Vector3.zero;
        panel.localRotation = Quaternion.identity;
    }

    private void EnsurePanelMount()
    {
        if (panelMount != null)
            return;

        Transform existing = transform.Find("Panel Mount");
        if (existing != null)
        {
            panelMount = existing;
            return;
        }

        GameObject mount = new("Panel Mount");
        panelMount = mount.transform;
        panelMount.SetParent(transform, false);
        panelMount.localPosition = new Vector3(0.65f, -0.10f, 1.10f);
    }

    public static WorkshopAssistantAnchor FindOrCreate()
    {
        WorkshopAssistantAnchor existing =
            FindFirstObjectByType<WorkshopAssistantAnchor>(FindObjectsInactive.Include);
        if (existing != null)
            return existing;

        GameObject root = new("Workshop Assistant UI");
        return root.AddComponent<WorkshopAssistantAnchor>();
    }
}
