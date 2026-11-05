using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Starts the existing stitching workflow directly for the isolated sewing
/// machine test scene. No shoe-selection, cutting, or gluing state is required.
/// </summary>
[DisallowMultipleComponent]
public sealed class SewingMachineTestBootstrap : MonoBehaviour
{
    [SerializeField] private GameObject testWorkpiece;
    [SerializeField] private XROrigin playerOrigin;
    [SerializeField] private bool automaticallyEnterStation = true;

    private SewingWorkflowManager workflow;

    private void Start()
    {
        workflow = GetComponent<SewingWorkflowManager>() ??
                   gameObject.AddComponent<SewingWorkflowManager>();

        if (testWorkpiece == null)
        {
            Debug.LogError(
                "Sewing Machine Test is missing FinishedStitchforTesting.",
                this);
            return;
        }

        testWorkpiece.SetActive(true);
        workflow.BeginStandaloneTest(testWorkpiece);

        if (!automaticallyEnterStation)
            return;

        playerOrigin ??= FindFirstObjectByType<XROrigin>();
        if (playerOrigin != null)
            workflow.EnterPlayerStation(playerOrigin);
    }
}
