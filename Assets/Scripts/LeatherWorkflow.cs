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
    [SerializeField] private PatternManager tracingPatternManager;

    private void Awake()
    {
        if (leather == null)
            leather = GetComponent<LeatherRespawn>();

        tracingPatternManager ??= FindFirstObjectByType<PatternManager>(
            FindObjectsInactive.Include
        );

        if (!leatherConfirmed && patternManager != null &&
            tracingPatternManager == null)
            patternManager.SetActive(false);

        if (!leatherConfirmed)
            tracingPatternManager?.HideAllShoeContent();

        if (chalkGrab != null)
            chalkGrab.enabled = leatherConfirmed;
    }

    private void OnEnable()
    {
        if (leather != null)
            leather.LeatherPlaced += OnLeatherPlaced;
    }

    private void OnDisable()
    {
        if (leather != null)
            leather.LeatherPlaced -= OnLeatherPlaced;
    }

    private void OnLeatherPlaced()
    {
        if (!leatherConfirmed && chalkGrab != null)
            chalkGrab.enabled = true;

        tracingPatternManager?.ShowSelectedPatternVisuals();

        WorkshopSessionManager.Instance?.RecordEvent(
            "LeatherPlaced",
            "Leather snapped onto the tracing table."
        );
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

        if (patternManager != null && tracingPatternManager == null)
            patternManager.SetActive(true);

        if (tracingPatternManager != null &&
            !tracingPatternManager.BeginTracing())
        {
            return false;
        }

        if (chalkGrab != null)
            chalkGrab.enabled = true;

        Debug.Log("Leather Confirmed!");
        WorkshopSessionManager.Instance?.RecordEvent(
            "TracingStarted",
            "The user grabbed the chalk after placing the leather."
        );
        TracingStarted?.Invoke();

        return true;
    }
}
