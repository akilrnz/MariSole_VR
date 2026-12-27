using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.UI;

[DisallowMultipleComponent]
public sealed class WorkshopEditablePanels : MonoBehaviour
{
    [Serializable]
    public sealed class ChecklistRow
    {
        public GameObject root;
        public Image checkbox;
        public TMP_Text label;
    }

    public static WorkshopEditablePanels Instance { get; private set; }

    [Header("Module Checklist")]
    [SerializeField] private GameObject checklistPanel;
    [SerializeField] private TMP_Text checklistTitle;
    [SerializeField] private ChecklistRow[] checklistRows;

    [Header("Left Wrist Guide")]
    [SerializeField] private GameObject wristGuidePanel;
    [SerializeField] private TMP_Text wristGuideTitle;
    [SerializeField] private TMP_Text wristGuideStatus;
    [SerializeField] private TMP_Text wristGuideInstruction;
    [SerializeField] private Image wristGuideVisual;
    [SerializeField] private Vector3 wristWorldOffset = new(-0.09f, 0.025f, 0.025f);
    [SerializeField, Min(1f)] private float wristFollowSpeed = 12f;
    [Header("Wrist X Button / Compact Panel")]
    [SerializeField, Range(0.08f, 0.25f)] private float wristMaximumWidth = 0.16f;
    [SerializeField, Range(0.06f, 0.20f)] private float wristMaximumHeight = 0.12f;

    [Header("Feedback Toast")]
    [SerializeField] private GameObject feedbackToastPanel;
    [SerializeField] private TMP_Text feedbackToastText;
    [SerializeField, Min(0.5f)] private float toastDuration = 2f;

    [Header("Stage Assessment")]
    [SerializeField] private GameObject stageAssessmentPanel;
    [SerializeField] private TMP_Text stageAssessmentTitle;
    [SerializeField] private TMP_Text stageAssessmentResult;
    [SerializeField] private TMP_Text stageAssessmentFeedback;
    [SerializeField] private Button stageRetryButton;
    [SerializeField] private Button stageContinueButton;
    private Button timedTracingSkipButton;
    private string originalStageContinueLabel;

    [Header("Assessment Player Follow")]
    [SerializeField, Min(1f)] private float assessmentDistance = 1.6f;
    [SerializeField] private float assessmentVerticalOffset = -0.12f;
    [SerializeField, Min(0f)] private float assessmentSmoothTime = 0.12f;
    [SerializeField, Min(0f)] private float assessmentRotationSpeed = 9f;
    [SerializeField, Min(0.4f)] private float assessmentMaximumWidth = 1f;
    [SerializeField, Min(0.4f)] private float assessmentMaximumHeight = 1.05f;

    [Header("Overall Assessment")]
    [SerializeField] private GameObject overallAssessmentPanel;
    [SerializeField] private TMP_Text overallAssessmentTitle;
    [SerializeField] private TMP_Text overallAssessmentBody;
    [SerializeField] private TMP_Text overallAssessmentFooter;

    private readonly List<string> activeStepLabels = new();
    private readonly WorkshopChecklistProgress checklistProgress = new();
    public WorkshopChecklistProgress ChecklistProgress => checklistProgress;
    private WorkshopSessionManager checklistSession;
    private WorkshopEventLogger checklistLogger;
    private WorkshopProcess checklistProcess = WorkshopProcess.ShoeSelection;
    private int currentChecklistStep;
    private Transform leftWrist;
    private readonly WristGuideState wristGuideState = new();
    private InputAction wristToggleAction;
    private bool hasWristGuideContent;
    private float nextWristReferenceSearch;
    private Camera playerCamera;
    private GameObject followingAssessment;
    private float followingAssessmentDistance;
    private Vector3 assessmentFollowVelocity;
    private float stageAssessmentBaseScale;
    private float overallAssessmentBaseScale;
    private float toastHideAt;
    private bool cutToastFollowsView;
    private Vector3 toastHomePosition;
    private Quaternion toastHomeRotation;
    private WorkshopPanelContentEntry[] authoredGuideEntries;
    private string lastGuideError;

    private static readonly Color PendingColor = new(0.35f, 0.40f, 0.42f, 1f);
    private static readonly Color CurrentColor = new(1f, 0.76f, 0.16f, 1f);
    private static readonly Color CompletedColor = new(0.18f, 0.84f, 0.43f, 1f);

    private void Awake()
    {
        Instance = this;
        EnsureWristToggleInput();
        foreach (Canvas canvas in GetComponentsInChildren<Canvas>(true))
        {
            // The shoe-selection board is a manually authored, fixed-layout
            // canvas. Its saved RectTransforms, fonts, and artwork must remain
            // identical in Play Mode.
            if (canvas.GetComponent<ShoeSelectionPanel>() != null)
                continue;

            WorkshopFlexiblePanel flexible = canvas.GetComponent<WorkshopFlexiblePanel>() ??
                canvas.gameObject.AddComponent<WorkshopFlexiblePanel>();
            flexible.Configure(((RectTransform)canvas.transform).rect.width,
                false);
        }
        authoredGuideEntries = GetComponentsInChildren<WorkshopPanelContentEntry>(true);
        Transform gallery = transform.Find("All Guide Panels - Edit Here");
        if (gallery != null) gallery.gameObject.SetActive(false);
        HideOldFloatingGuide();
        FitWristGuideSize();
        if (wristGuidePanel != null) wristGuidePanel.SetActive(false);
        if (feedbackToastPanel != null) feedbackToastPanel.SetActive(false);
        if (stageAssessmentPanel != null) stageAssessmentPanel.SetActive(false);
        if (overallAssessmentPanel != null) overallAssessmentPanel.SetActive(false);
        if (checklistPanel != null) checklistPanel.SetActive(false);
        WorkshopStationChecklistSet.EnsureIn(transform);
    }

    private void Start()
    {
        ResolvePlayerReferences();
        BindChecklist();
    }

    private void BindChecklist()
    {
        if (checklistSession != null)
            return;
        checklistSession = WorkshopSessionManager.Instance;
        if (checklistSession == null)
            return;
        checklistSession.ProcessChanged += OnProcessChanged;
        checklistLogger = checklistSession.GetComponent<WorkshopEventLogger>();
        if (checklistLogger != null)
        {
            checklistLogger.EventRecorded += OnChecklistEvent;
            // Some controllers start before this panel's Start callback.
            foreach (WorkshopEventRecord record in checklistLogger.Records)
                checklistProgress.Apply(record.process, record.eventType,
                    WorkshopChecklistProgress.UsesDerbyLastingChecklist(checklistSession));
        }
        SetModuleChecklist(checklistSession.CurrentProcess);
    }

    private void OnChecklistEvent(WorkshopEventRecord record)
    {
        if (record == null || !checklistProgress.Apply(record.process, record.eventType,
                WorkshopChecklistProgress.UsesDerbyLastingChecklist(checklistSession)))
            return;
        RefreshChecklistRows();
        if (record.eventType == "ProcessCompleted" && record.process >= WorkshopProcess.PatternMaking &&
            record.process <= WorkshopProcess.Lasting && record.process != WorkshopProcess.Cutting)
            ShowCompletedStageAssessment(record.process);
    }

    private void OnDestroy()
    {
        wristToggleAction?.Dispose();
        if (checklistSession != null)
            checklistSession.ProcessChanged -= OnProcessChanged;
        if (checklistLogger != null)
            checklistLogger.EventRecorded -= OnChecklistEvent;
        if (Instance == this)
            Instance = null;
    }

    private void LateUpdate()
    {
        BindChecklist();
        UpdateAssessmentFollow(false);
        if (feedbackToastPanel != null && feedbackToastPanel.activeSelf && Time.time >= toastHideAt)
            feedbackToastPanel.SetActive(false);
        if (cutToastFollowsView)
        {
            if (feedbackToastPanel != null && feedbackToastPanel.activeInHierarchy)
                PositionCutToast();
            else
                RestoreToastPosition();
        }
        UpdateUnguidedWrist();

        if (wristGuidePanel == null)
            return;
        if ((leftWrist == null || playerCamera == null) && Time.unscaledTime >= nextWristReferenceSearch)
        {
            nextWristReferenceSearch = Time.unscaledTime + 0.5f;
            ResolvePlayerReferences();
        }
        bool assessmentVisible = (stageAssessmentPanel != null && stageAssessmentPanel.activeInHierarchy) ||
            (overallAssessmentPanel != null && overallAssessmentPanel.activeInHierarchy);
        bool canShow = hasWristGuideContent && !assessmentVisible && leftWrist != null && playerCamera != null;
        var device = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        bool pressed = (wristToggleAction != null && wristToggleAction.enabled && wristToggleAction.IsPressed()) ||
            (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool devicePressed) && devicePressed);
        wristGuideState.Sample(pressed, canShow);
        SetWristGuideVisible(canShow && wristGuideState.Visible);
        if (!wristGuidePanel.activeSelf) return;
        FitWristGuideSize();
        GetWristGuidePose(out Vector3 targetPosition, out Quaternion targetRotation);
        float blend = 1f - Mathf.Exp(-wristFollowSpeed * Time.unscaledDeltaTime);
        wristGuidePanel.transform.position = Vector3.Lerp(
            wristGuidePanel.transform.position,
            targetPosition,
            blend);
        wristGuidePanel.transform.rotation = Quaternion.Slerp(
            wristGuidePanel.transform.rotation,
            targetRotation,
            blend);
        // The wrist card stays within its physical size cap after every content update.
    }

    private void OnEnable()
    {
        EnsureWristToggleInput();
        HideOldFloatingGuide();
    }

    private void OnDisable()
    {
        wristToggleAction?.Disable();
        wristGuideState.ResetInput();
    }

    private void EnsureWristToggleInput()
    {
        // On Touch controllers, the left-hand primary face button is X.
        wristToggleAction ??= new InputAction("Toggle Wrist Guide", InputActionType.Button,
            "<XRController>{LeftHand}/primaryButton");
        if (!wristToggleAction.enabled) wristToggleAction.Enable();
    }

    private void HideOldFloatingGuide()
    {
        foreach (Transform item in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (item.gameObject.scene == gameObject.scene && item.name == "Floating Workflow Guide")
                item.gameObject.SetActive(false);
    }

    private void FitWristGuideSize()
    {
        if (wristGuidePanel == null) return;
        RectTransform rect = wristGuidePanel.GetComponent<RectTransform>();
        float scale = WristPanelSizing.FitScale(rect.rect.width, rect.rect.height, wristMaximumWidth, wristMaximumHeight);
        Vector3 inherited = rect.parent != null ? rect.parent.lossyScale : Vector3.one;
        rect.localScale = new Vector3(scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.x)),
            scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.y)), scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.z)));
    }

    private void GetWristGuidePose(out Vector3 position, out Quaternion rotation)
    {
        RectTransform rect = wristGuidePanel.GetComponent<RectTransform>();
        Vector3 scale = rect.lossyScale;
        float height = rect.rect.height * Mathf.Abs(scale.y);
        // Put the bottom edge above and to the outside of the wrist, leaving
        // the tracked hand visible instead of placing the card over its palm.
        Vector3 center = leftWrist.position + Vector3.up * (wristWorldOffset.y + height * 0.5f) +
            playerCamera.transform.right * wristWorldOffset.x + playerCamera.transform.forward * wristWorldOffset.z;
        rotation = Quaternion.LookRotation(center - playerCamera.transform.position, Vector3.up);
        Vector2 visualCenter = rect.rect.center;
        position = center - rotation * new Vector3(visualCenter.x * Mathf.Abs(scale.x), visualCenter.y * Mathf.Abs(scale.y), 0f);
    }

    private void SetWristGuideVisible(bool visible)
    {
        if (wristGuidePanel == null || wristGuidePanel.activeSelf == visible) return;
        if (visible && leftWrist != null && playerCamera != null)
        {
            FitWristGuideSize();
            GetWristGuidePose(out Vector3 position, out Quaternion rotation);
            wristGuidePanel.transform.SetPositionAndRotation(position, rotation);
        }
        wristGuidePanel.SetActive(visible);
        if (visible) FitWristGuideSize();
    }

    public static bool TryShowGuide(string title, string status, string instruction)
    {
        if (!WorkshopGuidanceMode.IsGuided)
        {
            WorkshopUnguidedAssist.Context(title);
            TryHideGuide();
            // Handled, so callers do not open their legacy tutorial popup.
            return true;
        }
        if (Instance == null)
            return false;
        Instance.ShowGuide(title, status, instruction);
        return true;
    }

    private GameObject unguidedWrist;
    private Button hintButton;
    private TMP_Text hintButtonLabel;
    private TMP_Text hintText;

    private void UpdateUnguidedWrist()
    {
        WorkshopUnguidedAssist assist = WorkshopUnguidedAssist.ForWrist();
        var session = WorkshopSessionManager.Instance;
        bool visible = !WorkshopSettingsMenu.IsOpen && assist != null && session != null && session.CurrentProcess > WorkshopProcess.ShoeSelection &&
            session.CurrentProcess < WorkshopProcess.Completed &&
            (stageAssessmentPanel == null || !stageAssessmentPanel.activeSelf);
        if (!visible || leftWrist == null || playerCamera == null)
        {
            if (unguidedWrist != null) unguidedWrist.SetActive(false);
            return;
        }
        if (unguidedWrist == null) BuildUnguidedWrist();
        unguidedWrist.SetActive(true);
        hintButton.interactable = assist.CanAsk;
        string caption = assist.HintSideLabel == null ? "Get Hint" : $"Get Hint · {assist.HintSideLabel}";
        if (hintButtonLabel.text != caption) hintButtonLabel.text = caption;
        string message = MariSolePanelCopy.Clean(assist.HintText ?? string.Empty);
        if (hintText.text != message) hintText.text = message;
        hintText.transform.parent.gameObject.SetActive(message.Length > 0);
        Vector3 center = leftWrist.position + Vector3.up * (wristWorldOffset.y + 0.035f) +
            playerCamera.transform.right * wristWorldOffset.x + playerCamera.transform.forward * wristWorldOffset.z;
        Vector3 direction = center - playerCamera.transform.position;
        if (direction.sqrMagnitude > 0.0001f)
            unguidedWrist.transform.SetPositionAndRotation(center, Quaternion.LookRotation(direction, Vector3.up));
    }

    private void BuildUnguidedWrist()
    {
        unguidedWrist = new GameObject("Unguided - Left Wrist Hints", typeof(RectTransform), typeof(Canvas),
            typeof(TrackedDeviceGraphicRaycaster));
        unguidedWrist.transform.SetParent(transform, false);
        Canvas canvas = unguidedWrist.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 101;
        canvas.worldCamera = playerCamera;
        var root = (RectTransform)unguidedWrist.transform;
        root.sizeDelta = new Vector2(380, 280);
        root.localScale = Vector3.one * 0.0008f;

        Image buttonBackground = CreateHintBackground(root, "Get Hint", new Vector2(0, 0), new Vector2(255, 75),
            new Color(0.35f, 0.20f, 0.10f, 1f));
        hintButton = buttonBackground.gameObject.AddComponent<Button>();
        hintButton.targetGraphic = buttonBackground;
        hintButton.onClick.AddListener(() => WorkshopUnguidedAssist.ForWrist()?.RequestHint());
        hintButtonLabel = CreateHintText(buttonBackground.rectTransform, "Get Hint", 32);
        Image clueCard = CreateHintBackground(root, "Clue Card", new Vector2(0, 115), new Vector2(380, 150),
            new Color(0.17f, 0.09f, 0.06f, 0.97f));
        clueCard.raycastTarget = false;
        hintText = CreateHintText(clueCard.rectTransform, "", 25);
    }

    private static Image CreateHintBackground(RectTransform root, string title, Vector2 position, Vector2 size, Color color)
    {
        GameObject obj = new(title, typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)obj.transform;
        rect.SetParent(root, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var image = obj.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private TMP_Text CreateHintText(RectTransform parent, string message, float size)
    {
        GameObject obj = new("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = (RectTransform)obj.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(12, 8);
        rect.offsetMax = new Vector2(-12, -8);
        var text = obj.GetComponent<TextMeshProUGUI>();
        if (wristGuideInstruction != null) text.font = wristGuideInstruction.font;
        text.text = message;
        text.fontSize = size;
        text.color = new Color(1f, 0.89f, 0.70f, 1f);
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    public static bool TryHideGuide()
    {
        if (Instance == null)
            return false;
        Instance.hasWristGuideContent = false;
        Instance.wristGuideState.Hide();
        Instance.SetWristGuideVisible(false);
        return true;
    }

    public static bool TryShowStageAssessment(
        CuttingAssessmentResult result,
        Action onRetry,
        Action onContinue)
    {
        if (Instance == null || result == null)
            return false;
        Instance.ShowStageAssessment(result, onRetry, onContinue);
        return true;
    }

    public static bool TryShowOverall(string title, string body, string footer)
    {
        if (Instance == null)
            return false;
        Instance.ShowOverall(title, body, footer);
        return true;
    }

    public static void HideForOverallDisplay()
    {
        if (Instance == null) return;
        TryHideGuide();
        Instance.DismissStageAssessment();
        Instance.followingAssessment = null;
        if (Instance.overallAssessmentPanel != null)
            Instance.overallAssessmentPanel.SetActive(false);
        if (Instance.feedbackToastPanel != null)
            Instance.feedbackToastPanel.SetActive(false);
    }

    private void ShowGuide(string title, string status, string instruction)
    {
        string sourceTitle = title;
        if (MariSolePanelCopy.IsSetupIssue(title))
        {
            string diagnostic = title + ": " + status + "\n" + instruction;
            if (lastGuideError != diagnostic) Debug.LogWarning(diagnostic, this);
            lastGuideError = diagnostic;
        }
        WorkshopPanelContentEntry authored = FindAuthoredGuide(title);
        if (authored != null)
            authored.Resolve(ref title, ref status, ref instruction);
        MariSolePanelCopy.CleanGuide(sourceTitle, ref title, ref status, ref instruction);

        if (wristGuideTitle != null) wristGuideTitle.text = title;
        if (wristGuideStatus != null) wristGuideStatus.text = status;
        if (wristGuideInstruction != null) wristGuideInstruction.text = instruction;
        if (wristGuideVisual != null)
        {
            Sprite visual = authored != null ? authored.Visual : null;
            wristGuideVisual.sprite = visual;
            wristGuideVisual.gameObject.SetActive(visual != null);
        }
        // New instructions update the stored wrist card without opening it.
        hasWristGuideContent = true;
        wristGuidePanel?.GetComponent<WorkshopFlexiblePanel>()?.RefreshLayout();
        FitWristGuideSize();

        WorkshopProcess process = WorkshopSessionManager.Instance != null
            ? WorkshopSessionManager.Instance.CurrentProcess
            : checklistProcess;
        if (process != checklistProcess)
            SetModuleChecklist(process);
        RefreshChecklistRows();
    }

    private WorkshopPanelContentEntry FindAuthoredGuide(string runtimeTitle)
    {
        authoredGuideEntries ??= GetComponentsInChildren<WorkshopPanelContentEntry>(true);
        foreach (WorkshopPanelContentEntry entry in authoredGuideEntries)
            if (entry != null && entry.Matches(runtimeTitle))
                return entry;
        return null;
    }

    public void ShowToast(string message)
    {
        RestoreToastPosition();
        ShowToastContent(message);
    }

    internal void ShowCuttingToast(string message)
    {
        if (feedbackToastPanel != null && !cutToastFollowsView)
        {
            Transform panel = feedbackToastPanel.transform;
            toastHomePosition = panel.localPosition;
            toastHomeRotation = panel.localRotation;
            cutToastFollowsView = true;
        }
        ShowToastContent(message);
        PositionCutToast();
    }

    private void ShowToastContent(string message)
    {
        if (feedbackToastText != null) feedbackToastText.text = MariSolePanelCopy.Clean(message);
        if (feedbackToastPanel != null) feedbackToastPanel.SetActive(true);
        toastHideAt = Time.time + toastDuration;
    }

    private void PositionCutToast()
    {
        if (feedbackToastPanel == null) return;
        playerCamera ??= Camera.main;
        if (playerCamera == null) return;
        Transform eye = playerCamera.transform;
        Vector3 position = eye.position + eye.forward * 1.05f + eye.right * 0.31f + eye.up * 0.17f;
        feedbackToastPanel.transform.SetPositionAndRotation(position,
            Quaternion.LookRotation(position - eye.position, Vector3.up));
    }

    private void RestoreToastPosition()
    {
        if (!cutToastFollowsView) return;
        cutToastFollowsView = false;
        if (feedbackToastPanel != null)
            feedbackToastPanel.transform.SetLocalPositionAndRotation(toastHomePosition, toastHomeRotation);
    }

    internal void ClearToastIfCurrent(string message)
    {
        if (feedbackToastText != null && feedbackToastText.text == MariSolePanelCopy.Clean(message))
        {
            feedbackToastPanel?.SetActive(false);
            RestoreToastPosition();
        }
    }

    private void ShowStageAssessment(
        CuttingAssessmentResult result,
        Action onRetry,
        Action onContinue)
    {
        if (wristGuidePanel != null) wristGuidePanel.SetActive(false);
        if (stageAssessmentTitle != null) stageAssessmentTitle.text = "CUTTING ASSESSMENT";
        if (stageAssessmentResult != null)
        {
            stageAssessmentResult.text =
                $"Overall Score: <b>{result.finalScore:0.0}%</b>\n" +
                $"Path Accuracy: {result.pathAccuracyScore:0.0}%\n" +
                $"Outline Coverage: {result.coveragePercent:0.0}%\n" +
                $"Within Tolerance: {result.withinTolerancePercent:0.0}%\n" +
                $"Average Deviation: {result.averageDeviationMillimeters:0.0} mm\n" +
                $"Sequence Violations: {result.sequenceViolations}";
        }
        if (stageAssessmentFeedback != null)
        {
            stageAssessmentFeedback.text = result.Passed
                ? "Passed. Continue, or retry for a better score. Retries affect the final stage score."
                : $"A score of {result.passingScore:0}% is required. Please retry.";
        }

        ConfigureButton(stageRetryButton, () =>
        {
            DismissStageAssessment();
            onRetry?.Invoke();
        }, true);
        ConfigureButton(stageContinueButton, () =>
        {
            DismissStageAssessment();
            onContinue?.Invoke();
        }, result.Passed);
        PositionPanelInFront(stageAssessmentPanel, assessmentDistance);
        if (stageAssessmentPanel != null) stageAssessmentPanel.SetActive(true);
    }

    private void DismissStageAssessment()
    {
        if (followingAssessment == stageAssessmentPanel)
        {
            followingAssessment = null;
            assessmentFollowVelocity = Vector3.zero;
        }
        if (stageAssessmentPanel != null)
            stageAssessmentPanel.SetActive(false);
        stageRetryButton?.onClick.RemoveAllListeners();
        stageContinueButton?.onClick.RemoveAllListeners();
        ConfigureButton(timedTracingSkipButton, null, false);
        if (originalStageContinueLabel != null)
            SetAssessmentButtonLabel(stageContinueButton, originalStageContinueLabel);
    }

    internal bool ShowTimedStage(string title, string body, string footer,
        string continueLabel, Action onContinue, Action onRetry = null, Action onSkip = null,
        string skipLabel = "Skip")
    {
        if (stageAssessmentPanel == null || stageContinueButton == null ||
            (onRetry != null && stageRetryButton == null)) return false;

        TMP_Text continueText = stageContinueButton.GetComponentInChildren<TMP_Text>(true);
        originalStageContinueLabel ??= continueText != null ? continueText.text : "Continue";
        SetAssessmentButtonLabel(stageContinueButton, continueLabel);

        if (onSkip != null && timedTracingSkipButton == null)
        {
            timedTracingSkipButton = Instantiate(stageContinueButton, stageContinueButton.transform.parent, false);
            timedTracingSkipButton.name = "Unguided Stage Skip Button";
        }
        if (onSkip != null)
            SetAssessmentButtonLabel(timedTracingSkipButton, skipLabel);

        if (stageAssessmentTitle != null) stageAssessmentTitle.text = MariSolePanelCopy.Clean(title);
        if (stageAssessmentResult != null) stageAssessmentResult.text = MariSolePanelCopy.Clean(body);
        if (stageAssessmentFeedback != null) stageAssessmentFeedback.text = MariSolePanelCopy.Clean(footer);
        ConfigureButton(stageContinueButton, BindAssessmentChoice(onContinue), true);
        ConfigureButton(stageRetryButton, BindAssessmentChoice(onRetry), onRetry != null);
        ConfigureButton(timedTracingSkipButton, BindAssessmentChoice(onSkip), onSkip != null);
        PositionPanelInFront(stageAssessmentPanel, assessmentDistance);
        return true;
    }

    private Action BindAssessmentChoice(Action action) => action == null ? null : () =>
    {
        DismissStageAssessment();
        action();
    };

    private static void SetAssessmentButtonLabel(Button button, string label)
    {
        TMP_Text text = button != null ? button.GetComponentInChildren<TMP_Text>(true) : null;
        if (text != null) text.text = label;
    }

    private void ShowOverall(string title, string body, string footer)
    {
        if (wristGuidePanel != null) wristGuidePanel.SetActive(false);
        if (stageAssessmentPanel != null) stageAssessmentPanel.SetActive(false);
        if (overallAssessmentTitle != null) overallAssessmentTitle.text = MariSolePanelCopy.Clean(title);
        if (overallAssessmentBody != null) overallAssessmentBody.text = MariSolePanelCopy.Clean(body);
        if (overallAssessmentFooter != null) overallAssessmentFooter.text = MariSolePanelCopy.Clean(footer);
        RefreshChecklistRows();
        PositionPanelInFront(overallAssessmentPanel, assessmentDistance + 0.15f);
        if (overallAssessmentPanel != null) overallAssessmentPanel.SetActive(true);
    }

    private static void ConfigureButton(Button button, Action action, bool visible)
    {
        if (button == null)
            return;
        button.onClick.RemoveAllListeners();
        if (action != null)
            button.onClick.AddListener(() => action());
        button.gameObject.SetActive(visible);
    }

    private void ShowCompletedStageAssessment(WorkshopProcess process)
    {
        WorkshopStageAssessmentResult result = checklistSession != null
            ? checklistSession.AssessmentTracker?.GetResult(process) : null;
        if (result == null || !result.completed || result.usesTimedStageRules ||
            stageAssessmentPanel == null) return;
        if (stageAssessmentTitle != null)
            stageAssessmentTitle.text = GetProcessTitle(process) + " ASSESSMENT";
        if (stageAssessmentResult != null)
            stageAssessmentResult.text = $"Stage Score: <b>{result.finalScore:0.0}%</b>\n" +
                $"Raw Score: {result.rawScore:0.0}%\nRetries: {result.retryCount}\n" +
                $"Rule Violations: {result.ruleViolationCount}\n\n{result.details}";
        if (stageAssessmentFeedback != null)
            stageAssessmentFeedback.text = "Stage complete. Select Continue.";
        // Completed production stages have no rollback path. Cutting keeps
        // its detailed Retry/Continue assessment before tray handoff.
        ConfigureButton(stageRetryButton, null, false);
        ConfigureButton(stageContinueButton, DismissStageAssessment, true);
        PositionPanelInFront(stageAssessmentPanel, assessmentDistance);
    }

    public static void RebuildAssessmentLayout(GameObject panel)
    {
        if (panel == null) return;
        foreach (RectTransform rect in panel.GetComponentsInChildren<RectTransform>(true))
        {
            if (rect == panel.transform) continue;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            Vector3 position = rect.anchoredPosition3D;
            position.z = 0f;
            rect.anchoredPosition3D = position;
        }
        foreach (TMP_Text text in panel.GetComponentsInChildren<TMP_Text>(true))
        {
            text.lineSpacing = 0f;
            text.paragraphSpacing = 4f;
        }
        RectTransform canvasRect = panel.GetComponent<RectTransform>();
        WorkshopFlexiblePanel layout = panel.GetComponent<WorkshopFlexiblePanel>() ??
            panel.AddComponent<WorkshopFlexiblePanel>();
        layout.Configure(canvasRect.rect.width, false);
        layout.RefreshLayout();
    }

    private void PositionPanelInFront(GameObject panel, float distance)
    {
        if (panel == null) return;
        if (stageAssessmentPanel != null && stageAssessmentPanel != panel)
            stageAssessmentPanel.SetActive(false);
        if (overallAssessmentPanel != null && overallAssessmentPanel != panel)
            overallAssessmentPanel.SetActive(false);
        SetWristGuideVisible(false);
        if (feedbackToastPanel != null) feedbackToastPanel.SetActive(false);
        foreach (CuttingAssessmentPanel legacy in FindObjectsByType<CuttingAssessmentPanel>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            legacy.gameObject.SetActive(false);

        if (panel == overallAssessmentPanel && overallAssessmentBaseScale <= 0f)
            overallAssessmentBaseScale = Mathf.Max(0.00001f, Mathf.Abs(panel.transform.lossyScale.x));
        if (panel != overallAssessmentPanel && stageAssessmentBaseScale <= 0f)
            stageAssessmentBaseScale = Mathf.Max(0.00001f, Mathf.Abs(panel.transform.lossyScale.x));
        panel.SetActive(true);
        RebuildAssessmentLayout(panel);
        RectTransform rect = panel.GetComponent<RectTransform>();
        float baseScale = panel == overallAssessmentPanel ? overallAssessmentBaseScale : stageAssessmentBaseScale;
        float scale = Mathf.Min(baseScale, assessmentMaximumWidth / Mathf.Max(1f, rect.rect.width),
            assessmentMaximumHeight / Mathf.Max(1f, rect.rect.height));
        Vector3 inherited = panel.transform.parent != null ? panel.transform.parent.lossyScale : Vector3.one;
        panel.transform.localScale = new Vector3(scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.x)),
            scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.y)), scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.z)));
        followingAssessment = panel;
        followingAssessmentDistance = distance;
        assessmentFollowVelocity = Vector3.zero;
        UpdateAssessmentFollow(true);
    }

    private void UpdateAssessmentFollow(bool snap)
    {
        if (followingAssessment == null || !followingAssessment.activeInHierarchy) return;
        playerCamera ??= Camera.main;
        if (playerCamera == null) return;
        Vector3 forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.ProjectOnPlane(playerCamera.transform.up, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f) return;
        forward.Normalize();
        Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
        Vector3 center = playerCamera.transform.position + forward * followingAssessmentDistance +
            Vector3.up * assessmentVerticalOffset;
        RectTransform rect = followingAssessment.GetComponent<RectTransform>();
        Vector2 visualCenter = rect.rect.center;
        Vector3 scale = followingAssessment.transform.lossyScale;
        Vector3 target = center - rotation * new Vector3(visualCenter.x * Mathf.Abs(scale.x),
            visualCenter.y * Mathf.Abs(scale.y), 0f);
        Transform follow = followingAssessment.transform;
        if (snap || (follow.position - target).sqrMagnitude > 6.25f)
        {
            follow.SetPositionAndRotation(target, rotation);
            assessmentFollowVelocity = Vector3.zero;
            return;
        }
        follow.position = assessmentSmoothTime <= 0f ? target : Vector3.SmoothDamp(follow.position, target,
            ref assessmentFollowVelocity, assessmentSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        follow.rotation = assessmentRotationSpeed <= 0f ? rotation : Quaternion.Slerp(follow.rotation, rotation,
            1f - Mathf.Exp(-assessmentRotationSpeed * Time.unscaledDeltaTime));
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        SetModuleChecklist(process);
    }

    private void SetModuleChecklist(WorkshopProcess process)
    {
        checklistProcess = process;
        activeStepLabels.Clear();
        activeStepLabels.AddRange(WorkshopChecklistProgress.GetSteps(process,
            WorkshopChecklistProgress.UsesDerbyLastingChecklist(checklistSession)));
        if (checklistTitle != null)
            checklistTitle.text = GetProcessTitle(process);
        RefreshChecklistRows();
    }

    private void RefreshChecklistRows()
    {
        if (checklistRows == null)
            return;
        currentChecklistStep = checklistProgress.NextStep(checklistProcess);
        for (int i = 0; i < checklistRows.Length; i++)
        {
            ChecklistRow row = checklistRows[i];
            bool visible = i < activeStepLabels.Count;
            if (row?.root != null) row.root.SetActive(visible);
            if (!visible || row == null) continue;
            bool summary = checklistProcess == WorkshopProcess.Completed;
            bool completed = summary
                ? checklistProgress.IsModuleComplete(WorkshopChecklistProgress.ProductionStages[i])
                : i < currentChecklistStep;
            bool current = !summary && !completed && i == currentChecklistStep;
            if (row.label != null)
                row.label.text = (completed ? "[x]" : current ? ">" : "[ ]") + "  " + MariSolePanelCopy.Clean(activeStepLabels[i]);
            if (row.checkbox != null)
                row.checkbox.color = completed ? CompletedColor : current ? CurrentColor : PendingColor;
        }
        checklistPanel?.GetComponent<WorkshopFlexiblePanel>()?.RefreshLayout();
    }

    private void ResolvePlayerReferences()
    {
        playerCamera = Camera.main;
        leftWrist = FindTransform("hands:b_l_hand") ??
                    FindTransform("Left Controller") ??
                    FindTransform("LeftHand Controller");
    }

    private static Transform FindTransform(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static string GetProcessTitle(WorkshopProcess process) => process switch
    {
        WorkshopProcess.PatternMaking => "PATTERN MAKING / TRACING",
        WorkshopProcess.Cutting => "CUTTING",
        WorkshopProcess.BondingAndGluing => "BONDING & GLUING",
        WorkshopProcess.Stitching => "STITCHING",
        WorkshopProcess.Lasting => "LASTING",
        WorkshopProcess.FinishingAndBoxing => "FINISHING & BOXING",
        WorkshopProcess.Completed => "WORKSHOP COMPLETE",
        _ => "WORKSHOP CHECKLIST"
    };

#if UNITY_EDITOR
    public void ConfigureEditorReferences(
        GameObject checklist,
        TMP_Text checklistHeading,
        ChecklistRow[] rows,
        GameObject wrist,
        TMP_Text wristTitle,
        TMP_Text wristStatus,
        TMP_Text wristInstruction,
        Image wristVisual,
        GameObject toast,
        TMP_Text toastText,
        GameObject stageAssessment,
        TMP_Text stageTitle,
        TMP_Text stageResult,
        TMP_Text stageFeedback,
        Button retry,
        Button continueButton,
        GameObject overall,
        TMP_Text overallTitle,
        TMP_Text overallBody,
        TMP_Text overallFooter)
    {
        checklistPanel = checklist;
        checklistTitle = checklistHeading;
        checklistRows = rows;
        wristGuidePanel = wrist;
        wristGuideTitle = wristTitle;
        wristGuideStatus = wristStatus;
        wristGuideInstruction = wristInstruction;
        wristGuideVisual = wristVisual;
        feedbackToastPanel = toast;
        feedbackToastText = toastText;
        stageAssessmentPanel = stageAssessment;
        stageAssessmentTitle = stageTitle;
        stageAssessmentResult = stageResult;
        stageAssessmentFeedback = stageFeedback;
        stageRetryButton = retry;
        stageContinueButton = continueButton;
        overallAssessmentPanel = overall;
        overallAssessmentTitle = overallTitle;
        overallAssessmentBody = overallBody;
        overallAssessmentFooter = overallFooter;
    }
#endif
}
