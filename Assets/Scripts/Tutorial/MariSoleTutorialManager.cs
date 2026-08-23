using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public enum MariSoleTutorialState
{
    Welcome,
    Marker1,
    Marker2,
    Marker3,
    Look,
    Click,
    Grab,
    Complete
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
    [SerializeField] private GameObject[] panels = new GameObject[6];
    [SerializeField] private Button startButton;
    [SerializeField] private Button clickPracticeButton;
    [SerializeField] private Button enterWorkshopButton;

    [Header("Ordered objectives")]
    [SerializeField] private MariSoleMovementMarker[] movementMarkers =
        new MariSoleMovementMarker[3];
    [SerializeField] private XRGrabInteractable grabTarget;
    [SerializeField] private MariSoleHighlight grabHighlight;
    [SerializeField] private GameObject tablePlacementGlow;

    [Header("Completion")]
    [SerializeField] private string nextSceneName = "Workshop Module";
    [SerializeField, Range(0.25f, 0.95f)] private float turnStickThreshold = 0.65f;
    [SerializeField, Min(0.1f)] private float turnStickHoldSeconds = 0.3f;

    // Marker 1, Marker 2, Marker 3, Look/Turn, Click, Grab.
    private readonly bool[] completed = new bool[6];
    private MariSoleTutorialState state = MariSoleTutorialState.Welcome;
    private InputDevice rightController;
    private float turnStickTimer;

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
            UpdateRightStickLookObjective();
    }

    public void StartTutorial()
    {
        if (state == MariSoleTutorialState.Welcome)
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

        completed[markerIndex] = true;
        movementMarkers[markerIndex]?.SetVisualState(
            MariSoleMarkerVisualState.Completed);

        SetState(markerIndex < 2
            ? (MariSoleTutorialState)((int)MariSoleTutorialState.Marker1 + markerIndex + 1)
            : MariSoleTutorialState.Look);
    }

    public void CompleteClickPractice()
    {
        if (state != MariSoleTutorialState.Click)
            return;

        completed[4] = true;
        SetState(MariSoleTutorialState.Grab);
    }

    public void EnterWorkshop()
    {
        if (state != MariSoleTutorialState.Complete)
            return;

        if (!Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError(
                $"Tutorial complete, but scene '{nextSceneName}' is not enabled in Build Settings.");
            return;
        }

        SceneManager.LoadScene(nextSceneName);
    }

    private void BindEvents()
    {
        startButton?.onClick.AddListener(StartTutorial);
        clickPracticeButton?.onClick.AddListener(CompleteClickPractice);
        enterWorkshopButton?.onClick.AddListener(EnterWorkshop);
        grabTarget?.selectEntered.AddListener(OnGrabbed);
    }

    private void UnbindEvents()
    {
        startButton?.onClick.RemoveListener(StartTutorial);
        clickPracticeButton?.onClick.RemoveListener(CompleteClickPractice);
        enterWorkshopButton?.onClick.RemoveListener(EnterWorkshop);
        grabTarget?.selectEntered.RemoveListener(OnGrabbed);
    }

    private void UpdateRightStickLookObjective()
    {
        if (!rightController.isValid)
            rightController = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

        bool movedStick = rightController.isValid &&
                          rightController.TryGetFeatureValue(
                              CommonUsages.primary2DAxis,
                              out Vector2 axis) &&
                          Mathf.Abs(axis.x) >= turnStickThreshold;

        turnStickTimer = movedStick
            ? turnStickTimer + Time.unscaledDeltaTime
            : 0f;

        if (turnStickTimer < turnStickHoldSeconds)
            return;

        completed[3] = true;
        SetState(MariSoleTutorialState.Click);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        if (state != MariSoleTutorialState.Grab)
            return;

        completed[5] = true;
        SetState(MariSoleTutorialState.Complete);
    }

    private void SetState(MariSoleTutorialState next)
    {
        state = next;
        turnStickTimer = 0f;

        foreach (GameObject panel in panels)
            if (panel != null)
                panel.SetActive(false);

        int panelIndex = next switch
        {
            MariSoleTutorialState.Welcome => 0,
            MariSoleTutorialState.Marker1 or
            MariSoleTutorialState.Marker2 or
            MariSoleTutorialState.Marker3 => 1,
            MariSoleTutorialState.Look => 2,
            MariSoleTutorialState.Click => 3,
            MariSoleTutorialState.Grab => 4,
            MariSoleTutorialState.Complete => 5,
            _ => -1
        };

        if (panelIndex >= 0 && panels[panelIndex] != null)
            panels[panelIndex].SetActive(true);

        if (objectivesCanvas != null)
        {
            objectivesCanvas.SetActive(
                next != MariSoleTutorialState.Welcome &&
                next != MariSoleTutorialState.Complete);
        }

        for (int i = 0; i < movementMarkers.Length; i++)
        {
            bool current = (next == MariSoleTutorialState.Marker1 && i == 0) ||
                           (next == MariSoleTutorialState.Marker2 && i == 1) ||
                           (next == MariSoleTutorialState.Marker3 && i == 2);
            movementMarkers[i]?.SetVisualState(current
                ? MariSoleMarkerVisualState.Active
                : completed[i]
                    ? MariSoleMarkerVisualState.Completed
                    : MariSoleMarkerVisualState.Inactive);
        }

        bool grabStep = next == MariSoleTutorialState.Grab;
        grabHighlight?.SetHighlighted(grabStep);
        if (tablePlacementGlow != null)
            tablePlacementGlow.SetActive(grabStep);

        PresentCurrentPanel();
        UpdateObjectives();
    }

    private void PresentCurrentPanel()
    {
        if (playerCamera == null || mainPanelAnchor == null)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(
            playerCamera.transform.forward,
            Vector3.up).normalized;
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
            "<b><color=#6B3E26>LEARN HOW TO WALK</color></b>\n" +
            Line(0, "  Marker 1", state == MariSoleTutorialState.Marker1) + "\n" +
            Line(1, "  Marker 2", state == MariSoleTutorialState.Marker2) + "\n" +
            Line(2, "  Marker 3", state == MariSoleTutorialState.Marker3) + "\n" +
            Line(3, "Look / Turn Around", state == MariSoleTutorialState.Look) + "\n" +
            Line(4, "Click a Button", state == MariSoleTutorialState.Click) + "\n" +
            Line(5, "Grab a Tool", state == MariSoleTutorialState.Grab);

        int count = 0;
        foreach (bool item in completed)
            if (item)
                count++;

        if (progressText != null)
            progressText.text = $"Progress: {count} / 6";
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
        XRInteractionManager manager = FindFirstObjectByType<XRInteractionManager>(
            FindObjectsInactive.Include);
        if (manager != null && !manager.gameObject.activeSelf)
            manager.gameObject.SetActive(true);
    }
}
