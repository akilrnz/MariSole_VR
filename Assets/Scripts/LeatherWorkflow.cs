using UnityEngine;

public class LeatherWorkflow : MonoBehaviour
{
    public GameObject patternTemplate;

    public bool leatherConfirmed = false;

    public void ConfirmLeather()
    {
        leatherConfirmed = true;

        Debug.Log("Leather Confirmed!");

        if(patternTemplate != null)
        {
            patternTemplate.SetActive(true);
        }
    }
}