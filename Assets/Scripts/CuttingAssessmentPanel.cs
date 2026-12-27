using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public sealed class CuttingAssessmentPanel : MonoBehaviour
{
    private TMP_Text titleText;
    private TMP_Text resultText;
    private TMP_Text feedbackText;
    private Button retryButton;
    private Button continueButton;
    private Action retryAction;
    private Action continueAction;

    public static CuttingAssessmentPanel Create()
    {
        CuttingAssessmentPanel existing = FindFirstObjectByType<CuttingAssessmentPanel>(
            FindObjectsInactive.Include);
        if (existing != null)
            return existing;

        EnsureEventSystem();

        GameObject canvasObject = new(
            "Cutting Assessment Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(TrackedDeviceGraphicRaycaster),
            typeof(CuttingAssessmentPanel));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 40;
        canvas.worldCamera = Camera.main;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(720f, 620f);
        canvasRect.localScale = Vector3.one * 0.0012f;

        if (Camera.main != null)
        {
            Transform cameraTransform = Camera.main.transform;
            canvasObject.transform.position =
                cameraTransform.position + cameraTransform.forward * 1.25f;
            canvasObject.transform.rotation = Quaternion.LookRotation(
                cameraTransform.forward,
                cameraTransform.up);
        }

        CuttingAssessmentPanel panel = canvasObject.GetComponent<CuttingAssessmentPanel>();
        panel.Build(canvasRect);
        WorkshopAssistantAnchor.FindOrCreate().AttachPanel(panel.transform);
        canvasObject.SetActive(false);
        return panel;
    }

    internal static void ShowGuidedCompletion(string title, string body, string footer, Action next)
        => ShowStageAction(title, body, footer, "Next Stage", next);

    internal static void ShowStageAction(string title, string body, string footer, string actionLabel, Action action)
    {
        if (WorkshopEditablePanels.Instance?.ShowTimedStage(title, body, footer, actionLabel, action) == true)
            return;

        CuttingAssessmentPanel panel = Create();
        panel.ShowFinalSummary(title, body, footer);
        panel.continueAction = action;
        TMP_Text label = panel.continueButton.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
            label.text = actionLabel;
        panel.continueButton.gameObject.SetActive(true);
    }

    public void Show(
        CuttingAssessmentResult result,
        Action onRetry,
        Action onContinue)
    {
        if (WorkshopEditablePanels.TryShowStageAssessment(result, onRetry, onContinue))
        {
            gameObject.SetActive(false);
            return;
        }

        retryAction = onRetry;
        continueAction = onContinue;

        titleText.text = "CUTTING ASSESSMENT";
        resultText.text =
            $"Overall Score: <b>{result.finalScore:0.0}%</b>\n" +
            $"Path Accuracy: {result.pathAccuracyScore:0.0}%\n" +
            $"Average Deviation: {result.averageDeviationMillimeters:0.0} mm\n" +
            $"Maximum Deviation: {result.maximumDeviationMillimeters:0.0} mm\n" +
            $"Within Tolerance: {result.withinTolerancePercent:0.0}%\n" +
            $"Outline Coverage: {result.coveragePercent:0.0}%\n" +
            $"Off-path Samples: {result.offPathSamples}\n" +
            $"Sequence Violations: {result.sequenceViolations}";

        feedbackText.text = result.Passed
            ? "Passed. Continue to the next process, or retry for a better score."
            : $"A score of {result.passingScore:0}% is required. Please retry.";

        retryButton.gameObject.SetActive(true);
        continueButton.gameObject.SetActive(result.Passed);
        gameObject.SetActive(true);
    }

    public void ShowProgress(
        string patternName,
        int patternNumber,
        int totalPatterns,
        float patternProgress,
        float overallProgress,
        float averageDeviationMillimeters,
        string instruction)
    {
        if (WorkshopEditablePanels.TryShowGuide(
                "CUTTING IN PROGRESS",
                $"Pattern {patternNumber}/{totalPatterns}: <b>{patternName}</b>\n" +
                $"Pattern progress: {patternProgress:0}% | Overall: {overallProgress:0}%",
                instruction))
        {
            gameObject.SetActive(false);
            return;
        }

        retryAction = null;
        continueAction = null;
        titleText.text = "CUTTING IN PROGRESS";
        resultText.text =
            $"Active Pattern: <b>{patternName}</b>\n" +
            $"Pattern: {patternNumber}/{totalPatterns}\n" +
            $"Pattern Progress: {patternProgress:0}%\n" +
            $"Overall Progress: {overallProgress:0}%\n" +
            $"Live Average Deviation: {averageDeviationMillimeters:0.0} mm";
        feedbackText.text = instruction;
        retryButton.gameObject.SetActive(false);
        continueButton.gameObject.SetActive(false);
        gameObject.SetActive(true);
    }

    public void Hide()
    {
        WorkshopEditablePanels.TryHideGuide();
        gameObject.SetActive(false);
    }

    public void ShowHandoff(string title, string status, string instruction)
    {
        if (WorkshopEditablePanels.TryShowGuide(title, status, instruction))
        {
            gameObject.SetActive(false);
            return;
        }

        MariSolePanelCopy.CleanGuide(title, ref title, ref status, ref instruction);
        ShowFinalSummary(title, status, instruction);
    }

    public void ShowFinalSummary(string title, string status, string footer)
    {
        retryAction = null;
        continueAction = null;
        titleText.text = title;
        resultText.text = status;
        feedbackText.text = footer;
        retryButton.gameObject.SetActive(false);
        continueButton.gameObject.SetActive(false);
        gameObject.SetActive(true);
    }

    private void Build(RectTransform root)
    {
        Image background = CreateImage(
            root,
            "Panel Background",
            new Color(0.035f, 0.075f, 0.10f, 0.98f),
            Vector2.zero,
            new Vector2(700f, 600f));

        titleText = CreateText(
            background.rectTransform,
            "Title",
            "CUTTING ASSESSMENT",
            34f,
            new Vector2(0f, -45f),
            new Vector2(640f, 55f),
            new Color(0.95f, 0.78f, 0.24f));
        titleText.fontStyle = FontStyles.Bold;

        resultText = CreateText(
            background.rectTransform,
            "Results",
            string.Empty,
            23f,
            new Vector2(0f, -235f),
            new Vector2(620f, 300f),
            Color.white);

        feedbackText = CreateText(
            background.rectTransform,
            "Feedback",
            string.Empty,
            20f,
            new Vector2(0f, -420f),
            new Vector2(620f, 70f),
            new Color(0.78f, 0.90f, 0.94f));

        retryButton = CreateButton(
            background.rectTransform,
            "Retry Button",
            "RETRY",
            new Vector2(-155f, -525f),
            new Color(0.72f, 0.30f, 0.20f, 1f),
            OnRetryClicked);

        continueButton = CreateButton(
            background.rectTransform,
            "Continue Button",
            "CONTINUE",
            new Vector2(155f, -525f),
            new Color(0.10f, 0.55f, 0.65f, 1f),
            OnContinueClicked);
    }

    private void LateUpdate()
    {
        if (GetComponentInParent<WorkshopAssistantAnchor>() != null)
        {
            transform.localRotation = Quaternion.identity;
            return;
        }

        if (Camera.main == null)
            return;

        Vector3 flatForward = Vector3.ProjectOnPlane(
            Camera.main.transform.forward,
            Vector3.up);
        if (flatForward.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
    }

    private void OnRetryClicked()
    {
        ButtonClickSound.Play();
        retryAction?.Invoke();
    }

    private void OnContinueClicked()
    {
        ButtonClickSound.Play();
        continueAction?.Invoke();
    }

    private static Button CreateButton(
        Transform parent,
        string objectName,
        string label,
        Vector2 position,
        Color color,
        UnityEngine.Events.UnityAction onClick)
    {
        Image image = CreateImage(
            parent,
            objectName,
            color,
            position,
            new Vector2(250f, 68f));
        image.raycastTarget = true;

        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(onClick);

        TMP_Text text = CreateText(
            image.rectTransform,
            "Label",
            label,
            25f,
            Vector2.zero,
            new Vector2(230f, 60f),
            Color.white);
        text.fontStyle = FontStyles.Bold;
        return button;
    }

    private static Image CreateImage(
        Transform parent,
        string objectName,
        Color color,
        Vector2 position,
        Vector2 size)
    {
        RectTransform rect = CreateRect(parent, objectName, position, size);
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
        Vector2 position,
        Vector2 size,
        Color color)
    {
        RectTransform rect = CreateRect(parent, objectName, position, size);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    private static RectTransform CreateRect(
        Transform parent,
        string objectName,
        Vector2 position,
        Vector2 size)
    {
        GameObject child = new(objectName, typeof(RectTransform));
        RectTransform rect = child.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static void EnsureEventSystem()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            GameObject eventSystemObject = new(
                "XR EventSystem",
                typeof(EventSystem),
                typeof(XRUIInputModule));
            eventSystem = eventSystemObject.GetComponent<EventSystem>();
        }

        XRUIInputModule xrInputModule = eventSystem.GetComponent<XRUIInputModule>();
        if (xrInputModule == null)
            xrInputModule = eventSystem.gameObject.AddComponent<XRUIInputModule>();

        foreach (BaseInputModule module in eventSystem.GetComponents<BaseInputModule>())
        {
            if (module != xrInputModule)
                module.enabled = false;
        }
    }
}
