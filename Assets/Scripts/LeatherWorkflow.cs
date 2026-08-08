using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class LeatherWorkflow : MonoBehaviour
{
    public event Action TracingStarted;

    public GameObject patternManager;

    public LeatherRespawn leather;

    public bool leatherConfirmed;
    public XRGrabInteractable chalkGrab;

    private void Awake()
    {
        if (leather == null)
            leather = GetComponent<LeatherRespawn>();

        if (!leatherConfirmed && patternManager != null)
            patternManager.SetActive(false);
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

        if (patternManager != null)
            patternManager.SetActive(true);

        if (chalkGrab != null)
            chalkGrab.enabled = true;

        Debug.Log("Leather Confirmed!");
        TracingStarted?.Invoke();

        return true;
    }
}
