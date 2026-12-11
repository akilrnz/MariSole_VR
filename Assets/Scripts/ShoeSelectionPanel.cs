using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class ShoeSelectionPanel : MonoBehaviour
{
    private WorkshopSessionManager session;
    [SerializeField] private TMP_Text feedbackText;
    [SerializeField] private Transform buttonContainer;
    [SerializeField] private ShoeSelectionButton buttonTemplate;
    [SerializeField] private float buttonSpacing = 82f;
    [SerializeField] private float minimumButtonGap = 36f;
    [SerializeField] private bool faceCamera = false;
    [Tooltip("Keep the cards arranged and assigned exactly as they appear in the saved scene.")]
    [SerializeField] private bool useSceneAuthoredCards = true;

    private void Awake()
    {
        EnsureXrUiInfrastructure();
    }

    public static ShoeSelectionPanel Create(WorkshopSessionManager owner)
    {
        ShoeSelectionPanel existing = FindFirstObjectByType<ShoeSelectionPanel>(
            FindObjectsInactive.Include
        );
        if (existing != null)
        {
            existing.Bind(owner);
            return existing;
        }

        GameObject canvasObject = new(
            "Shoe Selection Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(TrackedDeviceGraphicRaycaster),
            typeof(ShoeSelectionPanel)
        );

        Transform board = GameObject.Find("ShoeSelectionBoard")?.transform;
        Transform table = GameObject.Find("Tracing Table")?.transform;
        if (table != null && board == null)
        {
            canvasObject.transform.SetParent(table, false);
            canvasObject.transform.localPosition = new Vector3(0f, 1.15f, 0.45f);
        }

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(720f, 500f);
        canvasRect.localScale = Vector3.one * 0.0012f;

        if (board != null)
        {
            canvasObject.transform.SetPositionAndRotation(
                board.position,
                board.rotation
            );
            // Preserve the intended world size even when the board mesh uses
            // a large or non-uniform scale.
            canvasObject.transform.SetParent(board, true);
        }

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 30;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        ShoeSelectionPanel panel = canvasObject.GetComponent<ShoeSelectionPanel>();
        panel.session = owner;
        IReadOnlyList<ShoeDefinition> shoes = owner != null
            ? owner.AvailableShoes
            : Resources.LoadAll<ShoeDefinition>("ShoeDefinitions");
        panel.BuildContent(canvasRect, shoes);
        return panel;
    }

    private void AttachToDedicatedBoard()
    {
        Transform board = GameObject.Find("ShoeSelectionBoard")?.transform;
        if (board == null || transform == board || transform.IsChildOf(board))
            return;

        // The scene-authored canvas is already visually positioned on the
        // board. Preserve that world pose and scale when organizing it under
        // the board at runtime.
        transform.SetParent(board, true);
    }

    private void Start()
    {
        AttachToDedicatedBoard();
        session ??= WorkshopSessionManager.Instance ??
                    FindFirstObjectByType<WorkshopSessionManager>(
                        FindObjectsInactive.Include
                    );
        Bind(session);
    }

    public void Bind(WorkshopSessionManager owner)
    {
        if (owner == null)
            return;

        session = owner;
        if (useSceneAuthoredCards)
            BindSceneAuthoredCards(owner.AvailableShoes);
        else
            RefreshButtons(owner.AvailableShoes);
    }

    public void FacePlayerTowardBoard()
    {
        if (isActiveAndEnabled && gameObject.scene.name == "Workshop Module")
            StartCoroutine(FaceBoardAfterTrackingStarts());
    }

    private IEnumerator FaceBoardAfterTrackingStarts()
    {
        yield return null;
        AimPlayerAtBoard();
        // XR can publish its first tracked orientation after scene startup.
        yield return new WaitForSecondsRealtime(0.45f);
        AimPlayerAtBoard();
    }

    private void AimPlayerAtBoard()
    {
        if (session == null || session.CurrentProcess != WorkshopProcess.ShoeSelection) return;
        Camera camera = Camera.main;
        var origin = camera != null
            ? camera.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>()
            : null;
        if (origin == null || origin.Camera == null) return;
        Vector3 direction = Vector3.ProjectOnPlane(transform.position - camera.transform.position, Vector3.up);
        if (direction.sqrMagnitude > 0.01f)
            origin.MatchOriginUpCameraForward(Vector3.up, direction.normalized);
    }

    public void ShowFeedback(string message)
    {
        if (feedbackText != null)
            feedbackText.text = message;
    }

    public void SelectShoe(ShoeDefinition shoe)
    {
        if (session != null && session.SelectShoe(shoe))
        {
            gameObject.SetActive(false);
            return;
        }

        if (feedbackText != null)
        {
            feedbackText.text = session != null &&
                                !string.IsNullOrWhiteSpace(session.LastValidationMessage)
                ? session.LastValidationMessage
                : "That shoe could not be loaded. Check its setup.";
        }
    }

    private void BindSceneAuthoredCards(IReadOnlyList<ShoeDefinition> shoes)
    {
        if (shoes == null)
            return;

        ShoeSelectionButton[] buttons = GetComponentsInChildren<
            ShoeSelectionButton>(true);
        foreach (ShoeSelectionButton button in buttons)
        {
            if (button == null)
                continue;

            string cardName = NormalizeForMatch(button.gameObject.name);
            ShoeDefinition match = null;
            foreach (ShoeDefinition shoe in shoes)
            {
                if (shoe == null)
                    continue;

                string shoeId = NormalizeForMatch(shoe.ShoeId);
                string displayName = NormalizeForMatch(shoe.DisplayName);
                if ((!string.IsNullOrEmpty(shoeId) && cardName.Contains(shoeId)) ||
                    (!string.IsNullOrEmpty(displayName) &&
                     (cardName.Contains(displayName) || displayName.Contains(cardName))))
                {
                    match = shoe;
                    break;
                }
            }

            if (match == null)
                continue;

            button.Configure(this, match);
            button.ConfigureAvailability(true);
        }
    }

    private static string NormalizeForMatch(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var result = new System.Text.StringBuilder(value.Length);
        foreach (char character in value)
            if (char.IsLetterOrDigit(character))
                result.Append(char.ToLowerInvariant(character));
        return result.ToString();
    }

    private void BuildContent(
        RectTransform canvasRect,
        IReadOnlyList<ShoeDefinition> shoes
    )
    {
        Image background = CreateImage(
            canvasRect,
            "Panel Background",
            new Color(0.035f, 0.075f, 0.10f, 0.98f),
            Vector2.zero,
            new Vector2(700f, 480f)
        );

        TMP_Text title = CreateText(
            background.rectTransform,
            "Title",
            "CHOOSE A SHOE TO MAKE",
            36f,
            new Vector2(0f, -48f),
            new Vector2(650f, 55f),
            new Color(0.95f, 0.78f, 0.24f)
        );
        title.fontStyle = FontStyles.Bold;

        buttonContainer = background.rectTransform;
        int shoeCount = shoes?.Count ?? 0;
        float spacing = shoeCount > 4 ? 68f : 82f;
        buttonSpacing = spacing;
        float firstY = -135f;
        for (int i = 0; i < shoeCount; i++)
        {
            CreateShoeButton(
                background.rectTransform,
                shoes[i],
                new Vector2(0f, firstY - i * spacing)
            );
        }

        string feedback = shoeCount == 0
            ? "No Shoe Definitions were found."
            : "Point at a shoe and select it to begin Pattern Making.";
        feedbackText = CreateText(
            background.rectTransform,
            "Feedback",
            feedback,
            20f,
            new Vector2(0f, -430f),
            new Vector2(640f, 40f),
            new Color(0.78f, 0.90f, 0.94f)
        );
    }

    private void CreateShoeButton(
        Transform parent,
        ShoeDefinition shoe,
        Vector2 anchoredPosition
    )
    {
        Image image = CreateImage(
            parent,
            $"{shoe.DisplayName} Button",
            new Color(0.10f, 0.55f, 0.65f, 1f),
            anchoredPosition,
            new Vector2(480f, 64f)
        );

        image.raycastTarget = true;
        Button uiButton = image.gameObject.AddComponent<Button>();
        uiButton.targetGraphic = image;

        ShoeSelectionButton button =
            image.gameObject.AddComponent<ShoeSelectionButton>();
        button.Configure(this, shoe);
        buttonTemplate ??= button;

        TMP_Text label = CreateText(
            image.rectTransform,
            "Label",
            shoe.DisplayName,
            27f,
            Vector2.zero,
            new Vector2(450f, 58f),
            Color.white
        );
        label.fontStyle = FontStyles.Bold;
    }

    private void RefreshButtons(IReadOnlyList<ShoeDefinition> shoes)
    {
        if (buttonContainer == null || shoes == null)
            return;

        ShoeSelectionButton[] buttons =
            buttonContainer.GetComponentsInChildren<ShoeSelectionButton>(true);
        if (buttonTemplate == null && buttons.Length > 0)
            buttonTemplate = buttons[0];

        if (buttonTemplate == null)
            return;

        float firstY = buttonTemplate.GetComponent<RectTransform>()
            .anchoredPosition.y;
        RectTransform templateRect = buttonTemplate.GetComponent<RectTransform>();
        float actualButtonHeight = Mathf.Max(templateRect.rect.height, templateRect.sizeDelta.y);
        float safeSpacing = Mathf.Max(buttonSpacing, actualButtonHeight + minimumButtonGap);
        buttonSpacing = safeSpacing;
        for (int i = 0; i < shoes.Count; i++)
        {
            ShoeSelectionButton button;
            bool createdFromTemplate = false;
            if (i < buttons.Length)
            {
                button = buttons[i];
            }
            else
            {
                GameObject clone = Instantiate(
                    buttonTemplate.gameObject,
                    buttonContainer
                );
                button = clone.GetComponent<ShoeSelectionButton>();
                createdFromTemplate = true;
            }

            button.gameObject.name = $"{shoes[i].DisplayName} Button";
            button.Configure(this, shoes[i], createdFromTemplate);
            button.gameObject.SetActive(true);
            button.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(0f, firstY - i * safeSpacing);
        }

        for (int i = shoes.Count; i < buttons.Length; i++)
            buttons[i].gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (!faceCamera || Camera.main == null)
            return;

        transform.rotation = Quaternion.LookRotation(
            Camera.main.transform.forward,
            Camera.main.transform.up
        );
    }

    private void EnsureXrUiInfrastructure()
    {
        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null)
        {
            if (GetComponent<TrackedDeviceGraphicRaycaster>() == null)
                gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();

            if (canvas.renderMode == RenderMode.WorldSpace && canvas.worldCamera == null)
                canvas.worldCamera = Camera.main;
        }

        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            GameObject eventSystemObject = new(
                "XR EventSystem",
                typeof(EventSystem),
                typeof(XRUIInputModule)
            );
            eventSystem = eventSystemObject.GetComponent<EventSystem>();
        }

        XRUIInputModule xrInputModule = eventSystem.GetComponent<XRUIInputModule>();
        if (xrInputModule == null)
            xrInputModule = eventSystem.gameObject.AddComponent<XRUIInputModule>();

        foreach (BaseInputModule inputModule in
                 eventSystem.GetComponents<BaseInputModule>())
        {
            if (inputModule != xrInputModule)
                inputModule.enabled = false;
        }
    }

    private static RectTransform CreateRect(
        Transform parent,
        string objectName,
        Vector2 anchoredPosition,
        Vector2 size
    )
    {
        GameObject child = new(objectName, typeof(RectTransform));
        RectTransform rect = child.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image CreateImage(
        Transform parent,
        string objectName,
        Color color,
        Vector2 anchoredPosition,
        Vector2 size
    )
    {
        RectTransform rect = CreateRect(parent, objectName, anchoredPosition, size);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text CreateText(
        Transform parent,
        string objectName,
        string content,
        float fontSize,
        Vector2 anchoredPosition,
        Vector2 size,
        Color color
    )
    {
        RectTransform rect = CreateRect(parent, objectName, anchoredPosition, size);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }
}
