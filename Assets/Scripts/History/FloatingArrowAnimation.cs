using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gives a destination arrow a gentle, VR-friendly vertical bob.
/// </summary>
[DisallowMultipleComponent]
public sealed class FloatingArrowAnimation : MonoBehaviour
{
    [Tooltip("Maximum distance above and below the arrow's starting position.")]
    [SerializeField, Min(0f)] private float bobAmplitude = 0.2f;
    [SerializeField, Min(0.1f)] private float cycleSeconds = 1.8f;
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private bool rotate;
    [SerializeField] private float rotationDegreesPerSecond = 20f;

    private Vector3 startingWorldPosition;

    public void Configure(float amplitudeMeters, float secondsPerCycle)
    {
        bobAmplitude = Mathf.Max(0f, amplitudeMeters);
        cycleSeconds = Mathf.Max(0.1f, secondsPerCycle);
        rotate = false;
        if (isActiveAndEnabled)
            startingWorldPosition = transform.position;
    }

    public void SetAnchorPosition(Vector3 worldPosition)
    {
        startingWorldPosition = worldPosition;
        transform.position = worldPosition;
    }

    private void OnEnable() => startingWorldPosition = transform.position;

    private void LateUpdate()
    {
        float time = useUnscaledTime ? Time.unscaledTime : Time.time;
        float angle = time * Mathf.PI * 2f / cycleSeconds;
        // Animate in world metres. Several workshop arrows are children of
        // imported models with very small or non-uniform scales, which made a
        // local-space bob visually disappear.
        transform.position = startingWorldPosition +
                             Vector3.up * (Mathf.Sin(angle) * bobAmplitude);

        if (rotate)
        {
            float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            transform.Rotate(Vector3.up, rotationDegreesPerSecond * deltaTime, Space.Self);
        }
    }

    private void OnDisable() => transform.position = startingWorldPosition;
}

public static class WorkshopArrowUtility
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void HideAuthoredArrowsUntilRequested()
    {
        SceneManager.sceneLoaded -= HideArrowsOnWorkshopReload;
        SceneManager.sceneLoaded += HideArrowsOnWorkshopReload;
        HideSceneArrows();
    }

    private static void HideArrowsOnWorkshopReload(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Workshop Module")
            HideSceneArrows(scene);
    }

    private static void HideSceneArrows(Scene scene = default)
    {
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate == null || (scene.IsValid() && candidate.gameObject.scene != scene) ||
                candidate.name.IndexOf(
                    "arrow",
                    System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            Configure(candidate.gameObject);
            SetVisible(candidate.gameObject, false);
        }
    }

    public static void Configure(GameObject arrow, float amplitude = 0.06f, float cycle = 1.8f)
    {
        if (arrow == null)
            return;
        FloatingArrowAnimation bob = arrow.GetComponent<FloatingArrowAnimation>();
        if (bob == null) bob = arrow.AddComponent<FloatingArrowAnimation>();
        bob.Configure(amplitude, cycle);
        WorkshopArrowVisibilityState state = arrow.GetComponent<WorkshopArrowVisibilityState>();
        if (state == null) state = arrow.AddComponent<WorkshopArrowVisibilityState>();
        state.Initialize(bob);
        foreach (UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grab in
                 arrow.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(true))
            grab.enabled = false;
        foreach (Collider arrowCollider in arrow.GetComponentsInChildren<Collider>(true))
            arrowCollider.enabled = false;
        foreach (Rigidbody body in arrow.GetComponentsInChildren<Rigidbody>(true))
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = false;
        }
    }

    public static void SetVisible(GameObject arrow, bool visible)
    {
        if (arrow == null)
            return;
        WorkshopArrowVisibilityState state = arrow.GetComponent<WorkshopArrowVisibilityState>();
        if (state == null)
        {
            Configure(arrow);
            state = arrow.GetComponent<WorkshopArrowVisibilityState>();
        }
        state.SetVisible(visible && WorkshopGuidanceMode.IsGuided);
    }

    public static void ConfigureChildren(Transform root)
    {
        if (root == null)
            return;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child != root && child.name.IndexOf("arrow", System.StringComparison.OrdinalIgnoreCase) >= 0)
                Configure(child.gameObject);
    }

    public static void SetChildrenVisible(Transform root, bool visible)
    {
        if (root == null)
            return;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child != root && child.name.IndexOf("arrow", System.StringComparison.OrdinalIgnoreCase) >= 0)
                SetVisible(child.gameObject, visible);
    }
}

[DisallowMultipleComponent]
public sealed class WorkshopArrowVisibilityState : MonoBehaviour
{
    private Renderer[] renderers;
    private FloatingArrowAnimation bob;
    private bool desiredVisible;
    private float nextVisibilityCheck;

    public void Initialize(FloatingArrowAnimation animation)
    {
        bob = animation;
        renderers = GetComponentsInChildren<Renderer>(true);
        Apply();
    }

    public void SetVisible(bool visible)
    {
        desiredVisible = visible;
        Apply();
    }

    private void LateUpdate()
    {
        // Visibility changes are applied immediately below. Only occasionally
        // reconcile another scene component changing an arrow's renderer.
        if (Time.unscaledTime < nextVisibilityCheck) return;
        nextVisibilityCheck = Time.unscaledTime + 0.25f;
        Apply();
    }

    private void Apply()
    {
        renderers ??= GetComponentsInChildren<Renderer>(true);
        foreach (Renderer arrowRenderer in renderers)
            if (arrowRenderer != null && arrowRenderer.enabled != desiredVisible)
                arrowRenderer.enabled = desiredVisible;
        if (bob != null && bob.enabled != desiredVisible)
            bob.enabled = desiredVisible;
    }
}

public static class GuidedToolCue
{
    private static GuidedToolCueController controller;

    public static void Show(Transform target)
    {
        Show(target, true);
    }

    public static void Show(Transform target, bool highlightTarget)
    {
        if (!WorkshopGuidanceMode.IsGuided)
        {
            if (target == null) WorkshopUnguidedAssist.ClearSuggestion();
            else WorkshopUnguidedAssist.Suggest(target);
            return;
        }
        if (target == null)
        {
            Hide();
            return;
        }
        ResolveController()?.Show(target, highlightTarget);
    }

    public static void ShowAt(Transform target, Vector3 worldAnchor, float scaleMultiplier = 1f)
    {
        if (!WorkshopGuidanceMode.IsGuided) { Show(target, false); return; }
        if (target == null) { Hide(); return; }
        ResolveController()?.Show(target, false, target.InverseTransformPoint(worldAnchor), scaleMultiplier);
    }

    public static void ShowByName(params string[] names)
    {
        ShowByName(true, names);
    }

    public static void ShowByNameWithoutGlow(params string[] names)
    {
        ShowByName(false, names);
    }

    private static void ShowByName(bool highlightTarget, params string[] names)
    {
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            foreach (string requested in names)
            {
                if (candidate != null && candidate.name.Equals(
                        requested,
                        System.StringComparison.OrdinalIgnoreCase))
                {
                    Show(candidate, highlightTarget);
                    return;
                }
            }
        }
        Hide();
    }

    public static void Hide()
    {
        WorkshopUnguidedAssist.ClearSuggestion();
        if (controller != null)
            controller.Hide();
    }

    public static void HideFor(Transform target)
    {
        if (target != null) WorkshopUnguidedAssist.ClearSuggestion(target);
        if (controller != null && target != null)
            controller.HideFor(target);
    }

    private static GuidedToolCueController ResolveController()
    {
        if (controller != null)
            return controller;

        Transform materialArrow = null;
        Transform fallback = null;
        foreach (Transform candidate in Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate == null || candidate.name.IndexOf(
                    "arrow",
                    System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            fallback ??= candidate;
            if (candidate.name.Equals("MaterialArrow", System.StringComparison.OrdinalIgnoreCase))
            {
                materialArrow = candidate;
                break;
            }
        }

        if (materialArrow == null && fallback != null)
        {
            GameObject copy = Object.Instantiate(fallback.gameObject);
            copy.name = "MaterialArrow (Runtime Fallback)";
            materialArrow = copy.transform;
        }
        if (materialArrow == null)
            return null;

        // The authored arrow may live under a proximity/LOD-controlled parent.
        // Keep the reusable pointer at scene root so it remains visible from afar.
        materialArrow.SetParent(null, true);
        materialArrow.gameObject.SetActive(true);
        controller = materialArrow.GetComponent<GuidedToolCueController>();
        if (controller == null) controller = materialArrow.gameObject.AddComponent<GuidedToolCueController>();
        controller.Initialize();
        return controller;
    }
}

[DisallowMultipleComponent]
public sealed class GuidedToolCueController : MonoBehaviour
{
    private Transform target;
    private Renderer[] targetRenderers = System.Array.Empty<Renderer>();
    private UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable targetGrab;
    private FloatingArrowAnimation bob;
    private MaterialPropertyBlock glowBlock;
    private bool highlightTarget;
    private Vector3? fixedLocalAnchor;
    private Vector3 originalScale;

    public void Initialize()
    {
        glowBlock ??= new MaterialPropertyBlock();
        originalScale = transform.localScale;
        WorkshopArrowUtility.Configure(gameObject, 0.065f, 1.55f);
        bob = GetComponent<FloatingArrowAnimation>();
        WorkshopArrowUtility.SetVisible(gameObject, false);
    }

    public void Show(Transform requestedTarget, bool shouldHighlightTarget = true,
        Vector3? localAnchor = null, float scaleMultiplier = 1f)
    {
        ClearGlow();
        target = requestedTarget;
        highlightTarget = shouldHighlightTarget;
        fixedLocalAnchor = localAnchor;
        transform.localScale = originalScale * scaleMultiplier;
        if (!fixedLocalAnchor.HasValue)
            targetRenderers = target.GetComponentsInChildren<Renderer>(true);
        targetGrab = fixedLocalAnchor.HasValue ? null :
            target.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(true) ??
            target.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(true);
        WorkshopArrowUtility.SetVisible(gameObject, true);
        UpdateArrowPosition();
    }

    public void Hide()
    {
        ClearGlow();
        target = null;
        targetGrab = null;
        fixedLocalAnchor = null;
        highlightTarget = false;
        transform.localScale = originalScale;
        WorkshopArrowUtility.SetVisible(gameObject, false);
    }

    public void HideFor(Transform requestedTarget)
    {
        if (target == requestedTarget) Hide();
    }

    private void Update()
    {
        if (target == null)
            return;
        if (targetGrab != null && targetGrab.isSelected)
        {
            Hide();
            return;
        }
        UpdateArrowPosition();
        if (!highlightTarget)
            return;

        float pulse = 0.22f + (Mathf.Sin(Time.unscaledTime * 5f) + 1f) * 0.10f;
        Color glow = Color.Lerp(Color.white, new Color(1f, 0.72f, 0.12f, 1f), pulse);
        glowBlock.Clear();
        glowBlock.SetColor("_BaseColor", glow);
        glowBlock.SetColor("_Color", glow);
        glowBlock.SetColor("_EmissionColor", glow * 0.7f);
        foreach (Renderer targetRenderer in targetRenderers)
            if (targetRenderer != null)
                targetRenderer.SetPropertyBlock(glowBlock);
    }

    private void UpdateArrowPosition()
    {
        if (fixedLocalAnchor.HasValue)
        {
            bob?.SetAnchorPosition(target.TransformPoint(fixedLocalAnchor.Value));
            return;
        }
        Bounds bounds = default;
        bool found = false;
        foreach (Renderer targetRenderer in targetRenderers)
        {
            if (targetRenderer == null || !targetRenderer.enabled || !targetRenderer.gameObject.activeInHierarchy ||
                !targetRenderer.transform.IsChildOf(target))
                continue;
            if (!found) { bounds = targetRenderer.bounds; found = true; }
            else bounds.Encapsulate(targetRenderer.bounds);
        }
        Vector3 anchor = found
            ? new Vector3(bounds.center.x, bounds.max.y + 0.16f, bounds.center.z)
            : target.position + Vector3.up * 0.18f;
        bob?.SetAnchorPosition(anchor);
    }

    private void ClearGlow()
    {
        if (highlightTarget)
            foreach (Renderer targetRenderer in targetRenderers)
                if (targetRenderer != null)
                    targetRenderer.SetPropertyBlock(null);
        targetRenderers = System.Array.Empty<Renderer>();
    }
}
