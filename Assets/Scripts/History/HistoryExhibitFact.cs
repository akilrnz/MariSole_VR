using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Makes one existing museum exhibit selectable only after the visitor chooses
/// Explore Museum at the end of the guided tour.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(XRSimpleInteractable))]
public sealed class HistoryExhibitFact : MonoBehaviour
{
    [Header("Exhibit Fact")]
    [SerializeField] private string factTitle = "Exhibit";
    [SerializeField, TextArea(4, 10)] private string factText;
    [SerializeField] private AudioClip optionalFactNarration;

    internal string FactTitle => factTitle;
    internal string FactText => factText;
    internal AudioClip Narration => optionalFactNarration;

    private HistoryTourSystem tourSystem;
    private HistoryExhibitFactPresenter presenter;
    private XRSimpleInteractable interactable;

    private void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();
        tourSystem = FindFirstObjectByType<HistoryTourSystem>();
        presenter = FindFirstObjectByType<HistoryExhibitFactPresenter>(FindObjectsInactive.Include);
        ConfigureColliderList();
        UpdateAvailability();
    }

    private void OnEnable()
    {
        if (interactable != null)
        {
            interactable.selectEntered.AddListener(OnSelected);
            interactable.hoverEntered.AddListener(OnHoverEntered);
            interactable.hoverExited.AddListener(OnHoverExited);
        }
        if (tourSystem != null)
            tourSystem.FreeExplorationChanged += OnFreeExplorationChanged;
        UpdateAvailability();
    }

    private void OnDisable()
    {
        if (interactable != null)
        {
            interactable.selectEntered.RemoveListener(OnSelected);
            interactable.hoverEntered.RemoveListener(OnHoverEntered);
            interactable.hoverExited.RemoveListener(OnHoverExited);
        }
        if (tourSystem != null)
            tourSystem.FreeExplorationChanged -= OnFreeExplorationChanged;
    }

    private void OnSelected(SelectEnterEventArgs _)
    {
        if (tourSystem == null || !tourSystem.IsFreeExplorationActive)
            return;

        presenter ??= FindFirstObjectByType<HistoryExhibitFactPresenter>(FindObjectsInactive.Include);
        presenter?.Show(factTitle, factText, optionalFactNarration);
    }

    private void OnHoverEntered(HoverEnterEventArgs _)
    {
        if (tourSystem == null || !tourSystem.IsFreeExplorationActive)
            return;

        presenter ??= FindFirstObjectByType<HistoryExhibitFactPresenter>(FindObjectsInactive.Include);
        presenter?.ShowPrompt(factTitle);
    }

    private void OnHoverExited(HoverExitEventArgs _) => presenter?.HidePrompt();

    private void OnFreeExplorationChanged(bool _) => UpdateAvailability();

    private void UpdateAvailability()
    {
        if (interactable != null)
            interactable.enabled = tourSystem != null && tourSystem.IsFreeExplorationActive;
        if (tourSystem == null || !tourSystem.IsFreeExplorationActive)
            presenter?.HidePrompt();
    }

    private void ConfigureColliderList()
    {
        if (interactable == null)
            return;

        interactable.colliders.Clear();
        foreach (Collider exhibitCollider in GetComponentsInChildren<Collider>(true))
        {
            if (exhibitCollider != null && !exhibitCollider.isTrigger)
                interactable.colliders.Add(exhibitCollider);
        }

        if (interactable.colliders.Count == 0)
        {
            Debug.LogWarning(
                $"Clickable exhibit '{name}' needs a non-trigger Collider before it can be selected.",
                this);
        }
    }
}
