using UnityEngine;

public class ConfirmLeatherButton : MonoBehaviour
{
    public LeatherWorkflow workflow;

    public void ConfirmPlacement()
    {
        if(workflow != null)
        {
            workflow.ConfirmLeather();
        }
    }
}