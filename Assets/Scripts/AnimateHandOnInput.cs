using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

public class AnimateHandOnInput : MonoBehaviour
{
    public InputActionProperty triggerValue;
    public InputActionProperty gripValue;

    public Animator handAnimator;

    private UnityEngine.XR.InputDevice controllerDevice;
    private XRNode controllerNode;

    private void Awake()
    {
        if (handAnimator == null)
            handAnimator = GetComponent<Animator>();

        string hierarchyName = GetHierarchyName().ToLowerInvariant();
        controllerNode = hierarchyName.Contains("left")
            ? XRNode.LeftHand
            : XRNode.RightHand;

        EnableAction(triggerValue);
        EnableAction(gripValue);
    }

    private void Update()
    {
        if (handAnimator == null)
            return;

        if (!controllerDevice.isValid)
            controllerDevice = InputDevices.GetDeviceAtXRNode(controllerNode);

        // Prefer the configured Input System actions, but retain an XR-device
        // fallback so the animation still works in scenes where those action
        // references were not enabled or were not serialized correctly.
        float trigger = Mathf.Max(
            ReadAction(triggerValue),
            ReadDeviceAxis(UnityEngine.XR.CommonUsages.trigger));
        float grip = Mathf.Max(
            ReadAction(gripValue),
            ReadDeviceAxis(UnityEngine.XR.CommonUsages.grip));

        handAnimator.SetFloat("Trigger", trigger);
        handAnimator.SetFloat("Grip", grip);
    }

    private static void EnableAction(InputActionProperty property)
    {
        if (property.action != null && !property.action.enabled)
            property.action.Enable();
    }

    private static float ReadAction(InputActionProperty property)
    {
        return property.action != null && property.action.enabled
            ? Mathf.Clamp01(property.action.ReadValue<float>())
            : 0f;
    }

    private float ReadDeviceAxis(InputFeatureUsage<float> usage)
    {
        return controllerDevice.isValid &&
               controllerDevice.TryGetFeatureValue(usage, out float value)
            ? Mathf.Clamp01(value)
            : 0f;
    }

    private string GetHierarchyName()
    {
        System.Text.StringBuilder names = new();
        Transform current = transform;
        while (current != null)
        {
            names.Append(current.name).Append('/');
            current = current.parent;
        }
        return names.ToString();
    }
}
