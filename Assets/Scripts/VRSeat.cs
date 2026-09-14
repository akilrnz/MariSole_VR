using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Reusable VR seat interaction. The right-controller A button (or E while
/// testing in the Editor) toggles between sitting and standing.
/// </summary>
[DisallowMultipleComponent]
public sealed class VRSeat : MonoBehaviour
{
    [Header("Seat Setup")]
    [SerializeField] private Transform seatAnchor;
    [SerializeField, Min(0.5f)] private float interactionDistance = 1.8f;
    [SerializeField, Min(0.5f)] private float maximumHeightDifference = 2f;

    [Header("Prompt")]
    [SerializeField] private string sitPrompt = "Press A to Sit";
    [SerializeField] private string standPrompt = "Press A to Stand Up";
    [SerializeField, Min(0.5f)] private float promptDistance = 1.15f;
    [SerializeField] private float promptVerticalOffset = -0.18f;

    private static VRSeat activeSeat;

    private readonly List<Behaviour> disabledLocomotion = new();
    private InputAction sitStandAction;
    private XROrigin xrOrigin;
    private Camera playerCamera;
    private GameObject promptRoot;
    private TMP_Text promptLabel;
    private Vector3 savedOriginPosition;
    private Quaternion savedOriginRotation;
    private bool isSeated;

    public Transform SeatAnchor => seatAnchor;
    public bool IsSeated => isSeated;

    public void Configure(Transform anchor) => seatAnchor = anchor;

    private void Awake()
    {
        sitStandAction = new InputAction("Sit or Stand", InputActionType.Button);
        sitStandAction.AddBinding("<XRController>{RightHand}/primaryButton");
        sitStandAction.AddBinding("<Keyboard>/e");
        CreatePrompt();
    }

    private void OnEnable() => sitStandAction?.Enable();

    private void OnDisable()
    {
        sitStandAction?.Disable();
        if (promptRoot != null)
            promptRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (activeSeat == this)
            StandUp();
        sitStandAction?.Dispose();
        if (promptRoot != null)
            Destroy(promptRoot);
    }

    private void Update()
    {
        ResolvePlayer();
        if (playerCamera == null || xrOrigin == null || seatAnchor == null)
        {
            SetPromptVisible(false);
            return;
        }

        if (activeSeat != null && activeSeat != this)
        {
            SetPromptVisible(false);
            return;
        }

        bool nearby = IsPlayerNearby();
        bool shouldShow = isSeated || nearby;
        SetPromptVisible(shouldShow);
        if (!shouldShow)
            return;

        promptLabel.text = isSeated ? standPrompt : sitPrompt;
        PositionPrompt();

        if (sitStandAction.WasPressedThisFrame())
        {
            if (isSeated)
                StandUp();
            else
                SitDown();
        }
    }

    private bool IsPlayerNearby()
    {
        Vector3 difference = playerCamera.transform.position - seatAnchor.position;
        float planarDistance = new Vector2(difference.x, difference.z).magnitude;
        return planarDistance <= interactionDistance &&
               Mathf.Abs(difference.y) <= maximumHeightDifference;
    }

    private void SitDown()
    {
        if (activeSeat != null || xrOrigin == null || playerCamera == null)
            return;

        activeSeat = this;
        isSeated = true;
        savedOriginPosition = xrOrigin.transform.position;
        savedOriginRotation = xrOrigin.transform.rotation;

        float yawDelta = Mathf.DeltaAngle(
            playerCamera.transform.eulerAngles.y,
            seatAnchor.eulerAngles.y);
        xrOrigin.transform.RotateAround(
            playerCamera.transform.position,
            Vector3.up,
            yawDelta);
        xrOrigin.MoveCameraToWorldLocation(seatAnchor.position);
        SetLocomotionEnabled(false);
    }

    private void StandUp()
    {
        if (!isSeated)
            return;

        SetLocomotionEnabled(true);
        if (xrOrigin != null)
            xrOrigin.transform.SetPositionAndRotation(savedOriginPosition, savedOriginRotation);

        isSeated = false;
        if (activeSeat == this)
            activeSeat = null;
    }

    private void SetLocomotionEnabled(bool enabled)
    {
        if (enabled)
        {
            foreach (Behaviour behaviour in disabledLocomotion)
                if (behaviour != null)
                    behaviour.enabled = true;
            disabledLocomotion.Clear();
            return;
        }

        disabledLocomotion.Clear();
        foreach (Behaviour behaviour in xrOrigin.GetComponentsInChildren<Behaviour>(true))
        {
            if (behaviour == null || !behaviour.enabled || !IsMovementProvider(behaviour))
                continue;

            behaviour.enabled = false;
            disabledLocomotion.Add(behaviour);
        }
    }

    private static bool IsMovementProvider(Behaviour behaviour)
    {
        for (System.Type type = behaviour.GetType(); type != null; type = type.BaseType)
        {
            if (type.Name.Contains("MoveProvider") ||
                type.Name.Contains("TeleportationProvider"))
            {
                return true;
            }
        }

        return false;
    }

    private void ResolvePlayer()
    {
        playerCamera ??= Camera.main;
        xrOrigin ??= playerCamera != null
            ? playerCamera.GetComponentInParent<XROrigin>()
            : FindFirstObjectByType<XROrigin>();

        if (playerCamera == null && xrOrigin != null)
            playerCamera = xrOrigin.Camera;
    }

    private void CreatePrompt()
    {
        promptRoot = new GameObject(
            $"{name} Seat Prompt",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(Image));

        Canvas canvas = promptRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 150;

        RectTransform promptRect = promptRoot.GetComponent<RectTransform>();
        promptRect.sizeDelta = new Vector2(390f, 110f);
        promptRect.localScale = Vector3.one * 0.0014f;

        CanvasScaler scaler = promptRoot.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;

        Image background = promptRoot.GetComponent<Image>();
        background.color = new Color(0.94f, 0.87f, 0.72f, 0.97f);
        background.raycastTarget = false;

        GameObject textObject = new(
            "Prompt Text",
            typeof(RectTransform),
            typeof(TextMeshProUGUI));
        textObject.transform.SetParent(promptRoot.transform, false);
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(20f, 10f);
        textRect.offsetMax = new Vector2(-20f, -10f);

        promptLabel = textObject.GetComponent<TextMeshProUGUI>();
        promptLabel.text = sitPrompt;
        promptLabel.fontSize = 34f;
        promptLabel.fontStyle = FontStyles.Bold;
        promptLabel.alignment = TextAlignmentOptions.Center;
        promptLabel.color = new Color(0.24f, 0.12f, 0.055f, 1f);
        promptLabel.raycastTarget = false;

        promptRoot.SetActive(false);
    }

    private void PositionPrompt()
    {
        Transform cameraTransform = playerCamera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f)
            forward = Vector3.forward;

        promptRoot.transform.SetPositionAndRotation(
            cameraTransform.position +
            forward * promptDistance +
            Vector3.up * promptVerticalOffset,
            Quaternion.LookRotation(forward, Vector3.up));
    }

    private void SetPromptVisible(bool visible)
    {
        if (promptRoot != null && promptRoot.activeSelf != visible)
            promptRoot.SetActive(visible);
    }

    private void OnDrawGizmosSelected()
    {
        Transform anchor = seatAnchor != null ? seatAnchor : transform;
        Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.9f);
        Gizmos.DrawWireSphere(anchor.position, 0.18f);
        Gizmos.DrawLine(anchor.position, anchor.position + anchor.forward * 0.55f);
    }
}
