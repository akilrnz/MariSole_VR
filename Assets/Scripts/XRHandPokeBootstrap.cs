using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Ensures every XROrigin in every loaded scene has left and right hand poke
/// interaction aligned with the animated index fingertips.
/// </summary>
public static class XRHandPokeBootstrap
{
    private const string LeftControllerName = "Left Controller";
    private const string RightControllerName = "Right Controller";
    private const string LeftTipBone = "hands:b_l_index_ignore";
    private const string RightTipBone = "hands:b_r_index_ignore";
    private const string LeftPointName = "Left Hand Index Poke Point";
    private const string RightPointName = "Right Hand Index Poke Point";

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
        ConfigureAllPlayers();
        if (subscribed)
            return;

        SceneManager.sceneLoaded += OnSceneLoaded;
        subscribed = true;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) =>
        ConfigureAllPlayers();

    public static void ConfigureAllPlayers()
    {
        XROrigin[] players = UnityEngine.Object.FindObjectsByType<XROrigin>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (XROrigin player in players)
        {
            if (player == null)
                continue;

            ConfigureHand(
                player,
                InteractorHandedness.Left,
                LeftControllerName,
                LeftTipBone,
                LeftPointName);

            ConfigureHand(
                player,
                InteractorHandedness.Right,
                RightControllerName,
                RightTipBone,
                RightPointName);
        }
    }

    private static void ConfigureHand(
        XROrigin player,
        InteractorHandedness handedness,
        string controllerName,
        string fingertipBoneName,
        string pokePointName)
    {
        Transform controller = FindDescendant(player.transform, controllerName);
        if (controller == null)
            return;

        XRControllerHandAnimationDriver animationDriver =
            ConfigureHandAnimation(controller, handedness);

        Transform fingertip = FindDescendant(controller, fingertipBoneName) ??
                              FindDescendant(player.transform, fingertipBoneName);

        XRPokeInteractor poke = FindPokeInteractor(controller, handedness);
        if (poke == null)
            poke = CreatePokeInteractor(controller, handedness);

        if (poke == null)
            return;

        Transform pokePoint = fingertip != null
            ? GetOrCreatePoint(fingertip, pokePointName, Vector3.zero)
            : GetOrCreatePoint(
                controller,
                pokePointName + " (Controller Fallback)",
                new Vector3(0f, 0f, 0.075f));

        poke.handedness = handedness;
        poke.attachTransform = pokePoint;
        poke.pokeDepth = 0.08f;
        poke.pokeWidth = 0.012f;
        poke.pokeSelectWidth = 0.018f;
        poke.pokeHoverRadius = 0.02f;
        poke.pokeInteractionOffset = 0.003f;
        poke.enableUIInteraction = true;
        poke.clickUIOnDown = true;
        poke.requirePokeFilter = true;
        poke.gameObject.SetActive(true);

        if (animationDriver != null)
            animationDriver.SetPokeInteractor(poke);

        XRInteractionGroup group = controller.GetComponent<XRInteractionGroup>();
        if (group != null && poke.containingGroup == null)
            group.AddGroupMember(poke);
    }

    private static XRControllerHandAnimationDriver ConfigureHandAnimation(
        Transform controller,
        InteractorHandedness handedness)
    {
        Animator animator = controller.GetComponentInChildren<Animator>(true);
        if (animator == null)
            return null;

        // Hand meshes can leave the headset camera frustum briefly while poking.
        // Keep their bones updating so the pose does not freeze when they return.
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        XRControllerHandAnimationDriver driver =
            animator.GetComponent<XRControllerHandAnimationDriver>();
        if (driver == null)
            driver = animator.gameObject.AddComponent<XRControllerHandAnimationDriver>();

        driver.Configure(
            animator,
            handedness == InteractorHandedness.Left
                ? XRNode.LeftHand
                : XRNode.RightHand);

        return driver;
    }

    private static XRPokeInteractor FindPokeInteractor(
        Transform controller,
        InteractorHandedness handedness)
    {
        XRPokeInteractor[] pokes = controller.GetComponentsInChildren<XRPokeInteractor>(true);
        foreach (XRPokeInteractor poke in pokes)
        {
            if (poke != null &&
                (poke.handedness == handedness || poke.handedness == InteractorHandedness.None))
            {
                return poke;
            }
        }
        return null;
    }

    private static XRPokeInteractor CreatePokeInteractor(
        Transform controller,
        InteractorHandedness handedness)
    {
        GameObject interactorObject = new(
            handedness == InteractorHandedness.Left
                ? "Left Hand Poke Interactor (Auto)"
                : "Right Hand Poke Interactor (Auto)");
        interactorObject.transform.SetParent(controller, false);
        return interactorObject.AddComponent<XRPokeInteractor>();
    }

    private static Transform GetOrCreatePoint(
        Transform parent,
        string pointName,
        Vector3 localPosition)
    {
        Transform point = parent.Find(pointName);
        if (point == null)
        {
            GameObject pointObject = new(pointName);
            point = pointObject.transform;
            point.SetParent(parent, false);
        }

        point.localPosition = localPosition;
        point.localRotation = Quaternion.identity;
        point.localScale = Vector3.one;
        return point;
    }

    private static Transform FindDescendant(Transform root, string objectName)
    {
        if (root == null)
            return null;

        Transform[] descendants = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform descendant in descendants)
        {
            if (descendant.name.Equals(objectName, StringComparison.OrdinalIgnoreCase))
                return descendant;
        }
        return null;
    }
}

/// <summary>
/// Drives the existing Grip/Trigger hand blend trees directly from the XR
/// controller. This runtime fallback makes the animated hands work even when a
/// scene's serialized InputActionProperty references are missing or disabled.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class XRControllerHandAnimationDriver : MonoBehaviour
{
    private static readonly int GripParameter = Animator.StringToHash("Grip");
    private static readonly int TriggerParameter = Animator.StringToHash("Trigger");

    [SerializeField] private Animator handAnimator;
    [SerializeField] private XRNode controllerNode = XRNode.RightHand;
    [SerializeField, Min(0f)] private float animationSpeed = 14f;
    [SerializeField] private XRPokeInteractor pokeInteractor;

    private InputDevice controllerDevice;
    private float displayedGrip;
    private float displayedTrigger;
    private Transform[] indexBones = Array.Empty<Transform>();
    private Quaternion[] extendedIndexRotations = Array.Empty<Quaternion>();
    private XRBaseInteractor[] controllerInteractors = Array.Empty<XRBaseInteractor>();
    private bool usePokePose;

    public void Configure(Animator animator, XRNode node)
    {
        handAnimator = animator;
        controllerNode = node;
        controllerDevice = default;
        CacheExtendedIndexPose();
        enabled = handAnimator != null;
    }

    public void SetPokeInteractor(XRPokeInteractor interactor)
    {
        pokeInteractor = interactor;
        Transform controller = interactor != null ? interactor.transform : transform;
        while (controller.parent != null &&
               !controller.name.Contains("Controller", StringComparison.OrdinalIgnoreCase))
        {
            controller = controller.parent;
        }

        controllerInteractors =
            controller.GetComponentsInChildren<XRBaseInteractor>(true);
    }

    private void Awake()
    {
        if (handAnimator == null)
            handAnimator = GetComponent<Animator>();
    }

    private void Update()
    {
        if (handAnimator == null)
            return;

        if (!controllerDevice.isValid)
            controllerDevice = InputDevices.GetDeviceAtXRNode(controllerNode);

        float grip = ReadAxis(CommonUsages.grip);
        float trigger = ReadAxis(CommonUsages.trigger);
        bool hoveringPokeTarget = pokeInteractor != null &&
                                  (pokeInteractor.hasHover || pokeInteractor.hasSelection);
        bool manualPoint = grip >= 0.55f &&
                           trigger <= 0.25f &&
                           !IsHoldingObject();
        usePokePose = hoveringPokeTarget || manualPoint;

        // Curl the middle, ring, little finger and thumb into a pointing pose.
        // LateUpdate restores only the index finger to its extended rotation.
        if (usePokePose)
        {
            grip = 1f;
            trigger = 0f;
        }

        float blend = 1f - Mathf.Exp(-animationSpeed * Time.unscaledDeltaTime);

        displayedGrip = Mathf.Lerp(displayedGrip, grip, blend);
        displayedTrigger = Mathf.Lerp(displayedTrigger, trigger, blend);

        handAnimator.SetFloat(GripParameter, displayedGrip);
        handAnimator.SetFloat(TriggerParameter, displayedTrigger);
    }

    private void LateUpdate()
    {
        if (!usePokePose || indexBones.Length != extendedIndexRotations.Length)
            return;

        for (int i = 0; i < indexBones.Length; i++)
        {
            if (indexBones[i] != null)
                indexBones[i].localRotation = extendedIndexRotations[i];
        }
    }

    private void CacheExtendedIndexPose()
    {
        string side = controllerNode == XRNode.LeftHand ? "l" : "r";
        string[] names =
        {
            $"hands:b_{side}_index1",
            $"hands:b_{side}_index2",
            $"hands:b_{side}_index3"
        };

        indexBones = new Transform[names.Length];
        extendedIndexRotations = new Quaternion[names.Length];
        Transform[] descendants = GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < names.Length; i++)
        {
            foreach (Transform descendant in descendants)
            {
                if (!descendant.name.Equals(names[i], StringComparison.OrdinalIgnoreCase))
                    continue;

                indexBones[i] = descendant;
                extendedIndexRotations[i] = descendant.localRotation;
                break;
            }
        }
    }

    private float ReadAxis(InputFeatureUsage<float> usage)
    {
        return controllerDevice.isValid &&
               controllerDevice.TryGetFeatureValue(usage, out float value)
            ? Mathf.Clamp01(value)
            : 0f;
    }

    private bool IsHoldingObject()
    {
        foreach (XRBaseInteractor interactor in controllerInteractors)
        {
            if (interactor != null &&
                interactor != pokeInteractor &&
                interactor.hasSelection)
            {
                return true;
            }
        }

        return false;
    }
}
