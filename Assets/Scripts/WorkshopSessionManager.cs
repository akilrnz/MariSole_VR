using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using TMPro;

[RequireComponent(typeof(WorkshopEventLogger))]
public class WorkshopSessionManager : MonoBehaviour
{
    public static WorkshopSessionManager Instance { get; private set; }

    public event Action<ShoeDefinition> ShoeSelected;
    public event Action<WorkshopProcess> ProcessChanged;
    public event Action<WorkshopRuleResult> ValidationEvaluated;

    [SerializeField] private List<ShoeDefinition> availableShoes = new();
    [SerializeField] private PatternManager patternManager;

    private readonly HashSet<WorkshopProcess> completedProcesses = new();
    private WorkshopEventLogger eventLogger;
    private WorkshopAssessmentTracker assessmentTracker;
    private CuttingManager cuttingManager;
    private GluingSequenceManager gluingSequenceManager;
    private SewingWorkflowManager sewingWorkflowManager;
    private LastingWorkflowManager lastingWorkflowManager;
    private FinishingBoxingWorkflowManager finishingBoxingWorkflowManager;
    private LeatherRespawn leather;

    public IReadOnlyList<ShoeDefinition> AvailableShoes => availableShoes;
    public ShoeDefinition SelectedShoe { get; private set; }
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
        eventLogger = GetComponent<WorkshopEventLogger>();
        assessmentTracker = GetComponent<WorkshopAssessmentTracker>();
        if (assessmentTracker == null)
            assessmentTracker = gameObject.AddComponent<WorkshopAssessmentTracker>();
        patternManager ??= FindFirstObjectByType<PatternManager>(
            FindObjectsInactive.Include
        );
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
            $"Loaded {availableShoes.Count} available shoe definition(s).",
            CurrentProcess
        );

#if UNITY_EDITOR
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

        WorkshopBondingTestMode bondingTest =
            FindFirstObjectByType<WorkshopBondingTestMode>(FindObjectsInactive.Include);
        if (bondingTest != null && bondingTest.TryBegin(this))
            return;
#endif

        WorkshopStitchingTestMode stitchingTest =
            FindFirstObjectByType<WorkshopStitchingTestMode>(FindObjectsInactive.Include);
        if (stitchingTest != null && stitchingTest.TryBegin(this))
            return;
        ShoeSelectionPanel.Create(this);
    }

#if UNITY_EDITOR
    internal PatternTray StitchingHandoffTestTray { get; private set; }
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
            float tracingScore = patternManager != null
                ? patternManager.OverallProgress * 100f
                : 100f;
            ReportStageScore(
                WorkshopProcess.PatternMaking,
                tracingScore,
                patternManager != null
                    ? $"Completed {patternManager.CompletedPatternCount}/{patternManager.TotalPatterns} tracing patterns."
                    : "Tracing sequence completed.");
            TryCompleteCurrentProcess(true, result.Message);
        }
    }

    private bool Evaluate(WorkshopRuleResult result)
    {
        LastValidationMessage = result.Message;
        if (!result.IsValid)
            assessmentTracker?.RecordRuleViolation(CurrentProcess, result.Message);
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
public sealed class LastingWorkflowManager : MonoBehaviour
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
        PullAwayAnimation,
        PositioningUpperForOutsole,
        PullingLastFirstPass,
        PullingLastSecondPass,
        ApplyingOutsoleGlue,
        WaitingForOutsole,
        LastingComplete,
        WaitingForRightUpper,
        CarryRightToStand,
        RightStandSnapped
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
    private const float PullAwayDistance = 0.28f;
    private const float PullAwayDuration = 0.85f;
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
    private Transform plainLast;
    private Transform plainLastRight;
    private Vector3 rightStandPosition;
    private Quaternion rightStandRotation;
    private Vector3 rightStandScale;
    private Transform installedMidsole;
    private Transform authoredMidsoleSource;
    private Transform finishedStretchContainer;
    private Transform midsoleSource;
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
    private GameObject dryingGuide;
    private GameObject dryingBarBackground;
    private GameObject dryingBarFill;
    private TMP_Text dryingCountdownText;
    private Vector3 dryingBarCenter;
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
    private Vector3 successfulWholeShoePullDirection;
    private Transform pullPartInteractor;
    private Transform pullPartLeverHandle;
    private Vector3 pullPartGrabStartWorldPosition;
    private Vector3 pullLeverHandleRestPosition;
    private Quaternion pullLeverHandleRestRotation;
    private float pullPartGrabStartProgress;
    private float pullPartProgress;
    private Coroutine pullAwayRoutine;
    private Coroutine heelPullRoutine;
    private bool heelPullAnimating;
    private bool heelGripWasPressed;
    private GameObject standGuide;
    private GameObject midsoleGuide;
    private GameObject outsoleGuide;
    private GameObject pullPartGuide;
    private Vector3 authoredStandPosition;
    private Quaternion authoredStandRotation;
    private Vector3 authoredStandScale;
    private float nextUpperSearch;
    private float nextTestingUpperSearch;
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
        if (lastingGrab != null)
            lastingGrab.selectExited.RemoveListener(OnLastingReleased);
        if (midsoleGrab != null)
            midsoleGrab.selectExited.RemoveListener(OnMidsoleReleased);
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
            else if (NormalizeObjectName(candidate.name).Equals(
                         "nailplacementpokedvisuals",
                         StringComparison.Ordinal))
                pokedNailPlacementTemplate = candidate;
            else if (NormalizeObjectName(candidate.name).Equals("nailplacement", StringComparison.Ordinal))
                nailPlacementTemplate = candidate;
            else if (NormalizeObjectName(candidate.name).Equals(
                         "pullfromlasting",
                         StringComparison.Ordinal))
                pullRoot = candidate;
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
            HideFinishedStretchPoints();
            if (installedMidsole != null)
                installedMidsole.gameObject.SetActive(false);
            lastingLeft.gameObject.SetActive(false);
        }
        CaptureAuthoredNailPoses();
        CapturePullSetup();
        if (finalShoeAsset != null)
        {
            finalShoeAuthoredPosition = finalShoeAsset.position;
            finalShoeAuthoredRotation = finalShoeAsset.rotation;
            finalShoeAuthoredScale = finalShoeAsset.localScale;
            finalShoeAuthoredMaterials.Clear();
            foreach (Renderer renderer in
                     finalShoeAsset.GetComponentsInChildren<Renderer>(true))
                finalShoeAuthoredMaterials[renderer] =
                    (Material[])renderer.sharedMaterials.Clone();
            finalShoeAsset.gameObject.SetActive(false);
        }
        if (outsoleSource != null)
            SetBodyStationary(outsoleSource.gameObject);
        if (lastingRight != null)
        {
            rightStandPosition = lastingRight.position;
            rightStandRotation = lastingRight.rotation;
            rightStandScale = lastingRight.localScale;
            lastingRight.gameObject.SetActive(false);
        }

        // The authored left last now uses the clearer ShoeLastLeft name.
        // Keep the legacy lookup as a fallback for older scene/prefab copies.
        plainLast = FindTransformByNormalizedName("ShoeLastLeft") ??
                    FindRootStartingWith("SHOELAST_DIRECT");
        plainLastRight = FindTransformByNormalizedName("ShoeLastRight");
        if (plainLastRight != null)
            plainLastRight.gameObject.SetActive(false);
        Transform lastingTableRoot = FindNearestNamedTransform(
            plainLast != null ? plainLast.position : Vector3.zero,
            "LastingTable");
        lastingTable = FindDescendant(lastingTableRoot, "Object_4") ?? lastingTableRoot;
        TryBindTestingUpper();
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        if (process == WorkshopProcess.Lasting)
            BeginLasting();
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

        plainLast.gameObject.SetActive(true);
        stage = Stage.WaitingForUpper;
        bool derby = IsDerbyLasting;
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
#if UNITY_EDITOR
        if (UnityEngine.InputSystem.Keyboard.current?.f8Key.wasPressedThisFrame == true)
            StartAtNailRemovalForTesting();
        if (UnityEngine.InputSystem.Keyboard.current?.f9Key.wasPressedThisFrame == true)
            StartAtHeelPullForTesting();
#endif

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
        if (testingUpperGrab == null && Time.unscaledTime >= nextTestingUpperSearch)
        {
            nextTestingUpperSearch = Time.unscaledTime + 0.5f;
            TryBindTestingUpper();
        }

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
        // The saved OxfordLastingLeft pose is the authoritative upright pose.
        // Imported last meshes use inconsistent model axes, so matching their
        // renderer rotations made the fitted assembly tilt sideways.
        return authoredStandRotation;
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
            panel?.ShowHandoff(
                "MOVE TO SHOE LAST STAND",
                "The assembly is outside the stand snap area.",
                "Move it inside the green guide and release Grip again.");
            return;
        }

        lastingLeft.SetPositionAndRotation(authoredStandPosition, authoredStandRotation);
        lastingLeft.localScale = authoredStandScale;
        RestoreLockedNailLocalPoses();
        SetBodyStationary(lastingLeft.gameObject);
        lastingGrab.enabled = false;
        if (standGuide != null)
            standGuide.SetActive(false);
        CreateMidsoleSource();
        stage = Stage.WaitingForMidsole;
        panel?.ShowHandoff(
            "PLACE THE MIDSOLE",
            "The left lasting assembly is locked on the stand.",
            "Pick up the Midsole from the Lasting Table and release it inside the green guide under the upper.");
        session?.RecordEvent("LastingStandSnapped", "Left lasting assembly snapped to its authored stand pose.");
    }

    private void BeginRightDerbyLasting()
    {
        // The left output remains on its authored display spot, but the
        // pair must not advance to finishing during the right-fit test.
        if (lastingRight == null || plainLastRight == null)
        {
            panel?.ShowHandoff("RIGHT LASTING SETUP INCOMPLETE",
                "The left Derby is finished.",
                "Check that ShoeLastRight and OxfordLastingRight are in the Workshop scene.");
            return;
        }

        plainLastRight.gameObject.SetActive(true);
        stage = Stage.WaitingForRightUpper;
        GuidedToolCue.Show(plainLastRight);
        panel?.ShowHandoff("START LASTING - RIGHT SHOE",
            "The left Derby is finished. The right Shoe Last is ready.",
            "Take the right stitched Derby upper from the tray, place it over the highlighted last, and release Grip.");
        session?.RecordEvent("RightLastingStarted", "Unlocked the shared right Shoe Last for Derby.");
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
        lastingRight.SetPositionAndRotation(plainLastBounds.center, rightStandRotation);
        if (TryGetRendererBounds(lastingRight, out Bounds combinedBounds))
            lastingRight.position += plainLastBounds.center - combinedBounds.center;
        GuidedToolCue.Hide();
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
            "The right Derby upper is fitted onto the shared right Shoe Last.",
            "Grab the assembly and release it over the highlighted right stand.");
        session?.RecordEvent("RightLastingUpperFitted", "Right Derby upper fitted to ShoeLastRight.");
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

        lastingRight.SetPositionAndRotation(rightStandPosition, rightStandRotation);
        lastingRight.localScale = rightStandScale;
        SetBodyStationary(lastingRight.gameObject);
        stage = Stage.RightStandSnapped;
        lastingGrab.selectExited.RemoveListener(OnLastingReleased);
        lastingGrab.enabled = false;
        if (standGuide != null)
            standGuide.SetActive(false);
        panel?.ShowHandoff("RIGHT ASSEMBLY ON THE STAND",
            "The right Derby upper is fitted and snapped to the right stand.",
            "Stop here for this test. Right-side midsole and finishing are not enabled yet.");
        session?.RecordEvent("RightLastingStandSnapped", "Right Derby assembly snapped to its authored stand pose.");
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

    private void CreateMidsoleSource()
    {
        if (installedMidsole == null)
        {
            panel?.ShowHandoff(
                "MIDSOLE SETUP INCOMPLETE",
                "OxfordLastingLeft has no child named <b>Midsole</b>.",
                "Add the Midsole reference under OxfordLastingLeft and restart Play Mode.");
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
        if (stage != Stage.WaitingForMidsole || midsoleSource == null || installedMidsole == null)
            return;

        Bounds sourceBounds = GetRendererBoundsOrDefault(midsoleSource);
        Bounds targetBounds = GetRendererBoundsOrDefault(installedMidsole);
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(MidsoleSnapDistance * 2f);
        if (!forgivingTarget.Intersects(sourceBounds) &&
            Vector3.Distance(sourceBounds.center, targetBounds.center) > MidsoleSnapDistance)
        {
            panel?.ShowHandoff(
                "ALIGN THE MIDSOLE",
                "The Midsole is outside its placement guide.",
                "Place it inside the green guide and release Grip again.");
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
                "Confirm that OxfordLastingLeft contains numbered StretchedPoint objects.");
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
        session?.RecordEvent("LastingMidsolePlaced", "Left Midsole installed before stretching.");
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
        AudioSource.PlayClipAtPoint(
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
        WorkshopNailPickup.ReleasedAny -= OnAnyNailReleased;
        WorkshopNailPickup.ReleasedAny += OnAnyNailReleased;

        hammer = FindFirstObjectByType<WorkshopHammerController>(FindObjectsInactive.Include);
        if (hammer == null)
        {
            Transform hammerTransform = FindTransformByNormalizedName("Hammer");
            if (hammerTransform != null)
            {
                XRGrabInteractable grab = hammerTransform.GetComponent<XRGrabInteractable>() ??
                                          ConfigureGrab(hammerTransform.gameObject);
                hammer = hammerTransform.gameObject.AddComponent<WorkshopHammerController>();
                hammer.Configure(grab);
            }
        }

        if (NailTargetCount == 0)
        {
            FinishNailing();
            return;
        }
        stage = Stage.PlacingNail;
        GuidedToolCue.ShowByName("NailBox");
        ShowNailGuide();
        panel?.ShowHandoff(
            "PLACE NAIL 1",
            $"The lasting assembly requires <b>{NailTargetCount}</b> holding Nails.",
            $"Take a Nail from NailBox and release it on the green guide at {GetNailTargetLabel()}.");
        session?.RecordEvent("LastingNailingStarted", $"{NailTargetCount} nail targets created.");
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
            panel?.ShowHandoff(
                $"PLACE NAIL {activeNailTarget + 1}",
                "The Nail was released outside the active green guide.",
                $"Place it at {GetNailTargetLabel()} and release Grip.");
            return;
        }

        nail.ConsumeForWorkflow();
        activeNailVisual = HasAuthoredNailPose
            ? authoredNailPoses[activeNailTarget]
            : null;
        SetNailVisualVisible(activeNailVisual, true);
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
        if (hammer != null)
            GuidedToolCue.Show(hammer.transform);
        HideCurrentNailGuide();
        panel?.ShowHandoff(
            $"HAMMER NAIL {activeNailTarget + 1}",
            $"Nail locked at {GetNailTargetLabel()}. Strikes: <b>0/{HammerHitsPerNail}</b>",
            "Lift the Hammer away, then strike the Nail head directly—not from the side.");
    }

    private void UpdateHammering()
    {
        if (activeNailVisual == null)
            return;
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
        hammer.PlayImpactFeedback(0.68f, 0.09f, Mathf.Lerp(0.78f, 1f, strikeAccuracy));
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

        hammer.SendHapticImpulse(0.85f, 0.14f);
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
        activeNailTarget++;
        activeNailVisual = null;
        if (activeNailTarget >= NailTargetCount)
        {
            FinishNailing();
            return;
        }

        stage = Stage.PlacingNail;
        GuidedToolCue.ShowByName("NailBox");
        ShowNailGuide();
        panel?.ShowHandoff(
            $"PLACE NAIL {activeNailTarget + 1}",
            $"Previous Nail secured at {averageAccuracy * 100f:0}% accuracy. Remaining: <b>{NailTargetCount - activeNailTarget}</b>",
            $"Take another Nail and place it at {GetNailTargetLabel()}.");
    }

    private void FinishNailing()
    {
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
        CreateDryingProgressBar();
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
            dryingTickSource.volume = 0.32f;
        }
        dryingTickSource.transform.position = dryingZone != null ? dryingZone.position : lastingLeft.position;
        dryingTickSource.clip = WorkshopProceduralSfx.ClockTick;
        dryingTickSource.Play();
        panel?.ShowHandoff(
            "DRYING",
            $"Drying time: <b>{DryingDuration:0} seconds</b>",
            "Leave the lasting assembly inside the DryingZone.");
        session?.RecordEvent("LastingDryingStarted", $"{DryingDuration:0}-second drying timer started.");
    }

    private void UpdateDrying()
    {
        float elapsed = Time.time - dryingStartedAt;
        float progress = Mathf.Clamp01(elapsed / DryingDuration);
        UpdateDryingProgressBar(progress);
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
        AudioSource.PlayClipAtPoint(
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
        session?.RecordEvent("LastingDryingComplete", "Drying timer completed.");
    }

    private void BeginNailRemoval()
    {
        activeRemovalNail = 0;
        clawLatched = false;
        stage = Stage.RemovingNails;
        if (hammer != null)
            GuidedToolCue.Show(hammer.transform);
        ShowRemovalNailGuide();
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
        if (pullAwayRoutine != null)
        {
            StopCoroutine(pullAwayRoutine);
            pullAwayRoutine = null;
        }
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
            "LASTING TEST MODE: F9 started directly at the heel lever interaction.",
            pullPart);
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
        if (hammer == null || !hammer.IsHeld)
        {
            clawLatched = false;
            return;
        }

        Transform targetNail = pokedNailPoses[activeRemovalNail];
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
        AudioSource.PlayClipAtPoint(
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
        clawLatched = false;
        session?.RecordEvent(
            "LastingNailRemovalComplete",
            "All holding nails removed; PullPart interaction unlocked.");
        BeginPullPartInteraction();
    }

    private void BeginPullPartInteraction()
    {
        if (pullRoot == null || pullPart == null)
        {
            stage = Stage.AwaitingPullRedesign;
            panel?.ShowHandoff(
                "PULLING SETUP INCOMPLETE",
                "PullFromLasting or its child PullPart could not be found.",
                "Save the new pulling asset in the scene using those exact names, then restart Play Mode.");
            return;
        }

        // PullFromLasting is authored inside OxfordLastingLeft. Keep that parent
        // active so both the pulling asset and ShoeLastMesh remain visible.
        lastingLeft.gameObject.SetActive(true);
        RestorePullRootAuthoredPose();
        ShowOnlyPullingVisualsOnLastingAsset();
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
        heelGripWasPressed = IsEitherControllerGripPressed();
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
        bool gripPressed = IsEitherControllerGripPressed();
        if (gripPressed && !heelGripWasPressed)
            StartHeelPullAnimation();
        heelGripWasPressed = gripPressed;
    }

    private static bool IsEitherControllerGripPressed()
    {
        UnityEngine.XR.InputDevice left =
            UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
        UnityEngine.XR.InputDevice right =
            UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        bool leftPressed = left.isValid &&
                           ((left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool leftGrip) &&
                             leftGrip) ||
                            (left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float leftGripValue) &&
                             leftGripValue >= 0.55f));
        bool rightPressed = right.isValid &&
                            ((right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool rightGrip) &&
                              rightGrip) ||
                             (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float rightGripValue) &&
                              rightGripValue >= 0.55f));
        return leftPressed || rightPressed;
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
        pullGrab = ConfigureGrab(pullRoot.gameObject);
        pullGrab.selectEntered.RemoveListener(OnWholeShoePullGrabbed);
        pullGrab.selectExited.RemoveListener(OnWholeShoePullReleased);
        pullGrab.selectEntered.AddListener(OnWholeShoePullGrabbed);
        pullGrab.selectExited.AddListener(OnWholeShoePullReleased);
        wholeShoePullRestPosition = pullRoot.position;
        wholeShoePullRestRotation = pullRoot.rotation;
        stage = Stage.PullingWholeShoeFromLast;
        panel?.ShowHandoff(
            "PULL THE SHOE FROM THE LAST",
            "The heel end is now loosened and locked in its pulled position.",
            "Grip the whole shoe and pull it away from the Shoe Last, then release Grip to finish the removal.");
        session?.RecordEvent("LastingWholeShoePullStarted", "Whole-shoe pull unlocked after PullPart completion.");
    }

    private void OnWholeShoePullGrabbed(SelectEnterEventArgs args)
    {
        if (stage == Stage.PullingWholeShoeFromLast)
            pullGrabStartedAt = pullRoot.position;
    }

    private void OnWholeShoePullReleased(SelectExitEventArgs args)
    {
        if (stage != Stage.PullingWholeShoeFromLast || pullRoot == null)
            return;

        Vector3 pullDelta = pullRoot.position - pullGrabStartedAt;
        if (pullDelta.magnitude < LastPullDistance)
        {
            pullRoot.SetPositionAndRotation(wholeShoePullRestPosition, wholeShoePullRestRotation);
            panel?.ShowHandoff(
                "PULL THE SHOE FROM THE LAST",
                "The whole-shoe pull was too short.",
                "Grip the shoe again and pull it farther away from the Shoe Last before releasing.");
            return;
        }

        successfulWholeShoePullDirection = pullDelta.normalized;
        pullGrab.enabled = false;
        pullGrab.selectEntered.RemoveListener(OnWholeShoePullGrabbed);
        pullGrab.selectExited.RemoveListener(OnWholeShoePullReleased);
        session?.RecordEvent("LastingWholeShoePullComplete", "Manual whole-shoe pull reached the removal threshold.");
        if (pullAwayRoutine != null)
            StopCoroutine(pullAwayRoutine);
        pullAwayRoutine = StartCoroutine(AnimatePullFromLasting());
    }

    private IEnumerator AnimatePullFromLasting()
    {
        stage = Stage.PullAwayAnimation;
        AudioSource.PlayClipAtPoint(
            WorkshopProceduralSfx.LeatherPull,
            pullRoot.position,
            0.48f);
        panel?.ShowHandoff(
            "REMOVING THE SHOE LAST",
            "The heel is loosened.",
            "The upper is now being pulled smoothly away from the Shoe Last.");

        Vector3 startPosition = pullRoot.position;
        Vector3 worldPullDirection = successfulWholeShoePullDirection;
        if (worldPullDirection.sqrMagnitude < 0.0001f)
            worldPullDirection = Vector3.up;
        Vector3 endPosition = startPosition + worldPullDirection * PullAwayDistance;
        Transform lastVisual = FindDescendant(lastingLeft, "ShoeLastMesh") ??
                               FindDescendant(pullRoot, "ShoeLastMesh") ??
                               FindDescendant(lastingLeft, "SHOELAST_DIRECT");

        float elapsed = 0f;
        while (elapsed < PullAwayDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / PullAwayDuration);
            float eased = normalized * normalized * (3f - 2f * normalized);
            pullRoot.position = Vector3.Lerp(startPosition, endPosition, eased);
            SetRendererFade(lastVisual, 1f - eased);
            yield return null;
        }

        pullRoot.position = endPosition;
        Vector3 removedShoeCenter = GetRendererBoundsOrDefault(pullRoot).center;
        pullRoot.SetParent(null, true);
        if (lastVisual != null)
            lastVisual.gameObject.SetActive(false);
        PrepareRemovedUpperForOutsoleZone(removedShoeCenter);
        pullAwayRoutine = null;
    }

    private static void SetRendererFade(Transform root, float alpha)
    {
        if (root == null)
            return;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material material = renderer.material;
            if (material.HasProperty("_BaseColor"))
            {
                Color color = material.GetColor("_BaseColor");
                color.a = alpha;
                material.SetColor("_BaseColor", color);
            }
            if (material.HasProperty("_Color"))
            {
                Color color = material.color;
                color.a = alpha;
                material.color = color;
            }
        }
    }

    private void PrepareRemovedUpperForOutsoleZone(Vector3 removedShoeCenter)
    {
        if (pullPartGrab != null)
            pullPartGrab.enabled = false;
        foreach (Collider partCollider in pullPart.GetComponentsInChildren<Collider>(true))
            partCollider.enabled = false;
        Rigidbody partBody = pullPart.GetComponent<Rigidbody>();
        if (partBody != null)
        {
            partBody.linearVelocity = Vector3.zero;
            partBody.angularVelocity = Vector3.zero;
            partBody.useGravity = false;
            partBody.isKinematic = true;
            partBody.detectCollisions = false;
        }

        pullRoot.gameObject.SetActive(false);
        ShowFinishedStretchedUpper();
        Transform upperMesh = FindDescendant(lastingLeft, "UnstretchedUpperMesh");
        if (upperMesh != null)
            upperMesh.gameObject.SetActive(true);
        if (installedMidsole != null)
            installedMidsole.gameObject.SetActive(true);
        removedUpperRoot = lastingLeft;
        Bounds removedBounds = GetRendererBoundsOrDefault(removedUpperRoot);
        removedUpperRoot.position += removedShoeCenter - removedBounds.center;
        SetOutsoleGluingZoneVisible(true);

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
        if (stage != Stage.PositioningUpperForOutsole || removedUpperRoot == null)
            return;

        if (outsoleGluingZone == null)
        {
            panel?.ShowHandoff(
                "OUTSOLE GLUING ZONE MISSING",
                "No object named OutsoleGluingZone was found in the saved scene.",
                "Save that zone in the Workshop Module scene, then restart Play Mode.");
            return;
        }

        Bounds upperBounds = GetRendererBoundsOrDefault(removedUpperRoot);
        Bounds zoneBounds = GetColliderOrRendererBounds(outsoleGluingZone);
        Bounds forgivingZone = zoneBounds;
        forgivingZone.Expand(0.35f);
        if (!forgivingZone.Intersects(upperBounds) &&
            Vector3.Distance(upperBounds.center, zoneBounds.center) > 0.5f)
        {
            panel?.ShowHandoff(
                "PLACE THE REMOVED SHOE IN THE ZONE",
                "The shoe is outside OutsoleGluingZone.",
                "Move it into the highlighted zone and release Grip again.");
            return;
        }

        removedUpperRoot.rotation = outsoleGluingZone.rotation * Quaternion.Euler(180f, 0f, 0f);
        Bounds alignedBounds = GetRendererBoundsOrDefault(removedUpperRoot);
        removedUpperRoot.position += zoneBounds.center - alignedBounds.center;
        SetBodyStationary(removedUpperRoot.gameObject);
        pullGrab.enabled = false;
        SetOutsoleGluingZoneVisible(false);
        BeginOutsoleGlueForFinishedUpper();
    }

    private void SetOutsoleGluingZoneVisible(bool visible)
    {
        if (outsoleGluingZone == null)
            return;
        foreach (Renderer zoneRenderer in
                 outsoleGluingZone.GetComponentsInChildren<Renderer>(true))
            zoneRenderer.enabled = visible;
    }

    private static bool IsOnLastingWorkSurface(Bounds workpieceBounds)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (!candidate.name.Equals("Object_4", StringComparison.OrdinalIgnoreCase) ||
                candidate.GetComponent<Collider>() == null || candidate.parent == null ||
                candidate.parent.name.IndexOf("LastingTable", StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            Bounds surfaceBounds = candidate.GetComponent<Collider>().bounds;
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
        LastingGluePointBootstrap.EnsureForRoot(removedUpperRoot);
        Transform zoneTransform = FindDescendant(removedUpperRoot, "SoleBondGlue") ??
                                  FindDescendant(removedUpperRoot, "OutsoleGlue");
        lastingGlueZone = zoneTransform != null
            ? zoneTransform.GetComponent<PatternGlueZone>()
            : null;
        if (lastingGlueZone == null && zoneTransform != null)
            lastingGlueZone = zoneTransform.gameObject.AddComponent<PatternGlueZone>();
        if (lastingGlueZone == null || lastingGlueZone.PointCount == 0)
            lastingGlueZone = CreateFallbackOutsoleGlueZone(removedUpperRoot);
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
                bounds.max.y + 0.004f,
                bounds.center.z + Mathf.Sin(angle) * bounds.extents.z * 0.72f);
            SetWorldScale(marker.transform, Vector3.one * 0.018f);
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
        if (outsoleSource == null)
        {
            panel?.ShowHandoff(
                "OUTSOLE MISSING",
                "No root object named Outsole was found.",
                "Add the Oxford Outsole to the Lasting station and restart Play Mode.");
            return;
        }

        outsoleSource.gameObject.SetActive(true);
        outsoleGrab = ConfigureGrab(outsoleSource.gameObject);
        outsoleGrab.selectExited.RemoveListener(OnOutsoleReleased);
        outsoleGrab.selectExited.AddListener(OnOutsoleReleased);
        GuidedToolCue.Show(outsoleSource);
        Bounds targetBounds = GetFinishedUpperOutsoleTargetBounds();
        outsoleGuide = CreateMeshGuide(
            outsoleSource,
            "Outsole Placement Guide",
            new Color(0.1f, 1f, 0.28f, 0.30f));
        if (outsoleGuide != null && TryGetRendererBounds(outsoleGuide.transform, out Bounds guideBounds))
            outsoleGuide.transform.position += targetBounds.center - guideBounds.center;
        stage = Stage.WaitingForOutsole;
        panel?.ShowHandoff(
            "ATTACH THE OUTSOLE",
            "Rugby coverage is complete.",
            "Grab the Outsole, align it with the green sole guide, then release Grip.");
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
            panel?.ShowHandoff(
                "ALIGN THE OUTSOLE",
                "The Outsole is outside the green sole guide.",
                "Move it over the bottom of the upper and release Grip again.");
            return;
        }

        outsoleGrab.selectExited.RemoveListener(OnOutsoleReleased);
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
            finalShoeAsset.gameObject.SetActive(true);
            RestoreFinalShoeAuthoredMaterials();
            ApplySelectedLeatherToFinishedShoe(finalShoeAsset);
            finalShoeAsset.SetPositionAndRotation(
                finalShoeAuthoredPosition,
                finalShoeAuthoredRotation);
            finalShoeAsset.localScale = finalShoeAuthoredScale;
            pullGrab = ConfigureGrab(finalShoeAsset.gameObject);
        }
        else
        {
            removedUpperRoot.name = "Oxford Finished Shoe - Left";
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
        string shoeName = session?.SelectedShoe?.DisplayName ?? "shoe";
        session?.RecordEvent("LastingCompleted", $"Outsole glued; finished left {shoeName} is ready for finishing and boxing.");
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
            if (IsDerbyLasting)
            {
                BeginRightDerbyLasting();
                return;
            }
            session.TryCompleteCurrentProcess(true, "Outsole glued and the finished left shoe is ready for finishing and boxing.");
        }
        panel?.ShowHandoff(
            "LASTING COMPLETE",
            $"The outsole is glued. The left {shoeName} is finished.",
            "The shoe is ready for the Finishing and Boxing module.");
    }

    private Bounds GetFinishedUpperOutsoleTargetBounds()
    {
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
        pose.Nail.localPosition = pose.LocalPosition;
        pose.Nail.localRotation = pose.LocalRotation;
        pose.Nail.localScale = pose.LocalScale;
    }

    private void SetDryingZoneVisuals(bool visible)
    {
        if (dryingZone == null)
            return;
        foreach (Renderer renderer in dryingZone.GetComponentsInChildren<Renderer>(true))
            renderer.enabled = visible;
    }

    private void ShowNailGuide()
    {
        HideCurrentNailGuide();
        Transform authoredGuide = FindActiveAuthoredNailGuide();
        if (authoredGuide != null)
        {
            nailGuide = authoredGuide.gameObject;
            nailGuide.SetActive(true);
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
        Transform authoredGuide = FindAuthoredNailGuideFor(targetNail);
        if (authoredGuide != null)
        {
            nailGuide = authoredGuide.gameObject;
            nailGuide.SetActive(true);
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
        Transform guide = FindActiveAuthoredNailGuide();
        return guide != null ? guide.position : GetActiveNailReadyPosition();
    }

    private float GetActiveNailGuideSnapDistance()
    {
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
        if (nailPlacementTemplate == null)
            return;

        if (lastingLeft != null && nailPlacementTemplate.parent != lastingLeft)
            nailPlacementTemplate.SetParent(lastingLeft, true);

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
    {
        Bounds local = CalculateLocalRendererBounds(nail);
        Vector3 axis = local.size.x >= local.size.y && local.size.x >= local.size.z
            ? Vector3.right
            : local.size.y >= local.size.z ? Vector3.up : Vector3.forward;
        Vector3 currentWorldAxis = nail.TransformDirection(axis).normalized;
        Vector3 desired = -lastingLeft.up.normalized;
        return Quaternion.FromToRotation(currentWorldAxis, desired) * nail.rotation;
    }

    private void CreateDryingProgressBar()
    {
        HideDryingProgressBar();
        dryingBarCenter = dryingZone.position + Vector3.up * 0.32f;
        dryingBarBackground = CreateGuide(
            "Drying Progress Background",
            new Bounds(dryingBarCenter, new Vector3(0.34f, 0.045f, 0.025f)),
            new Color(0.08f, 0.08f, 0.08f, 0.72f));
        dryingBarFill = CreateGuide(
            "Drying Progress Fill",
            new Bounds(dryingBarCenter - Vector3.right * 0.165f, new Vector3(0.01f, 0.032f, 0.03f)),
            new Color(0.1f, 0.75f, 1f, 0.9f));

        GameObject countdownObject = new("Drying Countdown");
        TextMeshPro countdown = countdownObject.AddComponent<TextMeshPro>();
        dryingCountdownText = countdown;
        countdown.text = $"{Mathf.CeilToInt(DryingDuration)}s";
        countdown.fontSize = 5.5f;
        countdown.fontStyle = FontStyles.Bold;
        countdown.alignment = TextAlignmentOptions.Center;
        countdown.color = new Color(1f, 0.84f, 0.48f, 1f);
        countdown.outlineColor = new Color32(30, 18, 8, 255);
        countdown.outlineWidth = 0.18f;
        countdown.rectTransform.sizeDelta = new Vector2(2.2f, 0.55f);
        countdown.transform.position = dryingBarCenter + Vector3.up * 0.10f;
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
        FaceDryingCountdownTowardUser();
    }

    private void HideDryingProgressBar()
    {
        if (dryingBarBackground != null)
        {
            dryingBarBackground.SetActive(false);
            Destroy(dryingBarBackground);
            dryingBarBackground = null;
        }
        if (dryingBarFill != null)
        {
            dryingBarFill.SetActive(false);
            Destroy(dryingBarFill);
            dryingBarFill = null;
        }
        if (dryingCountdownText != null)
        {
            dryingCountdownText.gameObject.SetActive(false);
            Destroy(dryingCountdownText.gameObject);
            dryingCountdownText = null;
        }
    }

    private void UpdateDryingProgressBar(float progress)
    {
        if (dryingBarFill == null)
            return;
        float width = Mathf.Max(0.01f, 0.33f * progress);
        dryingBarFill.transform.localScale = new Vector3(width, 0.032f, 0.03f);
        dryingBarFill.transform.position = dryingBarCenter + Vector3.right * (-0.165f + width * 0.5f);
        if (dryingCountdownText != null)
        {
            float remaining = Mathf.Max(0f, DryingDuration - (Time.time - dryingStartedAt));
            dryingCountdownText.text = $"{Mathf.CeilToInt(remaining)}s";
            FaceDryingCountdownTowardUser();
        }
    }

    private void FaceDryingCountdownTowardUser()
    {
        if (dryingCountdownText == null || Camera.main == null)
            return;
        Vector3 towardCamera = (Camera.main.transform.position - dryingBarCenter).normalized;
        dryingCountdownText.transform.position =
            dryingBarCenter + Vector3.up * 0.10f + towardCamera * 0.035f;
        Vector3 forward = dryingCountdownText.transform.position - Camera.main.transform.position;
        if (forward.sqrMagnitude > 0.001f)
            dryingCountdownText.transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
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
        midsoleGuide = CreateMeshGuide(
            installedMidsole,
            "Left Midsole Placement Guide",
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
            int materialCount = Mathf.Max(1, sourceRenderer.sharedMaterials.Length);
            Material[] materials = new Material[materialCount];
            for (int i = 0; i < materials.Length; i++)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                                Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                materials[i] = new Material(shader);
            }
            guideRenderer.sharedMaterials = materials;
            GluingPatternSlot.SetGuideColor(guideRenderer, color);
            guideRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            guideRenderer.receiveShadows = false;
        }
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

        foreach (Renderer renderer in finishedShoe.GetComponentsInChildren<Renderer>(true))
        {
            string path = NormalizeObjectName(GetRelativeTransformPath(renderer.transform, finishedShoe));
            if (path.Contains("outsole") || path.Contains("sole") ||
                path.Contains("lace") || path.Contains("eyelet") || path.Contains("metal") ||
                path.Contains("insole"))
                continue;

            bool rendererIsLeatherSurface =
                path.Contains("upper") || path.Contains("leather") ||
                path.Contains("top") || path.Contains("highmid") ||
                path.Contains("lowmid") || path.Contains("quarter") ||
                path.Contains("vamp") || path.Contains("stretch");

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
            pullPartLeverHandle.SetParent(heel.parent, true);
        }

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
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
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
            nestedBody.linearVelocity = Vector3.zero;
            nestedBody.angularVelocity = Vector3.zero;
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

    private Transform FindStitchedUpper(WorkshopShoeSide side)
    {
        if (IsDerbyLasting)
        {
            foreach (WorkshopTrayItemIdentity identity in FindObjectsByType<WorkshopTrayItemIdentity>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (identity.Stage == WorkshopTrayItemStage.StitchedUpper &&
                    identity.ShoeSide == side &&
                    string.Equals(identity.ShoeId, session.SelectedShoe.ShoeId, StringComparison.OrdinalIgnoreCase) &&
                    identity.GetComponentInParent<PatternTray>() == null)
                    return identity.transform;
            }
            return null;
        }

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
