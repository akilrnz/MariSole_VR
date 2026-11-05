using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.UI;
using UnityEngine.XR;

[DisallowMultipleComponent]
public sealed class HistoryNpcInteraction : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float interactionDistance = 2.2f;
    [SerializeField, Min(0.5f)] private float interactionExitDistance = 2.65f;
    [SerializeField, Min(0.5f)] private float panelDistanceFromPlayer = 1.15f;
    [SerializeField] private float panelVerticalOffset = -0.05f;
    [SerializeField, Min(0.0005f)] private float panelScale = 0.00135f;
    [SerializeField, Min(0.01f)] private float panelPositionSmoothTime = 0.08f;
    [SerializeField, Min(0.1f)] private float rotationFollowSpeed = 10f;

    [Header("Interaction Audio")]
    [SerializeField] private AudioClip openingInteractionAudio;
    [SerializeField, Range(0f, 1f)] private float interactionAudioVolume = 1f;

    private HistoryTourSystem tourSystem;
    private Camera playerCamera;
    private Canvas canvas;
    private GameObject promptPanel;
    private GameObject choicePanel;
    private Button simulationButton;
    private TMP_Text simulationButtonLabel;
    private AudioSource interactionAudioSource;
    private NpcMouthAnimator mouthAnimator;
    private InputAction interactAction;
    private bool choiceOpen;
    private bool fallbackWasPressed;
    private bool interfaceWasVisible;
    private bool interactionOwnsMouthAnimation;
    private Vector3 panelVelocity;

    public void Configure(HistoryTourSystem system)
    {
        tourSystem = system;
        BuildInterface();
    }

    private void Awake()
    {
        interactAction = new InputAction("Interact With Marisole", InputActionType.Button);
        interactAction.AddBinding("<XRController>{RightHand}/primaryButton");
        interactAction.AddBinding("<XRController>{LeftHand}/primaryButton");
        mouthAnimator = GetComponentInChildren<NpcMouthAnimator>(true);
        EnsureInteractionAudioSource();
        BuildInterface();
    }

    private void OnEnable() => interactAction?.Enable();

    private void OnDisable()
    {
        interactAction?.Disable();
        HideInterface();
    }

    private void OnDestroy()
    {
        StopInteractionAudio();
        interactAction?.Dispose();
        if (canvas != null)
            Destroy(canvas.gameObject);
    }

    private void Update()
    {
        ResolvePlayerCamera();
        float allowedDistance = interfaceWasVisible
            ? Mathf.Max(interactionDistance, interactionExitDistance)
            : interactionDistance;
        bool available = tourSystem != null &&
                         tourSystem.CanInteractWithNpc &&
                         playerCamera != null &&
                         Vector3.Distance(playerCamera.transform.position, transform.position) <= allowedDistance;
        if (!available)
        {
            choiceOpen = false;
            HideInterface();
            return;
        }

        BuildInterface();
        UpdateSimulationChoice();
        canvas.gameObject.SetActive(true);
        promptPanel.SetActive(!choiceOpen);
        choicePanel.SetActive(choiceOpen);
        if (!interfaceWasVisible)
        {
            PositionInterface(true);
            interfaceWasVisible = true;
        }

        if (WasInteractionPressed())
        {
            choiceOpen = !choiceOpen;
            if (choiceOpen)
            {
                PositionInterface(true);
                PlayOpeningInteractionAudio();
            }
            else
            {
                StopInteractionAudio();
            }
            promptPanel.SetActive(!choiceOpen);
            choicePanel.SetActive(choiceOpen);
        }
    }

    private void LateUpdate()
    {
        if (canvas == null || !canvas.gameObject.activeSelf || playerCamera == null || choiceOpen)
            return;

        PositionInterface(false);
    }

    private void PositionInterface(bool immediate)
    {
        Vector3 toNpc = Vector3.ProjectOnPlane(
            transform.position - playerCamera.transform.position,
            Vector3.up);
        if (toNpc.sqrMagnitude < 0.01f)
            toNpc = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up);
        if (toNpc.sqrMagnitude < 0.01f)
            toNpc = Vector3.forward;

        Vector3 direction = toNpc.normalized;
        float distance = Mathf.Clamp(
            toNpc.magnitude * 0.65f,
            0.65f,
            panelDistanceFromPlayer);
        Vector3 targetPosition =
            playerCamera.transform.position + direction * distance +
            Vector3.up * panelVerticalOffset;
        Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);

        if (immediate)
        {
            panelVelocity = Vector3.zero;
            canvas.transform.SetPositionAndRotation(targetPosition, targetRotation);
            return;
        }

        Vector3 nextPosition = Vector3.SmoothDamp(
            canvas.transform.position,
            targetPosition,
            ref panelVelocity,
            panelPositionSmoothTime,
            Mathf.Infinity,
            Time.unscaledDeltaTime);
        float blend = 1f - Mathf.Exp(-rotationFollowSpeed * Time.unscaledDeltaTime);
        canvas.transform.SetPositionAndRotation(
            nextPosition,
            Quaternion.Slerp(canvas.transform.rotation, targetRotation, blend));
    }

    private bool WasInteractionPressed()
    {
        bool actionPressed = interactAction != null && interactAction.WasPressedThisFrame();

        UnityEngine.XR.InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        UnityEngine.XR.InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        bool pressed =
            right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool rightPressed) && rightPressed ||
            left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool leftPressed) && leftPressed;
        bool pressedThisFrame = pressed && !fallbackWasPressed;
        fallbackWasPressed = pressed;
        return actionPressed || pressedThisFrame;
    }

    private void BuildInterface()
    {
        if (canvas != null)
            return;

        HistoryVrUiFactory.EnsureXrEventSystem();
        canvas = HistoryVrUiFactory.CreateWorldCanvas(
            "Marisole Post-Tour Interaction",
            new Vector2(800f, 430f),
            panelScale,
            180);

        promptPanel = HistoryVrUiFactory.CreatePanel(canvas.transform, "Interaction Prompt", new Vector2(760f, 150f)).gameObject;
        HistoryVrUiFactory.CreateText(
            promptPanel.transform,
            "Prompt",
            "PRESS A OR X TO INTERACT WITH MARISOLE",
            30f,
            Vector2.zero,
            new Vector2(700f, 100f)).fontStyle = TMPro.FontStyles.Bold;

        choicePanel = HistoryVrUiFactory.CreatePanel(canvas.transform, "Marisole Choices", new Vector2(780f, 410f)).gameObject;
        HistoryVrUiFactory.CreateText(
            choicePanel.transform,
            "Choice Title",
            "WHAT WOULD YOU LIKE TO DO?",
            34f,
            new Vector2(0f, 140f),
            new Vector2(700f, 60f)).fontStyle = TMPro.FontStyles.Bold;
        simulationButton = HistoryVrUiFactory.CreateButton(
            choicePanel.transform,
            "Follow To Simulation Button",
            "FOLLOW ME TO SIMULATION",
            new Vector2(0f, 45f),
            new Vector2(620f, 78f),
            ChooseSimulation);
        simulationButtonLabel = simulationButton.GetComponentInChildren<TMP_Text>(true);
        HistoryVrUiFactory.CreateButton(
            choicePanel.transform,
            "Repeat Tour Button",
            "DO THE TOUR AGAIN",
            new Vector2(0f, -50f),
            new Vector2(620f, 78f),
            ChooseRepeatTour);
        HistoryVrUiFactory.CreateButton(
            choicePanel.transform,
            "Cancel Button",
            "CANCEL",
            new Vector2(0f, -140f),
            new Vector2(360f, 64f),
            CloseChoices);

        choicePanel.SetActive(false);
        canvas.gameObject.SetActive(false);
    }

    private void ChooseSimulation()
    {
        choiceOpen = false;
        StopInteractionAudio();
        HideInterface();
        if (tourSystem != null && tourSystem.IsWaitingAtSimulationEntrance)
            tourSystem.ProceedToWorkshop();
        else
            tourSystem?.StartSimulationJourney();
    }

    private void UpdateSimulationChoice()
    {
        if (simulationButtonLabel == null)
            return;

        simulationButtonLabel.text = tourSystem != null && tourSystem.IsWaitingAtSimulationEntrance
            ? "ENTER SIMULATION"
            : "FOLLOW ME TO SIMULATION";
    }

    private void ChooseRepeatTour()
    {
        choiceOpen = false;
        StopInteractionAudio();
        HideInterface();
        tourSystem?.RestartFromFirstStand();
    }

    private void CloseChoices()
    {
        choiceOpen = false;
        StopInteractionAudio();
        if (promptPanel != null)
            promptPanel.SetActive(true);
        if (choicePanel != null)
            choicePanel.SetActive(false);
    }

    private void HideInterface()
    {
        StopInteractionAudio();
        interfaceWasVisible = false;
        panelVelocity = Vector3.zero;
        if (canvas != null)
            canvas.gameObject.SetActive(false);
    }

    private void ResolvePlayerCamera()
    {
        if (playerCamera == null || !playerCamera.isActiveAndEnabled)
            playerCamera = Camera.main;
    }

    private void EnsureInteractionAudioSource()
    {
        if (interactionAudioSource != null)
            return;

        GameObject audioObject = new("Marisole Interaction Audio");
        audioObject.transform.SetParent(transform, false);
        interactionAudioSource = audioObject.AddComponent<AudioSource>();
        interactionAudioSource.playOnAwake = false;
        interactionAudioSource.loop = false;
        interactionAudioSource.spatialBlend = 1f;
        interactionAudioSource.rolloffMode = AudioRolloffMode.Linear;
        interactionAudioSource.minDistance = 1f;
        interactionAudioSource.maxDistance = 8f;
    }

    private void PlayOpeningInteractionAudio()
    {
        if (openingInteractionAudio == null)
            return;

        StopInteractionAudio();
        EnsureInteractionAudioSource();
        interactionAudioSource.clip = openingInteractionAudio;
        interactionAudioSource.volume = interactionAudioVolume;
        interactionAudioSource.Play();

        mouthAnimator ??= GetComponentInChildren<NpcMouthAnimator>(true);
        if (mouthAnimator != null)
        {
            mouthAnimator.SetNarrationSource(interactionAudioSource);
            mouthAnimator.SetNarrationActive(true);
            interactionOwnsMouthAnimation = true;
        }
    }

    private void StopInteractionAudio()
    {
        if (interactionAudioSource != null)
            interactionAudioSource.Stop();
        if (interactionOwnsMouthAnimation)
            mouthAnimator?.SetNarrationActive(false);
        interactionOwnsMouthAnimation = false;
    }
}
