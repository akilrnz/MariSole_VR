using System;
using System.Collections;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public enum MariSoleTutorialState
{
    Welcome, Look, Controller, Marker1, Marker2, Marker3,
    Grab, Release, Interact, Complete
}

[DisallowMultipleComponent]
public sealed class MariSoleTutorialManager : MonoBehaviour
{
    [Header("Player and presentation")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Transform mainPanelAnchor;
    [SerializeField] private GameObject objectivesCanvas;
    [SerializeField] private TMP_Text objectivesText;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private GameObject[] panels = new GameObject[8];
    [SerializeField] private Button startButton;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button enterWorkshopButton;

    [Header("Ordered objectives")]
    [SerializeField] private Transform lookTarget;
    [SerializeField] private MariSoleMovementMarker[] movementMarkers = new MariSoleMovementMarker[3];
    [SerializeField] private XRGrabInteractable grabTarget;
    [SerializeField] private MariSolePlacementZone placementZone;
    [SerializeField] private XRSimpleInteractable interactionTarget;
    [SerializeField] private MariSoleHighlight grabHighlight;
    [SerializeField] private MariSoleHighlight interactionHighlight;

    [Header("Completion")]
    [SerializeField] private string nextSceneName = "Workshop Module";
    [SerializeField, Range(5f, 35f)] private float lookAngle = 16f;
    [SerializeField, Min(0.25f)] private float lookHoldSeconds = 1.15f;

    private readonly bool[] completed = new bool[7];
    private MariSoleTutorialState state = MariSoleTutorialState.Welcome;
    private float lookTimer;
    private bool grabWasReleased;

    public MariSoleTutorialState CurrentState => state;

    private void Awake()
    {
        playerCamera ??= Camera.main;
        EnsureInteractionManagerIsActive();
        BindEvents();
        SetState(MariSoleTutorialState.Welcome);
    }

    private void OnDestroy() => UnbindEvents();

    private void Update()
    {
        if (state == MariSoleTutorialState.Look)
            UpdateLookObjective();

        if (state == MariSoleTutorialState.Release && grabWasReleased &&
            placementZone != null && placementZone.ContainsTarget)
        {
            CompleteRelease();
        }
    }

    public void StartTutorial()
    {
        if (state == MariSoleTutorialState.Welcome)
            SetState(MariSoleTutorialState.Look);
    }

    public void ContinueFromController()
    {
        if (state == MariSoleTutorialState.Controller)
            SetState(MariSoleTutorialState.Marker1);
    }

    public void ReachMarker(int markerIndex)
    {
        int expected = state switch
        {
            MariSoleTutorialState.Marker1 => 0,
            MariSoleTutorialState.Marker2 => 1,
            MariSoleTutorialState.Marker3 => 2,
            _ => -1
        };

        if (markerIndex != expected)
            return;

        completed[markerIndex + 1] = true;
        if (movementMarkers[markerIndex] != null)
            movementMarkers[markerIndex].SetVisualState(MariSoleMarkerVisualState.Completed);

        SetState(markerIndex < 2
            ? (MariSoleTutorialState)((int)MariSoleTutorialState.Marker1 + markerIndex + 1)
            : MariSoleTutorialState.Grab);
    }

    public void EnterWorkshop()
    {
        if (state != MariSoleTutorialState.Complete)
            return;

        if (!Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError($"Tutorial complete, but scene '{nextSceneName}' is not enabled in Build Settings.");
            return;
        }

        SceneManager.LoadScene(nextSceneName);
    }

    private void BindEvents()
    {
        startButton?.onClick.AddListener(StartTutorial);
        continueButton?.onClick.AddListener(ContinueFromController);
        enterWorkshopButton?.onClick.AddListener(EnterWorkshop);
        grabTarget?.selectEntered.AddListener(OnGrabbed);
        grabTarget?.selectExited.AddListener(OnReleased);
        interactionTarget?.selectEntered.AddListener(OnInteracted);
    }

    private void UnbindEvents()
    {
        startButton?.onClick.RemoveListener(StartTutorial);
        continueButton?.onClick.RemoveListener(ContinueFromController);
        enterWorkshopButton?.onClick.RemoveListener(EnterWorkshop);
        grabTarget?.selectEntered.RemoveListener(OnGrabbed);
        grabTarget?.selectExited.RemoveListener(OnReleased);
        interactionTarget?.selectEntered.RemoveListener(OnInteracted);
    }

    private void UpdateLookObjective()
    {
        if (playerCamera == null || lookTarget == null)
            return;

        Vector3 direction = (lookTarget.position - playerCamera.transform.position).normalized;
        float angle = Vector3.Angle(playerCamera.transform.forward, direction);
        lookTimer = angle <= lookAngle ? lookTimer + Time.deltaTime : 0f;

        if (lookTimer < lookHoldSeconds)
            return;

        completed[0] = true;
        SetState(MariSoleTutorialState.Controller);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        if (state != MariSoleTutorialState.Grab)
            return;

        completed[4] = true;
        grabWasReleased = false;
        SetState(MariSoleTutorialState.Release);
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        if (state == MariSoleTutorialState.Release)
            grabWasReleased = true;
    }

    private void CompleteRelease()
    {
        completed[5] = true;
        grabWasReleased = false;
        SetState(MariSoleTutorialState.Interact);
    }

    private void OnInteracted(SelectEnterEventArgs args)
    {
        if (state != MariSoleTutorialState.Interact)
            return;

        completed[6] = true;
        SetState(MariSoleTutorialState.Complete);
    }

    private void SetState(MariSoleTutorialState next)
    {
        state = next;
        lookTimer = 0f;

        for (int i = 0; i < panels.Length; i++)
            if (panels[i] != null)
                panels[i].SetActive(false);

        int panelIndex = next switch
        {
            MariSoleTutorialState.Welcome => 0,
            MariSoleTutorialState.Look => 1,
            MariSoleTutorialState.Controller => 2,
            MariSoleTutorialState.Marker1 or MariSoleTutorialState.Marker2 or MariSoleTutorialState.Marker3 => 3,
            MariSoleTutorialState.Grab => 4,
            MariSoleTutorialState.Release => 5,
            MariSoleTutorialState.Interact => 6,
            MariSoleTutorialState.Complete => 7,
            _ => -1
        };

        if (panelIndex >= 0 && panels[panelIndex] != null)
            panels[panelIndex].SetActive(true);

        if (objectivesCanvas != null)
        {
            objectivesCanvas.SetActive(next != MariSoleTutorialState.Welcome && next != MariSoleTutorialState.Complete);
            if (objectivesCanvas.activeSelf && playerCamera != null && objectivesCanvas.transform.parent == playerCamera.transform)
            {
                objectivesCanvas.transform.localPosition = new Vector3(-0.88f, -0.17f, 1.8f);
                objectivesCanvas.transform.localRotation = Quaternion.identity;
            }
        }

        for (int i = 0; i < movementMarkers.Length; i++)
        {
            bool current = (next == MariSoleTutorialState.Look && i == 0) ||
                           (next == MariSoleTutorialState.Marker1 && i == 0) ||
                           (next == MariSoleTutorialState.Marker2 && i == 1) ||
                           (next == MariSoleTutorialState.Marker3 && i == 2);
            movementMarkers[i]?.SetVisualState(current
                ? MariSoleMarkerVisualState.Active
                : completed[i + 1] ? MariSoleMarkerVisualState.Completed : MariSoleMarkerVisualState.Inactive);
        }

        grabHighlight?.SetHighlighted(next == MariSoleTutorialState.Grab || next == MariSoleTutorialState.Release);
        interactionHighlight?.SetHighlighted(next == MariSoleTutorialState.Interact);
        if (interactionTarget != null)
            interactionTarget.enabled = next == MariSoleTutorialState.Interact;

        PresentCurrentPanel();
        UpdateObjectives();
    }

    private void PresentCurrentPanel()
    {
        if (playerCamera == null || mainPanelAnchor == null)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = Vector3.forward;

        float distance = state == MariSoleTutorialState.Welcome ? 2.25f : 1.9f;
        mainPanelAnchor.position = playerCamera.transform.position + forward * distance;
        mainPanelAnchor.rotation = Quaternion.LookRotation(forward, Vector3.up);
    }

    private void UpdateObjectives()
    {
        if (objectivesText == null)
            return;

        objectivesText.text =
            Line(0, "Look Around", state == MariSoleTutorialState.Look) + "\n" +
            "<b><color=#6B3E26>MOVE AROUND</color></b>\n" +
            Line(1, "  Marker 1", state == MariSoleTutorialState.Marker1) + "\n" +
            Line(2, "  Marker 2", state == MariSoleTutorialState.Marker2) + "\n" +
            Line(3, "  Marker 3", state == MariSoleTutorialState.Marker3) + "\n" +
            Line(4, "Grab", state == MariSoleTutorialState.Grab) + "\n" +
            Line(5, "Release", state == MariSoleTutorialState.Release) + "\n" +
            Line(6, "Interact", state == MariSoleTutorialState.Interact);

        int count = 0;
        foreach (bool item in completed)
            if (item) count++;
        if (progressText != null)
            progressText.text = $"Progress: {count} / 7";
    }

    private string Line(int index, string label, bool current)
    {
        if (completed[index])
            return $"<color=#2F7D32>✓ {label}</color>";
        if (current)
            return $"<b><color=#C47A2C>● {label}</color></b>";
        return $"<color=#6D6259>○ {label}</color>";
    }

    private static void EnsureInteractionManagerIsActive()
    {
        XRInteractionManager manager = FindFirstObjectByType<XRInteractionManager>(FindObjectsInactive.Include);
        if (manager != null && !manager.gameObject.activeSelf)
            manager.gameObject.SetActive(true);
    }
}
