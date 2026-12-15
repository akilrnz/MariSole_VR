using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using TMPro;

[RequireComponent(typeof(WorkshopEventLogger))]
public class WorkshopSessionManager : MonoBehaviour
{
    public static WorkshopSessionManager Instance { get; private set; }
    private static bool replayRequested;

    internal static void BeginReplay()
    {
        LeatherMaterialSelection.Clear();
        replayRequested = true;
    }

    public event Action<ShoeDefinition> ShoeSelected;
    public event Action<WorkshopProcess> ProcessChanged;
    public event Action<WorkshopRuleResult> ValidationEvaluated;

    [SerializeField] private List<ShoeDefinition> availableShoes = new();
    [SerializeField] private PatternManager patternManager;

    private readonly HashSet<WorkshopProcess> completedProcesses = new();
    private WorkshopEventLogger eventLogger;
    private WorkshopAssessmentTracker assessmentTracker;
    private UnguidedTracingAssessment timedTracing;
    private bool awaitingGuidedTracingReview;
    private CuttingManager cuttingManager;
    private GluingSequenceManager gluingSequenceManager;
    private SewingWorkflowManager sewingWorkflowManager;
    private LastingWorkflowManager lastingWorkflowManager;
    private FinishingBoxingWorkflowManager finishingBoxingWorkflowManager;
    private LeatherRespawn leather;

    public IReadOnlyList<ShoeDefinition> AvailableShoes => availableShoes;
    public ShoeDefinition SelectedShoe { get; private set; }
    public bool UsesPairedShoeHandoff =>
        string.Equals(SelectedShoe?.ShoeId, "oxford", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(SelectedShoe?.ShoeId, "derby", StringComparison.OrdinalIgnoreCase);
    public bool StopAfterBondingTrayForTesting { get; private set; }
    public string LastValidationMessage { get; private set; } = string.Empty;
    public WorkshopAssessmentTracker AssessmentTracker => assessmentTracker;
    public WorkshopProcess CurrentProcess { get; private set; } =
        WorkshopProcess.ShoeSelection;

#if UNITY_EDITOR
    public void ForceFinishingProcessForTesting()
    {
        if (CurrentProcess == WorkshopProcess.FinishingAndBoxing)
            return;

        CurrentProcess = WorkshopProcess.FinishingAndBoxing;
        assessmentTracker?.BeginStage(CurrentProcess);
        ProcessChanged?.Invoke(CurrentProcess);
        eventLogger?.Record(
            "FinishingTestStart",
            "Editor test mode started directly from the completed lasting shoe.",
            CurrentProcess);
    }
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (FindFirstObjectByType<LeatherWorkflow>(FindObjectsInactive.Include) == null ||
            FindFirstObjectByType<WorkshopSessionManager>(FindObjectsInactive.Include) != null)
        {
            return;
        }

        new GameObject(
            "Workshop Session",
            typeof(WorkshopEventLogger),
            typeof(WorkshopSessionManager)
        );
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (GetComponent<WorkshopSettingsMenu>() == null)
            gameObject.AddComponent<WorkshopSettingsMenu>();
        eventLogger = GetComponent<WorkshopEventLogger>();
        assessmentTracker = GetComponent<WorkshopAssessmentTracker>();
        if (assessmentTracker == null)
            assessmentTracker = gameObject.AddComponent<WorkshopAssessmentTracker>();
        patternManager ??= FindFirstObjectByType<PatternManager>(
            FindObjectsInactive.Include
        );
        if (patternManager != null)
        {
            timedTracing = gameObject.AddComponent<UnguidedTracingAssessment>();
            timedTracing.Configure(this, patternManager);
        }
        cuttingManager = GetComponent<CuttingManager>();
        if (cuttingManager == null)
            cuttingManager = gameObject.AddComponent<CuttingManager>();
        cuttingManager.Configure(this);

        gluingSequenceManager = GetComponent<GluingSequenceManager>();
        if (gluingSequenceManager == null)
            gluingSequenceManager = gameObject.AddComponent<GluingSequenceManager>();
        gluingSequenceManager.Configure(this);

        sewingWorkflowManager = GetComponent<SewingWorkflowManager>();
        if (sewingWorkflowManager == null)
            sewingWorkflowManager = gameObject.AddComponent<SewingWorkflowManager>();
        sewingWorkflowManager.Configure(this);

        lastingWorkflowManager = GetComponent<LastingWorkflowManager>();
        if (lastingWorkflowManager == null)
            lastingWorkflowManager = gameObject.AddComponent<LastingWorkflowManager>();
        lastingWorkflowManager.Configure(this);

        finishingBoxingWorkflowManager = GetComponent<FinishingBoxingWorkflowManager>();
        if (finishingBoxingWorkflowManager == null)
            finishingBoxingWorkflowManager = gameObject.AddComponent<FinishingBoxingWorkflowManager>();
        finishingBoxingWorkflowManager.Configure(this);

        leather = FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);
        leather?.SetInteractionEnabled(false);

        // The authored Workshop UI now owns tracing guidance. Remove any old
        // scene copy that survived an older save or merge so it can never
        // overlap the new guide panel in Play Mode.
        foreach (TracingAssessmentPanel legacy in FindObjectsByType<TracingAssessmentPanel>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
            if (legacy != null)
                Destroy(legacy.gameObject);

        foreach (ShoeDefinition resourceShoe in Resources.LoadAll<ShoeDefinition>(
                     "ShoeDefinitions"))
        {
            if (resourceShoe == null)
                continue;

            bool alreadyAvailable = availableShoes.Exists(existing =>
                existing != null && string.Equals(
                    existing.ShoeId,
                    resourceShoe.ShoeId,
                    StringComparison.OrdinalIgnoreCase
                ));
            if (!alreadyAvailable)
                availableShoes.Add(resourceShoe);
        }
    }

    private void OnEnable()
    {
        if (patternManager != null)
            patternManager.TracingFinished += OnPatternMakingFinished;
    }

    private void OnDisable()
    {
        if (patternManager != null)
            patternManager.TracingFinished -= OnPatternMakingFinished;

        if (Instance == this)
            Instance = null;
    }

    private void Start()
    {
        assessmentTracker?.BeginStage(CurrentProcess);
        eventLogger.Record(
            "SessionStarted",
            $"Loaded {availableShoes.Count} available shoe definition(s). Mode: {WorkshopGuidanceMode.Name}.",
            CurrentProcess
        );

        if (replayRequested)
        {
            replayRequested = false;
            ShoeSelectionPanel.Create(this).FacePlayerTowardBoard();
            return;
        }

#if UNITY_EDITOR
        bool oxfordFinishingRequested = UnityEditor.SessionState.GetBool(
            FinishingBoxingWorkflowManager.OxfordFinishingTestKey, false);
        if (WorkshopGuidanceMode.IsUnguidedEditorTest && !oxfordFinishingRequested)
        {
            ShoeSelectionPanel.Create(this).FacePlayerTowardBoard();
            return;
        }

        bool derbyBoxingRequested = UnityEditor.SessionState.GetBool(
            FinishingBoxingWorkflowManager.DerbyBoxingTestKey, false);
        bool derbyFinishingRequested = UnityEditor.SessionState.GetBool(
            FinishingBoxingWorkflowManager.DerbyFinishingTestKey, false);
        bool oxfordLeftLaceRequested = UnityEditor.SessionState.GetBool(
            FinishingBoxingWorkflowManager.OxfordLeftLaceTestKey, false);
        bool otherTestRequested =
            UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyLastingTableTestKey, false) ||
            UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyMidsoleTestKey, false) ||
            UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyLastingHandoffTestKey, false) ||
            UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyPairTestKey, false);
        bool useDefaultCheckpoint = !otherTestRequested && gameObject.scene.name == "Workshop Module";
        bool useDefaultFinishingCheckpoint = useDefaultCheckpoint &&
            !oxfordLeftLaceRequested && !oxfordFinishingRequested && !derbyFinishingRequested && !derbyBoxingRequested;
        if (useDefaultFinishingCheckpoint && WorkshopStitchingTestMode.OpenedDirectlyInWorkshop)
        {
            WorkshopBondingTestMode bondingTest =
                FindFirstObjectByType<WorkshopBondingTestMode>(FindObjectsInactive.Include);
            if (bondingTest != null && bondingTest.isActiveAndEnabled && bondingTest.TryBegin(this))
                return;
        }
        bool startAtOxfordFinishing = oxfordLeftLaceRequested || oxfordFinishingRequested ||
            (useDefaultFinishingCheckpoint && FinishingBoxingWorkflowManager.UseOxfordFinishingForRegularPlay);
        bool startAtBoxing = !startAtOxfordFinishing &&
            (derbyBoxingRequested || (useDefaultFinishingCheckpoint && FinishingBoxingWorkflowManager.UseDerbyBoxingForRegularPlay));
        if (startAtOxfordFinishing || startAtBoxing || derbyFinishingRequested ||
            (useDefaultFinishingCheckpoint && FinishingBoxingWorkflowManager.UseDerbyFinishingForRegularPlay))
        {
            UnityEditor.SessionState.EraseBool(FinishingBoxingWorkflowManager.DerbyFinishingTestKey);
            UnityEditor.SessionState.EraseBool(FinishingBoxingWorkflowManager.DerbyBoxingTestKey);
            UnityEditor.SessionState.EraseBool(FinishingBoxingWorkflowManager.OxfordFinishingTestKey);
            UnityEditor.SessionState.EraseBool(FinishingBoxingWorkflowManager.OxfordLeftLaceTestKey);
            string testShoeId = startAtOxfordFinishing ? "oxford" : "derby";
            ShoeDefinition testShoe = availableShoes.Find(shoe => shoe != null &&
                string.Equals(shoe.ShoeId, testShoeId, StringComparison.OrdinalIgnoreCase));
            Material testLeather = startAtOxfordFinishing
                ? UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Prefabs/Models/ShoePattern/TanLeather.mat") : null;
            if (finishingBoxingWorkflowManager != null &&
                finishingBoxingWorkflowManager.TrySeedFinishingTray(testShoe, startAtBoxing, testLeather,
                    skipToLeftLace: oxfordLeftLaceRequested))
            {
                SelectedShoe = testShoe;
                foreach (WorkshopProcess process in new[] { WorkshopProcess.ShoeSelection, WorkshopProcess.PatternMaking,
                             WorkshopProcess.Cutting, WorkshopProcess.BondingAndGluing, WorkshopProcess.Stitching,
                             WorkshopProcess.Lasting })
                    completedProcesses.Add(process);
                foreach (ShoeSelectionPanel selection in FindObjectsByType<ShoeSelectionPanel>(FindObjectsSortMode.None))
                    if (selection.gameObject.scene == gameObject.scene) selection.gameObject.SetActive(false);
                leather?.SetInteractionEnabled(false);
                ShoeSelected?.Invoke(testShoe);
                ChangeProcess(WorkshopProcess.FinishingAndBoxing);
                return;
            }
        }

        if (useDefaultCheckpoint && FinishingBoxingWorkflowManager.UseShoeSelectionForRegularPlay)
        {
            ShoeSelectionPanel.Create(this).FacePlayerTowardBoard();
            return;
        }

        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate.gameObject.activeInHierarchy &&
                string.Equals(candidate.name, "FinishingStartForTesting", StringComparison.OrdinalIgnoreCase))
            {
                // FinishingBoxingWorkflowManager owns this test start. Do not let
                // the older stitching shortcut or shoe-selection UI override it.
                return;
            }
        }
#endif

#if UNITY_EDITOR
        if (UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyLastingTableTestKey, false))
        {
            UnityEditor.SessionState.EraseBool(WorkshopStitchingTestMode.DerbyLastingTableTestKey);
            WorkshopStitchingTestMode test = FindFirstObjectByType<WorkshopStitchingTestMode>(FindObjectsInactive.Include);
            if (test != null && test.TryBeginDerbyPair(this, startAtHandoff: true, startAtLastingTable: true))
                return;
        }

        if (UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyMidsoleTestKey, false))
        {
            UnityEditor.SessionState.EraseBool(WorkshopStitchingTestMode.DerbyMidsoleTestKey);
            WorkshopStitchingTestMode test = FindFirstObjectByType<WorkshopStitchingTestMode>(FindObjectsInactive.Include);
            if (test != null && test.TryBeginDerbyPair(this, startAtHandoff: true, startAtMidsole: true))
                return;
        }

        if (UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyLastingHandoffTestKey, false))
        {
            UnityEditor.SessionState.EraseBool(WorkshopStitchingTestMode.DerbyLastingHandoffTestKey);
            WorkshopStitchingTestMode handoffTest =
                FindFirstObjectByType<WorkshopStitchingTestMode>(FindObjectsInactive.Include);
            if (handoffTest != null && handoffTest.TryBeginDerbyPair(this, startAtHandoff: true))
                return;
        }

        if (UnityEditor.SessionState.GetBool(WorkshopStitchingTestMode.DerbyPairTestKey, false))
        {
            UnityEditor.SessionState.EraseBool(WorkshopStitchingTestMode.DerbyPairTestKey);
            WorkshopStitchingTestMode derbyTest =
                FindFirstObjectByType<WorkshopStitchingTestMode>(FindObjectsInactive.Include);
            if (derbyTest != null && derbyTest.TryBeginDerbyPair(this))
                return;
        }

#endif

        WorkshopStitchingTestMode stitchingTest =
            FindFirstObjectByType<WorkshopStitchingTestMode>(FindObjectsInactive.Include);
        if (stitchingTest != null && stitchingTest.TryBegin(this))
            return;
        ShoeSelectionPanel.Create(this).FacePlayerTowardBoard();
    }

#if UNITY_EDITOR
    internal PatternTray StitchingHandoffTestTray { get; private set; }

    internal void BeginDerbyLastingTestMode(ShoeDefinition shoe, GameObject upper)
    {
        SelectedShoe = shoe;
        foreach (WorkshopProcess step in new[] { WorkshopProcess.ShoeSelection, WorkshopProcess.PatternMaking,
                     WorkshopProcess.Cutting, WorkshopProcess.BondingAndGluing, WorkshopProcess.Stitching })
            completedProcesses.Add(step);
        leather?.SetInteractionEnabled(false);
        ShoeSelected?.Invoke(shoe);
        ChangeProcess(WorkshopProcess.Lasting);
        lastingWorkflowManager?.PositionAtLastingForTest(upper != null ? upper.transform : null);
    }
#endif

    public void BeginStitchingTestMode(ShoeDefinition shoe, GameObject upper, PatternTray handoffTray = null)
    {
        if (shoe == null || upper == null) return;
#if UNITY_EDITOR
        StitchingHandoffTestTray = handoffTray;
#endif
        SelectedShoe = shoe;
        completedProcesses.Add(WorkshopProcess.ShoeSelection);
        completedProcesses.Add(WorkshopProcess.PatternMaking);
        completedProcesses.Add(WorkshopProcess.Cutting);
        completedProcesses.Add(WorkshopProcess.BondingAndGluing);
        leather?.SetInteractionEnabled(false);
        eventLogger.Record(
            "StitchingTestStarted",
            handoffTray != null ? "Started with both stitched uppers in the Pattern Tray."
                : $"Started after bonding with {upper.name} already available.",
            WorkshopProcess.Stitching);
        ShoeSelected?.Invoke(shoe);
        ChangeProcess(WorkshopProcess.Stitching);
    }

#if UNITY_EDITOR
    public void BeginBondingTestMode(ShoeDefinition shoe, bool stopAfterTrayCollection = false)
    {
        if (shoe == null)
            return;

        StopAfterBondingTrayForTesting = stopAfterTrayCollection;
        SelectedShoe = shoe;
        completedProcesses.Add(WorkshopProcess.ShoeSelection);
        completedProcesses.Add(WorkshopProcess.PatternMaking);
        completedProcesses.Add(WorkshopProcess.Cutting);
        leather?.SetInteractionEnabled(false);
        eventLogger.Record(
            "BondingTestStarted",
            "Started with the cut pattern pieces already collected on the gluing table.",
            WorkshopProcess.BondingAndGluing);
        ShoeSelected?.Invoke(shoe);
        ChangeProcess(WorkshopProcess.BondingAndGluing);
    }
#endif

    public bool SelectShoe(ShoeDefinition shoe)
    {
        WorkshopRuleResult sequenceRule =
            WorkshopRuleValidator.ValidateSequence(
                CurrentProcess,
                WorkshopProcess.ShoeSelection
            );
        if (!Evaluate(sequenceRule))
            return false;

        if (shoe == null)
            return Evaluate(WorkshopRuleResult.Fail("No shoe was selected."));

        if (!shoe.IsValid(out string reason))
            return Evaluate(WorkshopRuleResult.Fail(reason));

        if (patternManager == null || !patternManager.ConfigureForShoe(shoe))
        {
            return Evaluate(WorkshopRuleResult.Fail(
                "The selected shoe's pattern set could not be loaded."
            ));
        }

        SelectedShoe = shoe;
        leather?.SetInteractionEnabled(true);
        eventLogger.Record("ShoeSelected", shoe.DisplayName, CurrentProcess);
        ShoeSelected?.Invoke(shoe);
        ChangeProcess(WorkshopProcess.PatternMaking);
        return true;
    }

    public bool CanPerform(WorkshopProcess process)
    {
        WorkshopRuleResult result =
            WorkshopRuleValidator.ValidateSequence(CurrentProcess, process);
        return Evaluate(result);
    }

    public bool TryCompleteCurrentProcess(bool requirementsMet, string details)
    {
        if (!requirementsMet)
            return Evaluate(WorkshopRuleResult.Fail(details));

        assessmentTracker?.CompleteStage(CurrentProcess, details);
        completedProcesses.Add(CurrentProcess);
        eventLogger.Record("ProcessCompleted", details, CurrentProcess);
        ChangeProcess(GetNextProcess(CurrentProcess));
        return true;
    }

    public bool IsProcessCompleted(WorkshopProcess process) =>
        completedProcesses.Contains(process);

    public void RecordEvent(string eventType, string details)
    {
        eventLogger?.Record(eventType, details, CurrentProcess);
    }

    public void ReportStageScore(WorkshopProcess process, float rawScore, string details)
    {
        assessmentTracker?.ReportStageScore(process, rawScore, details);
        eventLogger?.Record(
            "StageScoreUpdated",
            $"Raw score {Mathf.Clamp(rawScore, 0f, 100f):0.0}%. {details}",
            process);
    }

    public void RegisterStageRetry(WorkshopProcess process, string reason)
    {
        assessmentTracker?.RegisterRetry(process, reason);
        eventLogger?.Record("StageRetried", reason, process);
    }

    private void OnPatternMakingFinished()
    {
        if (awaitingGuidedTracingReview)
            return;
        if (CurrentProcess != WorkshopProcess.PatternMaking)
        {
            Evaluate(WorkshopRuleResult.Fail(
                "Tracing completion was received outside Pattern Making."
            ));
            return;
        }

        WorkshopRuleResult result =
            WorkshopRuleValidator.ValidatePatternMaking(
                SelectedShoe,
                patternManager
            );
        if (Evaluate(result))
        {
            if (!WorkshopGuidanceMode.IsGuided && timedTracing != null)
            {
                timedTracing.FinishTracing(result.Message);
                return;
            }
            if (WorkshopGuidanceMode.IsGuided)
            {
                string completedPatterns = patternManager != null
                    ? $"Patterns traced: {patternManager.CompletedPatternCount}/{patternManager.TotalPatterns}"
                    : "All required patterns traced.";
                awaitingGuidedTracingReview = true;
                ReportStageScore(WorkshopProcess.PatternMaking, 100f, completedPatterns);
                RecordEvent("TracingAssessmentCompleted", $"Passed. {completedPatterns}");
                CuttingAssessmentPanel.ShowGuidedCompletion("TRACING ASSESSMENT",
                    $"<b>Passed</b>\n{completedPatterns}", "Next Stage opens Cutting.", () =>
                    {
                        if (!awaitingGuidedTracingReview || CurrentProcess != WorkshopProcess.PatternMaking)
                            return;
                        awaitingGuidedTracingReview = false;
                        TryCompleteCurrentProcess(true, completedPatterns);
                    });
                return;
            }
            ReportStageScore(WorkshopProcess.PatternMaking,
                patternManager != null ? patternManager.OverallProgress * 100f : 100f,
                patternManager != null
                    ? $"Completed {patternManager.CompletedPatternCount}/{patternManager.TotalPatterns} tracing patterns."
                    : "Tracing sequence completed.");
            TryCompleteCurrentProcess(true, result.Message);
        }
    }

    internal void AdvanceAfterTimedTracing(bool skipped, string details)
    {
        if (CurrentProcess != WorkshopProcess.PatternMaking) return;
        if (skipped)
            TryAdvanceSkippedProcess(WorkshopProcess.PatternMaking, details);
        else
            TryCompleteCurrentProcess(true, details);
    }

    internal bool TryAdvanceSkippedProcess(WorkshopProcess process, string details)
    {
        if (CurrentProcess != process || assessmentTracker?.GetResult(process)?.skipped != true)
            return false;
        RecordEvent("ProcessSkipped", details);
        ChangeProcess(GetNextProcess(process));
        return true;
    }

    private bool Evaluate(WorkshopRuleResult result)
    {
        LastValidationMessage = result.Message;
        if (!result.IsValid)
        {
            assessmentTracker?.RecordRuleViolation(CurrentProcess, result.Message);
            if (!WorkshopGuidanceMode.IsGuided)
                WorkshopEditablePanels.Instance?.ShowToast(result.Message);
        }
        ValidationEvaluated?.Invoke(result);
        eventLogger?.Record(
            result.IsValid ? "RulePassed" : "RuleRejected",
            result.Message,
            CurrentProcess
        );
        return result.IsValid;
    }

    private void ChangeProcess(WorkshopProcess process)
    {
        CurrentProcess = process;
        assessmentTracker?.BeginStage(process);
        eventLogger.Record("ProcessStarted", process.ToString(), process);
        ProcessChanged?.Invoke(process);
    }

    private static WorkshopProcess GetNextProcess(WorkshopProcess process)
    {
        return process switch
        {
            WorkshopProcess.ShoeSelection => WorkshopProcess.PatternMaking,
            WorkshopProcess.PatternMaking => WorkshopProcess.Cutting,
            WorkshopProcess.Cutting => WorkshopProcess.BondingAndGluing,
            WorkshopProcess.BondingAndGluing => WorkshopProcess.Stitching,
            WorkshopProcess.Stitching => WorkshopProcess.Lasting,
            WorkshopProcess.Lasting => WorkshopProcess.FinishingAndBoxing,
            WorkshopProcess.FinishingAndBoxing => WorkshopProcess.Completed,
            _ => WorkshopProcess.Completed
        };
    }
}

/// <summary>
/// Runtime setup for the first, left-shoe lasting pass. The authored
/// OxfordLastingLeft transform is treated as the exact stand pose, so scene
/// artists can reposition the model/stand without copying coordinates here.
/// </summary>
[DisallowMultipleComponent]
public sealed partial class LastingWorkflowManager : MonoBehaviour
{
    private sealed class StretchPair
    {
        public int Index;
        public Transform Unstretched;
        public Transform Finished;
    }

    private sealed class LockedNailPose
    {
        public Transform Nail;
        public Transform Parent;
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 LocalScale;
    }

    private enum Stage
    {
        Dormant,
        WaitingForUpper,
        CarryToStand,
        WaitingForMidsole,
        ApplyingLastingGlue,
        ReadyToStretch,
        PlacingNail,
        HammeringNail,
        ReadyForDrying,
        Drying,
        DryingComplete,
        RemovingNails,
        AwaitingPullRedesign,
        PullingHeelPart,
        PullingWholeShoeFromLast,
        PositioningUpperForOutsole,
        PullingLastFirstPass,
        PullingLastSecondPass,
        ApplyingOutsoleGlue,
        WaitingForOutsole,
        LastingComplete,
        WaitingForRightUpper,
        CarryRightToStand,
        PairRack
    }

    private const float UpperFitDistance = 0.24f;
    private const float StandSnapDistance = 0.55f;
    private const float MidsoleSnapDistance = 0.22f;
    private const float NailSnapDistance = 0.14f;
    private const float HammerContactRadius = 0.028f;
    private const float HammerWindupDistance = 0.07f;
    private const float MinimumHammerApproachSpeed = 0.35f;
    private const float MinimumStrikeAlignment = 0.72f;
    private const int HammerHitsPerNail = 3;
    private const float DryingDuration = 12f;
    private const float ClawLatchDistance = 0.04f;
    private const float ClawPullDistance = 0.075f;
    private const float PullPartCompletionThreshold = 0.92f;
    private const float HeelLeverDragDistance = 0.12f;
    private const float HeelPullAnimationDuration = 0.6f;
    private const float LastPullDistance = 0.11f;
    private const float OutsoleSnapDistance = 0.28f;
    private static readonly Vector3 PullPartDefaultLocalPosition =
        new(-0.113f, -0.353f, 0.227f);
    private static readonly Quaternion PullPartDefaultLocalRotation =
        Quaternion.Euler(-1.488f, 1.726f, 1.729f);
    private static readonly Vector3 PullPartPulledLocalPosition =
        new(-0.1f, -0.03f, 0.227f);
    private static readonly Quaternion PullPartPulledLocalRotation =
        Quaternion.Euler(-2.215f, 0.538f, 37.32f);

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel panel;
    private Stage stage = Stage.Dormant;
    private Transform lastingLeft;
    private Transform lastingRight;
    private bool workingOnRight;
    private string ActiveSideLabel => workingOnRight ? "right" : "left";
    private Transform plainLast;
    private Transform plainLastRight;
    private Vector3 rightStandPosition;
    private Quaternion rightStandRotation;
    private Vector3 rightStandScale;
    private Transform installedMidsole;
    private Transform authoredMidsoleSource;
    private Transform finishedStretchContainer;
    private Transform midsoleSource;
    private Transform midsoleContainer;
    private XRGrabInteractable midsoleDispenser;
    private BoxCollider midsolePickupCollider;
    private XRBaseInputInteractor[] midsoleInteractors;
    private bool midsoleDispensing;
    private GameObject upperFitGuide;
    private Transform outsolePlacementPreview;
    private Transform outsolePoseReference;
    private Transform lastingTable;
    private Transform dryingZone;
    private Transform pullRoot;
    private Transform pullPart;
    private Transform removedUpperRoot;
    private Transform outsoleGluingZone;
    private Transform finalShoeAsset;
    private Vector3 finalShoeAuthoredPosition;
    private Quaternion finalShoeAuthoredRotation;
    private Vector3 finalShoeAuthoredScale;
    private readonly Dictionary<Renderer, Material[]> finalShoeAuthoredMaterials = new();
    private Transform lastingPullOne;
    private Transform lastingPullTwo;
    private Transform outsoleSource;
    private Transform leftOutsolePickup;
    private Transform rightOutsolePickup;
    private Transform finalRightShoeAsset;
    private XRGrabInteractable lastingGrab;
    private XRGrabInteractable midsoleGrab;
    private XRGrabInteractable testingUpperGrab;
    private XRGrabInteractable pullGrab;
    private XRGrabInteractable pullPartGrab;
    private XRGrabInteractable outsoleGrab;
    private Transform testingUpper;
    private PatternGlueZone lastingGlueZone;
    private LastingPlierController lastingPlier;
    private readonly List<StretchPair> stretchPairs = new();
    private StretchPair latchedStretchPoint;
    private Vector3 latchedStartPosition;
    private Quaternion latchedStartRotation;
    private Vector3 jawToPointOffset;
    private int activeStretchPair;
    private readonly List<StretchPair> nailTargets = new();
    private readonly List<Transform> authoredNailPoses = new();
    private readonly List<Transform> pokedNailPoses = new();
    private readonly List<LockedNailPose> lockedNailPoses = new();
    private Transform nailPlacementTemplate;
    private Transform pokedNailPlacementTemplate;
    private int activeNailTarget;
    private Transform activeNailVisual;
    private WorkshopHammerController hammer;
    private int hammerHits;
    private float nailAccuracyTotal;
    private float lastingNailAccuracyTotal;
    private int lastingNailsScored;
    private bool hammerStrikeArmed;
    private float nextHammerHitTime;
    private GameObject nailGuide;
    private Transform hammerCueTarget;
    private Transform lastingNailBox;
    private Vector3 nailBoxCueLocalAnchor;
    private GameObject dryingGuide;
    private sealed class DryingDisplay
    {
        public GameObject Background;
        public GameObject Fill;
        public TMP_Text Countdown;
        public Vector3 Center;
    }
    private DryingDisplay dryingDisplay;
    private static readonly Quaternion DryingBarRotation = Quaternion.AngleAxis(270f, Vector3.up);
    private static readonly Vector3 DryingBarFillAxis = DryingBarRotation * Vector3.right;
    private float dryingStartedAt;
    private float nextDryingPanelUpdate;
    private AudioSource dryingTickSource;
    private int activeRemovalNail;
    private bool clawLatched;
    private Vector3 clawLatchPosition;
    private Vector3 pullAuthoredPosition;
    private Quaternion pullAuthoredRotation;
    private Vector3 pullAuthoredScale;
    private Transform pullAuthoredParent;
    private Vector3 pullAuthoredLocalPosition;
    private Quaternion pullAuthoredLocalRotation;
    private Vector3 pullGrabStartedAt;
    private Vector3 wholeShoePullRestPosition;
    private Quaternion wholeShoePullRestRotation;
    private Transform pullPartInteractor;
    private Transform pullPartLeverHandle;
    private Vector3 pullPartGrabStartWorldPosition;
    private Vector3 pullLeverHandleRestPosition;
    private Quaternion pullLeverHandleRestRotation;
    private float pullPartGrabStartProgress;
    private float pullPartProgress;
    private Coroutine heelPullRoutine;
    private bool heelPullAnimating;
    private bool heelGripWasPressed;
    private XRBaseInputInteractor[] heelInteractors;
    private GameObject standGuide;
    private GameObject midsoleGuide;
    private GameObject outsoleGuide;
    private GameObject pullPartGuide;
    private Vector3 authoredStandPosition;
    private Quaternion authoredStandRotation;
    private Vector3 authoredStandScale;
    private float nextUpperSearch;
    private bool configured;
    private bool lastingTestAutoStarted;
    private bool waitingForStretchRelease;
    private GameObject stretchGripGuide;
    private GameObject stretchTargetGuide;

    public void Configure(WorkshopSessionManager owner)
    {
        if (configured)
            return;

        configured = true;
        session = owner;
        CaptureSceneSetup();
#if UNITY_EDITOR
        Transform lastingTestMarker = FindTransformByNormalizedName("FinishedStitchforTesting");
        if (lastingTestMarker != null && lastingTestMarker.gameObject.activeInHierarchy)
            StartCoroutine(AutoStartAtBeginningOfLastingForTesting());
#endif
        if (session != null)
        {
            session.ProcessChanged -= OnProcessChanged;
            session.ProcessChanged += OnProcessChanged;
            if (session.CurrentProcess == WorkshopProcess.Lasting)
                BeginLasting();
        }
    }

#if UNITY_EDITOR
    private IEnumerator AutoStartAtBeginningOfLastingForTesting()
    {
        if (lastingTestAutoStarted)
            yield break;
        lastingTestAutoStarted = true;

        // Let all runtime tool bootstraps finish their first-frame setup before
        // replacing the normal sequence with the beginning-of-lasting test state.
        yield return null;
        if (unguidedPairFittingActive)
            yield break;

        panel ??= CuttingAssessmentPanel.Create();
        if (lastingLeft == null || plainLast == null)
        {
            Debug.LogError(
                "LASTING TEST SHORTCUT: OxfordLastingLeft or the plain Shoe Last is missing.",
                this);
            yield break;
        }

        plainLast.gameObject.SetActive(true);
        stage = Stage.WaitingForUpper;
        panel?.ShowHandoff(
            "START LASTING - TEST MODE",
            "The finished stitched upper and left Shoe Last are ready.",
            "Grab FinishedStitchforTesting, place it over the Shoe Last, and release Grip to fit it.");
        session?.RecordEvent(
            "LastingBeginningTestStarted",
            "Earlier workshop processes were bypassed; testing started before fitting the upper to the last.");
    }
#endif

    private void OnDestroy()
    {
        if (session != null)
            session.ProcessChanged -= OnProcessChanged;
        UnbindUnguidedFitting();
        if (lastingGrab != null)
            lastingGrab.selectExited.RemoveListener(OnLastingReleased);
        if (midsoleGrab != null)
            midsoleGrab.selectExited.RemoveListener(OnMidsoleReleased);
        if (midsoleDispenser != null)
            midsoleDispenser.selectEntered.RemoveListener(OnMidsoleContainerSelected);
        if (upperFitGuide != null)
            Destroy(upperFitGuide);
        if (testingUpperGrab != null)
            testingUpperGrab.selectEntered.RemoveListener(OnTestingUpperGrabbed);
        if (pullGrab != null)
        {
            pullGrab.selectEntered.RemoveListener(OnPullGrabbed);
            pullGrab.selectExited.RemoveListener(OnPullReleased);
            pullGrab.selectEntered.RemoveListener(OnWholeShoePullGrabbed);
            pullGrab.selectExited.RemoveListener(OnWholeShoePullReleased);
            pullGrab.selectExited.RemoveListener(OnFinishedUpperReleased);
        }
        if (pullPartGrab != null)
        {
            pullPartGrab.selectEntered.RemoveListener(OnPullPartGrabbed);
            pullPartGrab.selectExited.RemoveListener(OnPullPartReleased);
        }
        if (outsoleGrab != null)
            outsoleGrab.selectExited.RemoveListener(OnOutsoleReleased);
        WorkshopNailPickup.ReleasedAny -= OnAnyNailReleased;
        WorkshopNailPickup.PickedUpAny -= OnLastingNailPickedUp;
        UnsubscribeFromLastingPlier();
        UnsubscribeFromGlueZone();
    }

    private void CaptureSceneSetup()
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate.parent == null &&
                candidate.name.Equals("OxfordLastingLeft", StringComparison.OrdinalIgnoreCase))
                lastingLeft = candidate;
            else if (candidate.parent == null &&
                     candidate.name.Equals("OxfordLastingRight", StringComparison.OrdinalIgnoreCase))
                lastingRight = candidate;
            else if (candidate.name.Equals("DryingZone", StringComparison.OrdinalIgnoreCase))
                dryingZone = candidate;
            else if (NormalizeObjectName(candidate.name) == "midsolecontainer")
                midsoleContainer = candidate;
            else if (NormalizeObjectName(candidate.name) == "nailbox")
                lastingNailBox = candidate;
            else if (NormalizeObjectName(candidate.name).Equals(
                         "outsolegluingzone",
                         StringComparison.Ordinal))
                outsoleGluingZone = candidate;
            else if (candidate.parent == null &&
                     (NormalizeObjectName(candidate.name).Equals(
                          "oxfordfinalleft",
                          StringComparison.Ordinal) ||
                      NormalizeObjectName(candidate.name).Equals(
                          "oxfordfinal",
                          StringComparison.Ordinal)))
                finalShoeAsset = candidate;
            else if (candidate.parent == null &&
                     candidate.name.Equals("Outsole", StringComparison.OrdinalIgnoreCase))
                outsoleSource = candidate;
            else if (candidate.parent == null && NormalizeObjectName(candidate.name) == "oxfordfinalright")
                finalRightShoeAsset = candidate;
        }

        if (lastingLeft != null)
        {
            authoredStandPosition = lastingLeft.position;
            authoredStandRotation = lastingLeft.rotation;
            authoredStandScale = lastingLeft.localScale;
            ResolveLeftMidsolePair();
            if (authoredMidsoleSource != null)
            {
                // This is the separately placed pickup Midsole. Detach it at
                // runtime while preserving the table pose authored in Edit
                // Mode; otherwise moving OxfordLastingLeft also moves it.
                authoredMidsoleSource.SetParent(null, true);
                SetBodyStationary(authoredMidsoleSource.gameObject);
            }
            finishedStretchContainer = FindDescendant(lastingLeft, "StretchPointsFinished");
            BindLastingAssemblyDetails(lastingLeft);
            HideFinishedStretchPoints();
            if (installedMidsole != null)
                installedMidsole.gameObject.SetActive(false);
            lastingLeft.gameObject.SetActive(false);
        }
        SetOutsoleGluingZoneVisible(false);
        ConfigureFinalShoeReference(finalShoeAsset);
        if (outsoleSource != null)
            SetBodyStationary(outsoleSource.gameObject);
        if (finalRightShoeAsset != null) finalRightShoeAsset.gameObject.SetActive(false);
        if (lastingRight != null)
        {
            rightStandPosition = lastingRight.position;
            rightStandRotation = lastingRight.rotation;
            rightStandScale = lastingRight.localScale;
            // The authored duplicate has the same child names. Keep these
            // hidden until the right-side step explicitly enables them.
            foreach (string hidden in new[] { "Midsole", "StretchPointsFinished", "NailPlacement",
                         "NailPlacementPokedReference", "PullFromLasting" })
            {
                Transform part = FindDescendant(lastingRight, hidden);
                if (part != null) part.gameObject.SetActive(false);
            }
            lastingRight.gameObject.SetActive(false);
        }

        // The authored left last now uses the clearer ShoeLastLeft name.
        // Keep the legacy lookup as a fallback for older scene/prefab copies.
        plainLast = FindTransformByNormalizedName("ShoeLastLeft") ??
                    FindRootStartingWith("SHOELAST_DIRECT");
        plainLastRight = FindTransformByNormalizedName("ShoeLastRight");
        if (plainLastRight != null)
            plainLastRight.gameObject.SetActive(true);
        Transform lastingTableRoot = FindNearestNamedTransform(
            plainLast != null ? plainLast.position : Vector3.zero,
            "LastingTable");
        lastingTable = FindDescendant(lastingTableRoot, "Object_4") ?? lastingTableRoot;
        TryBindTestingUpper();
    }

    private void ConfigureFinalShoeReference(Transform shoe)
    {
        finalShoeAsset = shoe;
        finalShoeAuthoredMaterials.Clear();
        if (shoe == null) return;
        finalShoeAuthoredPosition = shoe.position;
        finalShoeAuthoredRotation = shoe.rotation;
        finalShoeAuthoredScale = shoe.localScale;
        foreach (Renderer renderer in shoe.GetComponentsInChildren<Renderer>(true))
            finalShoeAuthoredMaterials[renderer] = (Material[])renderer.sharedMaterials.Clone();
        shoe.gameObject.SetActive(false);
    }

    private void BindLastingAssemblyDetails(Transform assembly, bool captureNails = true)
    {
        nailPlacementTemplate = FindDescendant(assembly, "NailPlacement");
        pokedNailPlacementTemplate = FindDescendant(assembly, "NailPlacementPokedVisuals");
        pullRoot = FindDescendant(assembly, "PullFromLasting");
        pullPart = null;
        if (captureNails)
            CaptureAuthoredNailPoses();
        CapturePullSetup();
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        if (process == WorkshopProcess.Lasting)
            BeginLasting();
        else
        {
            UnbindUnguidedFitting();
            DisposeUnguidedLastingAssessment();
        }
    }

    private void BeginLasting()
    {
        panel ??= CuttingAssessmentPanel.Create();
        if (lastingLeft == null || plainLast == null)
        {
            string missing = lastingLeft == null
                ? "OxfordLastingLeft"
                : "SHOELAST_DIRECT(1)";
            panel?.ShowHandoff(
                "LASTING SETUP INCOMPLETE",
                $"Missing scene object: <b>{missing}</b>",
                "Restore that object in the Workshop Module hierarchy, then restart Play Mode.");
            Debug.LogError($"Lasting cannot start. Missing {missing}.", this);
            return;
        }

        if (!WorkshopGuidanceMode.IsGuided && session?.UsesPairedShoeHandoff == true &&
            BeginUnguidedPairFitting())
            return;

        plainLast.gameObject.SetActive(true);
        stage = Stage.WaitingForUpper;
        bool derby = IsDerbyLasting;
        ShowUpperFitGuide(plainLast);
        panel?.ShowHandoff(
            "START LASTING - LEFT SHOE",
            derby ? "Keep the right Derby upper in the tray for now." :
                "The left Shoe Last is ready on the Lasting Table.",
            derby ? "Take the left stitched Derby upper, bring it over the shared left Shoe Last, and release Grip." :
                "Bring the left stitched upper over the Shoe Last and release Grip to fit it.");
        session?.RecordEvent("LastingStarted", "Left-shoe testing workflow started.");
    }

    private void Update()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
#if UNITY_EDITOR
        if (UnityEngine.InputSystem.Keyboard.current?.f8Key.wasPressedThisFrame == true)
            StartAtNailRemovalForTesting();
        if (UnityEngine.InputSystem.Keyboard.current?.f9Key.wasPressedThisFrame == true)
            StartAtHeelPullForTesting();
#endif

        if (UpdateUnguidedLastingAssessment())
            return;
        if (unguidedPairFittingActive)
        {
            UpdateUnguidedPairFitting();
            RefreshUnguidedLastingHint();
            return;
        }
        UpdateUnguidedRack();
        UpdateUnguidedFinish();
        if (unguidedPreparationActive || unguidedPairMidsoleActive || stage == Stage.PairRack)
            RefreshUnguidedLastingHint();
        if (unguidedPreparationActive)
        {
            if (unguidedPairMidsoleActive)
                TryMidsoleProximityGrip();
            UpdateUnguidedPreparation();
            return;
        }

        if (stage == Stage.ReadyForDrying || stage == Stage.Drying ||
            stage == Stage.DryingComplete)
        {
            RestoreLockedNailLocalPoses();
        }

        if (stage == Stage.ReadyToStretch)
            UpdateStretching();
        else if (stage == Stage.HammeringNail)
            UpdateHammering();
        else if (stage == Stage.Drying)
            UpdateDrying();
        else if (stage == Stage.RemovingNails)
            UpdateNailRemoval();
        else if (stage == Stage.PullingHeelPart)
            UpdateHeelGripFallback();
        else if (stage == Stage.WaitingForMidsole)
            TryMidsoleProximityGrip();
        bool waitingForRight = stage == Stage.WaitingForRightUpper;
        if ((stage != Stage.WaitingForUpper && !waitingForRight) ||
            Time.unscaledTime < nextUpperSearch)
            return;

        nextUpperSearch = Time.unscaledTime + 0.12f;
        Transform upper = FindStitchedUpper(waitingForRight ? WorkshopShoeSide.Right : WorkshopShoeSide.Left);
        if (upper == null || IsHeld(upper))
            return;

        Transform currentLast = waitingForRight ? plainLastRight : plainLast;
        if (!TryGetRendererBounds(upper, out Bounds upperBounds) ||
            !TryGetRendererBounds(currentLast, out Bounds lastBounds))
            return;

        Bounds forgivingLastBounds = lastBounds;
        forgivingLastBounds.Expand(UpperFitDistance * 2f);
        if (forgivingLastBounds.Intersects(upperBounds) ||
            Vector3.Distance(upperBounds.center, lastBounds.center) <= UpperFitDistance)
        {
            if (waitingForRight)
                FitRightUpper(upper, lastBounds);
            else
                FitUpper(upper, lastBounds);
        }
    }

    private void LateUpdate()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        // Apply the constrained heel drag after XRI has updated the grabbed
        // transform, so the whole shoe cannot visually follow the controller.
        if (stage == Stage.PullingHeelPart && !heelPullAnimating)
            UpdatePullPartInteraction();
    }

    private void TryBindTestingUpper()
    {
        Transform candidate = FindTransformByNormalizedName("FinishedStitchforTesting");
        if (candidate == null)
            return;

        XRGrabInteractable grab = candidate.GetComponentInParent<XRGrabInteractable>();
        if (grab == null)
            grab = ConfigureGrab(candidate.gameObject);

        if (testingUpperGrab != null && testingUpperGrab != grab)
            testingUpperGrab.selectEntered.RemoveListener(OnTestingUpperGrabbed);
        testingUpperGrab = grab;
        testingUpper = grab.transform;
        testingUpperGrab.selectEntered.RemoveListener(OnTestingUpperGrabbed);
        testingUpperGrab.selectEntered.AddListener(OnTestingUpperGrabbed);
    }

    private void OnTestingUpperGrabbed(SelectEnterEventArgs args)
    {
        if (stage != Stage.Dormant)
            return;

        panel ??= CuttingAssessmentPanel.Create();
        if (lastingLeft == null || plainLast == null)
        {
            panel?.ShowHandoff(
                "LASTING TEST SETUP INCOMPLETE",
                "OxfordLastingLeft or the plain Shoe Last is missing.",
                "Restore the lasting test objects in the Workshop Module hierarchy.");
            return;
        }

        plainLast.gameObject.SetActive(true);
        stage = Stage.WaitingForUpper;
        panel?.ShowHandoff(
            "LASTING TEST MODE",
            "FinishedStitchforTesting was picked up. Earlier workshop processes are bypassed for this Play Mode run.",
            "Bring it over the left Shoe Last on the Lasting Table and release Grip.");
        session?.RecordEvent(
            "LastingTestShortcutStarted",
            "FinishedStitchforTesting was grabbed; prior process validation was bypassed for testing.");
        Debug.Log("LASTING TEST MODE: prior processes were bypassed for this Play Mode run.", testingUpper);
    }

    private void FitUpper(Transform stitchedUpper, Bounds plainLastBounds)
    {
        if (stage != Stage.WaitingForUpper || stitchedUpper == null)
            return;

        ClearUpperFitGuide();
        lastingLeft.gameObject.SetActive(true);
        LockNestedLastingPhysics(lastingLeft);
        HideFinishedStretchPoints();
        ApplySelectedLeatherToLastingAssembly(lastingLeft, stitchedUpper);
        if (stitchedUpper.TryGetComponent(out WorkshopTrayItemIdentity stitchedIdentity))
        {
            WorkshopTrayItemIdentity assemblyIdentity =
                lastingLeft.GetComponent<WorkshopTrayItemIdentity>() ??
                lastingLeft.gameObject.AddComponent<WorkshopTrayItemIdentity>();
            assemblyIdentity.Configure(stitchedIdentity.ShoeId, stitchedIdentity.ShoeSide,
                WorkshopTrayItemStage.LastingWorkpiece);
        }
        lastingLeft.localScale = authoredStandScale;
        lastingLeft.rotation = ResolveFittedAssemblyRotation();
        lastingLeft.position = plainLastBounds.center;
        if (TryGetRendererBounds(lastingLeft, out Bounds combinedBounds))
            lastingLeft.position += plainLastBounds.center - combinedBounds.center;

        if (installedMidsole != null)
            installedMidsole.gameObject.SetActive(false);
        stitchedUpper.gameObject.SetActive(false);
        plainLast.gameObject.SetActive(false);

        lastingGrab = ConfigureGrab(lastingLeft.gameObject);
        lastingGrab.selectExited.RemoveListener(OnLastingReleased);
        lastingGrab.selectExited.AddListener(OnLastingReleased);
        ShowStandGuide();
        stage = Stage.CarryToStand;
        panel?.ShowHandoff(
            "UPPER FITTED",
            "The stitched upper and left Shoe Last are now one lasting assembly.",
            "Grab the assembly, bring it to the green Shoe Last Stand guide, then release Grip.");
        session?.RecordEvent("LastingUpperFitted", "Stitched upper fitted to the left Shoe Last.");
    }

    private void ApplySelectedLeatherToLastingAssembly(Transform assembly, Transform sourceUpper)
    {
        if (assembly == null)
            return;

        Material leather = LeatherMaterialSelection.CurrentMaterial;
        if (leather == null && session?.SelectedShoe != null)
            leather = session.SelectedShoe.LeatherMaterial;

        // Test starts may not have passed through leather selection. In that
        // case, inherit the visible material from the incoming stitched upper.
        if (leather == null && sourceUpper != null)
        {
            foreach (Renderer sourceRenderer in
                     sourceUpper.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material candidate in sourceRenderer.sharedMaterials)
                {
                    if (candidate == null)
                        continue;
                    string candidateName = NormalizeObjectName(candidate.name);
                    if (!candidateName.Contains("leather") &&
                        !candidateName.Contains("black") &&
                        !candidateName.Contains("brown") &&
                        !candidateName.Contains("tan"))
                        continue;
                    leather = candidate;
                    break;
                }
                if (leather != null)
                    break;
            }
        }

        if (leather == null)
            return;

        foreach (Renderer renderer in assembly.GetComponentsInChildren<Renderer>(true))
        {
            string path = NormalizeObjectName(GetRelativeTransformPath(renderer.transform, assembly));
            bool entirelyLeather =
                path.Contains("unstretcheduppermesh") ||
                path.Contains("stretchpointsfinished") ||
                path.Contains("unstretchpoints");
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                string materialName = materials[i] != null
                    ? NormalizeObjectName(materials[i].name)
                    : string.Empty;
                if (!entirelyLeather && !materialName.Contains("leather"))
                    continue;
                materials[i] = leather;
                changed = true;
            }
            if (changed)
                renderer.sharedMaterials = materials;
        }
    }

    private static string GetRelativeTransformPath(Transform target, Transform root)
    {
        string result = target != null ? target.name : string.Empty;
        for (Transform current = target != null ? target.parent : null;
             current != null && current != root;
             current = current.parent)
        {
            result = current.name + "/" + result;
        }
        return result;
    }

    private Quaternion ResolveFittedAssemblyRotation()
    {
        // The fitting table pose is separate from the authored stand pose.
        // Derby and Oxford use the same last/upper meshes.
        return Quaternion.Euler(180f, -90f, -180f);
    }

    private void OnLastingReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.CarryRightToStand)
        {
            if (lastingGrab != null && !lastingGrab.isSelected)
                TrySnapRightAssembly();
            return;
        }

        if (stage == Stage.ReadyForDrying)
        {
            TryPlaceOnDryingRack();
            return;
        }
        if (stage == Stage.DryingComplete)
        {
            TryReturnToStandAfterDrying();
            return;
        }
        if (stage != Stage.CarryToStand || lastingLeft == null)
            return;

        if (Vector3.Distance(lastingLeft.position, authoredStandPosition) > StandSnapDistance)
        {
            WorkshopUnguidedAssist.RejectedRelease(lastingLeft, lastingLeft.position);
            panel?.ShowHandoff(
                "MOVE TO SHOE LAST STAND",
                "The assembly is outside the stand snap area.",
                "Move it inside the green guide and release Grip again.");
            return;
        }

        SnapActiveAssemblyForMidsole();
    }

    private void SnapActiveAssemblyForMidsole()
    {
        lastingLeft.SetPositionAndRotation(authoredStandPosition, authoredStandRotation);
        lastingLeft.localScale = authoredStandScale;
        RestoreLockedNailLocalPoses();
        SetBodyStationary(lastingLeft.gameObject);
        lastingGrab.enabled = false;
        if (standGuide != null)
            standGuide.SetActive(false);
        if (workingOnRight && unguidedRightMount?.MidsoleInstalled == true)
        {
            session?.RecordEvent("RightLastingStandSnapped", "Continued with the mounted right assembly and its installed midsole.");
            BeginLastingGlue();
            return;
        }
        stage = Stage.WaitingForMidsole;
        panel?.ShowHandoff(
            "PLACE THE MIDSOLE",
            $"The {ActiveSideLabel} lasting assembly is locked on the stand.",
            midsoleContainer != null
                ? "Grip MidsoleContainer to receive a midsole, then release it in the green guide under the upper."
                : "Pick up the Midsole from the Lasting Table and release it in the green guide under the upper.");
        if (midsoleContainer != null) SetupMidsoleDispenser();
        else CreateMidsoleSource();
        session?.RecordEvent(workingOnRight ? "RightLastingStandSnapped" : "LastingStandSnapped",
            $"The {ActiveSideLabel} assembly snapped to its authored stand pose.");
    }

#if UNITY_EDITOR
    internal void PositionAtLastingForTest(Transform upper)
    {
        if (upper != null && stage == Stage.WaitingForUpper && plainLast != null && lastingLeft != null)
        {
            // This older shortcut deliberately starts at the left midsole.
            UnbindUnguidedFitting();
            FitUpper(upper, GetRendererBoundsOrDefault(plainLast));
            SnapActiveAssemblyForMidsole();
        }
        StartCoroutine(PositionPlayerForLastingTest());
    }

    private IEnumerator PositionPlayerForLastingTest()
    {
        yield return null;
        var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        if (origin == null || origin.Camera == null || midsoleContainer == null) yield break;
        Vector3 tableCenter = GetRendererBoundsOrDefault(lastingTable).center;
        Vector3 center = GetRendererBoundsOrDefault(midsoleContainer).center;
        Vector3 front = Vector3.ProjectOnPlane(center - tableCenter, Vector3.up).normalized;
        if (front.sqrMagnitude < 0.001f) front = Vector3.right;
        origin.MatchOriginUpCameraForward(Vector3.up, -front);
        Vector3 position = center + front * 0.85f;
        position.y = origin.Camera.transform.position.y;
        origin.MoveCameraToWorldLocation(position);
    }
#endif

    private void BeginRightLasting()
    {
        // The left output remains on its authored display spot while the
        // shared lasting sequence processes the right assembly.
        if (lastingRight == null || plainLastRight == null)
        {
            panel?.ShowHandoff("RIGHT LASTING SETUP INCOMPLETE",
                "The left shoe is finished.",
                "Check that ShoeLastRight and OxfordLastingRight are in the Workshop scene.");
            return;
        }

        if (unguidedRightMount?.IsMounted == true)
        {
            AttachActiveLastingGrab(unguidedRightMount.Grab);
            session?.RecordEvent("RightLastingStarted", "Continued Lasting with the already mounted right upper.");
            StartRightAssemblyOnStand();
            return;
        }

        plainLastRight.gameObject.SetActive(true);
        stage = Stage.WaitingForRightUpper;
        ShowUpperFitGuide(plainLastRight);
        panel?.ShowHandoff("START LASTING - RIGHT SHOE",
            "You can park the finished left shoe in the Pattern Tray. The right Shoe Last is ready.",
            "Take the right stitched upper from the tray, place it over the highlighted last, and release Grip.");
        session?.RecordEvent("RightLastingStarted", "Unlocked the shared right Shoe Last.");
    }

    private void FitRightUpper(Transform stitchedUpper, Bounds plainLastBounds)
    {
        if (stage != Stage.WaitingForRightUpper || lastingRight == null ||
            !stitchedUpper.TryGetComponent(out WorkshopTrayItemIdentity sourceIdentity))
            return;

        lastingRight.gameObject.SetActive(true);
        LockNestedLastingPhysics(lastingRight);
        Transform finishedPoints = FindDescendant(lastingRight, "StretchPointsFinished");
        if (finishedPoints != null)
            finishedPoints.gameObject.SetActive(false);
        Transform midsole = FindDescendant(lastingRight, "Midsole");
        if (midsole != null)
            midsole.gameObject.SetActive(false);
        ApplySelectedLeatherToLastingAssembly(lastingRight, stitchedUpper);
        var identity = lastingRight.GetComponent<WorkshopTrayItemIdentity>() ??
            lastingRight.gameObject.AddComponent<WorkshopTrayItemIdentity>();
        identity.Configure(sourceIdentity.ShoeId, sourceIdentity.ShoeSide,
            WorkshopTrayItemStage.LastingWorkpiece);

        lastingRight.localScale = rightStandScale;
        lastingRight.SetPositionAndRotation(plainLastBounds.center, ResolveFittedAssemblyRotation());
        if (TryGetRendererBounds(lastingRight, out Bounds combinedBounds))
            lastingRight.position += plainLastBounds.center - combinedBounds.center;
        ClearUpperFitGuide();
        stitchedUpper.gameObject.SetActive(false);
        plainLastRight.gameObject.SetActive(false);

        if (lastingGrab != null)
            lastingGrab.selectExited.RemoveListener(OnLastingReleased);
        lastingGrab = ConfigureGrab(lastingRight.gameObject);
        lastingGrab.selectExited.AddListener(OnLastingReleased);
        stage = Stage.CarryRightToStand;

        Vector3 fittedPosition = lastingRight.position;
        lastingRight.position = rightStandPosition;
        Bounds targetBounds = GetRendererBoundsOrDefault(lastingRight);
        lastingRight.position = fittedPosition;
        if (standGuide != null)
            Destroy(standGuide);
        standGuide = CreateGuide("Right Lasting Stand Guide", targetBounds,
            new Color(0.10f, 1f, 0.28f, 0.32f));
        panel?.ShowHandoff("RIGHT UPPER FITTED",
            "The right upper is fitted onto the shared right Shoe Last.",
            "Grab the assembly and release it over the highlighted right stand.");
        session?.RecordEvent("RightLastingUpperFitted", "Right upper fitted to ShoeLastRight.");
    }

    private void TrySnapRightAssembly()
    {
        if (lastingRight == null)
            return;

        float rightDistance = Vector3.Distance(lastingRight.position, rightStandPosition);
        if (rightDistance > 0.30f ||
            rightDistance >= Vector3.Distance(lastingRight.position, authoredStandPosition))
        {
            panel?.ShowHandoff("MOVE TO THE RIGHT STAND",
                "The right assembly is not inside its stand guide.",
                "Move it over the highlighted right stand and release Grip.");
            return;
        }

        StartRightAssemblyOnStand();
    }

    private void StartRightAssemblyOnStand()
    {
        workingOnRight = true;
        // Switch the shared lasting state machine to the authored right assembly.
        lastingLeft = lastingRight;
        authoredStandPosition = rightStandPosition;
        authoredStandRotation = rightStandRotation;
        authoredStandScale = rightStandScale;
        installedMidsole = FindDescendant(lastingRight, "Midsole");
        authoredMidsoleSource = null;
        finishedStretchContainer = FindDescendant(lastingRight, "StretchPointsFinished");
        bool alreadyPrepared = unguidedRightMount?.Preparation?.IsReady == true;
        BindLastingAssemblyDetails(lastingRight, !alreadyPrepared);
        ConfigureFinalShoeReference(finalRightShoeAsset);
        removedUpperRoot = null;
        waitingForStretchRelease = false;
        if (alreadyPrepared)
        {
            ResumeUnguidedPreparedShoe(unguidedRightMount.Preparation);
            return;
        }
        SnapActiveAssemblyForMidsole();
    }

    private void ShowUpperFitGuide(Transform shoeLast)
    {
        ClearUpperFitGuide();
        upperFitGuide = CreateMeshGuide(shoeLast, "Shoe Last Upper Fit Guide",
            new Color(0.10f, 1f, 0.28f, 0.34f));
        // Lift the outline slightly above the solid last so it doesn't z-fight.
        if (upperFitGuide != null) upperFitGuide.transform.position += Vector3.up * 0.012f;
    }

    private void ClearUpperFitGuide()
    {
        if (upperFitGuide != null)
        {
            upperFitGuide.SetActive(false);
            Destroy(upperFitGuide);
        }
        upperFitGuide = null;
        GuidedToolCue.Hide();
    }

    private void TryReturnToStandAfterDrying()
    {
        if (lastingLeft == null)
            return;

        if (Vector3.Distance(lastingLeft.position, authoredStandPosition) > StandSnapDistance)
        {
            panel?.ShowHandoff(
                "RETURN TO SHOE LAST STAND",
                "The dried assembly is outside the stand snap area.",
                "Move it inside the green stand guide and release Grip again.");
            return;
        }

        lastingLeft.SetPositionAndRotation(authoredStandPosition, authoredStandRotation);
        lastingLeft.localScale = authoredStandScale;
        RestoreLockedNailLocalPoses();
        SetBodyStationary(lastingLeft.gameObject);
        if (lastingGrab != null)
            lastingGrab.enabled = false;
        if (standGuide != null)
            standGuide.SetActive(false);
        BeginNailRemoval();
    }

    private void SetupMidsoleDispenser()
    {
        if (GetMidsoleDispenseTemplate() == null)
        {
            CreateMidsoleSource(); // Reports the missing installed reference.
            return;
        }
        // Register the finished collider list with XRI. Changing it on an
        // already-enabled interactable leaves newly added colliders unmapped.
        var oldSimple = midsoleContainer.GetComponent<XRSimpleInteractable>();
        if (oldSimple != null) oldSimple.enabled = false;
        BoxCollider collider = midsoleContainer.GetComponent<BoxCollider>();
        if (collider == null) collider = midsoleContainer.gameObject.AddComponent<BoxCollider>();
        foreach (MeshCollider mesh in midsoleContainer.GetComponents<MeshCollider>())
            if (!mesh.convex) mesh.enabled = false;
        Rigidbody containerBody = midsoleContainer.GetComponent<Rigidbody>();
        if (containerBody == null) containerBody = midsoleContainer.gameObject.AddComponent<Rigidbody>();
        containerBody.isKinematic = true;
        containerBody.useGravity = false;
        midsoleDispenser = midsoleContainer.GetComponent<XRGrabInteractable>();
        if (midsoleDispenser == null)
            midsoleDispenser = midsoleContainer.gameObject.AddComponent<XRGrabInteractable>();
        midsoleDispenser.enabled = false;
        midsoleDispenser.trackPosition = false;
        midsoleDispenser.trackRotation = false;
        midsoleDispenser.trackScale = false;
        midsoleDispenser.throwOnDetach = false;
        Bounds bounds = CalculateLocalRendererBounds(midsoleContainer);
        collider.center = bounds.center;
        collider.size = Vector3.Max(bounds.size, Vector3.one * 0.035f);
        collider.isTrigger = false;
        collider.enabled = true;
        midsolePickupCollider = collider;
        midsoleDispenser.colliders.Clear();
        // Include any remaining colliders on the container or its contents.
        foreach (Collider candidate in midsoleContainer.GetComponentsInChildren<Collider>())
            if (candidate.enabled &&
                (candidate.transform == midsoleContainer ||
                 candidate.GetComponentInParent<XRBaseInteractable>() == midsoleDispenser))
                midsoleDispenser.colliders.Add(candidate);
        midsoleDispenser.selectEntered.RemoveListener(OnMidsoleContainerSelected);
        midsoleDispenser.selectEntered.AddListener(OnMidsoleContainerSelected);
        midsoleDispenser.enabled = true;
        SetBodyStationary(midsoleContainer.gameObject);
        midsoleInteractors = FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (!unguidedPairMidsoleActive) ShowMidsoleGuide();
        GuidedToolCue.Show(midsoleContainer, false);
        Debug.Log($"MidsoleContainer ready: {midsoleDispenser.colliders.Count} pickup collider(s).", midsoleContainer);
    }

    private void OnMidsoleContainerSelected(SelectEnterEventArgs args)
    {
        QueueMidsolePickup(args.interactorObject);
    }

    private void TryMidsoleProximityGrip()
    {
        if (midsolePickupCollider == null || midsoleDispensing || midsoleInteractors == null ||
            (midsoleSource != null && IsHeld(midsoleSource))) return;

        // A decorative mesh or the workbench can win the near-grab query.
        // A fresh grip next to the actual container also counts as a pickup.
        foreach (XRBaseInputInteractor hand in midsoleInteractors)
        {
            if (hand == null || !hand.isActiveAndEnabled || hand.hasSelection ||
                !hand.selectInput.ReadWasPerformedThisFrame()) continue;
            if (midsolePickupCollider.bounds.SqrDistance(hand.transform.position) > 0.10f * 0.10f)
                continue;
            QueueMidsolePickup(hand);
            break;
        }
    }

    private void QueueMidsolePickup(IXRSelectInteractor interactor)
    {
        if (LastingAssessmentPaused) return;
        if (interactor == null || stage != Stage.WaitingForMidsole || midsoleDispensing ||
            (midsoleSource != null && IsHeld(midsoleSource))) return;
        midsoleDispensing = true;
        StartCoroutine(DispenseMidsoleToHand(interactor));
    }

    private IEnumerator DispenseMidsoleToHand(IXRSelectInteractor interactor)
    {
        // Finish the container's select callback before changing its selection.
        yield return null;
        XRInteractionManager manager = midsoleDispenser != null ? midsoleDispenser.interactionManager : null;
        if (LastingAssessmentPaused || manager == null || interactor == null || stage != Stage.WaitingForMidsole)
        {
            midsoleDispensing = false;
            yield break;
        }
        if (interactor.IsSelecting(midsoleDispenser))
            manager.SelectExit(interactor, midsoleDispenser);
        else if (interactor.hasSelection)
        {
            midsoleDispensing = false;
            yield break; // Never take a different object out of the user's hand.
        }
        Transform template = GetMidsoleDispenseTemplate();
        if (template == null)
        {
            midsoleDispensing = false;
            yield break;
        }
        if (midsoleSource != null) Destroy(midsoleSource.gameObject);
        GameObject clone = Instantiate(template.gameObject, template.parent);
        clone.name = "Midsole (Dispensed)";
        midsoleSource = clone.transform;
        midsoleSource.SetParent(null, true);
        clone.SetActive(true);
        Quaternion rotation = template.rotation;
        Transform hand = interactor.GetAttachTransform(midsoleDispenser);
        Vector3 position = hand != null && Vector3.Distance(hand.position, interactor.transform.position) < 0.35f
            ? hand.position : interactor.transform.position;
        midsoleSource.SetPositionAndRotation(position, rotation);
        midsoleSource.position += position - GetRendererBoundsOrDefault(midsoleSource).center;
        midsoleGrab = ConfigureGrab(clone);
        midsoleGrab.selectExited.AddListener(OnMidsoleReleased);
        XRGrabInteractable dispensedGrab = midsoleGrab;
        XRBaseInputInteractor input = interactor as XRBaseInputInteractor;
        bool takingOverHeldGrip = input != null && input.selectInput.ReadIsPerformed() &&
                                  !input.isPerformingManualInteraction;
        if (takingOverHeldGrip)
            input.StartManualInteraction((IXRSelectInteractable)dispensedGrab);
        else
            manager.SelectEnter(interactor, dispensedGrab);
        midsoleDispensing = false;

        if (!interactor.IsSelecting(dispensedGrab))
        {
            // The pickup still exists if the grip ended during the transfer.
            // Make it obvious that the user can simply grip the dispensed item.
            GuidedToolCue.Show(midsoleSource, false);
            panel?.ShowHandoff("PICK UP THE MIDSOLE", "The midsole was dispensed, but was not held.",
                "Grip the highlighted midsole and place it inside the green guide.");
            yield break;
        }

        session?.RecordEvent("LastingMidsoleDispensed", "MidsoleContainer handed the loose midsole to the selecting controller.");
        GuidedToolCue.Hide();
        if (takingOverHeldGrip)
        {
            while (input != null && input.isActiveAndEnabled && dispensedGrab != null &&
                   input.IsSelecting(dispensedGrab) && input.selectInput.ReadIsPerformed())
                yield return null;
            if (input != null && input.isPerformingManualInteraction)
                input.EndManualInteraction();
        }
    }

    private void CreateMidsoleSource()
    {
        if (installedMidsole == null)
        {
            panel?.ShowHandoff(
                "MIDSOLE SETUP INCOMPLETE",
                $"The {ActiveSideLabel} assembly has no child named <b>Midsole</b>.",
                "Add the Midsole reference to that assembly and restart Play Mode.");
            return;
        }

        GameObject pickupObject;
        bool usingAuthoredPickup = authoredMidsoleSource != null;
        if (usingAuthoredPickup)
        {
            midsoleSource = authoredMidsoleSource;
            pickupObject = midsoleSource.gameObject;
            pickupObject.SetActive(true);
        }
        else
        {
            Vector3 targetWorldScale = installedMidsole.lossyScale;
            pickupObject = Instantiate(
                installedMidsole.gameObject,
                installedMidsole.position,
                installedMidsole.rotation);
            pickupObject.name = "Oxford_Left_Midsole";
            midsoleSource = pickupObject.transform;
            midsoleSource.SetParent(null, true);
            SetWorldScale(midsoleSource, targetWorldScale);
            pickupObject.SetActive(true);
        }

        if (!usingAuthoredPickup && lastingTable != null &&
            TryGetRendererBounds(lastingTable, out Bounds tableBounds))
        {
            Bounds sourceBounds = GetRendererBoundsOrDefault(midsoleSource);
            Vector3 tableRight = lastingTable.right.sqrMagnitude > 0.01f
                ? lastingTable.right.normalized
                : Vector3.right;
            Vector3 desiredCenter = tableBounds.center + tableRight * Mathf.Min(0.28f, tableBounds.extents.x * 0.45f);
            desiredCenter.y = tableBounds.max.y + sourceBounds.extents.y + 0.015f;
            midsoleSource.position += desiredCenter - sourceBounds.center;
        }

        midsoleGrab = ConfigureGrab(pickupObject);
        midsoleGrab.selectExited.RemoveListener(OnMidsoleReleased);
        midsoleGrab.selectExited.AddListener(OnMidsoleReleased);
        ShowMidsoleGuide();
        GuidedToolCue.Show(midsoleSource);
    }

    private void OnMidsoleReleased(SelectExitEventArgs args)
    {
        if (unguidedPairMidsoleActive)
        {
            QueueUnguidedMidsoleDrop(args);
            return;
        }
        if (stage != Stage.WaitingForMidsole || midsoleSource == null || installedMidsole == null)
            return;

        Bounds sourceBounds = GetRendererBoundsOrDefault(midsoleSource);
        Bounds targetBounds = GetStretchBounds(installedMidsole);
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(MidsoleSnapDistance * 2f);
        if (!forgivingTarget.Intersects(sourceBounds) &&
            Vector3.Distance(sourceBounds.center, targetBounds.center) > MidsoleSnapDistance)
        {
            if (!args.isCanceled) WorkshopUnguidedAssist.RejectedRelease(midsoleSource, sourceBounds.center);
            if (midsoleDispenser != null) GuidedToolCue.Show(midsoleContainer, false);
            panel?.ShowHandoff(
                "ALIGN THE MIDSOLE",
                "The Midsole is outside its placement guide.",
                "Try again inside the green guide. Grip the container for a replacement if needed.");
            return;
        }

        if (midsoleGrab != null)
            midsoleGrab.selectExited.RemoveListener(OnMidsoleReleased);
        GuidedToolCue.Hide();
        if (midsoleSource == authoredMidsoleSource)
            midsoleSource.gameObject.SetActive(false);
        else
            Destroy(midsoleSource.gameObject);
        midsoleSource = null;
        if (midsoleDispenser != null) midsoleDispenser.enabled = false;
        installedMidsole.gameObject.SetActive(true);
        if (midsoleGuide != null)
            midsoleGuide.SetActive(false);
        BeginLastingGlue();
    }

    private void BeginLastingGlue()
    {
        LastingGluePointBootstrap.EnsureForRoot(lastingLeft);
        Transform zoneTransform = FindDescendant(lastingLeft, "LastingMarginGlue");
        lastingGlueZone = zoneTransform != null
            ? zoneTransform.GetComponent<PatternGlueZone>()
            : null;
        if (lastingGlueZone == null)
        {
            panel?.ShowHandoff(
                "LASTING GLUE SETUP INCOMPLETE",
                "No glue guide could be generated from StretchPointsFinished.",
                "Confirm that the active assembly contains numbered StretchedPoint objects.");
            return;
        }

        stage = Stage.ApplyingLastingGlue;
        lastingGlueZone.CoverageChanged -= OnGlueCoverageChanged;
        lastingGlueZone.CoverageChanged += OnGlueCoverageChanged;
        lastingGlueZone.Completed -= OnLastingGlueCompleted;
        lastingGlueZone.Completed += OnLastingGlueCompleted;
        lastingGlueZone.Activate(1f);
        GuidedToolCue.ShowByName("GlueBrush", "Glue Brush", "PaintBrush3v2");
        panel?.ShowHandoff(
            "APPLY RUGBY BEFORE STRETCHING",
            "Midsole installed. Blue points mark the lasting glue margin.",
            "Dip the Glue Brush in Rugby, then cover the blue points around the lower edge of the upper.");
        session?.RecordEvent(workingOnRight ? "RightLastingMidsolePlaced" : "LastingMidsolePlaced",
            $"The {ActiveSideLabel} midsole was installed before stretching.");
    }

    private void OnGlueCoverageChanged(PatternGlueZone zone, int covered, int total)
    {
        if (stage != Stage.ApplyingLastingGlue || total <= 0)
            return;
        panel?.ShowHandoff(
            "APPLY RUGBY BEFORE STRETCHING",
            $"Glue coverage: <b>{covered}/{total}</b> points",
            "Continue brushing the remaining blue points. Covered points turn yellow, then green when complete.");
    }

    private void OnLastingGlueCompleted(PatternGlueZone zone)
    {
        UnsubscribeFromGlueZone();
        zone?.Deactivate();
        if (!BeginStretching()) return;
        session?.RecordEvent("LastingGlueComplete", "Lasting margin glue passed; stretching is unlocked.");
    }

    private bool BeginStretching()
    {
        stretchPairs.Clear();
        activeStretchPair = 0;
        latchedStretchPoint = null;
        waitingForStretchRelease = false;
        Transform unstretchedContainer = FindDescendant(lastingLeft, "UnstretchPoints");
        if (unstretchedContainer == null || finishedStretchContainer == null)
        {
            panel?.ShowHandoff("STRETCH SETUP INCOMPLETE", "UnstretchPoints or StretchPointsFinished is missing.",
                "Both containers need matching numbered point objects.");
            return false;
        }
        unstretchedContainer.gameObject.SetActive(true);
        finishedStretchContainer.gameObject.SetActive(true);
        int unmatched = 0;
        foreach (Transform point in unstretchedContainer)
        {
            if (!TryReadTrailingNumber(point.name, out int index)) continue;
            Transform target = FindNumberedChild(finishedStretchContainer, index);
            if (target == null) { unmatched++; continue; }
            point.gameObject.SetActive(true);
            target.gameObject.SetActive(false);
            stretchPairs.Add(new StretchPair { Index = index, Unstretched = point, Finished = target });
        }
        stretchPairs.Sort((a, b) => a.Index.CompareTo(b.Index));
        if (stretchPairs.Count == 0 || unmatched > 0)
        {
            panel?.ShowHandoff("STRETCH SETUP INCOMPLETE", $"Matched targets: {stretchPairs.Count}; missing matches: {unmatched}.",
                "Each UnstretchPoint needs a matching numbered StretchedPoint. No stretch step has been skipped.");
            Debug.LogError("Lasting stretch points are incomplete.", this);
            return false;
        }
        lastingPlier = null;
        foreach (LastingPlierController candidate in FindObjectsByType<LastingPlierController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (candidate.JawPoint == null) continue;
            if (lastingPlier == null || candidate.IsHeld) lastingPlier = candidate;
            if (candidate.IsHeld) break;
        }
        if (lastingPlier == null)
        {
            panel?.ShowHandoff("LASTING PLIER NOT FOUND", "No active plier with a JawPoint is available.",
                "Check that LastingPlier contains TopPivot, BottomPivot, bolt, and JawPoint.");
            return false;
        }
        lastingPlier.Closed -= OnPlierClosed;
        lastingPlier.Opened -= OnPlierOpened;
        lastingPlier.Closed += OnPlierClosed;
        lastingPlier.Opened += OnPlierOpened;
        stage = Stage.ReadyToStretch;
        GuidedToolCue.Show(lastingPlier.transform);
        ShowActiveStretchInstruction();
        session?.RecordEvent("LastingStretchStarted", $"Prepared {stretchPairs.Count} matching stretch targets.");
        return true;
    }

    private void UpdateStretching()
    {
        if (lastingPlier == null || !lastingPlier.IsClosed || lastingPlier.JawPoint == null || waitingForStretchRelease)
            return;
        // Closing slightly before reaching the leather must not permanently
        // miss the single Closed event. Accept the held jaws when they arrive.
        if (latchedStretchPoint == null)
            TryLatchStretchPoint(lastingPlier, false);
        if (latchedStretchPoint == null) return;
        Transform point = latchedStretchPoint.Unstretched;
        point.position = lastingPlier.JawPoint.position + jawToPointOffset;
        if (Vector3.Distance(point.position, latchedStartPosition) < 0.008f) return;
        Bounds moving = GetStretchBounds(point);
        Bounds target = GetStretchBounds(latchedStretchPoint.Finished);
        Bounds forgiving = target;
        forgiving.Expand(0.06f);
        if (forgiving.Intersects(moving) || Vector3.Distance(moving.center, target.center) <= 0.055f)
            CompleteActiveStretchPoint();
    }

    private void OnPlierClosed(LastingPlierController plier) => TryLatchStretchPoint(plier, true);

    private void TryLatchStretchPoint(LastingPlierController plier, bool showMiss)
    {
        if (stage != Stage.ReadyToStretch || waitingForStretchRelease || latchedStretchPoint != null ||
            activeStretchPair >= stretchPairs.Count || plier == null || plier.JawPoint == null) return;
        StretchPair current = stretchPairs[activeStretchPair];
        float distance = Mathf.Sqrt(GetStretchBounds(current.Unstretched).SqrDistance(plier.JawPoint.position));
        if (distance > 0.075f)
        {
            if (showMiss)
                panel?.ShowHandoff($"STRETCH POINT {current.Index}", "Move the closed jaws onto the orange point.",
                    "Hold the Index Trigger, grip the orange leather point, then pull it toward the blue target.");
            return;
        }
        latchedStretchPoint = current;
        latchedStartPosition = current.Unstretched.position;
        latchedStartRotation = current.Unstretched.rotation;
        jawToPointOffset = current.Unstretched.position - plier.JawPoint.position;
        if (stretchGripGuide != null) stretchGripGuide.SetActive(false);
        plier.SendHapticImpulse(0.35f, 0.08f);
        panel?.ShowHandoff($"POINT {current.Index} HELD", $"Stretch {activeStretchPair + 1}/{stretchPairs.Count}.",
            "Keep holding the Index Trigger and pull the leather to the blue target. Release only after confirmation.");
    }

    private void OnPlierOpened(LastingPlierController plier)
    {
        waitingForStretchRelease = false;
        if (stage != Stage.ReadyToStretch) return;
        if (latchedStretchPoint != null)
        {
            latchedStretchPoint.Unstretched.SetPositionAndRotation(latchedStartPosition, latchedStartRotation);
            latchedStretchPoint = null;
        }
        ShowActiveStretchInstruction();
    }

    private void CompleteActiveStretchPoint()
    {
        StretchPair completed = latchedStretchPoint;
        latchedStretchPoint = null;
        waitingForStretchRelease = true;
        completed.Unstretched.gameObject.SetActive(false);
        completed.Finished.gameObject.SetActive(true);
        WorkshopSettingsMenu.PlayEffect(
            WorkshopProceduralSfx.LeatherStretch,
            completed.Finished.position,
            0.38f);
        lastingPlier?.SendHapticImpulse(0.72f, 0.13f);
        session?.RecordEvent("LastingPointStretched", $"StretchPoint{completed.Index} completed; requires nail: {LastingPointRules.RequiresNail(completed.Index)}.");
        activeStretchPair++;
        if (activeStretchPair >= stretchPairs.Count)
        {
            if (stretchGripGuide != null) stretchGripGuide.SetActive(false);
            if (stretchTargetGuide != null) stretchTargetGuide.SetActive(false);
            UnsubscribeFromLastingPlier();
            BeginNailing();
            return;
        }
        ShowActiveStretchInstruction();
    }

    public static Bounds GetStretchBounds(Transform root)
    {
        // Finished targets are intentionally inactive. Renderer.bounds on a
        // hidden imported mesh is not a reliable target, so transform local
        // geometry bounds explicitly, including inactive children.
        Bounds result = default;
        bool found = false;
        if (root != null)
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (PatternGlueZone.IsGlueMarker(renderer.transform)) continue;
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                Bounds local = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : renderer.localBounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = renderer.transform.TransformPoint(local.center + Vector3.Scale(local.extents, sign));
                    if (!found) { result = new Bounds(point, Vector3.zero); found = true; }
                    else result.Encapsulate(point);
                }
            }
        return found ? result : new Bounds(root != null ? root.position : Vector3.zero, Vector3.one * 0.025f);
    }

    private void BeginNailing()
    {
        lastingNailAccuracyTotal = 0f;
        lastingNailsScored = 0;
        nailTargets.Clear();
        foreach (StretchPair pair in stretchPairs)
            if (LastingPointRules.RequiresNail(pair.Index))
                nailTargets.Add(pair);
        activeNailTarget = 0;
        activeNailVisual = null;
        CacheNailBoxCueAnchor();
        WorkshopNailPickup.ReleasedAny -= OnAnyNailReleased;
        WorkshopNailPickup.ReleasedAny += OnAnyNailReleased;
        WorkshopNailPickup.PickedUpAny -= OnLastingNailPickedUp;
        WorkshopNailPickup.PickedUpAny += OnLastingNailPickedUp;
        GuidedToolCue.Hide();

        ResolveLastingHammer();

        if (NailTargetCount == 0)
        {
            FinishNailing();
            return;
        }
        stage = Stage.PlacingNail;
        ShowNailGuide();
        ShowNailPickupCue();
        panel?.ShowHandoff(
            "PLACE NAIL 1",
            $"The lasting assembly requires <b>{NailTargetCount}</b> holding Nails.",
            $"Take a Nail from NailBox and release it on the green guide at {GetNailTargetLabel()}.");
        session?.RecordEvent("LastingNailingStarted", $"{NailTargetCount} nail targets created.");
    }

    private void ShowNailPickupCue()
    {
        if (lastingNailBox == null) { GuidedToolCue.Hide(); return; }
        GuidedToolCue.ShowAt(lastingNailBox, lastingNailBox.TransformPoint(nailBoxCueLocalAnchor), 0.72f);
    }

    private void CacheNailBoxCueAnchor()
    {
        if (lastingNailBox == null) return;
        Bounds bounds = default;
        bool found = false;
        foreach (Renderer renderer in lastingNailBox.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || renderer.GetComponentInParent<WorkshopNailPickup>() != null) continue;
            if (!found) { bounds = renderer.bounds; found = true; }
            else bounds.Encapsulate(renderer.bounds);
        }
        Vector3 top = found ? new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) : lastingNailBox.position;
        nailBoxCueLocalAnchor = lastingNailBox.InverseTransformPoint(top + Vector3.up * 0.13f);
    }

    private void OnLastingNailPickedUp(WorkshopNailPickup nail)
    {
        if (stage == Stage.PlacingNail) GuidedToolCue.Hide();
    }

    private void OnAnyNailReleased(WorkshopNailPickup nail)
    {
        if (stage != Stage.PlacingNail || nail == null || nail.IsHeld ||
            activeNailTarget >= NailTargetCount)
            return;

        Vector3 target = GetActiveNailGuidePosition();
        Bounds nailBounds = GetRendererBoundsOrDefault(nail.transform);
        float allowedDistance = GetActiveNailGuideSnapDistance();
        if (Vector3.Distance(nailBounds.center, target) > allowedDistance)
        {
            WorkshopUnguidedAssist.RejectedNailRelease(nail.transform);
            panel?.ShowHandoff(
                $"PLACE NAIL {activeNailTarget + 1}",
                "The Nail was released outside the active green guide.",
                $"Place it at {GetNailTargetLabel()} and release Grip.");
            return;
        }

        Quaternion nailRotation = GetActiveNailRotation(nail.transform);
        Vector3 nailOffset = nail.transform.position - nailBounds.center;
        nail.ConsumeForWorkflow();
        activeNailVisual = HasAuthoredNailPose ? authoredNailPoses[activeNailTarget] : nail.transform;
        SetNailVisualVisible(activeNailVisual, true);
        if (!HasAuthoredNailPose)
        {
            activeNailVisual.SetPositionAndRotation(target + nailOffset, nailRotation);
            activeNailVisual.position += target - GetRendererBoundsOrDefault(activeNailVisual).center;
            activeNailVisual.SetParent(lastingLeft, true);
            LockNailVisualToAssembly(activeNailVisual);
        }
        if (activeNailVisual != null)
        {
            Debug.Log(
                $"UNPOKED NAIL SHOWN: {activeNailVisual.name} at " +
                activeNailVisual.position.ToString("F6") +
                $"; activeInHierarchy={activeNailVisual.gameObject.activeInHierarchy}",
                activeNailVisual);
        }
        hammerHits = 0;
        nailAccuracyTotal = 0f;
        hammerStrikeArmed = false;
        stage = Stage.HammeringNail;
        HideCurrentNailGuide();
        GuidedToolCue.Hide();
        if (workingOnRight)
        {
            ShowRightNailMarker(activeNailVisual, "Right Hammer Strike Guide", new Color(1f, 0.72f, 0.12f, 0.60f));
        }
        RefreshHammerPickupCue();
        panel?.ShowHandoff(
            $"HAMMER NAIL {activeNailTarget + 1}",
            $"Nail locked at {GetNailTargetLabel()}. Strikes: <b>0/{HammerHitsPerNail}</b>",
            "Lift the Hammer away, then strike the Nail head directly—not from the side.");
    }

    private void UpdateHammering()
    {
        if (activeNailVisual == null)
            return;
        RefreshHammerPickupCue();
        if (hammer == null || !hammer.IsHeld)
            return;

        Bounds nailBounds = GetRendererBoundsOrDefault(activeNailVisual);
        Vector3 nailContactPoint = nailBounds.center;
        float distance = Vector3.Distance(hammer.HeadPosition, nailContactPoint);
        if (distance >= HammerWindupDistance)
        {
            hammerStrikeArmed = true;
            return;
        }
        if (distance > HammerContactRadius || !hammerStrikeArmed || Time.time < nextHammerHitTime)
            return;

        float approachSpeed = hammer.GetApproachSpeed(nailContactPoint);
        float headSpeed = hammer.HeadVelocity.magnitude;
        float alignment = headSpeed > 0.001f ? approachSpeed / headSpeed : 0f;
        if (approachSpeed < MinimumHammerApproachSpeed || alignment < MinimumStrikeAlignment)
            return;

        hammerStrikeArmed = false;
        nextHammerHitTime = Time.time + 0.2f;
        hammerHits++;
        float centerAccuracy = 1f - Mathf.Clamp01(distance / HammerContactRadius);
        float directionAccuracy = Mathf.InverseLerp(MinimumStrikeAlignment, 1f, alignment);
        float strikeAccuracy = centerAccuracy * 0.6f + directionAccuracy * 0.4f;
        nailAccuracyTotal += strikeAccuracy;
        hammer.PlayImpactFeedback(hammerHits >= HammerHitsPerNail ? 0.85f : 0.68f,
            hammerHits >= HammerHitsPerNail ? 0.14f : 0.09f, Mathf.Lerp(0.78f, 1f, strikeAccuracy));
        session?.RecordEvent(
            "LastingNailStrike",
            $"{GetNailTargetLabel()}: strike {hammerHits}/{HammerHitsPerNail}, accuracy {strikeAccuracy * 100f:0}%, alignment {alignment:0.00}.");

        if (hammerHits < HammerHitsPerNail)
        {
            panel?.ShowHandoff(
                $"HAMMER NAIL {activeNailTarget + 1}",
                $"Valid strikes: <b>{hammerHits}/{HammerHitsPerNail}</b> | Last accuracy: {strikeAccuracy * 100f:0}%",
                "Lift the Hammer outside the guide, then strike the same Nail head again.");
            return;
        }

        float averageAccuracy = nailAccuracyTotal / HammerHitsPerNail;
        lastingNailAccuracyTotal += averageAccuracy;
        lastingNailsScored++;
        session?.RecordEvent(
            "LastingNailSecured",
            $"{GetNailTargetLabel()} secured with average accuracy {averageAccuracy * 100f:0}%.");
        SetNailVisualVisible(activeNailVisual, false);
        if (HasPokedNailPose)
        {
            SetNailVisualVisible(pokedNailPoses[activeNailTarget], true);
            LockNailVisualToAssembly(pokedNailPoses[activeNailTarget]);
        }
        else if (!HasAuthoredNailPose && activeNailVisual != null)
        {
            SetNailVisualVisible(activeNailVisual, true);
            pokedNailPoses.Add(activeNailVisual);
        }
        activeNailTarget++;
        activeNailVisual = null;
        if (activeNailTarget >= NailTargetCount)
        {
            FinishNailing();
            return;
        }

        stage = Stage.PlacingNail;
        ShowNailGuide();
        ShowNailPickupCue();
        panel?.ShowHandoff(
            $"PLACE NAIL {activeNailTarget + 1}",
            $"Previous Nail secured at {averageAccuracy * 100f:0}% accuracy. Remaining: <b>{NailTargetCount - activeNailTarget}</b>",
            $"Take another Nail and place it at {GetNailTargetLabel()}.");
    }

    private void FinishNailing()
    {
        WorkshopNailPickup.PickedUpAny -= OnLastingNailPickedUp;
        GuidedToolCue.Hide();
        WorkshopNailPickup.ReleasedAny -= OnAnyNailReleased;
        HideCurrentNailGuide();
        LockCompletedNailsToAssembly();
        stage = Stage.ReadyForDrying;
        if (lastingGrab != null)
            lastingGrab.enabled = true;
        ShowDryingGuide();
        panel?.ShowHandoff(
            "MOVE TO DRYING RACK",
            $"All {NailTargetCount} holding Nails are secured.",
            "Grab the lasting assembly, remove it from the stand, and release it inside the green DryingZone.");
        session?.RecordEvent("LastingNailingComplete", $"{NailTargetCount} nails secured.");
    }

    private void TryPlaceOnDryingRack()
    {
        if (dryingZone == null || lastingLeft == null)
        {
            panel?.ShowHandoff(
                "DRYING ZONE MISSING",
                "No DryingZone was found under DryingRack.",
                "Restore DryingZone in the hierarchy and restart Play Mode.");
            return;
        }

        Bounds assemblyBounds = GetRendererBoundsOrDefault(lastingLeft);
        Bounds zoneBounds = GetColliderOrRendererBounds(dryingZone);
        Bounds forgivingZone = zoneBounds;
        forgivingZone.Expand(0.55f);
        if (!forgivingZone.Intersects(assemblyBounds) &&
            Vector3.Distance(assemblyBounds.center, zoneBounds.center) > 0.65f)
        {
            panel?.ShowHandoff(
                "PLACE ON DRYING RACK",
                "The lasting assembly is outside the DryingZone.",
                "Move it inside the green rack guide and release Grip again.");
            return;
        }

        RestoreLockedNailLocalPoses();
        lastingLeft.rotation = dryingZone.rotation;
        Bounds rotatedBounds = GetRendererBoundsOrDefault(lastingLeft);
        lastingLeft.position += zoneBounds.center - rotatedBounds.center;
        RestoreLockedNailLocalPoses();
        SetBodyStationary(lastingLeft.gameObject);
        if (lastingGrab != null)
            lastingGrab.enabled = false;
        if (dryingGuide != null)
            dryingGuide.SetActive(false);
        SetDryingZoneVisuals(false);
        BeginDrying();
    }

    private void BeginDrying()
    {
        GuidedToolCue.Hide();
        stage = Stage.Drying;
        dryingStartedAt = Time.time;
        nextDryingPanelUpdate = 0f;
        HideDryingProgressBar();
        dryingDisplay = CreateDryingProgressBar(dryingZone.position + Vector3.up * 0.32f);
        StartDryingClock(dryingZone.position);
        panel?.ShowHandoff(
            "DRYING",
            $"Drying time: <b>{DryingDuration:0} seconds</b>",
            "Leave the lasting assembly inside the DryingZone.");
        session?.RecordEvent("LastingDryingStarted", $"{DryingDuration:0}-second drying timer started.");
    }

    private void StartDryingClock(Vector3 position)
    {
        if (dryingTickSource == null)
        {
            GameObject sourceObject = new("Drying Clock SFX");
            sourceObject.transform.SetParent(transform, false);
            dryingTickSource = sourceObject.AddComponent<AudioSource>();
            dryingTickSource.playOnAwake = false;
            dryingTickSource.loop = true;
            dryingTickSource.spatialBlend = 1f;
            dryingTickSource.minDistance = 0.25f;
            dryingTickSource.maxDistance = 4f;
            WorkshopSettingsMenu.SetLoopVolume(dryingTickSource, 0.32f);
        }
        dryingTickSource.transform.position = position;
        dryingTickSource.clip = WorkshopProceduralSfx.ClockTick;
        dryingTickSource.Play();
    }

    private void UpdateDrying()
    {
        float elapsed = Time.time - dryingStartedAt;
        float progress = Mathf.Clamp01(elapsed / DryingDuration);
        UpdateDryingProgressBar(dryingDisplay, dryingStartedAt);
        if (Time.time >= nextDryingPanelUpdate && progress < 1f)
        {
            nextDryingPanelUpdate = Time.time + 1f;
            panel?.ShowHandoff(
                "DRYING",
                $"Progress: <b>{progress * 100f:0}%</b> | Remaining: {Mathf.CeilToInt(DryingDuration - elapsed)}s",
                "Keep the shoe inside the rack until the bar is full.");
        }
        if (progress < 1f)
            return;

        stage = Stage.DryingComplete;
        if (dryingTickSource != null)
            dryingTickSource.Stop();
        WorkshopSettingsMenu.PlayEffect(
            WorkshopProceduralSfx.Completion,
            dryingZone != null ? dryingZone.position : lastingLeft.position,
            0.48f);
        HideDryingProgressBar();
        if (lastingGrab != null)
            lastingGrab.enabled = true;
        ShowStandGuide();
        panel?.ShowHandoff(
            "DRYING COMPLETE",
            "The stretched upper has finished drying on the Shoe Last.",
            "The assembly is grabbable again. Pick it up, return it to the stand, then remove the Nails using the Hammer claw.");
        session?.RecordEvent(workingOnRight ? "RightLastingDryingComplete" : "LastingDryingComplete", "Drying timer completed.");
    }

    private void BeginNailRemoval()
    {
        activeRemovalNail = 0;
        clawLatched = false;
        stage = Stage.RemovingNails;
        ShowRemovalNailGuide();
        RefreshHammerPickupCue();
        panel?.ShowHandoff(
            "REMOVE THE HOLDING NAILS",
            $"Assembly locked on the stand. Nails remaining: <b>{pokedNailPoses.Count}</b>",
            "Place the Hammer claw around the first Nail, then pull the claw away from the shoe.");
        session?.RecordEvent("LastingNailRemovalStarted", "Dried assembly returned and locked to the stand.");
    }

    /// <summary>
    /// Editor testing shortcut used to iterate on nail removal and heel pulling
    /// without replaying procurement, stretching, nailing, and drying.
    /// In Editor Play Mode it starts automatically while the active
    /// FinishedStitchforTesting marker exists; F8 can restart it manually.
    /// Player builds keep the normal sequential workflow.
    /// </summary>
    public void StartAtNailRemovalForTesting()
    {
#if UNITY_EDITOR
        if (lastingLeft == null || pokedNailPoses.Count == 0)
        {
            Debug.LogError(
                "LASTING TEST SHORTCUT: OxfordLastingLeft or its poked Nail references are missing.",
                this);
            return;
        }

        panel ??= CuttingAssessmentPanel.Create();
        Transform testingMarker = FindTransformByNormalizedName("FinishedStitchforTesting");
        if (testingMarker != null)
            testingMarker.gameObject.SetActive(false);
        WorkshopNailPickup.ReleasedAny -= OnAnyNailReleased;
        UnsubscribeFromLastingPlier();
        UnsubscribeFromGlueZone();
        if (pullPartGuide != null)
            pullPartGuide.SetActive(false);

        RestorePullRootAuthoredPose();
        if (pullRoot != null)
            pullRoot.gameObject.SetActive(false);
        lastingLeft.SetPositionAndRotation(authoredStandPosition, authoredStandRotation);
        lastingLeft.localScale = authoredStandScale;
        lastingLeft.gameObject.SetActive(true);

        Transform shoeLastMesh = FindDescendant(lastingLeft, "ShoeLastMesh");
        if (shoeLastMesh != null)
            shoeLastMesh.gameObject.SetActive(true);
        Transform upperMesh = FindDescendant(lastingLeft, "UnstretchedUpperMesh");
        if (upperMesh != null)
            upperMesh.gameObject.SetActive(true);
        Transform unstretchedPoints = FindDescendant(lastingLeft, "UnstretchPoints");
        if (unstretchedPoints != null)
            unstretchedPoints.gameObject.SetActive(false);
        if (finishedStretchContainer != null)
        {
            finishedStretchContainer.gameObject.SetActive(true);
            foreach (Transform finishedPoint in finishedStretchContainer)
                finishedPoint.gameObject.SetActive(true);
        }
        if (installedMidsole != null)
            installedMidsole.gameObject.SetActive(true);
        if (plainLast != null)
            plainLast.gameObject.SetActive(false);

        LockCompletedNailsToAssembly();
        RestoreLockedNailLocalPoses();
        LockNestedLastingPhysics(lastingLeft);
        lastingGrab = ConfigureGrab(lastingLeft.gameObject);
        lastingGrab.selectExited.RemoveListener(OnLastingReleased);
        lastingGrab.selectExited.AddListener(OnLastingReleased);
        lastingGrab.enabled = false;
        SetBodyStationary(lastingLeft.gameObject);
        BeginNailRemoval();
        session?.RecordEvent(
            "LastingRemovalTestShortcut",
            "F8 prepared the lasting assembly directly at the Nail-removal stage.");
        Debug.Log(
            "LASTING TEST MODE: started directly at Nail removal. Normal sequential progress was bypassed for this Play Mode run.",
            lastingLeft);
#endif
    }

    public void StartAtHeelPullForTesting()
    {
#if UNITY_EDITOR
        StartAtNailRemovalForTesting();
        foreach (Transform pokedNail in pokedNailPoses)
            SetNailVisualVisible(pokedNail, false);
        CompleteNailRemovalForRedesign();
        Debug.Log(
            "LASTING TEST MODE: F9 started directly at whole-shoe removal.",
            pullRoot);
#endif
    }

    private void UpdateNailRemoval()
    {
        while (activeRemovalNail < pokedNailPoses.Count &&
               (pokedNailPoses[activeRemovalNail] == null ||
                !pokedNailPoses[activeRemovalNail].gameObject.activeInHierarchy))
        {
            activeRemovalNail++;
        }

        if (activeRemovalNail >= pokedNailPoses.Count)
        {
            CompleteNailRemovalForRedesign();
            return;
        }

        hammer ??= FindFirstObjectByType<WorkshopHammerController>(FindObjectsInactive.Include);
        Transform targetNail = pokedNailPoses[activeRemovalNail];
        RefreshHammerPickupCue();
        if (hammer == null || !hammer.IsHeld)
        {
            clawLatched = false;
            return;
        }

        Bounds nailBounds = GetRendererBoundsOrDefault(targetNail);
        Vector3 closest = nailBounds.ClosestPoint(hammer.ClawPosition);
        if (!clawLatched)
        {
            if (Vector3.Distance(hammer.ClawPosition, closest) > ClawLatchDistance)
                return;
            clawLatched = true;
            clawLatchPosition = hammer.ClawPosition;
            hammer.SendHapticImpulse(0.24f, 0.035f);
            panel?.ShowHandoff(
                $"PULL NAIL {activeRemovalNail + 1}",
                "The Hammer claw is hooked under the Nail head.",
                "Keep holding the Hammer and pull the claw away from the shoe.");
            return;
        }

        if (Vector3.Distance(hammer.ClawPosition, clawLatchPosition) < ClawPullDistance)
            return;

        SetNailVisualVisible(targetNail, false);
        WorkshopSettingsMenu.PlayEffect(
            WorkshopProceduralSfx.NailPull,
            targetNail.position,
            0.42f);
        hammer.SendHapticImpulse(0.5f, 0.07f);
        activeRemovalNail++;
        clawLatched = false;
        int remaining = Mathf.Max(0, pokedNailPoses.Count - activeRemovalNail);
        session?.RecordEvent("LastingNailRemoved", $"Removed holding Nail {activeRemovalNail}; {remaining} remaining.");
        if (remaining == 0)
        {
            CompleteNailRemovalForRedesign();
            return;
        }
        ShowRemovalNailGuide();
        panel?.ShowHandoff(
            "REMOVE THE HOLDING NAILS",
            $"Nail removed. Remaining: <b>{remaining}</b>",
            "Hook the Hammer claw under the next Nail and pull away from the shoe.");
    }

    private void CompleteNailRemovalForRedesign()
    {
        HideCurrentNailGuide();
        GuidedToolCue.Hide();
        clawLatched = false;
        session?.RecordEvent(
            "LastingNailRemovalComplete",
            "All holding nails removed; the heel is ready to loosen.");
        BeginPullPartInteraction();
    }

    private void BeginDirectShoeRemoval()
    {
        if (lastingLeft == null) return;

        if (pullRoot != null)
        {
            RestorePullRootAuthoredPose();
            ShowOnlyPullingVisualsOnLastingAsset();
            // The old assembly collider is no longer a grab target. It can
            // otherwise intercept the ray before it reaches the whole shoe.
            foreach (Collider collider in lastingLeft.GetComponents<Collider>())
                collider.enabled = false;
            foreach (XRBaseInteractable part in pullRoot.GetComponentsInChildren<XRBaseInteractable>(true))
                if (part.transform != pullRoot) part.enabled = false;
            foreach (Collider part in pullRoot.GetComponentsInChildren<Collider>(true))
                if (part.transform != pullRoot || part is MeshCollider) part.enabled = false;
        }
        else
        {
            pullRoot = lastingLeft;
            // Leave the last on the stand even when there is no separate pull mesh.
            Transform last = FindDescendant(lastingLeft, "ShoeLastMesh");
            if (last != null) last.SetParent(lastingLeft.parent, true);
        }

        BeginWholeShoePull();
    }

    private void BeginPullPartInteraction()
    {
        if (pullRoot == null || pullPart == null)
        {
            BeginDirectShoeRemoval();
            return;
        }

        // PullFromLasting is authored inside OxfordLastingLeft. Keep that parent
        // active so both the pulling asset and ShoeLastMesh remain visible.
        lastingLeft.gameObject.SetActive(true);
        RestorePullRootAuthoredPose();
        ShowOnlyPullingVisualsOnLastingAsset();
        foreach (Collider collider in lastingLeft.GetComponents<Collider>())
            collider.enabled = false;
        pullRoot.gameObject.SetActive(true);
        pullPart.localPosition = PullPartDefaultLocalPosition;
        pullPart.localRotation = PullPartDefaultLocalRotation;

        foreach (XRGrabInteractable nestedGrab in
                 pullRoot.GetComponentsInChildren<XRGrabInteractable>(true))
            nestedGrab.enabled = false;
        foreach (Rigidbody nestedBody in pullRoot.GetComponentsInChildren<Rigidbody>(true))
        {
            nestedBody.linearVelocity = Vector3.zero;
            nestedBody.angularVelocity = Vector3.zero;
            nestedBody.useGravity = false;
            nestedBody.isKinematic = true;
            nestedBody.detectCollisions = false;
        }

        pullPartGrab = ConfigureLeverHandle(pullPart);
        pullPartGrab.selectEntered.RemoveListener(OnPullPartGrabbed);
        pullPartGrab.selectExited.RemoveListener(OnPullPartReleased);
        pullPartGrab.selectEntered.AddListener(OnPullPartGrabbed);
        if (pullPartGuide != null)
            Destroy(pullPartGuide);
        pullPartGuide = CreateGuide(
            "PullPart Heel Guide",
            GetColliderOrRendererBounds(pullPart),
            new Color(1f, 0.72f, 0.08f, 0.42f));
        pullPartProgress = 0f;
        heelInteractors = FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        heelGripWasPressed = IsGripNearHeel();
        stage = Stage.PullingHeelPart;
        panel?.ShowHandoff(
            "LOOSEN THE HEEL",
            "All holding Nails are removed. The highlighted heel is ready.",
            "Grip the highlighted heel once. It will bend smoothly into its pulled position.");
        session?.RecordEvent("LastingPullPartStarted", "PullPart heel-loosening interaction started.");
    }

    private void OnPullPartGrabbed(SelectEnterEventArgs args)
    {
        StartHeelPullAnimation();
    }

    private void UpdateHeelGripFallback()
    {
        bool gripPressed = IsGripNearHeel();
        if (gripPressed && !heelGripWasPressed)
            StartHeelPullAnimation();
        heelGripWasPressed = gripPressed;
    }

    private bool IsGripNearHeel()
    {
        if (pullPartLeverHandle == null || heelInteractors == null) return false;
        Bounds heel = GetColliderOrRendererBounds(pullPartLeverHandle);
        foreach (XRBaseInputInteractor hand in heelInteractors)
        {
            if (hand != null && hand.isActiveAndEnabled && !hand.hasSelection &&
                heel.SqrDistance(hand.transform.position) <= 0.12f * 0.12f &&
                hand.selectInput.ReadIsPerformed()) return true;
        }
        return false;
    }

    private void StartHeelPullAnimation()
    {
        if (stage != Stage.PullingHeelPart || heelPullAnimating)
            return;

        if (pullPartGuide != null)
            pullPartGuide.SetActive(false);
        heelPullAnimating = true;
        if (pullPartGrab != null)
            pullPartGrab.enabled = false;
        if (heelPullRoutine != null)
            StopCoroutine(heelPullRoutine);
        heelPullRoutine = StartCoroutine(AnimateHeelToPulledPose());
    }

    private IEnumerator AnimateHeelToPulledPose()
    {
        Vector3 startPosition = pullPart.localPosition;
        Quaternion startRotation = pullPart.localRotation;
        float elapsed = 0f;
        while (elapsed < HeelPullAnimationDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / HeelPullAnimationDuration);
            float eased = normalized * normalized * (3f - 2f * normalized);
            pullPart.localPosition = Vector3.Lerp(
                startPosition,
                PullPartPulledLocalPosition,
                eased);
            pullPart.localRotation = Quaternion.Slerp(
                startRotation,
                PullPartPulledLocalRotation,
                eased);
            pullPartProgress = eased;
            yield return null;
        }

        pullPart.localPosition = PullPartPulledLocalPosition;
        pullPart.localRotation = PullPartPulledLocalRotation;
        pullPartProgress = 1f;
        heelPullAnimating = false;
        heelPullRoutine = null;
        if (pullPartLeverHandle != null)
            pullPartLeverHandle.gameObject.SetActive(false);
        session?.RecordEvent(
            "LastingPullPartComplete",
            "Heel grip completed the smooth authored pull animation.");
        BeginWholeShoePull();
    }

    private void UpdatePullPartInteraction()
    {
        if (pullPart == null || pullPartGrab == null || !pullPartGrab.isSelected ||
            pullPartLeverHandle == null || pullPart.parent == null)
            return;

        Vector3 handDelta = pullPartLeverHandle.position - pullPartGrabStartWorldPosition;
        float downwardTravel = Vector3.Dot(handDelta, Vector3.down);
        float progressDelta = downwardTravel / HeelLeverDragDistance;
        pullPartProgress = Mathf.Clamp01(pullPartGrabStartProgress + progressDelta);
        // The hand cannot freely carry this object. It only drives the authored
        // default-to-pulled lever arc (position + rotation) while dragging down.
        pullPart.localPosition = Vector3.Lerp(
            PullPartDefaultLocalPosition,
            PullPartPulledLocalPosition,
            pullPartProgress);
        pullPart.localRotation = Quaternion.Slerp(
            PullPartDefaultLocalRotation,
            PullPartPulledLocalRotation,
            pullPartProgress);
    }

    private void OnPullPartReleased(SelectExitEventArgs args)
    {
        if (stage != Stage.PullingHeelPart || pullPart == null)
            return;

        pullPartInteractor = null;

        if (pullPartProgress < PullPartCompletionThreshold)
        {
            pullPart.localPosition = PullPartDefaultLocalPosition;
            pullPart.localRotation = PullPartDefaultLocalRotation;
            pullPartProgress = 0f;
            pullPartLeverHandle.SetPositionAndRotation(
                pullLeverHandleRestPosition,
                pullLeverHandleRestRotation);
            if (pullPartGuide != null)
                pullPartGuide.SetActive(true);
            panel?.ShowHandoff(
                "LOOSEN THE HEEL",
                "PullPart did not reach the required pulled position.",
                "Grip the heel end again and drag it farther downward before releasing.");
            return;
        }

        pullPart.localPosition = PullPartPulledLocalPosition;
        pullPart.localRotation = PullPartPulledLocalRotation;
        pullPartGrab.enabled = false;
        if (pullPartLeverHandle != null)
            pullPartLeverHandle.gameObject.SetActive(false);
        if (pullPartGuide != null)
            pullPartGuide.SetActive(false);
        session?.RecordEvent("LastingPullPartComplete", "PullPart reached its authored pulled pose.");
        BeginWholeShoePull();
    }

    private void BeginWholeShoePull()
    {
        if (pullRoot != lastingLeft)
            foreach (Collider collider in lastingLeft.GetComponents<Collider>())
                collider.enabled = false;
        pullGrab = ConfigureGrab(pullRoot.gameObject);
        pullGrab.selectEntered.RemoveListener(OnWholeShoePullGrabbed);
        pullGrab.selectExited.RemoveListener(OnWholeShoePullReleased);
        pullGrab.selectEntered.AddListener(OnWholeShoePullGrabbed);
        pullGrab.selectExited.AddListener(OnWholeShoePullReleased);
        wholeShoePullRestPosition = pullRoot.position;
        wholeShoePullRestRotation = pullRoot.rotation;
        stage = Stage.PullingWholeShoeFromLast;
        ShowOutsolePlacementCue();
        panel?.ShowHandoff(
            "REMOVE THE SHOE FROM THE LAST",
            "The green outsole gluing zone is ready.",
            "Grip the whole shoe, lift it off the last, and place it directly in the green outsole zone.");
        session?.RecordEvent("LastingWholeShoePullStarted", "Whole-shoe removal is available.");
    }

    private void OnWholeShoePullGrabbed(SelectEnterEventArgs args)
    {
        if (stage != Stage.PullingWholeShoeFromLast || pullRoot == null ||
            (pullGrab != null && pullGrab.interactorsSelecting.Count > 1)) return;
        pullGrabStartedAt = pullRoot.position;
        ShowOutsolePlacementCue();
        panel?.ShowHandoff("PULL THE SHOE FROM THE LAST", "The outsole gluing zone is ready.",
            "Keep holding Grip, pull the shoe clear of the last, then release it in the green zone.");
    }

    private void OnWholeShoePullReleased(SelectExitEventArgs args)
    {
        if (stage != Stage.PullingWholeShoeFromLast || pullRoot == null ||
            (pullGrab != null && pullGrab.isSelected))
            return;

        Vector3 pullDelta = pullRoot.position - pullGrabStartedAt;
        if (args.isCanceled || pullDelta.magnitude < LastPullDistance)
        {
            pullRoot.SetPositionAndRotation(wholeShoePullRestPosition, wholeShoePullRestRotation);
            panel?.ShowHandoff(
                "PULL THE SHOE FROM THE LAST",
                "The whole-shoe pull was too short.",
                "Grip the shoe again and pull it farther away from the Shoe Last before releasing.");
            return;
        }

        bool releasedAtOutsoleZone = IsInsideOutsoleGluingZone(GetRendererBoundsOrDefault(pullRoot));
        pullGrab.selectEntered.RemoveListener(OnWholeShoePullGrabbed);
        pullGrab.selectExited.RemoveListener(OnWholeShoePullReleased);
        pullGrab.enabled = false;
        session?.RecordEvent("LastingWholeShoePullComplete", "Manual whole-shoe pull reached the removal threshold.");
        WorkshopSettingsMenu.PlayEffect(WorkshopProceduralSfx.LeatherPull, pullRoot.position, 0.48f);
        FinishPullRemoval();
        if (releasedAtOutsoleZone) SnapRemovedUpperToOutsoleZone();
    }

    private void FinishPullRemoval()
    {
        Transform lastVisual = FindDescendant(lastingLeft, "ShoeLastMesh") ??
                               FindDescendant(pullRoot, "ShoeLastMesh") ??
                               FindDescendant(lastingLeft, "SHOELAST_DIRECT");
        Vector3 removedShoeCenter = GetRendererBoundsOrDefault(pullRoot).center;
        pullRoot.SetParent(null, true);
        if (lastVisual != null)
            lastVisual.gameObject.SetActive(false);
        PrepareRemovedUpperForOutsoleZone(removedShoeCenter);
    }

    private void PrepareRemovedUpperForOutsoleZone(Vector3 removedShoeCenter)
    {
        if (pullPartGrab != null)
            pullPartGrab.enabled = false;
        if (pullPart != null)
            foreach (Collider partCollider in pullPart.GetComponentsInChildren<Collider>(true))
                partCollider.enabled = false;
        Rigidbody partBody = pullPart != null ? pullPart.GetComponent<Rigidbody>() : null;
        if (partBody != null)
        {
            partBody.linearVelocity = Vector3.zero;
            partBody.angularVelocity = Vector3.zero;
            partBody.useGravity = false;
            partBody.isKinematic = true;
            partBody.detectCollisions = false;
        }

        if (pullRoot != null && pullRoot != lastingLeft) pullRoot.gameObject.SetActive(false);
        ShowFinishedStretchedUpper();
        Transform upperMesh = FindDescendant(lastingLeft, "UnstretchedUpperMesh");
        if (upperMesh != null)
            upperMesh.gameObject.SetActive(true);
        if (installedMidsole != null)
            installedMidsole.gameObject.SetActive(true);
        removedUpperRoot = lastingLeft;
        Bounds removedBounds = GetRendererBoundsOrDefault(removedUpperRoot);
        removedUpperRoot.position += removedShoeCenter - removedBounds.center;
        ShowOutsolePlacementCue();

        pullGrab = ConfigureGrab(removedUpperRoot.gameObject);
        pullGrab.selectExited.RemoveListener(OnFinishedUpperReleased);
        pullGrab.selectExited.AddListener(OnFinishedUpperReleased);
        stage = Stage.PositioningUpperForOutsole;
        panel?.ShowHandoff(
            "MOVE TO THE OUTSOLE GLUING ZONE",
            "The shoe returned to its unbent form: Upper Mesh, Midsole, and finished stretch sections are visible.",
            "Grab the removed shoe and release it inside OutsoleGluingZone with the sole side facing upward.");
        session?.RecordEvent(
            "LastingUpperRemovedFromLast",
            "Unbent removed upper unlocked for placement in OutsoleGluingZone.");
    }

    private void OnFinishedUpperReleased(SelectExitEventArgs args)
    {
        if (args.isCanceled || stage != Stage.PositioningUpperForOutsole || removedUpperRoot == null ||
            (pullGrab != null && pullGrab.isSelected))
            return;

        if (outsoleGluingZone == null)
        {
            panel?.ShowHandoff(
                "OUTSOLE GLUING ZONE MISSING",
                "No object named OutsoleGluingZone was found in the saved scene.",
                "Save that zone in the Workshop Module scene, then restart Play Mode.");
            return;
        }

        if (!IsInsideOutsoleGluingZone(GetRendererBoundsOrDefault(removedUpperRoot)))
        {
            panel?.ShowHandoff(
                "PLACE THE REMOVED SHOE IN THE ZONE",
                "The shoe is outside OutsoleGluingZone.",
                "Move it into the highlighted zone and release Grip again.");
            return;
        }

        SnapRemovedUpperToOutsoleZone();
    }

    private bool IsInsideOutsoleGluingZone(Bounds shoeBounds)
    {
        if (outsoleGluingZone == null) return false;
        Bounds forgivingZone = GetColliderOrRendererBounds(outsoleGluingZone);
        forgivingZone.Expand(new Vector3(0.18f, 0.34f, 0.18f));
        return forgivingZone.Contains(shoeBounds.center) ||
               (forgivingZone.Intersects(shoeBounds) && forgivingZone.SqrDistance(shoeBounds.center) < 0.10f * 0.10f);
    }

    private void SnapRemovedUpperToOutsoleZone()
    {
        Bounds zoneBounds = GetColliderOrRendererBounds(outsoleGluingZone);
        pullGrab.selectExited.RemoveListener(OnFinishedUpperReleased);
        pullGrab.enabled = false;
        GuidedToolCue.Hide();
        SetOutsoleGluingZoneVisible(false);
        if (TryPlaceOutsolePreview(zoneBounds))
        {
            BeginOutsoleGlueForFinishedUpper();
            return;
        }

        removedUpperRoot.rotation = outsoleGluingZone.rotation * Quaternion.Euler(180f, 0f, 0f);
        Bounds alignedBounds = GetRendererBoundsOrDefault(removedUpperRoot);
        removedUpperRoot.position += zoneBounds.center - alignedBounds.center;
        SetBodyStationary(removedUpperRoot.gameObject);
        BeginOutsoleGlueForFinishedUpper();
    }

    private void ShowOutsolePlacementCue()
    {
        SetOutsoleGluingZoneVisible(true);
    }

    private bool TryPlaceOutsolePreview(Bounds zoneBounds)
    {
        if (FindFinalOutsole(finalShoeAsset) == null)
            return false; // Keep the removed upper when there is no separable outsole.

        GameObject preview = Instantiate(finalShoeAsset.gameObject);
        preview.name = $"{session?.SelectedShoe?.DisplayName ?? "Shoe"} {ActiveSideLabel} - Ready for Outsole";
        outsolePlacementPreview = preview.transform;
        outsolePoseReference = FindFinalOutsole(outsolePlacementPreview);
        outsolePoseReference.gameObject.SetActive(false);
        foreach (XRBaseInteractable interactable in preview.GetComponentsInChildren<XRBaseInteractable>(true))
            interactable.enabled = false;
        foreach (Collider collider in preview.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        SetBodyStationary(preview);
        preview.transform.SetPositionAndRotation(zoneBounds.center,
            finalShoeAuthoredRotation * Quaternion.Euler(180f, 0f, 0f));
        preview.SetActive(true);
        ApplySelectedLeatherToFinishedShoe(outsolePlacementPreview);
        Bounds previewBounds = GetRendererBoundsOrDefault(outsolePlacementPreview);
        preview.transform.position += new Vector3(zoneBounds.center.x - previewBounds.center.x,
            zoneBounds.max.y + 0.003f - previewBounds.min.y, zoneBounds.center.z - previewBounds.center.z);
        AddOutsolePrepMidsole(preview.transform);
        removedUpperRoot.gameObject.SetActive(false);
        removedUpperRoot = outsolePlacementPreview;
        return true;
    }

    private void AddOutsolePrepMidsole(Transform preview)
        => AddOutsolePrepMidsole(preview, installedMidsole, outsolePoseReference, removedUpperRoot.rotation);

    private void AddOutsolePrepMidsole(Transform preview, Transform installedMidsole,
        Transform outsolePoseReference, Quaternion removedRotation)
    {
        if (installedMidsole == null || FindDescendant(preview, "Midsole") != null) return;
        Transform display = new GameObject("Midsole").transform;
        display.SetParent(preview, true);
        display.SetPositionAndRotation(installedMidsole.position, Quaternion.identity);
        foreach (MeshRenderer original in installedMidsole.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!original.enabled || !original.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
            Transform copy = new GameObject(original.name).transform;
            copy.SetParent(display, true);
            copy.SetPositionAndRotation(original.transform.position, original.transform.rotation);
            SetWorldScale(copy, original.transform.lossyScale);
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            copy.gameObject.AddComponent<MeshRenderer>().sharedMaterials = original.sharedMaterials;
        }
        if (!TryGetRendererBounds(display, out Bounds midsoleBounds))
        {
            Destroy(display.gameObject);
            return;
        }
        Bounds soleBounds = GetStretchBounds(outsolePoseReference);
        Quaternion rotation = outsoleGluingZone.rotation * Quaternion.Euler(180f, 0f, 0f) *
                              Quaternion.Inverse(removedRotation);
        display.rotation = rotation;
        midsoleBounds = GetRendererBoundsOrDefault(display);
        // Match the visible midsole's long axis to the hidden outsole footprint.
        if ((midsoleBounds.size.x > midsoleBounds.size.z) != (soleBounds.size.x > soleBounds.size.z))
        {
            display.rotation = Quaternion.AngleAxis(90f, Vector3.up) * display.rotation;
            midsoleBounds = GetRendererBoundsOrDefault(display);
        }
        display.position += new Vector3(soleBounds.center.x - midsoleBounds.center.x,
            soleBounds.min.y - midsoleBounds.max.y + 0.001f, soleBounds.center.z - midsoleBounds.center.z);
    }

    private void SetOutsoleGluingZoneVisible(bool visible)
    {
        if (outsoleGluingZone == null)
            return;
        Collider zone = outsoleGluingZone.GetComponent<Collider>();
        if (zone is BoxCollider) zone.isTrigger = true;
        foreach (Renderer zoneRenderer in
                 outsoleGluingZone.GetComponentsInChildren<Renderer>(true))
        {
            zoneRenderer.enabled = visible;
            WorkshopUnguidedAssist.SetGuide(zoneRenderer, visible);
            if (visible) GluingPatternSlot.SetGuideColor(zoneRenderer, new Color(0.10f, 1f, 0.28f, 0.33f));
        }
        WorkshopArrowUtility.SetChildrenVisible(outsoleGluingZone, false);
    }

    private static bool IsOnLastingWorkSurface(Bounds workpieceBounds)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (!candidate.name.Equals("Object_4", StringComparison.OrdinalIgnoreCase) ||
                candidate.parent == null ||
                candidate.parent.name.IndexOf("LastingTable", StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            Collider surface = candidate.GetComponent<BoxCollider>();
            if (surface == null || !surface.enabled) surface = candidate.GetComponent<MeshCollider>();
            if (surface == null || !surface.enabled) continue;
            Bounds surfaceBounds = surface.bounds;
            Bounds forgiving = surfaceBounds;
            forgiving.Expand(new Vector3(0.18f, 0.25f, 0.18f));
            if (forgiving.Intersects(workpieceBounds) ||
                forgiving.SqrDistance(workpieceBounds.center) <= 0.04f)
                return true;
        }
        return false;
    }

    private void CapturePullSetup()
    {
        if (pullRoot == null)
            return;

        pullAuthoredPosition = pullRoot.position;
        pullAuthoredRotation = pullRoot.rotation;
        pullAuthoredScale = pullRoot.localScale;
        pullAuthoredParent = pullRoot.parent;
        pullAuthoredLocalPosition = pullRoot.localPosition;
        pullAuthoredLocalRotation = pullRoot.localRotation;
        pullPart = FindDescendant(pullRoot, "PullPart");
        if (pullPart != null)
        {
            pullPart.localPosition = PullPartDefaultLocalPosition;
            pullPart.localRotation = PullPartDefaultLocalRotation;
        }
        pullRoot.gameObject.SetActive(false);
    }

    private void RestorePullRootAuthoredPose()
    {
        if (pullRoot == null)
            return;

        if (pullAuthoredParent != null)
        {
            pullRoot.SetParent(pullAuthoredParent, false);
            pullRoot.localPosition = pullAuthoredLocalPosition;
            pullRoot.localRotation = pullAuthoredLocalRotation;
            pullRoot.localScale = pullAuthoredScale;
            return;
        }

        pullRoot.SetPositionAndRotation(pullAuthoredPosition, pullAuthoredRotation);
        pullRoot.localScale = pullAuthoredScale;
    }

    private void ShowOnlyPullingVisualsOnLastingAsset()
        => ShowOnlyPullingVisualsOnLastingAsset(lastingLeft, pullRoot);

    private static void ShowOnlyPullingVisualsOnLastingAsset(Transform lastingLeft, Transform pullRoot)
    {
        if (lastingLeft == null || pullRoot == null)
            return;

        // At this stage the authored PullFromLasting mesh replaces all earlier
        // stretching/nail visuals. Preserve its ancestor branch and ShoeLastMesh.
        foreach (Transform directChild in lastingLeft)
        {
            bool containsPullRoot = directChild == pullRoot || pullRoot.IsChildOf(directChild);
            bool isShoeLast = directChild.name.Equals(
                "ShoeLastMesh",
                StringComparison.OrdinalIgnoreCase);
            directChild.gameObject.SetActive(containsPullRoot || isShoeLast);
        }

        Transform shoeLast = FindDescendant(lastingLeft, "ShoeLastMesh");
        if (shoeLast != null)
            shoeLast.gameObject.SetActive(true);
        pullRoot.gameObject.SetActive(true);
    }

    private void BeginLastPullSequence()
    {
        if (pullRoot == null || lastingPullOne == null || lastingPullTwo == null)
        {
            panel?.ShowHandoff(
                "LAST REMOVAL SETUP INCOMPLETE",
                "Pull, LastingPull1, or LastingPull2 could not be found.",
                "Keep the Pull root and both numbered pull meshes in the Workshop Module hierarchy.");
            return;
        }

        lastingLeft.gameObject.SetActive(false);
        pullRoot.SetPositionAndRotation(pullAuthoredPosition, pullAuthoredRotation);
        pullRoot.localScale = pullAuthoredScale;
        pullRoot.gameObject.SetActive(true);
        lastingPullOne.gameObject.SetActive(true);
        lastingPullTwo.gameObject.SetActive(false);
        ConfigurePullGrab();
        stage = Stage.PullingLastFirstPass;
        panel?.ShowHandoff(
            "REMOVE THE SHOE LAST - PULL 1 OF 2",
            "All holding Nails have been removed.",
            "Grip the shoe at the Pull asset, pull it away from the stand, then release Grip.");
        session?.RecordEvent("LastingLastRemovalStarted", "Two-stage Shoe Last removal started.");
    }

    private void ConfigurePullGrab()
    {
        pullGrab = ConfigureGrab(pullRoot.gameObject);
        pullGrab.selectEntered.RemoveListener(OnPullGrabbed);
        pullGrab.selectExited.RemoveListener(OnPullReleased);
        pullGrab.selectEntered.AddListener(OnPullGrabbed);
        pullGrab.selectExited.AddListener(OnPullReleased);
    }

    private void OnPullGrabbed(SelectEnterEventArgs args)
    {
        pullGrabStartedAt = pullRoot != null ? pullRoot.position : Vector3.zero;
    }

    private void OnPullReleased(SelectExitEventArgs args)
    {
        if (pullRoot == null ||
            (stage != Stage.PullingLastFirstPass && stage != Stage.PullingLastSecondPass))
        {
            return;
        }

        float distance = Vector3.Distance(pullRoot.position, pullGrabStartedAt);
        if (distance < LastPullDistance)
        {
            pullRoot.SetPositionAndRotation(pullAuthoredPosition, pullAuthoredRotation);
            pullRoot.localScale = pullAuthoredScale;
            panel?.ShowHandoff(
                stage == Stage.PullingLastFirstPass
                    ? "REMOVE THE SHOE LAST - PULL 1 OF 2"
                    : "REMOVE THE SHOE LAST - PULL 2 OF 2",
                "The pull was too short.",
                "Grip again and pull farther away from the stand before releasing.");
            return;
        }

        if (stage == Stage.PullingLastFirstPass)
        {
            lastingPullOne.gameObject.SetActive(false);
            lastingPullTwo.gameObject.SetActive(true);
            pullRoot.SetPositionAndRotation(pullAuthoredPosition, pullAuthoredRotation);
            pullRoot.localScale = pullAuthoredScale;
            ConfigurePullGrab();
            stage = Stage.PullingLastSecondPass;
            panel?.ShowHandoff(
                "REMOVE THE SHOE LAST - PULL 2 OF 2",
                "The Shoe Last is partially removed.",
                "Grip the second Pull asset, pull it away from the stand, then release Grip.");
            session?.RecordEvent("LastingLastRemovalHalfway", "First Shoe Last pull completed.");
            return;
        }

        FinishLastRemoval();
    }

    private void FinishLastRemoval()
    {
        if (pullGrab != null)
        {
            pullGrab.selectEntered.RemoveListener(OnPullGrabbed);
            pullGrab.selectExited.RemoveListener(OnPullReleased);
        }
        pullRoot.gameObject.SetActive(false);
        ShowFinishedStretchedUpper();
        BeginOutsoleGlue();
    }

    private void ShowFinishedStretchedUpper()
    {
        lastingLeft.SetPositionAndRotation(authoredStandPosition, authoredStandRotation);
        lastingLeft.localScale = authoredStandScale;
        lastingLeft.gameObject.SetActive(true);
        SetBodyStationary(lastingLeft.gameObject);
        if (lastingGrab != null)
            lastingGrab.enabled = false;

        Transform shoeLastMesh = FindDescendant(lastingLeft, "ShoeLastMesh");
        if (shoeLastMesh != null)
            shoeLastMesh.gameObject.SetActive(false);
        if (nailPlacementTemplate != null)
            nailPlacementTemplate.gameObject.SetActive(false);
        Transform pokedReference = FindDescendant(lastingLeft, "NailPlacementPokedReference");
        if (pokedReference != null)
            pokedReference.gameObject.SetActive(false);
        Transform unstretchPoints = FindDescendant(lastingLeft, "UnstretchPoints");
        if (unstretchPoints != null)
            unstretchPoints.gameObject.SetActive(false);
        if (finishedStretchContainer != null)
        {
            finishedStretchContainer.gameObject.SetActive(true);
            foreach (Transform finished in finishedStretchContainer)
                finished.gameObject.SetActive(true);
        }
    }

    private void BeginOutsoleGlue()
    {
        LastingGluePointBootstrap.EnsureForRoot(lastingLeft);
        Transform zoneTransform = FindDescendant(lastingLeft, "SoleBondGlue");
        lastingGlueZone = zoneTransform != null
            ? zoneTransform.GetComponent<PatternGlueZone>()
            : null;
        if (lastingGlueZone == null)
        {
            panel?.ShowHandoff(
                "OUTSOLE GLUE SETUP INCOMPLETE",
                "No SoleBondGlue guide could be generated.",
                "Confirm that StretchPointsFinished still contains numbered StretchedPoint objects.");
            return;
        }

        stage = Stage.ApplyingOutsoleGlue;
        lastingGlueZone.CoverageChanged -= OnOutsoleGlueCoverageChanged;
        lastingGlueZone.CoverageChanged += OnOutsoleGlueCoverageChanged;
        lastingGlueZone.Completed -= OnOutsoleGlueCompleted;
        lastingGlueZone.Completed += OnOutsoleGlueCompleted;
        lastingGlueZone.Activate();
        GuidedToolCue.ShowByName("GlueBrush", "Glue Brush", "PaintBrush3v2");
        panel?.ShowHandoff(
            "APPLY RUGBY FOR THE OUTSOLE",
            "The finished stretched upper is ready. Blue points mark the sole bonding margin.",
            "Dip the Glue Brush in Rugby and cover the blue points before attaching the Outsole.");
        session?.RecordEvent("LastingOutsoleGlueStarted", "Sole bonding glue guide activated after last removal.");
    }

    private void BeginOutsoleGlueForFinishedUpper()
    {
        if (outsolePoseReference == null) LastingGluePointBootstrap.EnsureForRoot(removedUpperRoot);
        Transform zoneTransform = FindDescendant(removedUpperRoot, "SoleBondGlue") ??
                                  FindDescendant(removedUpperRoot, "OutsoleGlue");
        lastingGlueZone = zoneTransform != null
            ? zoneTransform.GetComponent<PatternGlueZone>()
            : null;
        if (lastingGlueZone == null && zoneTransform != null)
            lastingGlueZone = zoneTransform.gameObject.AddComponent<PatternGlueZone>();
        if (outsolePoseReference != null)
        {
            Bounds soleBounds = GetStretchBounds(outsolePoseReference);
            Transform midsole = FindDescendant(removedUpperRoot, "Midsole");
            float surfaceY = TryGetRendererBounds(midsole, out Bounds midsoleBounds)
                ? midsoleBounds.max.y : Mathf.Max(soleBounds.min.y, GetRendererBoundsOrDefault(removedUpperRoot).max.y);
            lastingGlueZone = CreateFallbackOutsoleGlueZone(removedUpperRoot, soleBounds, surfaceY);
        }
        else if (lastingGlueZone == null || lastingGlueZone.PointCount == 0)
            lastingGlueZone = CreateFallbackOutsoleGlueZone(removedUpperRoot);
        else
        {
            float surfaceY = installedMidsole != null && TryGetRendererBounds(installedMidsole, out Bounds midsoleBounds)
                ? midsoleBounds.max.y : GetRendererBoundsOrDefault(removedUpperRoot).max.y;
            foreach (Transform point in lastingGlueZone.transform)
                if (point.name.StartsWith("GluePoint", StringComparison.OrdinalIgnoreCase))
                {
                    Vector3 position = point.position;
                    position.y = Mathf.Max(position.y, surfaceY + 0.012f);
                    point.position = position;
                }
        }
        if (lastingGlueZone == null)
        {
            panel?.ShowHandoff(
                "OUTSOLE GLUE SETUP INCOMPLETE",
                "No outsole GlueZone could be created on the removed upper.",
                "Add a SoleBondGlue object with numbered GluePoint children.");
            return;
        }

        stage = Stage.ApplyingOutsoleGlue;
        lastingGlueZone.CoverageChanged -= OnOutsoleGlueCoverageChanged;
        lastingGlueZone.CoverageChanged += OnOutsoleGlueCoverageChanged;
        lastingGlueZone.Completed -= OnOutsoleGlueCompleted;
        lastingGlueZone.Completed += OnOutsoleGlueCompleted;
        lastingGlueZone.Activate(1f);
        GuidedToolCue.ShowByName("GlueBrush", "Glue Brush", "PaintBrush3v2");
        panel?.ShowHandoff(
            "APPLY RUGBY FOR THE OUTSOLE",
            "The upper is locked outsole-side-up. Blue points mark the bonding margin.",
            "Dip the Glue Brush in Rugby and cover the blue points before attaching the Outsole.");
        session?.RecordEvent("LastingOutsoleGlueStarted", "Outsole glue points activated on the removed upper.");
    }

    private static PatternGlueZone CreateFallbackOutsoleGlueZone(Transform upperRoot)
    {
        if (upperRoot == null || !TryGetRendererBounds(upperRoot, out Bounds bounds))
            return null;

        return CreateFallbackOutsoleGlueZone(upperRoot, bounds, bounds.max.y);
    }

    private static PatternGlueZone CreateFallbackOutsoleGlueZone(Transform upperRoot, Bounds bounds, float surfaceY)
    {
        GameObject zoneObject = new("SoleBondGlue");
        zoneObject.transform.SetParent(upperRoot, true);
        zoneObject.transform.SetPositionAndRotation(upperRoot.position, upperRoot.rotation);
        const int pointCount = 10;
        for (int index = 0; index < pointCount; index++)
        {
            float angle = index * Mathf.PI * 2f / pointCount;
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = $"GluePoint{index + 1:00}";
            marker.transform.SetParent(zoneObject.transform, true);
            marker.transform.position = new Vector3(
                bounds.center.x + Mathf.Cos(angle) * bounds.extents.x * 0.72f,
                surfaceY + 0.012f,
                bounds.center.z + Mathf.Sin(angle) * bounds.extents.z * 0.72f);
            SetWorldScale(marker.transform, Vector3.one * 0.020f);
            Collider markerCollider = marker.GetComponent<Collider>();
            if (markerCollider != null)
                Destroy(markerCollider);
            Renderer markerRenderer = marker.GetComponent<Renderer>();
            if (markerRenderer != null)
                GluingPatternSlot.SetGuideColor(
                    markerRenderer,
                    new Color(0.10f, 0.75f, 1f, 1f));
        }
        return zoneObject.AddComponent<PatternGlueZone>();
    }

    private void OnOutsoleGlueCoverageChanged(PatternGlueZone zone, int covered, int total)
    {
        if (stage != Stage.ApplyingOutsoleGlue || total <= 0)
            return;
        panel?.ShowHandoff(
            "APPLY RUGBY FOR THE OUTSOLE",
            $"Glue coverage: <b>{covered}/{total}</b> points",
            "Continue brushing until the sole bonding guide turns green.");
    }

    private void OnOutsoleGlueCompleted(PatternGlueZone zone)
    {
        zone.CoverageChanged -= OnOutsoleGlueCoverageChanged;
        zone.Completed -= OnOutsoleGlueCompleted;
        zone.Deactivate();
        lastingGlueZone = null;
        session?.RecordEvent("LastingOutsoleGlueComplete", "All required outsole glue points are covered.");
        BeginOutsolePlacement();
    }

    private void BeginOutsolePlacement()
    {
        outsoleSource = ResolveActiveOutsolePickup() ?? outsoleSource;
        if (outsoleSource == null)
        {
            panel?.ShowHandoff(
                "OUTSOLE MISSING",
                $"No {ActiveSideLabel} outsole pickup was found.",
                $"Add Outsole{(workingOnRight ? "Right" : "Left")} to the Lasting station.");
            return;
        }

        outsoleSource.gameObject.SetActive(true);
        outsoleGrab = ConfigureGrab(outsoleSource.gameObject);
        outsoleGrab.selectExited.RemoveListener(OnOutsoleReleased);
        outsoleGrab.selectExited.AddListener(OnOutsoleReleased);
        GuidedToolCue.Show(outsoleSource, false);
        Bounds targetBounds = GetFinishedUpperOutsoleTargetBounds();
        outsoleGuide = CreateMeshGuide(
            outsolePoseReference != null ? outsolePoseReference : outsoleSource,
            "Outsole Placement Guide",
            new Color(0.1f, 1f, 0.28f, 0.30f));
        if (outsoleGuide != null && TryGetRendererBounds(outsoleGuide.transform, out Bounds guideBounds))
            outsoleGuide.transform.position += targetBounds.center - guideBounds.center;
        stage = Stage.WaitingForOutsole;
        panel?.ShowHandoff(
            "ATTACH THE OUTSOLE",
            "Rugby coverage is complete.",
            $"Grab the {ActiveSideLabel} outsole marked by the arrow, then release it in the green shoe-shaped guide.");
    }

    private static Transform FindFinalOutsole(Transform shoe) => shoe == null ? null :
        FindDescendant(shoe, "Outsole") ?? FindDescendant(shoe, "Plane.016");

    private Transform ResolveActiveOutsolePickup()
        => ResolveOutsolePickup(workingOnRight, finalShoeAsset);

    private Transform ResolveOutsolePickup(bool right, Transform finalAsset)
    {
        Transform cached = right ? rightOutsolePickup : leftOutsolePickup;
        if (cached != null) return cached;
        Transform reference = FindFinalOutsole(finalAsset);
        Transform match = null;
        string side = right ? "right" : "left";
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!candidate.gameObject.scene.IsValid()) continue;
            string name = NormalizeObjectName(candidate.name);
            if (name == "outsole" + side || name == side + "outsole")
            {
                match = candidate;
                break;
            }
            // Legacy pickups share the name "Outsole". Compare the mesh and
            // handedness against the finished shoe instead of using scene order.
            if (name == "outsole" && candidate.parent == null && reference != null &&
                candidate.TryGetComponent(out MeshFilter model) &&
                reference.TryGetComponent(out MeshFilter authoredModel) && model.sharedMesh == authoredModel.sharedMesh &&
                Mathf.Sign(candidate.localToWorldMatrix.determinant) == Mathf.Sign(reference.localToWorldMatrix.determinant))
                match = candidate;
        }
        if (match == null && reference != null)
        {
            GameObject loose = Instantiate(reference.gameObject, reference.parent);
            loose.name = $"Outsole {side} (Lasting Pickup)";
            match = loose.transform;
            match.SetParent(null, true);
            Transform rest = leftOutsolePickup;
            Vector3 position = rest != null && rest.parent == null ? rest.position :
                outsoleGluingZone != null ? outsoleGluingZone.position - Vector3.right * 0.38f : finalShoeAuthoredPosition;
            if (right) position += Vector3.forward * 0.18f;
            match.SetPositionAndRotation(position, reference.rotation);
            loose.SetActive(true);
            match.position += position - GetRendererBoundsOrDefault(match).center;
        }
        if (right) rightOutsolePickup = match;
        else leftOutsolePickup = match;
        return match;
    }

    private void OnOutsoleReleased(SelectExitEventArgs args)
    {
        if (stage != Stage.WaitingForOutsole || outsoleSource == null || removedUpperRoot == null)
            return;

        Bounds outsoleBounds = GetRendererBoundsOrDefault(outsoleSource);
        Bounds targetBounds = GetFinishedUpperOutsoleTargetBounds();
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(OutsoleSnapDistance * 2f);
        if (!forgivingTarget.Intersects(outsoleBounds) &&
            Vector3.Distance(outsoleBounds.center, targetBounds.center) > OutsoleSnapDistance)
        {
            if (!args.isCanceled) WorkshopUnguidedAssist.RejectedMeshRelease(outsoleSource, "Outsole released outside its matching placement.");
            panel?.ShowHandoff(
                "ALIGN THE OUTSOLE",
                "The Outsole is outside the green sole guide.",
                "Move it over the bottom of the upper and release Grip again.");
            return;
        }

        outsoleGrab.selectExited.RemoveListener(OnOutsoleReleased);
        if (outsolePoseReference != null)
            outsoleSource.rotation = outsolePoseReference.rotation;
        Bounds alignedBounds = GetRendererBoundsOrDefault(outsoleSource);
        outsoleSource.position += targetBounds.center - alignedBounds.center;
        outsoleSource.SetParent(removedUpperRoot, true);
        SetBodyStationary(outsoleSource.gameObject);
        outsoleGrab.enabled = false;
        if (outsoleGuide != null)
            outsoleGuide.SetActive(false);
        FinishLastingWithShoe();
    }

    private void FinishLastingWithShoe()
    {
        stage = Stage.LastingComplete;
        if (finalShoeAsset != null)
        {
            removedUpperRoot.gameObject.SetActive(false);
            if (outsolePlacementPreview != null)
            {
                outsoleSource.gameObject.SetActive(false);
                Destroy(outsolePlacementPreview.gameObject);
                outsolePlacementPreview = null;
                outsolePoseReference = null;
            }
            finalShoeAsset.gameObject.SetActive(true);
            RestoreFinalShoeAuthoredMaterials();
            ApplySelectedLeatherToFinishedShoe(finalShoeAsset);
            finalShoeAsset.SetPositionAndRotation(
                finalShoeAuthoredPosition,
                finalShoeAuthoredRotation);
            finalShoeAsset.localScale = finalShoeAuthoredScale;
            pullGrab = ConfigureGrab(finalShoeAsset.gameObject);
            pullGrab.selectMode = InteractableSelectMode.Single;
        }
        else
        {
            removedUpperRoot.name = $"Finished Shoe - {ActiveSideLabel}";
            if (pullGrab != null)
                pullGrab.enabled = true;
        }
        Transform finishedShoe = finalShoeAsset != null ? finalShoeAsset : removedUpperRoot;
        if (finishedShoe != null && lastingLeft != null &&
            lastingLeft.TryGetComponent(out WorkshopTrayItemIdentity assemblyIdentity))
        {
            WorkshopTrayItemIdentity finishedIdentity = finishedShoe.GetComponent<WorkshopTrayItemIdentity>() ??
                finishedShoe.gameObject.AddComponent<WorkshopTrayItemIdentity>();
            finishedIdentity.Configure(assemblyIdentity.ShoeId, assemblyIdentity.ShoeSide,
                WorkshopTrayItemStage.LastedShoe);
        }
        if (finishedShoe != null && pullGrab != null)
        {
            if (!finishedShoe.TryGetComponent(out WorkshopTrayItemIdentity _))
                finishedShoe.gameObject.AddComponent<WorkshopTrayItemIdentity>().Configure(
                    session?.SelectedShoe?.ShoeId, workingOnRight ? WorkshopShoeSide.Right : WorkshopShoeSide.Left,
                    WorkshopTrayItemStage.LastedShoe);
            if (!finishedShoe.TryGetComponent(out WorkshopTrayAccessory accessory))
                accessory = finishedShoe.gameObject.AddComponent<WorkshopTrayAccessory>();
            accessory.Configure(pullGrab);
        }
        string shoeName = session?.SelectedShoe?.DisplayName ?? "shoe";
        session?.RecordEvent(workingOnRight ? "RightLastingCompleted" : "LastingCompleted",
            $"Outsole glued; the {ActiveSideLabel} {shoeName} is finished.");
        if (session != null && session.CurrentProcess == WorkshopProcess.Lasting)
        {
            float hammerScore = lastingNailsScored > 0
                ? lastingNailAccuracyTotal / lastingNailsScored * 100f
                : 100f;
            // Completion of the validated lasting sequence carries the base
            // score; hammer alignment refines it instead of defining the whole stage.
            float lastingScore = 70f + Mathf.Clamp01(hammerScore / 100f) * 30f;
            session.ReportStageScore(
                WorkshopProcess.Lasting,
                lastingScore,
                $"Completed lasting workflow; hammer accuracy {hammerScore:0.0}% across {lastingNailsScored} secured nail(s).");
            if (!workingOnRight && session.UsesPairedShoeHandoff)
            {
                BeginRightLasting();
                return;
            }
            if (session.UsesPairedShoeHandoff)
            {
                session.TryCompleteCurrentProcess(true,
                    $"Both {shoeName} outsoles are attached. Bring both lasted shoes in the Pattern Tray to the finishing table.");
                return;
            }
            session.TryCompleteCurrentProcess(true, workingOnRight
                ? "Both outsoles attached; the Oxford pair is ready for the next stage."
                : "Outsole glued and the finished left shoe is ready for finishing and boxing.");
        }
        panel?.ShowHandoff(
            "LASTING COMPLETE",
            workingOnRight ? $"Both {shoeName} outsoles are attached." : $"The outsole is glued. The left {shoeName} is finished.",
            "You can park the finished shoe in the Pattern Tray before taking it to Finishing.");
    }

    private Bounds GetFinishedUpperOutsoleTargetBounds()
    {
        if (outsolePoseReference != null) return GetStretchBounds(outsolePoseReference);
        Transform marker = FindDescendant(removedUpperRoot, "OutsoleTarget") ??
                           FindDescendant(removedUpperRoot, "OutsolePlacement") ??
                           FindDescendant(removedUpperRoot, "SoleTarget");
        if (marker != null)
            return GetColliderOrRendererBounds(marker);

        Transform glueZone = FindDescendant(removedUpperRoot, "SoleBondGlue") ??
                             FindDescendant(removedUpperRoot, "OutsoleGlue");
        bool found = false;
        Bounds pointsBounds = default;
        if (glueZone != null)
        {
            foreach (Transform point in glueZone)
            {
                if (!point.name.StartsWith("GluePoint", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!found)
                {
                    pointsBounds = new Bounds(point.position, Vector3.one * 0.04f);
                    found = true;
                }
                else
                {
                    pointsBounds.Encapsulate(point.position);
                }
            }
        }
        return found
            ? pointsBounds
            : GetRendererBoundsOrDefault(removedUpperRoot);
    }

    private void LockCompletedNailsToAssembly()
    {
        foreach (Transform unpoked in authoredNailPoses)
            SetNailVisualVisible(unpoked, false);
        foreach (Transform poked in pokedNailPoses)
        {
            SetNailVisualVisible(poked, true);
            LockNailVisualToAssembly(poked);
        }
    }

    private void LockNailVisualToAssembly(Transform nailVisual)
    {
        if (nailVisual == null)
            return;

        RestoreLockedNailLocalPose(nailVisual);

        WorkshopToolRecovery recovery = nailVisual.GetComponent<WorkshopToolRecovery>();
        if (recovery != null)
        {
            recovery.CommitToWorkflowPose();
            recovery.enabled = false;
        }
        foreach (Rigidbody body in nailVisual.GetComponentsInChildren<Rigidbody>(true))
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = false;
            body.interpolation = RigidbodyInterpolation.None;
            body.constraints = RigidbodyConstraints.FreezeAll;
        }
        foreach (Collider nailCollider in nailVisual.GetComponentsInChildren<Collider>(true))
            nailCollider.enabled = false;
        foreach (XRGrabInteractable nestedGrab in
                 nailVisual.GetComponentsInChildren<XRGrabInteractable>(true))
            nestedGrab.enabled = false;
    }

    private void RestoreLockedNailLocalPoses()
    {
        foreach (LockedNailPose pose in lockedNailPoses)
            RestoreLockedNailLocalPose(pose);
    }

    private void RestoreLockedNailLocalPose(Transform nailVisual)
    {
        foreach (LockedNailPose pose in lockedNailPoses)
        {
            if (pose.Nail != nailVisual)
                continue;
            RestoreLockedNailLocalPose(pose);
            return;
        }
    }

    private static void RestoreLockedNailLocalPose(LockedNailPose pose)
    {
        if (pose == null || pose.Nail == null)
            return;
        if (pose.Parent != null && pose.Nail.parent != pose.Parent)
            pose.Nail.SetParent(pose.Parent, false);
        if (pose.Nail.localPosition != pose.LocalPosition) pose.Nail.localPosition = pose.LocalPosition;
        if (pose.Nail.localRotation != pose.LocalRotation) pose.Nail.localRotation = pose.LocalRotation;
        if (pose.Nail.localScale != pose.LocalScale) pose.Nail.localScale = pose.LocalScale;
    }

    private void SetDryingZoneVisuals(bool visible)
    {
        if (dryingZone == null)
            return;
        foreach (Renderer renderer in dryingZone.GetComponentsInChildren<Renderer>(true))
        {
            renderer.enabled = visible;
            WorkshopUnguidedAssist.SetGuide(renderer, visible);
        }
    }

    private void ShowNailGuide()
    {
        HideCurrentNailGuide();
        if (workingOnRight && HasAuthoredNailPose)
        {
            ShowRightNailMarker(authoredNailPoses[activeNailTarget], "Right Nail Placement Guide",
                new Color(0.10f, 1f, 0.28f, 0.52f));
            return;
        }
        Transform authoredGuide = FindActiveAuthoredNailGuide();
        if (authoredGuide != null)
        {
            nailGuide = authoredGuide.gameObject;
            nailGuide.SetActive(true);
            WorkshopUnguidedAssist.SetGuide(nailGuide, true);
            foreach (Renderer guideRenderer in nailGuide.GetComponentsInChildren<Renderer>(true))
            {
                guideRenderer.enabled = true;
                GluingPatternSlot.SetGuideColor(
                    guideRenderer,
                    new Color(0.1f, 1f, 0.28f, 0.48f));
            }
            return;
        }

        nailGuide = CreateFlatSphereGuide(
            $"Nail Guide - Position {activeNailTarget + 1}",
            GetActiveNailReadyPosition(),
            GetActiveNailRotation(null),
            new Color(0.1f, 1f, 0.28f, 0.48f));
    }

    private void ShowRemovalNailGuide()
    {
        HideCurrentNailGuide();
        if (activeRemovalNail < 0 || activeRemovalNail >= pokedNailPoses.Count)
            return;

        Transform targetNail = pokedNailPoses[activeRemovalNail];
        if (workingOnRight)
        {
            ShowRightNailMarker(targetNail, "Right Nail Removal Guide", new Color(1f, 0.42f, 0.08f, 0.62f));
            return;
        }
        Transform authoredGuide = FindAuthoredNailGuideFor(targetNail);
        if (authoredGuide != null)
        {
            nailGuide = authoredGuide.gameObject;
            nailGuide.SetActive(true);
            WorkshopUnguidedAssist.SetGuide(nailGuide, true);
            foreach (Renderer guideRenderer in nailGuide.GetComponentsInChildren<Renderer>(true))
            {
                guideRenderer.enabled = true;
                GluingPatternSlot.SetGuideColor(
                    guideRenderer,
                    new Color(1f, 0.42f, 0.08f, 0.62f));
            }
            return;
        }

        Bounds nailBounds = GetRendererBoundsOrDefault(targetNail);
        nailGuide = CreateFlatSphereGuide(
            $"Nail Removal Guide - Position {activeRemovalNail + 1}",
            nailBounds.center,
            targetNail.rotation,
            new Color(1f, 0.42f, 0.08f, 0.62f));
    }

    private void ShowRightNailMarker(Transform nail, string label, Color color)
    {
        if (nail == null) return;
        // Compute from the right nail's geometry, including inactive unpoked
        // nails. A copied left guide is not a reliable world-space target.
        Bounds bounds = GetStretchBounds(nail);
        Vector3 marker = new(bounds.center.x, bounds.max.y + 0.007f, bounds.center.z);
        nailGuide = CreateFlatSphereGuide(label, marker, Quaternion.identity, color);
    }

    private void RefreshHammerPickupCue()
    {
        Transform nextTarget = hammer != null && !hammer.IsHeld ? hammer.transform : null;
        if (nextTarget == hammerCueTarget) return;
        hammerCueTarget = nextTarget;
        GuidedToolCue.Show(nextTarget, false);
    }

    private void ShowDryingGuide()
    {
        if (dryingZone == null)
            return;
        if (dryingGuide != null)
            Destroy(dryingGuide);
        dryingGuide = CreateGuide(
            "Drying Rack Guide",
            GetColliderOrRendererBounds(dryingZone),
            new Color(0.1f, 1f, 0.28f, 0.34f));
    }

    private Vector3 GetActiveNailPosition()
    {
        if (HasAuthoredNailPose)
            return authoredNailPoses[activeNailTarget].position;
        Bounds bounds = GetRendererBoundsOrDefault(nailTargets[activeNailTarget].Finished);
        return bounds.center;
    }

    private Vector3 GetActiveNailReadyPosition()
    {
        return GetActiveNailPosition();
    }

    private Vector3 GetActiveNailGuidePosition()
    {
        if (workingOnRight && nailGuide != null) return nailGuide.transform.position;
        Transform guide = FindActiveAuthoredNailGuide();
        return guide != null ? guide.position : GetActiveNailReadyPosition();
    }

    private float GetActiveNailGuideSnapDistance()
    {
        if (workingOnRight && nailGuide != null)
            return Mathf.Max(NailSnapDistance, 0.05f);
        Transform guide = FindActiveAuthoredNailGuide();
        if (guide == null)
            return NailSnapDistance;
        Bounds guideBounds = GetRendererBoundsOrDefault(guide);
        return Mathf.Max(0.04f, guideBounds.extents.magnitude + 0.035f);
    }

    private Quaternion GetActiveNailRotation(Transform nail)
    {
        return HasAuthoredNailPose
            ? authoredNailPoses[activeNailTarget].rotation
            : nail != null ? AlignNailToLasting(nail) : Quaternion.identity;
    }

    private int NailTargetCount => authoredNailPoses.Count > 0
        ? authoredNailPoses.Count
        : nailTargets.Count;

    private bool HasAuthoredNailPose =>
        authoredNailPoses.Count > 0 && activeNailTarget < authoredNailPoses.Count;

    private bool HasPokedNailPose =>
        pokedNailPoses.Count > 0 && activeNailTarget < pokedNailPoses.Count;

    private string GetNailTargetLabel()
    {
        return HasAuthoredNailPose
            ? $"authored Nail position {activeNailTarget + 1}"
            : $"StretchPoint{nailTargets[activeNailTarget].Index}";
    }

    private void CaptureAuthoredNailPoses()
    {
        authoredNailPoses.Clear();
        pokedNailPoses.Clear();
        lockedNailPoses.Clear();
        CaptureAuthoredNailPoses(lastingLeft, nailPlacementTemplate, pokedNailPlacementTemplate,
            authoredNailPoses, pokedNailPoses, lockedNailPoses);
    }

    private static void CaptureAuthoredNailPoses(Transform assembly, Transform nailPlacementTemplate,
        Transform pokedNailPlacementTemplate, List<Transform> authoredNailPoses, List<Transform> pokedNailPoses,
        List<LockedNailPose> lockedNailPoses)
    {
        if (nailPlacementTemplate == null)
            return;

        nailPlacementTemplate.gameObject.SetActive(true);
        if (assembly != null && nailPlacementTemplate.parent != assembly)
            nailPlacementTemplate.SetParent(assembly, true);

        foreach (Transform child in nailPlacementTemplate)
        {
            if (NormalizeObjectName(child.name).Equals(
                    "nailplacementpokedvisuals",
                    StringComparison.Ordinal))
                continue;
            if (child.name.StartsWith("NailGuide", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Renderer guideRenderer in child.GetComponentsInChildren<Renderer>(true))
                    guideRenderer.enabled = false;
                continue;
            }
            if (child.GetComponentInChildren<Renderer>(true) == null)
                continue;
            authoredNailPoses.Add(child);
            SetNailVisualVisible(child, false);
        }
        authoredNailPoses.Sort((left, right) =>
        {
            bool hasLeft = TryReadTrailingNumber(left.name, out int leftNumber);
            bool hasRight = TryReadTrailingNumber(right.name, out int rightNumber);
            if (hasLeft && hasRight)
                return leftNumber.CompareTo(rightNumber);
            return left.GetSiblingIndex().CompareTo(right.GetSiblingIndex());
        });

        if (pokedNailPlacementTemplate == null)
            return;
        pokedNailPlacementTemplate.gameObject.SetActive(true);
        foreach (Transform child in pokedNailPlacementTemplate)
        {
            if (!TryReadTrailingNumber(child.name, out _) ||
                child.GetComponentInChildren<Renderer>(true) == null)
                continue;
            pokedNailPoses.Add(child);
            SetNailVisualVisible(child, false);
        }
        pokedNailPoses.Sort((left, right) =>
        {
            TryReadTrailingNumber(left.name, out int leftNumber);
            TryReadTrailingNumber(right.name, out int rightNumber);
            return leftNumber.CompareTo(rightNumber);
        });
        foreach (Transform pokedNail in pokedNailPoses)
        {
            lockedNailPoses.Add(new LockedNailPose
            {
                Nail = pokedNail,
                Parent = pokedNail.parent,
                LocalPosition = pokedNail.localPosition,
                LocalRotation = pokedNail.localRotation,
                LocalScale = pokedNail.localScale
            });
        }
    }

    private static void SetNailVisualVisible(Transform nailVisual, bool visible)
    {
        if (nailVisual == null)
            return;
        if (visible)
            nailVisual.gameObject.SetActive(true);
        foreach (Renderer renderer in nailVisual.GetComponentsInChildren<Renderer>(true))
            renderer.enabled = visible;
        if (!visible)
            nailVisual.gameObject.SetActive(false);
    }

    private Transform FindActiveAuthoredNailGuide()
    {
        if (!HasAuthoredNailPose || nailPlacementTemplate == null)
            return null;
        Transform pose = authoredNailPoses[activeNailTarget];
        if (!TryReadTrailingNumber(pose.name, out int poseNumber))
            return null;
        string expected = $"NailGuide{poseNumber}";
        foreach (Transform child in nailPlacementTemplate)
        {
            if (NormalizeObjectName(child.name).Equals(
                    NormalizeObjectName(expected),
                    StringComparison.Ordinal))
                return child;
        }
        return null;
    }

    private Transform FindAuthoredNailGuideFor(Transform nailVisual)
        => FindAuthoredNailGuideFor(nailVisual, nailPlacementTemplate);

    private static Transform FindAuthoredNailGuideFor(Transform nailVisual, Transform nailPlacementTemplate)
    {
        if (nailVisual == null || nailPlacementTemplate == null ||
            !TryReadTrailingNumber(nailVisual.name, out int nailNumber))
        {
            return null;
        }

        string expected = NormalizeObjectName($"NailGuide{nailNumber}");
        foreach (Transform child in nailPlacementTemplate)
        {
            if (NormalizeObjectName(child.name).Equals(expected, StringComparison.Ordinal))
                return child;
        }
        return null;
    }

    private void HideCurrentNailGuide()
    {
        hammerCueTarget = null;
        if (nailGuide == null)
            return;
        bool authored = nailPlacementTemplate != null &&
                        nailGuide.transform.parent == nailPlacementTemplate;
        if (authored)
        {
            foreach (Renderer guideRenderer in nailGuide.GetComponentsInChildren<Renderer>(true))
                guideRenderer.enabled = false;
            nailGuide.SetActive(false);
        }
        else
        {
            Destroy(nailGuide);
        }
        nailGuide = null;
    }

    private Quaternion AlignNailToLasting(Transform nail)
        => AlignNailToLasting(nail, lastingLeft);

    private static Quaternion AlignNailToLasting(Transform nail, Transform assembly)
    {
        Bounds local = CalculateLocalRendererBounds(nail);
        Vector3 axis = local.size.x >= local.size.y && local.size.x >= local.size.z
            ? Vector3.right
            : local.size.y >= local.size.z ? Vector3.up : Vector3.forward;
        Vector3 currentWorldAxis = nail.TransformDirection(axis).normalized;
        Vector3 desired = -assembly.up.normalized;
        return Quaternion.FromToRotation(currentWorldAxis, desired) * nail.rotation;
    }

    private static DryingDisplay CreateDryingProgressBar(Vector3 center, string label = "")
    {
        var display = new DryingDisplay { Center = center };
        display.Background = CreateGuide(
            "Drying Progress Background",
            new Bounds(center, new Vector3(0.34f, 0.045f, 0.025f)),
            new Color(0.08f, 0.08f, 0.08f, 0.72f));
        display.Fill = CreateGuide(
            "Drying Progress Fill",
            new Bounds(center - DryingBarFillAxis * 0.165f, new Vector3(0.01f, 0.032f, 0.03f)),
            new Color(0.1f, 0.75f, 1f, 0.9f));
        display.Background.transform.rotation = DryingBarRotation;
        display.Fill.transform.rotation = DryingBarRotation;

        GameObject countdownObject = new("Drying Countdown");
        TextMeshPro countdown = countdownObject.AddComponent<TextMeshPro>();
        display.Countdown = countdown;
        countdown.text = $"{label}{Mathf.CeilToInt(DryingDuration)}s";
        countdown.fontSize = 5.5f;
        countdown.fontStyle = FontStyles.Bold;
        countdown.alignment = TextAlignmentOptions.Center;
        countdown.color = new Color(1f, 0.84f, 0.48f, 1f);
        countdown.outlineColor = new Color32(30, 18, 8, 255);
        countdown.outlineWidth = 0.18f;
        countdown.rectTransform.sizeDelta = new Vector2(2.2f, 0.55f);
        countdown.transform.position = center + Vector3.up * 0.10f;
        countdown.transform.localScale = Vector3.one * 0.095f;
        countdown.renderer.sortingOrder = 50;
        foreach (TMP_Text sceneText in FindObjectsByType<TMP_Text>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (sceneText == countdown || sceneText.font == null ||
                sceneText.font.name.IndexOf("Fredoka", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            countdown.font = sceneText.font;
            break;
        }
        FaceDryingCountdownTowardUser(display);
        return display;
    }

    private void HideDryingProgressBar()
    {
        DestroyDryingDisplay(dryingDisplay);
        dryingDisplay = null;
    }

    private static void DestroyDryingDisplay(DryingDisplay display)
    {
        if (display == null) return;
        foreach (GameObject visual in new[] { display.Background, display.Fill,
                     display.Countdown != null ? display.Countdown.gameObject : null })
            if (visual != null)
            {
                visual.SetActive(false);
                Destroy(visual);
            }
    }

    private static void UpdateDryingProgressBar(DryingDisplay display, float startedAt, string label = "")
    {
        if (display?.Fill == null)
            return;
        float elapsed = Time.time - startedAt;
        float progress = Mathf.Clamp01(elapsed / DryingDuration);
        float width = Mathf.Max(0.01f, 0.33f * progress);
        display.Fill.transform.localScale = new Vector3(width, 0.032f, 0.03f);
        display.Fill.transform.position = display.Center + DryingBarFillAxis * (-0.165f + width * 0.5f);
        if (display.Countdown != null)
        {
            float remaining = Mathf.Max(0f, DryingDuration - elapsed);
            display.Countdown.text = $"{label}{Mathf.CeilToInt(remaining)}s";
            FaceDryingCountdownTowardUser(display);
        }
    }

    private static void FaceDryingCountdownTowardUser(DryingDisplay display)
    {
        if (display.Countdown == null || Camera.main == null)
            return;
        Vector3 towardCamera = (Camera.main.transform.position - display.Center).normalized;
        display.Countdown.transform.position =
            display.Center + Vector3.up * 0.10f + towardCamera * 0.035f;
        Vector3 forward = display.Countdown.transform.position - Camera.main.transform.position;
        if (forward.sqrMagnitude > 0.001f)
            display.Countdown.transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    private static void SetGuideColor(GameObject guide, Color color)
    {
        if (guide == null)
            return;
        Renderer renderer = guide.GetComponent<Renderer>();
        if (renderer != null)
            GluingPatternSlot.SetGuideColor(renderer, color);
    }

    private static Bounds GetColliderOrRendererBounds(Transform target)
    {
        Collider collider = target.GetComponent<Collider>();
        return collider != null ? collider.bounds : GetRendererBoundsOrDefault(target);
    }

    private static Bounds CalculateLocalRendererBounds(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return new Bounds(Vector3.zero, Vector3.one * 0.03f);
        Bounds result = new(root.InverseTransformPoint(renderers[0].bounds.center), Vector3.zero);
        foreach (Renderer renderer in renderers)
        {
            Bounds world = renderer.bounds;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                result.Encapsulate(root.InverseTransformPoint(
                    world.center + Vector3.Scale(world.extents, new Vector3(x, y, z))));
        }
        return result;
    }

    private void ShowActiveStretchInstruction()
    {
        if (activeStretchPair >= stretchPairs.Count) return;
        StretchPair current = stretchPairs[activeStretchPair];
        if (stretchGripGuide != null) Destroy(stretchGripGuide);
        if (stretchTargetGuide != null) Destroy(stretchTargetGuide);
        stretchGripGuide = CreateMeshGuide(current.Unstretched, "Active Stretch Grip Guide",
            new Color(1f, 0.55f, 0.05f, 0.55f));
        stretchTargetGuide = CreateMeshGuide(current.Finished, "Active Stretch Destination Guide",
            new Color(0.1f, 0.65f, 1f, 0.48f));
        panel?.ShowHandoff($"STRETCH POINT {current.Index}", $"Point {activeStretchPair + 1}/{stretchPairs.Count}: UnstretchPoint{current.Index}.",
            waitingForStretchRelease ? "Release the Index Trigger, then grip the next orange point and pull to its blue target."
                : "Grip the orange leather point with the plier, hold the Index Trigger, and pull to the blue target.");
    }

    private void UnsubscribeFromLastingPlier()
    {
        if (lastingPlier == null)
            return;
        lastingPlier.Closed -= OnPlierClosed;
        lastingPlier.Opened -= OnPlierOpened;
    }

    private void UnsubscribeFromGlueZone()
    {
        if (lastingGlueZone == null)
            return;
        lastingGlueZone.CoverageChanged -= OnGlueCoverageChanged;
        lastingGlueZone.Completed -= OnLastingGlueCompleted;
        lastingGlueZone.CoverageChanged -= OnOutsoleGlueCoverageChanged;
        lastingGlueZone.Completed -= OnOutsoleGlueCompleted;
    }

    private void HideFinishedStretchPoints()
    {
        if (finishedStretchContainer == null)
            return;

        // Keep the container alive because the lasting glue guides and the
        // future stretch sequence use these authored transforms as targets.
        // Only each completed visual is hidden until its matching point has
        // actually been stretched.
        finishedStretchContainer.gameObject.SetActive(true);
        foreach (Transform finishedPoint in finishedStretchContainer)
            finishedPoint.gameObject.SetActive(false);
    }

    private void ResolveLeftMidsolePair()
    {
        installedMidsole = null;
        authoredMidsoleSource = null;
        if (lastingLeft == null)
            return;

        List<Transform> midsoles = new();
        foreach (Transform child in lastingLeft)
        {
            if (child.name.StartsWith("Midsole", StringComparison.OrdinalIgnoreCase))
                midsoles.Add(child);
        }

        if (midsoles.Count == 0)
            return;

        // The installed reference sits close to the lasting-root origin. The
        // separately authored pickup is visibly placed on the table and has a
        // much larger local offset, even if both are simply named "Midsole".
        midsoles.Sort((a, b) =>
            a.localPosition.sqrMagnitude.CompareTo(b.localPosition.sqrMagnitude));
        installedMidsole = midsoles[0];
        if (midsoles.Count > 1)
            authoredMidsoleSource = midsoles[midsoles.Count - 1];

        if (authoredMidsoleSource != null)
            return;

        // Prefer the separate Midsole that was manually placed on the table.
        // It is a scene-root object, while the installed reference remains a
        // hidden child of OxfordLastingLeft until placement succeeds.
        float nearestDistance = float.PositiveInfinity;
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate == installedMidsole || candidate.parent != null ||
                candidate == midsoleContainer ||
                !candidate.name.StartsWith("Midsole", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            float distance = (candidate.position - lastingLeft.position).sqrMagnitude;
            if (distance >= nearestDistance)
                continue;
            authoredMidsoleSource = candidate;
            nearestDistance = distance;
        }
    }

    private void ShowStandGuide()
    {
        Vector3 currentPosition = lastingLeft.position;
        Quaternion currentRotation = lastingLeft.rotation;
        Vector3 currentScale = lastingLeft.localScale;
        lastingLeft.SetPositionAndRotation(authoredStandPosition, authoredStandRotation);
        lastingLeft.localScale = authoredStandScale;
        Bounds bounds = GetRendererBoundsOrDefault(lastingLeft);
        lastingLeft.SetPositionAndRotation(currentPosition, currentRotation);
        lastingLeft.localScale = currentScale;
        standGuide = CreateGuide("Left Lasting Stand Guide", bounds, new Color(0.10f, 1f, 0.28f, 0.32f));
    }

    private void ShowMidsoleGuide()
    {
        if (midsoleGuide != null) Destroy(midsoleGuide);
        midsoleGuide = CreateMeshGuide(
            installedMidsole,
            $"{ActiveSideLabel} Midsole Placement Guide",
            new Color(0.10f, 1f, 0.28f, 0.30f));
    }

    private static GameObject CreateMeshGuide(
        Transform sourceRoot,
        string guideName,
        Color color)
    {
        if (sourceRoot == null)
            return null;

        GameObject guideRoot = new(guideName);
        guideRoot.transform.SetPositionAndRotation(sourceRoot.position, sourceRoot.rotation);
        foreach (Renderer sourceRenderer in sourceRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (PatternGlueZone.IsGlueMarker(sourceRenderer.transform))
                continue;
            Mesh mesh = sourceRenderer switch
            {
                SkinnedMeshRenderer skinned => skinned.sharedMesh,
                _ => sourceRenderer.GetComponent<MeshFilter>()?.sharedMesh
            };
            if (mesh == null)
                continue;

            GameObject meshObject = new(sourceRenderer.name + " Guide Mesh");
            meshObject.transform.SetParent(guideRoot.transform, true);
            meshObject.transform.SetPositionAndRotation(
                sourceRenderer.transform.position,
                sourceRenderer.transform.rotation);
            SetWorldScale(meshObject.transform, sourceRenderer.transform.lossyScale);
            meshObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer guideRenderer = meshObject.AddComponent<MeshRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                            Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            guideRenderer.material = new Material(shader);
            GluingPatternSlot.SetGuideColor(guideRenderer, color);
            Material guideMaterial = guideRenderer.material;
            if (guideMaterial.HasProperty("_Cull")) guideMaterial.SetFloat("_Cull", 0f);
            Material[] materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
            Array.Fill(materials, guideMaterial);
            guideRenderer.sharedMaterials = materials;
            guideRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            guideRenderer.receiveShadows = false;
        }
        WorkshopUnguidedAssist.SetGuide(guideRoot, true);
        return guideRoot;
    }

    private void ApplySelectedLeatherToFinishedShoe(Transform finishedShoe)
    {
        if (finishedShoe == null)
            return;
        Material leather = LeatherMaterialSelection.CurrentMaterial;
        if (leather == null && session?.SelectedShoe != null)
            leather = session.SelectedShoe.LeatherMaterial;
        if (leather == null)
            return;

        Transform outsole = FindFinalOutsole(finishedShoe);
        foreach (Renderer renderer in finishedShoe.GetComponentsInChildren<Renderer>(true))
        {
            if (outsole != null && (renderer.transform == outsole || renderer.transform.IsChildOf(outsole)))
                continue;
            string path = NormalizeObjectName(GetRelativeTransformPath(renderer.transform, finishedShoe));
            if (path.Contains("outsole") || path.Contains("sole") ||
                path.Contains("lace") || path.Contains("eyelet") || path.Contains("metal") ||
                path.Contains("insole"))
                continue;

            bool rendererIsLeatherSurface =
                path.Contains("upper") || path.Contains("leather") ||
                path.Contains("top") || path.Contains("highmid") ||
                path.Contains("lowmid") || path.Contains("quarter") ||
                path.Contains("vamp") || path.Contains("stretch") || NormalizeObjectName(renderer.name) == "plane009";

            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                string materialName = materials[i] != null
                    ? NormalizeObjectName(materials[i].name)
                    : string.Empty;
                if (materialName.Contains("outsole") || materialName.Contains("sole") ||
                    materialName.Contains("insole") || materialName.Contains("rubber") ||
                    materialName.Contains("lace") || materialName.Contains("metal"))
                    continue;
                // Never recolour a generic single-material renderer merely
                // because it has one slot—the outsole commonly has exactly
                // that setup. Require an explicitly leather surface/material.
                if (!rendererIsLeatherSurface && !materialName.Contains("leather"))
                    continue;
                materials[i] = leather;
                changed = true;
            }
            if (changed)
                renderer.sharedMaterials = materials;
        }
    }

    private void RestoreFinalShoeAuthoredMaterials()
    {
        foreach (KeyValuePair<Renderer, Material[]> entry in finalShoeAuthoredMaterials)
            if (entry.Key != null && entry.Value != null)
                entry.Key.sharedMaterials = (Material[])entry.Value.Clone();
    }

    private static GameObject CreateGuide(string guideName, Bounds bounds, Color color)
    {
        GameObject guide = GameObject.CreatePrimitive(PrimitiveType.Cube);
        guide.name = guideName;
        guide.transform.position = bounds.center;
        guide.transform.rotation = Quaternion.identity;
        guide.transform.localScale = new Vector3(
            Mathf.Max(0.04f, bounds.size.x),
            Mathf.Max(0.025f, bounds.size.y),
            Mathf.Max(0.04f, bounds.size.z));
        Collider guideCollider = guide.GetComponent<Collider>();
        if (guideCollider != null)
            Destroy(guideCollider);
        Renderer renderer = guide.GetComponent<Renderer>();
        if (renderer != null)
            GluingPatternSlot.SetGuideColor(renderer, color);
        // The drying timer is feedback, not a placement cue.
        if (!guideName.Contains("Timer") && !guideName.Contains("Progress"))
            WorkshopUnguidedAssist.SetGuide(guide, true);
        return guide;
    }

    private static GameObject CreateFlatSphereGuide(
        string guideName,
        Vector3 position,
        Quaternion rotation,
        Color color)
    {
        GameObject guide = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        guide.name = guideName;
        guide.transform.SetPositionAndRotation(position, rotation);
        guide.transform.localScale = new Vector3(0.048f, 0.007f, 0.048f);
        Collider guideCollider = guide.GetComponent<Collider>();
        if (guideCollider != null)
            Destroy(guideCollider);
        Renderer renderer = guide.GetComponent<Renderer>();
        if (renderer != null)
            GluingPatternSlot.SetGuideColor(renderer, color);
        WorkshopUnguidedAssist.SetGuide(guide, true);
        return guide;
    }

    private XRGrabInteractable ConfigureLeverHandle(Transform heel)
    {
        // The visible heel is never grabbed directly. An invisible proxy uses
        // the project's proven XR Grab path and its displacement drives the
        // constrained heel pose.
        XRGrabInteractable authoredGrab = heel.GetComponent<XRGrabInteractable>();
        if (authoredGrab != null)
            authoredGrab.enabled = false;
        XRSimpleInteractable authoredSimple = heel.GetComponent<XRSimpleInteractable>();
        if (authoredSimple != null)
            authoredSimple.enabled = false;

        if (pullPartLeverHandle == null)
        {
            GameObject handle = new("PullPart Lever Handle");
            pullPartLeverHandle = handle.transform;
        }
        // The left pull model was hidden at removal. Move the proxy out of
        // that hierarchy before enabling it for the new right PullPart.
        pullPartLeverHandle.SetParent(heel.parent, true);

        Bounds heelBounds = GetRendererBoundsOrDefault(heel);
        pullPartLeverHandle.SetPositionAndRotation(heelBounds.center, heel.rotation);
        pullPartLeverHandle.localScale = Vector3.one;
        pullLeverHandleRestPosition = pullPartLeverHandle.position;
        pullLeverHandleRestRotation = pullPartLeverHandle.rotation;
        pullPartLeverHandle.gameObject.SetActive(true);

        XRGrabInteractable leverGrab = ConfigureGrab(pullPartLeverHandle.gameObject);
        BoxCollider handleCollider = pullPartLeverHandle.GetComponent<BoxCollider>();
        if (handleCollider != null)
        {
            handleCollider.center = Vector3.zero;
            Vector3 scale = pullPartLeverHandle.lossyScale;
            handleCollider.size = new Vector3(
                heelBounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                heelBounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                heelBounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
            handleCollider.isTrigger = true;
        }
        leverGrab.matchAttachRotation = false;
        leverGrab.enabled = true;
        return leverGrab;
    }

    private static XRGrabInteractable ConfigureGrab(GameObject target)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body == null)
            body = target.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;
        body.detectCollisions = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        BoxCollider grabCollider = target.GetComponent<BoxCollider>();
        if (grabCollider == null)
            grabCollider = target.AddComponent<BoxCollider>();
        if (TryGetRendererBounds(target.transform, out Bounds worldBounds))
        {
            grabCollider.center = target.transform.InverseTransformPoint(worldBounds.center);
            Vector3 scale = target.transform.lossyScale;
            grabCollider.size = new Vector3(
                worldBounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                worldBounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                worldBounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
        }
        grabCollider.isTrigger = false;
        grabCollider.enabled = true;

        XRGrabInteractable grab = target.GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = target.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        grab.colliders.Add(grabCollider);
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = false;
        grab.snapToColliderVolume = true;
        grab.reinitializeDynamicAttachEverySingleGrab = true;
        grab.attachEaseInTime = 0f;
        grab.enabled = true;
        return grab;
    }

    private static void SetBodyStationary(GameObject target)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body == null)
            return;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.useGravity = false;
        body.isKinematic = true;
    }

    private static void LockNestedLastingPhysics(Transform lastingRoot)
    {
        if (lastingRoot == null)
            return;

        foreach (Rigidbody nestedBody in lastingRoot.GetComponentsInChildren<Rigidbody>(true))
        {
            if (nestedBody.transform == lastingRoot)
                continue;
            if (!nestedBody.isKinematic)
            {
                nestedBody.linearVelocity = Vector3.zero;
                nestedBody.angularVelocity = Vector3.zero;
            }
            nestedBody.useGravity = false;
            nestedBody.isKinematic = true;
            nestedBody.detectCollisions = true;
        }

        foreach (XRGrabInteractable nestedGrab in
                 lastingRoot.GetComponentsInChildren<XRGrabInteractable>(true))
        {
            if (nestedGrab.transform != lastingRoot)
                nestedGrab.enabled = false;
        }
    }

    private static bool IsHeld(Transform target)
    {
        XRGrabInteractable grab = target.GetComponentInParent<XRGrabInteractable>();
        return grab != null && grab.isSelected;
    }

    private bool IsDerbyLasting => string.Equals(
        session?.SelectedShoe?.ShoeId, "derby", StringComparison.OrdinalIgnoreCase);

    private Transform FindTaggedStitchedUpper(WorkshopShoeSide side, bool includeTray)
    {
        string shoeId = session?.SelectedShoe?.ShoeId;
        if (string.IsNullOrEmpty(shoeId)) return null;
        foreach (WorkshopTrayItemIdentity identity in FindObjectsByType<WorkshopTrayItemIdentity>(
                     FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (identity.Stage == WorkshopTrayItemStage.StitchedUpper && identity.ShoeSide == side &&
                string.Equals(identity.ShoeId, shoeId, StringComparison.OrdinalIgnoreCase) &&
                (includeTray || identity.GetComponentInParent<PatternTray>() == null))
                return identity.transform;
        return null;
    }

    private Transform FindStitchedUpper(WorkshopShoeSide side)
    {
        Transform taggedUpper = FindTaggedStitchedUpper(side, includeTray: false);
        if (taggedUpper != null || IsDerbyLasting || side == WorkshopShoeSide.Right)
            return taggedUpper;

        Transform fallback = null;
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            bool isStitchedUpper =
                candidate.name.IndexOf("StitchedUpper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                candidate.name.IndexOf("StitchUpper", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isStitchedUpper)
                continue;
            if (candidate.TryGetComponent(out WorkshopTrayItemIdentity identity) &&
                (identity.ShoeSide == WorkshopShoeSide.Right || candidate.GetComponentInParent<PatternTray>() != null))
                continue;

            // The stitching workflow can leave Oxford_StitchUpper parented to
            // the sewing/gluing work surface. Lasting must accept that completed
            // object even when it is not a scene root.
            if (NormalizeObjectName(candidate.name).Equals(
                    "oxfordstitchupper",
                    StringComparison.Ordinal))
            {
                return candidate;
            }

            fallback ??= candidate;
        }
        if (fallback != null)
            return fallback;

        Transform testing = FindTransformByNormalizedName("FinishedStitchforTesting");
        if (testing != null && testing.gameObject.activeInHierarchy)
            return testing.GetComponentInParent<XRGrabInteractable>()?.transform ?? testing;
        return null;
    }

    private static Transform FindTransformByNormalizedName(string expectedName)
    {
        string expected = NormalizeObjectName(expectedName);
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (NormalizeObjectName(candidate.name).Equals(expected, StringComparison.Ordinal))
                return candidate;
        }
        return null;
    }

    private static string NormalizeObjectName(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        System.Text.StringBuilder builder = new(value.Length);
        foreach (char character in value)
        {
            if (char.IsLetterOrDigit(character))
                builder.Append(char.ToLowerInvariant(character));
        }
        return builder.ToString();
    }

    private static Transform FindRootStartingWith(string prefix)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate.parent == null &&
                candidate.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    private static Transform FindNearestNamedTransform(Vector3 origin, string nameFragment)
    {
        Transform nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate.name.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            float distance = (candidate.position - origin).sqrMagnitude;
            if (distance >= nearestDistance)
                continue;
            nearest = candidate;
            nearestDistance = distance;
        }
        return nearest;
    }

    private static Transform FindDescendant(Transform root, string exactName)
    {
        if (root == null)
            return null;
        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
        {
            if (candidate.name.Equals(exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    private static Transform FindNumberedChild(Transform container, int number)
    {
        if (container == null)
            return null;
        foreach (Transform child in container)
        {
            if (TryReadTrailingNumber(child.name, out int childNumber) &&
                childNumber == number)
                return child;
        }
        return null;
    }

    private static bool TryReadTrailingNumber(string objectName, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(objectName))
            return false;
        int start = objectName.Length;
        while (start > 0 && char.IsDigit(objectName[start - 1]))
            start--;
        return start < objectName.Length &&
               int.TryParse(objectName.Substring(start), out number) &&
               number > 0;
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        if (root == null)
            return false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                PatternGlueZone.IsGlueMarker(renderer.transform))
                continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        return found;
    }

    private static Bounds GetRendererBoundsOrDefault(Transform root)
    {
        return TryGetRendererBounds(root, out Bounds bounds)
            ? bounds
            : new Bounds(root != null ? root.position : Vector3.zero, Vector3.one * 0.12f);
    }

    private static void SetWorldScale(Transform target, Vector3 worldScale)
    {
        Vector3 parentScale = target.parent != null ? target.parent.lossyScale : Vector3.one;
        target.localScale = new Vector3(
            worldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            worldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
            worldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
    }
}
