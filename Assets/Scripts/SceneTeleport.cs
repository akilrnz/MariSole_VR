using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Shows an XR-compatible confirmation HUD when the player enters the
/// Workshop teleporter, then loads the configured destination scene.
/// </summary>
public class SceneTeleport : MonoBehaviour
{
    [Header("Destination")]
    [SerializeField] private string sceneName = "WorkShop SImulation Module";

    [Header("Platform Marker")]
    [SerializeField] private GameObject arrowPrefab;
    [SerializeField] private Material arrowMaterial;
    [SerializeField] private float arrowHeight = 1.45f;
    [SerializeField] private float arrowWorldSize = 0.85f;

    [Header("Activation")]
    [SerializeField] private float activationRadius = 1.45f;
    [SerializeField] private float activationHeight = 2.75f;

    private const string HudName = "Process Testing Teleporter Confirmation";

    private Canvas confirmationHud;
    private Button yesButton;
    private Button noButton;
    private Transform arrowMarker;
    private Vector3 arrowBasePosition;
    private bool promptVisible;
    private bool declinedUntilExit;
    private bool loadingScene;

    private void Awake()
    {
        ConfigureTriggerVolume();
        EnsureXRUIEventSystem();
        CreateArrowMarker();
        CreateConfirmationHud();
    }

    private void ConfigureTriggerVolume()
    {
        Collider platformCollider = GetComponent<Collider>();
        if (platformCollider != null)
        {
            platformCollider.isTrigger = true;
        }

        // The visible TELEPORTER sphere is very flat, so give the XR Origin's
        // body/head a tall trigger volume without changing the visible mesh.
        BoxCollider trigger = gameObject.AddComponent<BoxCollider>();
        Vector3 scale = transform.lossyScale;
        trigger.isTrigger = true;
        trigger.center = new Vector3(0f, activationHeight / Mathf.Max(scale.y, 0.01f) * 0.5f, 0f);
        trigger.size = new Vector3(
            activationRadius * 2f / Mathf.Max(scale.x, 0.01f),
            activationHeight / Mathf.Max(scale.y, 0.01f),
            activationRadius * 2f / Mathf.Max(scale.z, 0.01f)
        );
    }

    private static void EnsureXRUIEventSystem()
    {
        XRUIInputModule xrInput = FindFirstObjectByType<XRUIInputModule>(
            FindObjectsInactive.Include
        );
        if (xrInput != null)
        {
            return;
        }

        GameObject eventObject;
        if (EventSystem.current != null)
        {
            eventObject = EventSystem.current.gameObject;
            BaseInputModule[] oldModules = eventObject.GetComponents<BaseInputModule>();
            foreach (BaseInputModule oldModule in oldModules)
            {
                oldModule.enabled = false;
            }
        }
        else
        {
            eventObject = new GameObject("XR UI EventSystem", typeof(EventSystem));
        }

        eventObject.AddComponent<XRUIInputModule>();
    }

    private void CreateArrowMarker()
    {
        if (arrowPrefab == null)
        {
            Debug.LogWarning("TELEPORTER has no arrow prefab assigned.", this);
            return;
        }

        GameObject markerRoot = new("TELEPORTER Arrow Marker");
        arrowMarker = markerRoot.transform;
        arrowBasePosition = transform.position + Vector3.up * arrowHeight;
        arrowMarker.position = arrowBasePosition;
        arrowMarker.rotation = Quaternion.Euler(0f, 0f, 90f);

        GameObject visual = Instantiate(arrowPrefab, arrowMarker);
        visual.name = "3D RightArrow Marker";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale = Vector3.one;

        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        if (arrowMaterial != null)
        {
            foreach (Renderer item in renderers)
            {
                item.sharedMaterial = arrowMaterial;
            }
        }

        if (TryGetRendererBounds(renderers, out Bounds bounds))
        {
            float largestSide = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (largestSide > 0.0001f)
            {
                visual.transform.localScale *= arrowWorldSize / largestSide;
                // Recalculate after scaling, then center the imported model on the marker.
                renderers = visual.GetComponentsInChildren<Renderer>(true);
                if (TryGetRendererBounds(renderers, out bounds))
                {
                    visual.transform.position += arrowMarker.position - bounds.center;
                }
            }
        }
    }

    private static bool TryGetRendererBounds(Renderer[] renderers, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer item in renderers)
        {
            if (!item.enabled)
            {
                continue;
            }

            if (!found)
            {
                bounds = item.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(item.bounds);
            }
        }

        return found;
    }

    private void CreateConfirmationHud()
    {
        GameObject canvasObject = new(
            HudName,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(TrackedDeviceGraphicRaycaster)
        );

        confirmationHud = canvasObject.GetComponent<Canvas>();
        confirmationHud.renderMode = RenderMode.WorldSpace;
        confirmationHud.sortingOrder = 100;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(720f, 390f);
        canvasRect.localScale = Vector3.one * 0.0015f;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;

        Image panel = CreateImage(
            canvasRect,
            "Panel",
            new Color(0.025f, 0.055f, 0.085f, 0.97f),
            Vector2.zero,
            new Vector2(700f, 370f),
            false
        );

        TextMeshProUGUI title = CreateText(
            panel.rectTransform,
            "Title",
            "ENTER PROCESS TESTING?",
            40f,
            new Vector2(0f, 115f),
            new Vector2(630f, 65f),
            new Color(0.98f, 0.76f, 0.20f)
        );
        title.fontStyle = FontStyles.Bold;

        CreateText(
            panel.rectTransform,
            "Message",
            "Proceed to the shoe-making process and tracing activity?",
            27f,
            new Vector2(0f, 38f),
            new Vector2(620f, 80f),
            Color.white
        );

        yesButton = CreateButton(
            panel.rectTransform,
            "Yes Button",
            "YES",
            new Vector2(-155f, -92f),
            new Color(0.08f, 0.62f, 0.38f)
        );
        noButton = CreateButton(
            panel.rectTransform,
            "No Button",
            "NO",
            new Vector2(155f, -92f),
            new Color(0.72f, 0.18f, 0.20f)
        );

        yesButton.onClick.AddListener(ConfirmTeleport);
        noButton.onClick.AddListener(CancelTeleport);
        canvasObject.SetActive(false);
    }

    private static Image CreateImage(
        Transform parent,
        string objectName,
        Color color,
        Vector2 anchoredPosition,
        Vector2 size,
        bool raycastTarget
    )
    {
        GameObject item = new(objectName, typeof(RectTransform), typeof(Image));
        RectTransform rect = item.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        Image image = item.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = raycastTarget;
        return image;
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        string objectName,
        string value,
        float fontSize,
        Vector2 anchoredPosition,
        Vector2 size,
        Color color
    )
    {
        GameObject item = new(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rect = item.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        TextMeshProUGUI text = item.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateButton(
        Transform parent,
        string objectName,
        string label,
        Vector2 anchoredPosition,
        Color color
    )
    {
        Image background = CreateImage(
            parent,
            objectName,
            color,
            anchoredPosition,
            new Vector2(230f, 90f),
            true
        );
        Button button = background.gameObject.AddComponent<Button>();
        button.targetGraphic = background;

        ColorBlock colors = button.colors;
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.25f);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = Color.Lerp(color, Color.black, 0.2f);
        button.colors = colors;

        TextMeshProUGUI text = CreateText(
            background.rectTransform,
            "Label",
            label,
            34f,
            Vector2.zero,
            new Vector2(210f, 70f),
            Color.white
        );
        text.fontStyle = FontStyles.Bold;
        return button;
    }

    private void Update()
    {
        Camera playerCamera = Camera.main;
        if (playerCamera != null)
        {
            Vector3 offset = playerCamera.transform.position - transform.position;
            float planarDistance = new Vector2(offset.x, offset.z).magnitude;
            bool inside = planarDistance <= activationRadius &&
                          Mathf.Abs(offset.y) <= activationHeight;

            if (inside && !promptVisible && !declinedUntilExit && !loadingScene)
            {
                ShowConfirmation();
            }
            else if (!inside)
            {
                declinedUntilExit = false;
            }
        }

        if (promptVisible && Keyboard.current != null)
        {
            if (Keyboard.current.yKey.wasPressedThisFrame ||
                Keyboard.current.enterKey.wasPressedThisFrame)
            {
                ConfirmTeleport();
            }
            else if (Keyboard.current.nKey.wasPressedThisFrame ||
                     Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                CancelTeleport();
            }
        }
    }

    private void LateUpdate()
    {
        if (arrowMarker != null)
        {
            float bob = Mathf.Sin(Time.unscaledTime * 2.5f) * 0.12f;
            arrowMarker.position = arrowBasePosition + Vector3.up * bob;
            arrowMarker.Rotate(Vector3.up, 35f * Time.unscaledDeltaTime, Space.World);
        }

        if (!promptVisible || confirmationHud == null || Camera.main == null)
        {
            return;
        }

        Transform cameraTransform = Camera.main.transform;
        Vector3 targetPosition = cameraTransform.position +
                                 cameraTransform.forward * 1.45f -
                                 cameraTransform.up * 0.08f;
        confirmationHud.transform.position = Vector3.Lerp(
            confirmationHud.transform.position,
            targetPosition,
            10f * Time.unscaledDeltaTime
        );
        confirmationHud.transform.rotation = cameraTransform.rotation;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (IsPlayerCollider(other) && !declinedUntilExit && !loadingScene)
        {
            ShowConfirmation();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!IsPlayerCollider(other))
        {
            return;
        }

        declinedUntilExit = false;
        if (promptVisible)
        {
            HideConfirmation();
        }
    }

    private static bool IsPlayerCollider(Collider other)
    {
        return other.GetComponentInParent<XROrigin>() != null ||
               other.GetComponentInParent<Camera>() != null ||
               other.CompareTag("Player");
    }

    private void ShowConfirmation()
    {
        if (confirmationHud == null || promptVisible)
        {
            return;
        }

        promptVisible = true;
        confirmationHud.gameObject.SetActive(true);

        if (Camera.main != null)
        {
            Transform cameraTransform = Camera.main.transform;
            confirmationHud.transform.position = cameraTransform.position +
                                                 cameraTransform.forward * 1.45f -
                                                 cameraTransform.up * 0.08f;
            confirmationHud.transform.rotation = cameraTransform.rotation;
        }

        yesButton.Select();
    }

    public void ConfirmTeleport()
    {
        if (loadingScene || MariSoleSceneLoader.IsLoading)
        {
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError(
                $"Cannot load teleporter destination '{sceneName}'. Add it to Build Settings.",
                this
            );
            return;
        }

        loadingScene = true;
        yesButton.interactable = false;
        noButton.interactable = false;
        MariSoleSceneLoader.Load(sceneName);
    }

    public void CancelTeleport()
    {
        declinedUntilExit = true;
        HideConfirmation();
    }

    private void HideConfirmation()
    {
        promptVisible = false;
        if (confirmationHud != null)
        {
            confirmationHud.gameObject.SetActive(false);
        }
    }
}
