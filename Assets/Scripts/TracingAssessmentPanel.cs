using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Drives the floating tracing panel: confirmation prompt, pattern checklist,
/// and point-based overall tracing progress.
/// </summary>
public class TracingAssessmentPanel : MonoBehaviour
{
    private static readonly string[] DefaultPatternNames =
    {
        "Front Vamp",
        "Side Quarter 1",
        "Side Quarter 2",
        "Sockliner"
    };

    [Serializable]
    public class PatternChecklistEntry
    {
        public TMP_Text label;
        public GameObject checkmark;

        public void SetCompleted(bool completed)
        {
            if (checkmark != null)
            {
                checkmark.SetActive(completed);
            }
        }

        public void SetVisible(bool visible)
        {
            if (label != null)
                label.gameObject.SetActive(visible);

            if (checkmark != null)
                checkmark.transform.parent.gameObject.SetActive(visible);
        }
    }

    [Header("Workflow")]
    [SerializeField] private LeatherWorkflow leatherWorkflow;
    [SerializeField] private PatternManager patternManager;

    [Header("Panel Sections")]
    [SerializeField] private GameObject confirmationSection;
    [SerializeField] private GameObject assessmentSection;

    [Header("Status")]
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private TMP_Text confirmationMessage;
    [SerializeField] private TMP_Text percentageText;
    [SerializeField] private Slider progressBar;

    [Header("Checklist (same order as PatternManager)")]
    [SerializeField] private PatternChecklistEntry[] patternChecklist;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsurePanelExistsAtRuntime()
    {
        if (FindFirstObjectByType<TracingAssessmentPanel>(
                FindObjectsInactive.Include
            ) == null &&
            FindFirstObjectByType<LeatherWorkflow>(
                FindObjectsInactive.Include
            ) != null)
        {
            CreateDefaultPanel();
        }
    }

    public static GameObject CreateDefaultPanel()
    {
        TracingAssessmentPanel existing =
            FindFirstObjectByType<TracingAssessmentPanel>(
                FindObjectsInactive.Include
            );
        if (existing != null)
        {
            return existing.gameObject;
        }

        GameObject canvasObject = new(
            "Tracing Assessment Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler)
        );

        Transform table = GameObject.Find("Tracing Table")?.transform;
        if (table != null)
        {
            canvasObject.transform.SetParent(table, false);
            canvasObject.transform.localPosition = new Vector3(0.82f, 1.08f, 0.12f);
            canvasObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(760f, 560f);
        canvasRect.localScale = Vector3.one * 0.0012f;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 20;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        Image background = CreateImage(
            canvasRect,
            "Panel Background",
            new Color(0.035f, 0.075f, 0.10f, 0.96f),
            Vector2.zero,
            new Vector2(740f, 540f)
        );

        TMP_Text title = CreateText(
            background.rectTransform,
            "Title",
            "TRACING ASSESSMENT",
            38f,
            new Vector2(0f, -38f),
            new Vector2(680f, 55f),
            new Color(0.95f, 0.78f, 0.24f),
            TextAlignmentOptions.Center
        );
        title.fontStyle = FontStyles.Bold;

        TMP_Text prompt = CreateText(
            background.rectTransform,
            "Prompt Text",
            "Place the leather on the tracing table.",
            25f,
            new Vector2(0f, -98f),
            new Vector2(680f, 55f),
            Color.white,
            TextAlignmentOptions.Center
        );

        RectTransform confirmSection = CreateRect(
            background.rectTransform,
            "Confirmation Section",
            new Vector2(0f, -225f),
            new Vector2(680f, 190f)
        );
        TMP_Text confirmationCopy = CreateText(
            confirmSection,
            "Confirmation Message",
            "Snap the leather onto the table to continue.",
            27f,
            new Vector2(0f, 25f),
            new Vector2(620f, 80f),
            new Color(0.78f, 0.90f, 0.94f),
            TextAlignmentOptions.Center
        );

        RectTransform assessmentSection = CreateRect(
            background.rectTransform,
            "Assessment Section",
            new Vector2(0f, -285f),
            new Vector2(680f, 360f)
        );

        PatternChecklistEntry[] entries =
            new PatternChecklistEntry[DefaultPatternNames.Length];
        for (int i = 0; i < DefaultPatternNames.Length; i++)
        {
            float rowY = -35f - i * 53f;
            TMP_Text label = CreateText(
                assessmentSection,
                $"{DefaultPatternNames[i]} Label",
                DefaultPatternNames[i],
                25f,
                new Vector2(-65f, rowY),
                new Vector2(470f, 45f),
                Color.white,
                TextAlignmentOptions.MidlineLeft
            );

            Image box = CreateImage(
                assessmentSection,
                $"{DefaultPatternNames[i]} Checkbox",
                new Color(0.16f, 0.24f, 0.27f, 1f),
                new Vector2(265f, rowY),
                new Vector2(34f, 34f)
            );
            Image checkmark = CreateImage(
                box.rectTransform,
                "Completed",
                new Color(0.20f, 0.85f, 0.45f, 1f),
                Vector2.zero,
                new Vector2(24f, 24f)
            );
            checkmark.gameObject.SetActive(false);

            entries[i] = new PatternChecklistEntry
            {
                label = label,
                checkmark = checkmark.gameObject
            };
        }

        CreateText(
            assessmentSection,
            "Progress Label",
            "OVERALL PROGRESS",
            21f,
            new Vector2(-205f, -260f),
            new Vector2(260f, 38f),
            new Color(0.72f, 0.86f, 0.90f),
            TextAlignmentOptions.MidlineLeft
        );

        Slider slider = CreateProgressBar(
            assessmentSection,
            new Vector2(-35f, -303f),
            new Vector2(540f, 28f)
        );
        TMP_Text percent = CreateText(
            assessmentSection,
            "Percentage Text",
            "0%",
            26f,
            new Vector2(285f, -303f),
            new Vector2(90f, 42f),
            new Color(0.95f, 0.78f, 0.24f),
            TextAlignmentOptions.Center
        );

        assessmentSection.gameObject.SetActive(false);

        TracingAssessmentPanel controller =
            canvasObject.AddComponent<TracingAssessmentPanel>();
        controller.confirmationSection = confirmSection.gameObject;
        controller.assessmentSection = assessmentSection.gameObject;
        controller.promptText = prompt;
        controller.confirmationMessage = confirmationCopy;
        controller.percentageText = percent;
        controller.progressBar = slider;
        controller.patternChecklist = entries;

        return canvasObject;
    }

    private void Awake()
    {
        if (leatherWorkflow == null)
        {
            leatherWorkflow = FindFirstObjectByType<LeatherWorkflow>(
                FindObjectsInactive.Include
            );
        }

        if (patternManager == null)
        {
            patternManager = FindFirstObjectByType<PatternManager>(
                FindObjectsInactive.Include
            );
        }

        DisableLegacyConfirmButtons();

        if (progressBar != null)
        {
            progressBar.minValue = 0f;
            progressBar.maxValue = 1f;
            progressBar.interactable = false;
        }
    }

    private void Start()
    {
        DisableLegacyConfirmButtons();
        SubscribeToWorkflow();
        ResetChecklist();
        RefreshPanelState();
        UpdateProgress(patternManager != null ? patternManager.OverallProgress : 0f);
    }

    public void StartTracing()
    {
        if (leatherWorkflow == null || !leatherWorkflow.ConfirmLeather())
        {
            SetPrompt("Place the leather correctly before starting.");
        }
    }

    private void SubscribeToWorkflow()
    {
        if (leatherWorkflow != null)
        {
            leatherWorkflow.TracingStarted += OnTracingStarted;

            if (leatherWorkflow.leather != null)
            {
                leatherWorkflow.leather.LeatherPlaced += OnLeatherPlaced;
            }
        }

        if (patternManager != null)
        {
            patternManager.PatternSetConfigured += ConfigureChecklist;
            patternManager.OverallProgressChanged += UpdateProgress;
            patternManager.PatternChecklistUpdated += CompleteChecklistItem;
            patternManager.TracingFinished += OnTracingFinished;

            if (patternManager.ConfiguredShoe != null)
                ConfigureChecklist(patternManager.ConfiguredShoe);
        }
    }

    private void RefreshPanelState()
    {
        bool tracingStarted = leatherWorkflow != null &&
                              leatherWorkflow.leatherConfirmed;
        bool leatherPlaced = leatherWorkflow != null &&
                             leatherWorkflow.leather != null &&
                             leatherWorkflow.leather.IsPlaced;

        SetSectionActive(confirmationSection, !tracingStarted);
        SetSectionActive(assessmentSection, tracingStarted);

        if (confirmationMessage != null)
        {
            confirmationMessage.text = leatherPlaced
                ? "Grab the chalk to start tracing."
                : "Snap the leather onto the table to continue.";
        }

        if (tracingStarted)
        {
            SetPrompt(" ");
        }
        else if (leatherPlaced)
        {
            SetPrompt("Leather is ready. Grab the chalk.");
        }
        else
        {
            SetPrompt("Place the leather on the tracing table.");
        }
    }

    private void OnLeatherPlaced()
    {
        RefreshPanelState();
    }

    private void DisableLegacyConfirmButtons()
    {
        if (confirmationSection == null)
        {
            return;
        }

        if (confirmationMessage == null)
        {
            Transform messageTransform =
                confirmationSection.transform.Find("Confirmation Message");
            if (messageTransform != null)
            {
                confirmationMessage = messageTransform.GetComponent<TMP_Text>();
            }
        }

        if (confirmationMessage != null &&
            confirmationMessage.transform is RectTransform messageRect)
        {
            messageRect.anchoredPosition = new Vector2(0f, 25f);
            messageRect.sizeDelta = new Vector2(620f, 80f);
        }

        // Confirmation now happens on the first chalk grab.
        ConfirmLeatherButton[] allConfirmButtons =
            FindObjectsByType<ConfirmLeatherButton>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );
        foreach (ConfirmLeatherButton button in allConfirmButtons)
        {
            button.gameObject.SetActive(false);
        }
    }

    private void OnTracingStarted()
    {
        RefreshPanelState();
        UpdateProgress(0f);
    }

    private void UpdateProgress(float normalizedProgress)
    {
        float progress = Mathf.Clamp01(normalizedProgress);

        if (progressBar != null)
        {
            progressBar.value = progress;
        }

        if (percentageText != null)
        {
            percentageText.text = $"{Mathf.RoundToInt(progress * 100f)}%";
        }
    }

    private void CompleteChecklistItem(int patternIndex)
    {
        if (patternChecklist == null ||
            patternIndex < 0 ||
            patternIndex >= patternChecklist.Length)
        {
            return;
        }

        patternChecklist[patternIndex]?.SetCompleted(true);
    }

    public void RefreshForShoe(ShoeDefinition shoe)
    {
        ConfigureChecklist(shoe);
        ResetChecklist();
        UpdateProgress(patternManager != null ? patternManager.OverallProgress : 0f);
        RefreshPanelState();
    }

    private void ConfigureChecklist(ShoeDefinition shoe)
    {
        if (shoe == null || assessmentSection == null)
            return;

        int requiredCount = patternManager != null
            ? patternManager.PatternDisplayNames.Count
            : shoe.Patterns.Count;
        if (patternChecklist == null)
            patternChecklist = Array.Empty<PatternChecklistEntry>();

        if (patternChecklist.Length < requiredCount)
        {
            int originalLength = patternChecklist.Length;
            Array.Resize(ref patternChecklist, requiredCount);

            for (int i = originalLength; i < requiredCount; i++)
                patternChecklist[i] = CreateChecklistEntry(i);
        }

        float spacing = requiredCount > 5 ? 34f : 45f;
        float firstRowY = -25f;
        for (int i = 0; i < patternChecklist.Length; i++)
        {
            PatternChecklistEntry entry = patternChecklist[i];
            bool isRequired = i < requiredCount;
            entry?.SetVisible(isRequired);

            if (!isRequired || entry == null)
                continue;

            entry.label.text = patternManager != null &&
                               i < patternManager.PatternDisplayNames.Count
                ? patternManager.PatternDisplayNames[i]
                : shoe.Patterns[i].DisplayName;
            entry.label.fontSize = requiredCount > 5 ? 20f : 23f;
            entry.label.rectTransform.anchoredPosition =
                new Vector2(-65f, firstRowY - i * spacing);

            RectTransform box =
                entry.checkmark.transform.parent.GetComponent<RectTransform>();
            box.anchoredPosition = new Vector2(265f, firstRowY - i * spacing);
            entry.SetCompleted(false);
        }
    }

    private PatternChecklistEntry CreateChecklistEntry(int index)
    {
        TMP_Text label = CreateText(
            assessmentSection.transform,
            $"Runtime Pattern {index + 1} Label",
            $"Pattern {index + 1}",
            23f,
            Vector2.zero,
            new Vector2(470f, 40f),
            Color.white,
            TextAlignmentOptions.MidlineLeft
        );

        Image box = CreateImage(
            assessmentSection.transform,
            $"Runtime Pattern {index + 1} Checkbox",
            new Color(0.16f, 0.24f, 0.27f, 1f),
            Vector2.zero,
            new Vector2(30f, 30f)
        );
        Image checkmark = CreateImage(
            box.rectTransform,
            "Completed",
            new Color(0.20f, 0.85f, 0.45f, 1f),
            Vector2.zero,
            new Vector2(21f, 21f)
        );
        checkmark.gameObject.SetActive(false);

        return new PatternChecklistEntry
        {
            label = label,
            checkmark = checkmark.gameObject
        };
    }

    private void ResetChecklist()
    {
        if (patternChecklist == null)
        {
            return;
        }

        for (int i = 0; i < patternChecklist.Length; i++)
        {
            patternChecklist[i]?.SetCompleted(
                patternManager != null && i < patternManager.CompletedPatternCount
            );
        }
    }

    private void OnTracingFinished()
    {
        UpdateProgress(1f);
        SetPrompt("Tracing complete!");
    }

    private void LateUpdate()
    {
        if (GetComponentInParent<WorkshopAssistantAnchor>() != null)
        {
            transform.localRotation = Quaternion.identity;
            return;
        }

        if (Camera.main == null)
        {
            return;
        }

        Vector3 cameraForward = Vector3.ProjectOnPlane(
            Camera.main.transform.forward,
            Vector3.up);
        if (cameraForward.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(cameraForward, Vector3.up);
    }

    public void SetGuidancePrompt(string message)
    {
        SetPrompt(message);
    }

    private void SetPrompt(string message)
    {
        if (promptText != null)
        {
            promptText.text = message;
        }
    }

    private static void SetSectionActive(GameObject section, bool isActive)
    {
        if (section != null)
        {
            section.SetActive(isActive);
        }
    }

    private void OnDestroy()
    {
        if (leatherWorkflow != null)
        {
            leatherWorkflow.TracingStarted -= OnTracingStarted;

            if (leatherWorkflow.leather != null)
            {
                leatherWorkflow.leather.LeatherPlaced -= OnLeatherPlaced;
            }
        }

        if (patternManager != null)
        {
            patternManager.PatternSetConfigured -= ConfigureChecklist;
            patternManager.OverallProgressChanged -= UpdateProgress;
            patternManager.PatternChecklistUpdated -= CompleteChecklistItem;
            patternManager.TracingFinished -= OnTracingFinished;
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
        Color color,
        TextAlignmentOptions alignment
    )
    {
        RectTransform rect = CreateRect(parent, objectName, anchoredPosition, size);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    private static Slider CreateProgressBar(
        Transform parent,
        Vector2 anchoredPosition,
        Vector2 size
    )
    {
        Image background = CreateImage(
            parent,
            "Progress Bar",
            new Color(0.14f, 0.22f, 0.25f, 1f),
            anchoredPosition,
            size
        );
        Slider slider = background.gameObject.AddComponent<Slider>();

        RectTransform fillArea = CreateRect(
            background.rectTransform,
            "Fill Area",
            Vector2.zero,
            size - new Vector2(8f, 8f)
        );
        fillArea.anchorMin = Vector2.zero;
        fillArea.anchorMax = Vector2.one;
        fillArea.offsetMin = new Vector2(4f, 4f);
        fillArea.offsetMax = new Vector2(-4f, -4f);

        Image fill = CreateImage(
            fillArea,
            "Fill",
            new Color(0.10f, 0.72f, 0.82f, 1f),
            Vector2.zero,
            Vector2.zero
        );
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = Vector2.zero;
        fill.rectTransform.offsetMax = Vector2.zero;

        slider.fillRect = fill.rectTransform;
        slider.targetGraphic = background;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 0f;
        slider.interactable = false;
        return slider;
    }
}
