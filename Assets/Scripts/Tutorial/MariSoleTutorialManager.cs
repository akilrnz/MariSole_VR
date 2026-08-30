using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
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
    TimedPrompt,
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
    [SerializeField] private TMP_Text countdownText;
    [SerializeField] private GameObject[] panels = new GameObject[6];
    [SerializeField] private XRSimpleInteractable enterWorkshopButton;

    [Header("Automatic panel timing")]
    [SerializeField, Min(0.5f)] private float welcomeSeconds = 5f;
    [SerializeField, Min(0.5f)] private float lookSeconds = 8f;
    [SerializeField, Min(0.5f)] private float instructionSeconds = 6f;
    [SerializeField, Min(0.1f)] private float panelFollowSpeed = 6f;
    [SerializeField, Min(0.5f)] private float panelDistance = 1.9f;
    [SerializeField] private float panelVerticalOffset = -0.05f;

    [Header("Ordered objectives")]
    [SerializeField] private MariSoleMovementMarker[] movementMarkers =
        new MariSoleMovementMarker[3];
    [SerializeField] private XRGrabInteractable[] grabTargets =
        System.Array.Empty<XRGrabInteractable>();
    [SerializeField] private GameObject tableGrabIndicator;

    [Header("Completion")]
    [SerializeField] private string nextSceneName = "Workshop Module";
    [SerializeField, Range(0.25f, 0.95f)] private float turnStickThreshold = 0.65f;
    [SerializeField, Min(0.1f)] private float turnStickHoldSeconds = 0.3f;

    // Marker 1, Marker 2, Marker 3, Look/Turn, Click, Grab.
    private readonly bool[] completed = new bool[6];
    private MariSoleTutorialState state = MariSoleTutorialState.Welcome;
    private InputDevice rightController;
    private float turnStickTimer;
    private float stateTimer;
    private int displayedCountdownSecond = -1;
    private bool panelPositionInitialized;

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

        UpdateTimedStep();
    }

    private void LateUpdate() => FollowPlayer();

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
            ? (MariSoleTutorialState)(
                (int)MariSoleTutorialState.Marker1 + markerIndex + 1)
            : MariSoleTutorialState.Look);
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
        enterWorkshopButton?.selectEntered.AddListener(OnEnterWorkshopSelected);
        foreach (XRGrabInteractable target in grabTargets)
            target?.selectEntered.AddListener(OnGrabbed);
    }

    private void UnbindEvents()
    {
        enterWorkshopButton?.selectEntered.RemoveListener(OnEnterWorkshopSelected);
        foreach (XRGrabInteractable target in grabTargets)
            target?.selectEntered.RemoveListener(OnGrabbed);
    }

    private void OnEnterWorkshopSelected(SelectEnterEventArgs args) =>
        EnterWorkshop();

    private void UpdateTimedStep()
    {
        float duration = state switch
        {
            MariSoleTutorialState.Welcome => welcomeSeconds,
            MariSoleTutorialState.Look => lookSeconds,
            MariSoleTutorialState.TimedPrompt => instructionSeconds,
            _ => 0f
        };

        if (duration <= 0f)
        {
            if (countdownText != null)
                countdownText.gameObject.SetActive(false);
            return;
        }

        stateTimer += Time.unscaledDeltaTime;
        float remaining = Mathf.Max(0f, duration - stateTimer);
        int remainingSecond = Mathf.CeilToInt(remaining);
        if (countdownText != null && displayedCountdownSecond != remainingSecond)
        {
            displayedCountdownSecond = remainingSecond;
            countdownText.gameObject.SetActive(true);
            countdownText.text = state == MariSoleTutorialState.Complete
                ? $"Entering workshop in {remainingSecond}..."
                : $"Continuing in {remainingSecond}...";
        }

        if (stateTimer < duration)
            return;

        switch (state)
        {
            case MariSoleTutorialState.Welcome:
                SetState(MariSoleTutorialState.Marker1);
                break;
            case MariSoleTutorialState.Look:
                completed[3] = true;
                SetState(MariSoleTutorialState.TimedPrompt);
                break;
            case MariSoleTutorialState.TimedPrompt:
                completed[4] = true;
                SetState(MariSoleTutorialState.Grab);
                break;
        }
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
        turnStickTimer = 0f;
        UpdateObjectives();
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        if (state != MariSoleTutorialState.Grab)
            return;

        completed[5] = true;
        if (tableGrabIndicator != null)
            tableGrabIndicator.SetActive(false);
        SetState(MariSoleTutorialState.Complete);
    }

    private void SetState(MariSoleTutorialState next)
    {
        bool keepPanelTimer = state != next &&
                              GetPanelIndex(state) == GetPanelIndex(next);
        state = next;
        turnStickTimer = 0f;
        if (!keepPanelTimer)
        {
            stateTimer = 0f;
            displayedCountdownSecond = -1;
        }

        foreach (GameObject panel in panels)
            if (panel != null)
                panel.SetActive(false);

        int panelIndex = GetPanelIndex(next);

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
        if (tableGrabIndicator != null)
            tableGrabIndicator.SetActive(grabStep);

        FollowPlayer(true);
        UpdateObjectives();
    }

    private static int GetPanelIndex(MariSoleTutorialState tutorialState)
    {
        return tutorialState switch
        {
            MariSoleTutorialState.Welcome => 0,
            MariSoleTutorialState.Marker1 or
            MariSoleTutorialState.Marker2 or
            MariSoleTutorialState.Marker3 => 1,
            MariSoleTutorialState.Look => 2,
            MariSoleTutorialState.TimedPrompt => 3,
            MariSoleTutorialState.Grab => 4,
            MariSoleTutorialState.Complete => 5,
            _ => -1
        };
    }

    private void FollowPlayer(bool immediate = false)
    {
        if (playerCamera == null || mainPanelAnchor == null)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(
            playerCamera.transform.forward,
            Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = Vector3.forward;

        float distance = state == MariSoleTutorialState.Welcome
            ? panelDistance + 0.35f
            : panelDistance;
        Vector3 targetPosition = playerCamera.transform.position +
                                 forward * distance +
                                 Vector3.up * panelVerticalOffset;
        Quaternion targetRotation = Quaternion.LookRotation(forward, Vector3.up);

        if (immediate || !panelPositionInitialized)
        {
            mainPanelAnchor.SetPositionAndRotation(targetPosition, targetRotation);
            panelPositionInitialized = true;
            return;
        }

        float blend = 1f - Mathf.Exp(-panelFollowSpeed * Time.unscaledDeltaTime);
        mainPanelAnchor.position = Vector3.Lerp(mainPanelAnchor.position, targetPosition, blend);
        mainPanelAnchor.rotation = Quaternion.Slerp(mainPanelAnchor.rotation, targetRotation, blend);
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
            Line(4, "Timed Controller Tip", state == MariSoleTutorialState.TimedPrompt) + "\n" +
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
