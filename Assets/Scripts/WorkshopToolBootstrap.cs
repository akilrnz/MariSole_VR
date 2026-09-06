using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Makes the models placed under a "Tools" object grabbable at runtime.
/// Scissors are also supported when they are placed directly in the scene.
/// </summary>
public static class WorkshopToolBootstrap
{
    private static bool subscribed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        if (subscribed)
            SceneManager.sceneLoaded -= OnSceneLoaded;

        subscribed = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        ConfigureSceneTools();

        if (subscribed)
            return;

        SceneManager.sceneLoaded += OnSceneLoaded;
        subscribed = true;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ConfigureSceneTools();
    }

    private static void ConfigureSceneTools()
    {
        Transform[] transforms = UnityEngine.Object.FindObjectsByType<Transform>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        var toolRoots = new HashSet<GameObject>();

        foreach (Transform candidate in transforms)
        {
            if (candidate == null)
                continue;

            if (candidate.name.Equals("Tools", StringComparison.OrdinalIgnoreCase) ||
                candidate.name.Equals("ToolsGrabbingTable", StringComparison.OrdinalIgnoreCase))
            {
                for (int childIndex = 0; childIndex < candidate.childCount; childIndex++)
                    toolRoots.Add(candidate.GetChild(childIndex).gameObject);
            }

            if (IsScissors(candidate.name) || IsGlueBrush(candidate.name))
                toolRoots.Add(ResolveToolRoot(candidate));
        }

        foreach (GameObject toolRoot in toolRoots)
            ConfigureTool(toolRoot);
    }

    private static bool IsScissors(string objectName)
    {
        return objectName.IndexOf("scissor", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsGlueBrush(string objectName)
    {
        return objectName.IndexOf("paintbrush", StringComparison.OrdinalIgnoreCase) >= 0 ||
               objectName.IndexOf("gluebrush", StringComparison.OrdinalIgnoreCase) >= 0 ||
               objectName.IndexOf("glue brush", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Imported tools often use a named mesh below a separate Rigidbody root
    /// (for example GlueBrush/PaintBrush3v2). Configuring both objects creates
    /// nested rigidbodies, allowing the visible mesh to separate and fall away
    /// as soon as Play Mode begins. Always configure the existing physics root.
    /// </summary>
    private static GameObject ResolveToolRoot(Transform candidate)
    {
        Rigidbody parentBody = candidate.GetComponentInParent<Rigidbody>();
        if (parentBody != null)
            return parentBody.gameObject;

        Transform root = candidate;
        while (root.parent != null &&
               (IsScissors(root.parent.name) || IsGlueBrush(root.parent.name)))
        {
            root = root.parent;
        }

        return root.gameObject;
    }

    private static void ConfigureTool(GameObject toolRoot)
    {
        if (toolRoot == null)
            return;

        Rigidbody body = toolRoot.GetComponent<Rigidbody>();
        if (body == null)
            body = toolRoot.AddComponent<Rigidbody>();

        body.useGravity = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        if (!HasSolidCollider(toolRoot))
            AddBoundsCollider(toolRoot);

        XRGrabInteractable grabInteractable = toolRoot.GetComponent<XRGrabInteractable>();
        if (grabInteractable == null)
            grabInteractable = toolRoot.AddComponent<XRGrabInteractable>();

        // XRGrabInteractable does not always repopulate its collider list when
        // it is added at runtime. Register the active solid tool colliders
        // explicitly so controller hover/select can find the brush.
        if (grabInteractable.colliders.Count == 0)
        {
            foreach (Collider toolCollider in
                     toolRoot.GetComponentsInChildren<Collider>(true))
            {
                if (IsUsableGrabCollider(toolCollider))
                    grabInteractable.colliders.Add(toolCollider);
            }
        }

        WorkshopToolRecovery recovery =
            toolRoot.GetComponent<WorkshopToolRecovery>();
        if (recovery == null)
            recovery = toolRoot.AddComponent<WorkshopToolRecovery>();
        recovery.Configure();

        if (!IsScissors(toolRoot.name))
            return;

        Transform grabPoint = FindDescendant(toolRoot.transform, "GrabPoint");
        if (grabPoint != null)
        {
            grabInteractable.attachTransform = grabPoint;
            grabInteractable.useDynamicAttach = false;
        }
        else
        {
            Debug.LogWarning(
                "Scissors: no child named GrabPoint was found; using the model origin.",
                toolRoot);
        }

        ScissorsPrimaryButton scissors = toolRoot.GetComponent<ScissorsPrimaryButton>();
        if (scissors == null)
            scissors = toolRoot.AddComponent<ScissorsPrimaryButton>();

        scissors.Configure(grabInteractable);
    }

    private static Transform FindDescendant(Transform root, string objectName)
    {
        Transform[] descendants = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform descendant in descendants)
        {
            if (descendant != root &&
                descendant.name.Equals(objectName, StringComparison.OrdinalIgnoreCase))
            {
                return descendant;
            }
        }

        return null;
    }

    private static BoxCollider AddBoundsCollider(GameObject toolRoot)
    {
        Renderer[] renderers = toolRoot.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return null;

        Transform root = toolRoot.transform;
        bool hasBounds = false;
        Bounds localBounds = default;

        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                continue;

            Bounds worldBounds = renderer.bounds;
            Vector3 center = worldBounds.center;
            Vector3 extents = worldBounds.extents;

            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 worldCorner = center + Vector3.Scale(extents, new Vector3(x, y, z));
                Vector3 localCorner = root.InverseTransformPoint(worldCorner);

                if (!hasBounds)
                {
                    localBounds = new Bounds(localCorner, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(localCorner);
                }
            }
        }

        if (!hasBounds)
            return null;

        BoxCollider collider = toolRoot.AddComponent<BoxCollider>();
        collider.center = localBounds.center;
        collider.size = localBounds.size;
        return collider;
    }

    private static bool HasSolidCollider(GameObject toolRoot)
    {
        foreach (Collider toolCollider in
                 toolRoot.GetComponentsInChildren<Collider>(true))
        {
            if (IsUsableGrabCollider(toolCollider))
                return true;
        }
        return false;
    }

    private static bool IsUsableGrabCollider(Collider toolCollider)
    {
        return toolCollider != null &&
               toolCollider.enabled &&
               toolCollider.gameObject.activeInHierarchy &&
               !toolCollider.isTrigger;
    }
}

/// <summary>
/// Opens the imported 1_high and 2_high scissors blades when grabbed, then
/// closes them while the holding controller's index trigger is pressed.
/// </summary>
[DisallowMultipleComponent]
public sealed class ScissorsPrimaryButton : MonoBehaviour
{
    private const string ControllerResourceName = "ScissorsController";
    private const string UpperBladeState = "1_high|Scene";
    private const string LowerBladeState = "2_high|Scene";
    private const float ClosedAnimationAmount = 0f;
    private const float OpenAnimationAmount = 1f;

    [SerializeField, Min(0.1f)] private float animationSpeed = 5f;

    private XRGrabInteractable grabInteractable;
    private Animator scissorsAnimator;
    private InputDevice heldController;
    private XRNode heldNode;
    private bool isHeld;
    private bool isTriggerPressed;
    private float animationAmount;

    public bool IsHeld => isHeld;
    public bool IsTriggerPressed => isTriggerPressed;
    public Transform CutPoint { get; private set; }

    public void SendHapticImpulse(float amplitude, float duration)
    {
        if (!isHeld || !heldController.isValid)
            return;

        if (!heldController.TryGetHapticCapabilities(out HapticCapabilities capabilities) ||
            !capabilities.supportsImpulse)
        {
            return;
        }

        heldController.SendHapticImpulse(
            0u,
            Mathf.Clamp01(amplitude),
            Mathf.Max(0f, duration));
    }

    public void Configure(XRGrabInteractable interactable)
    {
        if (grabInteractable != interactable)
        {
            Unsubscribe();
            grabInteractable = interactable;
            Subscribe();
        }

        SetupAnimator();
        SetupCutPoint();
        ApplyAnimation();
    }

    private void OnEnable()
    {
        if (grabInteractable == null)
            grabInteractable = GetComponent<XRGrabInteractable>();

        Subscribe();
        SetupAnimator();
        SetupCutPoint();
    }

    private void OnDisable()
    {
        Unsubscribe();
        isHeld = false;
        isTriggerPressed = false;
        heldController = default;
    }

    private void Update()
    {
        if (!isHeld)
            return;

        isTriggerPressed = ReadIndexTrigger();
        float targetAmount = isTriggerPressed
            ? ClosedAnimationAmount
            : OpenAnimationAmount;
        float nextAmount = Mathf.MoveTowards(
            animationAmount,
            targetAmount,
            animationSpeed * Time.deltaTime);

        if (Mathf.Approximately(nextAmount, animationAmount))
            return;

        animationAmount = nextAmount;
        ApplyAnimation();
    }

    private void Subscribe()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.RemoveListener(OnGrabbed);
        grabInteractable.selectExited.RemoveListener(OnReleased);
        grabInteractable.selectEntered.AddListener(OnGrabbed);
        grabInteractable.selectExited.AddListener(OnReleased);
    }

    private void Unsubscribe()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.RemoveListener(OnGrabbed);
        grabInteractable.selectExited.RemoveListener(OnReleased);
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        isHeld = true;
        heldNode = args.interactorObject.handedness == InteractorHandedness.Left
            ? XRNode.LeftHand
            : XRNode.RightHand;
        heldController = InputDevices.GetDeviceAtXRNode(heldNode);

        // Start opening as soon as the grip picks up the scissors.
        animationAmount = ClosedAnimationAmount;
        ApplyAnimation();
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        isHeld = false;
        isTriggerPressed = false;
        heldController = default;
    }

    private bool ReadIndexTrigger()
    {
        if (!heldController.isValid)
            heldController = InputDevices.GetDeviceAtXRNode(heldNode);

        return heldController.TryGetFeatureValue(
            CommonUsages.triggerButton,
            out bool triggerPressed) && triggerPressed;
    }

    private void SetupAnimator()
    {
        scissorsAnimator = GetComponent<Animator>();
        if (scissorsAnimator == null)
            scissorsAnimator = gameObject.AddComponent<Animator>();

        if (scissorsAnimator.runtimeAnimatorController == null)
        {
            scissorsAnimator.runtimeAnimatorController =
                Resources.Load<RuntimeAnimatorController>(ControllerResourceName);
        }

        if (scissorsAnimator.runtimeAnimatorController == null)
        {
            Debug.LogError(
                "Scissors: Resources/ScissorsController could not be loaded.",
                this);
            return;
        }

        scissorsAnimator.applyRootMotion = false;
        scissorsAnimator.speed = 0f;
    }

    private void SetupCutPoint()
    {
        if (CutPoint != null)
            return;

        Transform[] descendants = GetComponentsInChildren<Transform>(true);
        foreach (Transform descendant in descendants)
        {
            if (descendant != transform &&
                descendant.name.Equals("CutPoint", StringComparison.OrdinalIgnoreCase))
            {
                CutPoint = descendant;
                return;
            }
        }

        GameObject automaticPoint = new("CutPoint (Auto)");
        CutPoint = automaticPoint.transform;
        CutPoint.SetParent(transform, false);

        Renderer[] bladeRenderers = GetComponentsInChildren<Renderer>(true);
        if (bladeRenderers.Length > 0)
        {
            Vector3 averageCenter = Vector3.zero;
            foreach (Renderer bladeRenderer in bladeRenderers)
                averageCenter += bladeRenderer.bounds.center;

            averageCenter /= bladeRenderers.Length;
            CutPoint.position = averageCenter;
        }

        Debug.LogWarning(
            "Scissors: no child named CutPoint was found. An automatic fallback " +
            "was created; place a CutPoint between the blades for accurate cutting.",
            this);
    }

    private void ApplyAnimation()
    {
        if (scissorsAnimator == null || scissorsAnimator.runtimeAnimatorController == null)
            return;

        scissorsAnimator.Play(UpperBladeState, 0, animationAmount);

        if (scissorsAnimator.layerCount > 1)
            scissorsAnimator.Play(LowerBladeState, 1, animationAmount);

        scissorsAnimator.Update(0f);
    }
}
