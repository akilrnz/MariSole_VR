using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class LeatherRespawn : MonoBehaviour
{
    public event Action LeatherGrabbed;
    public event Action LeatherPlaced;

    public Transform respawnPoint;
    public float respawnDelay = 5f;

    private LeatherSwitcher switcher;
    private LeatherSnapZone snapZone;
    private XRGrabInteractable grabInteractable;
    private Rigidbody rigidBody;

    private bool isHeld;
    private bool hasBeenGrabbed;
    private bool waitingForRespawn;
    private bool isConfirmed;
    private float dropTime;
    private bool interactionAllowed = true;
    private Coroutine fadeRoutine;
    private Transform originalParent;
    private Vector3 originalLocalPosition;
    private Quaternion originalLocalRotation;
    private Vector3 originalLocalScale;

    [SerializeField] private bool isPlaced;

    public bool IsHeld => isHeld;
    public bool IsPlaced => isPlaced;
    public bool IsConfirmed => isConfirmed;

    private void Awake()
    {
        originalParent = transform.parent;
        originalLocalPosition = transform.localPosition;
        originalLocalRotation = transform.localRotation;
        originalLocalScale = transform.localScale;
    }

    private void Start()
    {
        switcher = GetComponent<LeatherSwitcher>();
        grabInteractable = GetComponent<XRGrabInteractable>();
        rigidBody = GetComponent<Rigidbody>();
        snapZone = FindFirstObjectByType<LeatherSnapZone>();

        grabInteractable.selectEntered.AddListener(OnGrab);
        grabInteractable.selectExited.AddListener(OnRelease);

        ResetToMaterialTable(true);
    }

    private void Update()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (!waitingForRespawn || isHeld || isPlaced || isConfirmed)
            return;

        if (Time.time - dropTime >= respawnDelay)
            ResetToMaterialTable(true);
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        if (isPlaced || isConfirmed)
            return;

        isHeld = true;
        hasBeenGrabbed = true;
        waitingForRespawn = false;

        Collider selectedCollider = null;
        if (args.interactorObject is XRRayInteractor rayInteractor &&
            rayInteractor.TryGetCurrent3DRaycastHit(out RaycastHit hit))
        {
            selectedCollider = hit.collider;
        }

        if (switcher != null &&
            !switcher.SelectMaterial(
                selectedCollider,
                args.interactorObject.transform.position))
        {
            Debug.LogWarning("No leather material choice could be resolved.", this);
        }

        switcher?.SetHanging();
        snapZone?.SetGuideVisible(true);
        WorkshopSessionManager.Instance?.RecordEvent(
            "LeatherMaterialSelected",
            $"Selected {LeatherMaterialSelection.CurrentChoiceId}."
        );
        LeatherGrabbed?.Invoke();
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        isHeld = false;

        if (isPlaced || isConfirmed)
            return;

        snapZone?.SetGuideVisible(false);
        dropTime = Time.time;
        waitingForRespawn = true;
        SetDroppedPhysics();
    }

    public bool TrySnapTo(Transform snapPoint)
    {
        if (snapPoint == null || !hasBeenGrabbed || isHeld || isPlaced || isConfirmed)
            return false;

        waitingForRespawn = false;
        isPlaced = true;

        SetRestingPhysics();
        transform.SetPositionAndRotation(snapPoint.position, snapPoint.rotation);
        switcher?.SetPlaced();
        snapZone?.SetGuideVisible(false);
        grabInteractable.enabled = false;

        Debug.Log("Leather Snapped!");
        LeatherPlaced?.Invoke();
        return true;
    }

    public bool MarkConfirmed()
    {
        if (!isPlaced)
            return false;

        isConfirmed = true;
        waitingForRespawn = false;
        grabInteractable.enabled = false;
        SetRestingPhysics();
        snapZone?.SetGuideVisible(false);
        return true;
    }

    public void Respawn()
    {
        if (isHeld || isPlaced || isConfirmed)
            return;

        ResetToMaterialTable(true);
    }

    public void SetInteractionEnabled(bool isEnabled)
    {
        interactionAllowed = isEnabled;

        if (grabInteractable != null && !isPlaced && !isConfirmed)
            grabInteractable.enabled = isEnabled;
    }

    public void HideExcessAfterCutting()
    {
        waitingForRespawn = false;
        isHeld = false;
        interactionAllowed = false;
        grabInteractable.enabled = false;
        SetRestingPhysics();
        switcher?.HideAll();
        snapZone?.SetGuideVisible(false);
    }

    public void FadeOutExcess(float duration, Action onComplete)
    {
        // A second Continue must never interrupt an in-progress material handoff.
        if (fadeRoutine != null)
            return;
        fadeRoutine = StartCoroutine(FadeOutRoutine(duration, onComplete));
    }

    private IEnumerator FadeOutRoutine(float duration, Action onComplete)
    {
        // Leather_Static can be an independent object on the tracing table;
        // fading the carrier hierarchy also targets the unselected swatches.
        GameObject placedSheet = switcher != null ? switcher.leatherStatic : null;
        Renderer[] renderers = placedSheet != null
            ? placedSheet.GetComponentsInChildren<Renderer>(false)
            : GetComponentsInChildren<Renderer>(false);
        var materials = new List<Material>();
        var startingColors = new List<Color>();
        var originalMaterials = new List<Material[]>(renderers.Length);

        try
        {
            foreach (Renderer renderer in renderers)
            {
                Material[] originals = renderer.sharedMaterials;
                originalMaterials.Add(originals);
                Material[] fading = new Material[originals.Length];
                for (int slot = 0; slot < originals.Length; slot++)
                {
                    if (originals[slot] == null)
                        continue;
                    // Explicitly own each fade clone. renderer.materials can
                    // return an existing instance also used by the cut pieces.
                    Material material = new(originals[slot])
                    {
                        name = originals[slot].name + " (Excess Fade)"
                    };
                    ConfigureTransparent(material);
                    fading[slot] = material;
                    materials.Add(material);
                    startingColors.Add(GetMaterialColor(material));
                }
                renderer.sharedMaterials = fading;
            }

            float elapsed = 0f;
            float safeDuration = Mathf.Max(0.05f, duration);
            while (elapsed < safeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = 1f - Mathf.Clamp01(elapsed / safeDuration);
                for (int i = 0; i < materials.Count; i++)
                {
                    Color color = startingColors[i];
                    color.a *= alpha;
                    SetMaterialColor(materials[i], color);
                }
                yield return null;
            }
            HideExcessAfterCutting();
        }
        finally
        {
            // Restore before the completion callback resolves the leather material.
            for (int i = 0; i < originalMaterials.Count; i++)
                if (renderers[i] != null)
                    renderers[i].sharedMaterials = originalMaterials[i];
            foreach (Material material in materials)
                if (material != null)
                    Destroy(material);
            fadeRoutine = null;
        }
        onComplete?.Invoke();
    }

    private static void ConfigureTransparent(Material material)
    {
        if (material == null)
            return;

        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend"))
            material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_AlphaClip"))
            material.SetFloat("_AlphaClip", 0f);
        if (material.HasProperty("_BlendModePreserveSpecular"))
            material.SetFloat("_BlendModePreserveSpecular", 0f);
        if (material.HasProperty("_SrcBlend"))
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend"))
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_SrcBlendAlpha"))
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (material.HasProperty("_DstBlendAlpha"))
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 0f);

        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.DisableKeyword("_ALPHAMODULATE_ON");
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetShaderPassEnabled("ShadowCaster", false);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    private static Color GetMaterialColor(Material material)
    {
        if (material.HasProperty("_BaseColor"))
            return material.GetColor("_BaseColor");
        return material.HasProperty("_Color")
            ? material.GetColor("_Color")
            : Color.white;
    }

    private static void SetMaterialColor(Material material, Color color)
    {
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        else if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
    }

    private void ResetToMaterialTable(bool moveToRespawnPoint)
    {
        waitingForRespawn = false;
        isHeld = false;
        hasBeenGrabbed = false;
        isPlaced = false;
        isConfirmed = false;

        SetRestingPhysics();

        if (moveToRespawnPoint && respawnPoint != null)
        {
            transform.SetParent(originalParent, true);
            transform.SetPositionAndRotation(
                respawnPoint.position,
                respawnPoint.rotation
            );
        }
        else if (moveToRespawnPoint)
        {
            transform.SetParent(originalParent, false);
            transform.localPosition = originalLocalPosition;
            transform.localRotation = originalLocalRotation;
            transform.localScale = originalLocalScale;
        }

        switcher?.ClearSelection();
        switcher?.SetChoices();
        snapZone?.SetGuideVisible(false);
        grabInteractable.enabled = interactionAllowed;
    }

    private void SetRestingPhysics()
    {
        if (!rigidBody.isKinematic)
        {
            rigidBody.linearVelocity = Vector3.zero;
            rigidBody.angularVelocity = Vector3.zero;
        }
        rigidBody.useGravity = false;
        rigidBody.isKinematic = true;
    }

    private void SetDroppedPhysics()
    {
        rigidBody.isKinematic = false;
        rigidBody.useGravity = true;
    }

    private void OnDestroy()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.RemoveListener(OnGrab);
        grabInteractable.selectExited.RemoveListener(OnRelease);
    }
}
