using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
    [SerializeField] private Vector3 wristWorldOffset = new(-0.04f, 0.13f, 0.03f);
    [SerializeField, Min(1f)] private float wristFollowSpeed = 12f;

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

    [Header("Overall Assessment")]
    [SerializeField] private GameObject overallAssessmentPanel;
    [SerializeField] private TMP_Text overallAssessmentTitle;
    [SerializeField] private TMP_Text overallAssessmentBody;
    [SerializeField] private TMP_Text overallAssessmentFooter;

    private readonly List<string> activeStepLabels = new();
    private readonly List<string[]> activeStepKeywords = new();
    private WorkshopProcess checklistProcess = WorkshopProcess.ShoeSelection;
    private int currentChecklistStep;
    private Transform leftWrist;
    private Camera playerCamera;
    private float toastHideAt;
    private Vector3 wristGuideScale;
    private WorkshopPanelContentEntry[] authoredGuideEntries;

    private static readonly Color PendingColor = new(0.35f, 0.40f, 0.42f, 1f);
    private static readonly Color CurrentColor = new(1f, 0.76f, 0.16f, 1f);
    private static readonly Color CompletedColor = new(0.18f, 0.84f, 0.43f, 1f);

    private void Awake()
    {
        Instance = this;
        authoredGuideEntries = GetComponentsInChildren<WorkshopPanelContentEntry>(true);
        wristGuideScale = wristGuidePanel != null
            ? wristGuidePanel.transform.localScale
            : Vector3.one;
        if (wristGuidePanel != null) wristGuidePanel.SetActive(false);
        if (feedbackToastPanel != null) feedbackToastPanel.SetActive(false);
        if (stageAssessmentPanel != null) stageAssessmentPanel.SetActive(false);
        if (overallAssessmentPanel != null) overallAssessmentPanel.SetActive(false);
        if (checklistPanel != null) checklistPanel.SetActive(true);
    }

    private void Start()
    {
        ResolvePlayerReferences();
        WorkshopSessionManager session = WorkshopSessionManager.Instance;
        if (session != null)
        {
            session.ProcessChanged += OnProcessChanged;
            SetModuleChecklist(session.CurrentProcess);
        }
    }

    private void OnDestroy()
    {
        WorkshopSessionManager session = WorkshopSessionManager.Instance;
        if (session != null)
            session.ProcessChanged -= OnProcessChanged;
        if (Instance == this)
            Instance = null;
    }

    private void LateUpdate()
    {
        if (feedbackToastPanel != null && feedbackToastPanel.activeSelf && Time.time >= toastHideAt)
            feedbackToastPanel.SetActive(false);

        if (wristGuidePanel == null || !wristGuidePanel.activeSelf)
            return;
        if (leftWrist == null || playerCamera == null)
            ResolvePlayerReferences();
        if (leftWrist == null || playerCamera == null)
            return;

        Vector3 targetPosition = leftWrist.position +
                                 Vector3.up * wristWorldOffset.y +
                                 playerCamera.transform.right * wristWorldOffset.x +
                                 playerCamera.transform.forward * wristWorldOffset.z;
        Quaternion targetRotation = Quaternion.LookRotation(
            targetPosition - playerCamera.transform.position,
            Vector3.up);
        float blend = 1f - Mathf.Exp(-wristFollowSpeed * Time.unscaledDeltaTime);
        wristGuidePanel.transform.position = Vector3.Lerp(
            wristGuidePanel.transform.position,
            targetPosition,
            blend);
        wristGuidePanel.transform.rotation = Quaternion.Slerp(
            wristGuidePanel.transform.rotation,
            targetRotation,
            blend);
        wristGuidePanel.transform.localScale = wristGuideScale;
    }

    public static bool TryShowGuide(string title, string status, string instruction)
    {
        if (Instance == null)
            return false;
        Instance.ShowGuide(title, status, instruction);
        return true;
    }

    public static bool TryHideGuide()
    {
        if (Instance == null)
            return false;
        if (Instance.wristGuidePanel != null)
            Instance.wristGuidePanel.SetActive(false);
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

    private void ShowGuide(string title, string status, string instruction)
    {
        WorkshopPanelContentEntry authored = FindAuthoredGuide(title);
        if (authored != null)
            authored.Resolve(ref title, ref status, ref instruction);

        if (wristGuideTitle != null) wristGuideTitle.text = title;
        if (wristGuideStatus != null) wristGuideStatus.text = status;
        if (wristGuideInstruction != null) wristGuideInstruction.text = instruction;
        if (wristGuideVisual != null)
        {
            Sprite visual = authored != null ? authored.Visual : null;
            wristGuideVisual.sprite = visual;
            wristGuideVisual.gameObject.SetActive(visual != null);
        }
        if (wristGuidePanel != null) wristGuidePanel.SetActive(true);

        WorkshopProcess process = WorkshopSessionManager.Instance != null
            ? WorkshopSessionManager.Instance.CurrentProcess
            : checklistProcess;
        if (process != checklistProcess)
            SetModuleChecklist(process);
        UpdateChecklistFromInstruction(title + " " + instruction);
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
        if (feedbackToastText != null) feedbackToastText.text = message;
        if (feedbackToastPanel != null) feedbackToastPanel.SetActive(true);
        toastHideAt = Time.time + toastDuration;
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

        ConfigureButton(stageRetryButton, onRetry, true);
        ConfigureButton(stageContinueButton, onContinue, result.Passed);
        PositionPanelInFront(stageAssessmentPanel, 1.15f);
        if (stageAssessmentPanel != null) stageAssessmentPanel.SetActive(true);
    }

    private void ShowOverall(string title, string body, string footer)
    {
        if (wristGuidePanel != null) wristGuidePanel.SetActive(false);
        if (stageAssessmentPanel != null) stageAssessmentPanel.SetActive(false);
        if (overallAssessmentTitle != null) overallAssessmentTitle.text = title;
        if (overallAssessmentBody != null) overallAssessmentBody.text = body;
        if (overallAssessmentFooter != null) overallAssessmentFooter.text = footer;
        MarkChecklistComplete();
        PositionPanelInFront(overallAssessmentPanel, 1.35f);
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

    private void PositionPanelInFront(GameObject panel, float distance)
    {
        if (panel == null)
            return;
        playerCamera ??= Camera.main;
        if (playerCamera == null)
            return;
        Transform cameraTransform = playerCamera.transform;
        panel.transform.position = cameraTransform.position +
                                   cameraTransform.forward * distance +
                                   Vector3.up * 0.02f;
        panel.transform.rotation = Quaternion.LookRotation(
            panel.transform.position - cameraTransform.position,
            Vector3.up);
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        SetModuleChecklist(process);
    }

    private void SetModuleChecklist(WorkshopProcess process)
    {
        checklistProcess = process;
        currentChecklistStep = 0;
        activeStepLabels.Clear();
        activeStepKeywords.Clear();

        switch (process)
        {
            case WorkshopProcess.PatternMaking:
                AddStep("Place the leather", "leather", "snap");
                AddStep("Get the chalk", "chalk");
                AddStep("Trace all patterns", "trace", "tracing");
                break;
            case WorkshopProcess.Cutting:
                AddStep("Get the scissors", "scissors");
                AddStep("Cut all pattern outlines", "cutting", "cut pattern");
                AddStep("Review the cutting score", "assessment", "score");
                AddStep("Collect the cut pieces", "cut pieces", "pattern tray");
                break;
            case WorkshopProcess.BondingAndGluing:
                AddStep("Move the tray to the gluing table", "gluing table", "tray");
                AddStep("Place the pattern pieces", "placement", "place pattern");
                AddStep("Apply Rugby to GluePoints", "rugby", "glue coverage");
                AddStep("Assemble the glued upper", "assembly", "glued upper");
                break;
            case WorkshopProcess.Stitching:
                AddStep("Place the upper at the sewing station", "place", "sewing station");
                AddStep("Sew the left seam", "left seam");
                AddStep("Sew the right seam", "right seam");
                AddStep("Sew the vertical seam", "vertical");
                AddStep("Complete the stitched upper", "stitching complete", "assessment passed");
                break;
            case WorkshopProcess.Lasting:
                AddStep("Fit the upper on the Shoe Last", "shoe last", "fit");
                AddStep("Place the midsole", "midsole");
                AddStep("Apply Rugby", "rugby", "glue");
                AddStep("Stretch the upper", "stretch");
                AddStep("Place and hammer the nails", "nail", "hammer");
                AddStep("Dry the lasted shoe", "drying", "dry");
                AddStep("Remove the nails", "remove nail", "claw");
                AddStep("Pull the shoe from the last", "pull", "heel");
                AddStep("Attach the outsole", "outsole");
                break;
            case WorkshopProcess.FinishingAndBoxing:
                AddStep("Place the finished shoe", "receive", "place shoe");
                AddStep("Clean the shoe", "clean");
                AddStep("Apply and buff polish", "polish", "cream", "buff");
                AddStep("Attach the insole", "insole");
                AddStep("Park the finished shoes", "move the shoe aside", "parking");
                AddStep("Prepare the tissue paper", "prepare paper", "tissuepapermaterials");
                AddStep("Place the shoes in the box", "place right shoe", "place left shoe");
                AddStep("Fold the TissueTop", "cover shoe", "folding paper");
                AddStep("Close the lid", "close box", "lid");
                break;
            case WorkshopProcess.Completed:
                AddStep("Workshop simulation complete", "overall");
                break;
        }

        if (checklistTitle != null)
            checklistTitle.text = GetProcessTitle(process);
        RefreshChecklistRows();
    }

    private void AddStep(string label, params string[] keywords)
    {
        activeStepLabels.Add(label);
        activeStepKeywords.Add(keywords);
    }

    private void UpdateChecklistFromInstruction(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return;
        string normalized = content.ToLowerInvariant();
        int matched = -1;
        for (int i = 0; i < activeStepKeywords.Count; i++)
        {
            foreach (string keyword in activeStepKeywords[i])
            {
                if (!string.IsNullOrWhiteSpace(keyword) && normalized.Contains(keyword))
                {
                    matched = i;
                    break;
                }
            }
            if (matched >= 0)
                break;
        }
        if (matched >= 0)
            currentChecklistStep = Mathf.Max(currentChecklistStep, matched);
        RefreshChecklistRows();
    }

    private void RefreshChecklistRows()
    {
        if (checklistRows == null)
            return;
        for (int i = 0; i < checklistRows.Length; i++)
        {
            ChecklistRow row = checklistRows[i];
            bool visible = i < activeStepLabels.Count;
            if (row?.root != null) row.root.SetActive(visible);
            if (!visible || row == null) continue;
            if (row.label != null)
            {
                string prefix = i < currentChecklistStep ? "✓" : i == currentChecklistStep ? "▶" : "○";
                row.label.text = prefix + "  " + activeStepLabels[i];
            }
            if (row.checkbox != null)
                row.checkbox.color = i < currentChecklistStep
                    ? CompletedColor
                    : i == currentChecklistStep ? CurrentColor : PendingColor;
        }
    }

    private void MarkChecklistComplete()
    {
        currentChecklistStep = activeStepLabels.Count;
        RefreshChecklistRows();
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
