using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Adds one consistent hover name and glow to meaningful workshop pickups,
/// including objects that are created later by a workflow step.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkshopItemHoverLabelSystem : MonoBehaviour
{
    private const float ScanInterval = 0.5f;
    private float nextScan;
    private WorkshopHoverLabelPresenter presenter;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSceneSubscription()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneSubscription()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        bool isWorkshop = false;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<WorkshopItemHoverLabelSystem>(true) != null) return;
            if (root.GetComponentInChildren<LeatherWorkflow>(true) != null) isWorkshop = true;
        }
        if (!isWorkshop) return;

        // Play Again loads a new scene inside the same application run;
        // recreate the scene-owned presenter on every workshop load.
        GameObject system = new("Workshop Item Hover Labels");
        SceneManager.MoveGameObjectToScene(system, scene);
        system.AddComponent<WorkshopItemHoverLabelSystem>();
    }

    private void Awake()
    {
        presenter = WorkshopHoverLabelPresenter.Create(transform);
        ScanForGrabbables();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextScan)
            return;
        nextScan = Time.unscaledTime + ScanInterval;
        ScanForGrabbables();
    }

    private void ScanForGrabbables()
    {
        foreach (XRGrabInteractable grab in FindObjectsByType<XRGrabInteractable>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (grab == null || grab.gameObject.scene != gameObject.scene ||
                grab.GetComponent<LeatherMaterialHoverController>() != null)
                continue;

            WorkshopItemHoverLabel hover = grab.GetComponent<WorkshopItemHoverLabel>();
            if ((hover != null && hover.IsConfiguredFor(presenter)) ||
                !TryResolveDisplayName(grab, out string displayName)) continue;
            hover ??= grab.gameObject.AddComponent<WorkshopItemHoverLabel>();
            hover.Configure(displayName, presenter);
        }
    }

    private static bool TryResolveDisplayName(XRGrabInteractable grab, out string label)
    {
        label = null;
        if (grab == null)
            return false;

        CutPatternPiece piece = grab.GetComponent<CutPatternPiece>();
        if (piece != null)
        {
            string id = Normalize(piece.PatternId);
            label = id.Contains("shoepart1") ? "Toe Cap Pattern" :
                    id.Contains("shoepart2") ? "Left Quarter Pattern" :
                    id.Contains("shoepart3") ? "Right Quarter Pattern" :
                    "Leather Pattern Piece";
            return true;
        }

        string name = Normalize(grab.name);
        string path = Normalize(GetPath(grab.transform));

        if (name.Contains("shoebrush")) label = "Shoe Brush";
        else if (name.Contains("wipingcloth") || name.Contains("polishingcloth")) label = "Wiping Cloth";
        else if (name.Contains("chalk")) label = "Chalk";
        else if (name.Contains("scissor")) label = "Scissors";
        else if (name.Contains("gluebrush") || name.Contains("rugbybrush")) label = "Glue Brush";
        else if (name.Contains("rugby") || name.Contains("adhesive")) label = "Rugby Adhesive";
        else if (name.Contains("lastingplier") || name.Contains("leatherplier")) label = "Lasting Pliers";
        else if (name.Contains("hammer")) label = "Hammer";
        else if (name.Contains("nail")) label = "Nail";
        else if (name.Contains("spool")) label = "Thread Spool";
        else if (name.Contains("patterntray")) label = "Pattern Tray";
        else if (name.Contains("midsole")) label = "Midsole";
        else if (name.Contains("outsole")) label = "Outsole";
        else if (name.Contains("insole")) label = "Insole";
        else if (name.Contains("tissuepaper") && !path.Contains("shoebox/tissuepaperin")) label = "Tissue Paper";
        else if (name.Contains("shoelace") || name.Contains("lacetip")) label = "Shoelace";
        else if (name.Contains("polishlid")) label = "Shoe Polish Lid";
        else if (name.Contains("shoepolish") || name == "polish") label = "Shoe Polish";
        else if (name.Contains("shoelastdirect") || name == "shoelast") label = "Shoe Last";
        else if (name.Contains("gluedupper") || name.Contains("bondedupper")) label = "Glued Upper";
        else if (name == "leftstitchedupper") label = "Left Stitched Upper";
        else if (name == "rightstitchedupper") label = "Right Stitched Upper";
        else if (name.Contains("stitchedupper") || name.Contains("stitchupper")) label = "Stitched Upper";
        else if (name.Contains("lastedshoe")) label = "Lasted Shoe";
        else if (name.Contains("oxfordfinal") || name.Contains("finishedshoe")) label = "Finished Shoe";
        else if (name == "lid" && path.Contains("shoebox")) label = "Shoebox Lid";

        return !string.IsNullOrWhiteSpace(label);
    }

    private static string GetPath(Transform target)
    {
        string result = target.name;
        for (Transform parent = target.parent; parent != null; parent = parent.parent)
            result = parent.name + "/" + result;
        return result;
    }

    private static string Normalize(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Replace("_", string.Empty)
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty)
                .ToLowerInvariant();
}

[DisallowMultipleComponent]
public sealed class WorkshopItemHoverLabel : MonoBehaviour
{
    private sealed class RendererState
    {
        public Renderer Renderer;
        public MaterialPropertyBlock Original;
    }

    private readonly List<RendererState> renderers = new();
    private XRGrabInteractable grab;
    private WorkshopHoverLabelPresenter presenter;
    private string displayName;
    private bool configured;

    public bool IsConfiguredFor(WorkshopHoverLabelPresenter labelPresenter) =>
        configured && presenter == labelPresenter;

    internal void SetDisplayName(string itemName) => displayName = itemName;

    public void Configure(string itemName, WorkshopHoverLabelPresenter labelPresenter)
    {
        displayName = itemName;
        presenter = labelPresenter;
        configured = true;
        CacheRenderers();
        Subscribe();
    }

    private void OnEnable()
    {
        if (configured)
            Subscribe();
    }

    private void OnDisable()
    {
        presenter?.Hide(this);
        SetGlow(false);
        Unsubscribe();
    }

    private void OnDestroy()
    {
        presenter?.Hide(this);
        SetGlow(false);
        Unsubscribe();
    }

    private void Subscribe()
    {
        grab ??= GetComponent<XRGrabInteractable>();
        if (grab == null)
            return;
        grab.hoverEntered.RemoveListener(OnHoverEntered);
        grab.hoverExited.RemoveListener(OnHoverExited);
        grab.selectEntered.RemoveListener(OnSelected);
        grab.hoverEntered.AddListener(OnHoverEntered);
        grab.hoverExited.AddListener(OnHoverExited);
        grab.selectEntered.AddListener(OnSelected);
    }

    private void Unsubscribe()
    {
        if (grab == null)
            return;
        grab.hoverEntered.RemoveListener(OnHoverEntered);
        grab.hoverExited.RemoveListener(OnHoverExited);
        grab.selectEntered.RemoveListener(OnSelected);
    }

    private void OnHoverEntered(HoverEnterEventArgs args)
    {
        // Another hand can hover an object that is already selected by the
        // first hand. A held item no longer needs an identification label.
        if (grab == null || grab.isSelected)
        {
            SetGlow(false);
            presenter?.Hide(this);
            return;
        }

        SetGlow(true);
        presenter?.Show(this, displayName, CalculateLabelPosition());
    }

    private void OnHoverExited(HoverExitEventArgs args)
    {
        SetGlow(false);
        presenter?.Hide(this);
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        SetGlow(false);
        presenter?.Hide(this);
    }

    private Vector3 CalculateLabelPosition()
    {
        bool found = false;
        Bounds bounds = default;
        foreach (RendererState state in renderers)
        {
            if (state.Renderer == null || !state.Renderer.enabled)
                continue;
            if (!found)
            {
                bounds = state.Renderer.bounds;
                found = true;
            }
            else bounds.Encapsulate(state.Renderer.bounds);
        }
        return found
            ? bounds.center + Vector3.up * (bounds.extents.y + 0.10f)
            : transform.position + Vector3.up * 0.12f;
    }

    private void CacheRenderers()
    {
        renderers.Clear();
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || renderer is LineRenderer ||
                renderer.GetComponentInParent<TracePoint>(true) != null)
                continue;
            MaterialPropertyBlock original = new();
            renderer.GetPropertyBlock(original);
            renderers.Add(new RendererState { Renderer = renderer, Original = original });
        }
    }

    private void SetGlow(bool enabled)
    {
        foreach (RendererState state in renderers)
        {
            Renderer renderer = state.Renderer;
            if (renderer == null)
                continue;
            if (!enabled)
            {
                renderer.SetPropertyBlock(state.Original);
                continue;
            }

            MaterialPropertyBlock block = new();
            renderer.GetPropertyBlock(block);
            Material material = renderer.sharedMaterial;
            Color baseColor = material != null && material.HasProperty("_BaseColor")
                ? material.GetColor("_BaseColor")
                : material != null && material.HasProperty("_Color")
                    ? material.color
                    : Color.white;
            Color bright = Color.Lerp(baseColor, Color.white, 0.32f);
            block.SetColor("_BaseColor", bright);
            block.SetColor("_Color", bright);
            block.SetColor("_EmissionColor", new Color(0.28f, 0.22f, 0.08f, 1f));
            renderer.SetPropertyBlock(block);
        }
    }
}

public sealed class WorkshopHoverLabelPresenter : MonoBehaviour
{
    private TMP_Text text;
    private WorkshopItemHoverLabel owner;

    public static WorkshopHoverLabelPresenter Create(Transform parent)
    {
        GameObject root = new("Shared Hover Name");
        root.transform.SetParent(parent, false);
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 100;
        RectTransform canvasRect = canvas.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(420f, 90f);
        canvasRect.localScale = Vector3.one * 0.00115f;

        GameObject labelObject = new("Name", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(root.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;

        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 38f;
        label.color = Color.white;
        label.enableWordWrapping = false;
        TMP_FontAsset fredoka = FindFredoka();
        if (fredoka != null)
            label.font = fredoka;
        label.outlineColor = new Color32(38, 20, 8, 255);
        label.outlineWidth = 0.22f;

        WorkshopHoverLabelPresenter presenter =
            root.AddComponent<WorkshopHoverLabelPresenter>();
        presenter.text = label;
        root.SetActive(false);
        return presenter;
    }

    public void Show(WorkshopItemHoverLabel requester, string value, Vector3 position)
    {
        if (requester == null || text == null)
            return;
        owner = requester;
        text.text = value;
        transform.position = position;
        gameObject.SetActive(true);
        FaceCamera();
    }

    public void Hide(WorkshopItemHoverLabel requester)
    {
        if (owner != requester)
            return;
        owner = null;
        gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (owner == null)
        {
            gameObject.SetActive(false);
            return;
        }
        FaceCamera();
    }

    private void FaceCamera()
    {
        Camera camera = Camera.main;
        if (camera == null)
            return;
        Vector3 direction = transform.position - camera.transform.position;
        if (direction.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(direction, camera.transform.up);
    }

    private static TMP_FontAsset FindFredoka()
    {
        foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (font != null && font.name.Contains("Fredoka", StringComparison.OrdinalIgnoreCase))
                return font;
        return null;
    }
}
