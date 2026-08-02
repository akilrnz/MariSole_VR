using UnityEngine;

public class LeatherWorkflow : MonoBehaviour
{
    public GameObject patternTemplate;
    public LeatherRespawn leather;
    public bool leatherConfirmed;

    private void Awake()
    {
        if (leather == null)
            leather = GetComponent<LeatherRespawn>();

        if (!leatherConfirmed && patternTemplate != null)
            patternTemplate.SetActive(false);
    }

    public bool ConfirmLeather()
    {
        if (leather == null || !leather.IsPlaced)
        {
            Debug.LogWarning("Place the leather in the Snap Zone before confirming.");
            return false;
        }

        if (leatherConfirmed)
            return true;

        if (!leather.MarkConfirmed())
            return false;

        leatherConfirmed = true;

        if (patternTemplate != null)
            patternTemplate.SetActive(true);

        Debug.Log("Leather Confirmed!");
        return true;
    }
}
