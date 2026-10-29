using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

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
    private CuttingManager cuttingManager;
    private GluingSequenceManager gluingSequenceManager;
    private SewingWorkflowManager sewingWorkflowManager;
    private LastingWorkflowManager lastingWorkflowManager;
    private LeatherRespawn leather;
    private GameObject assessmentPanel;

    public IReadOnlyList<ShoeDefinition> AvailableShoes => availableShoes;
    public ShoeDefinition SelectedShoe { get; private set; }
    public WorkshopProcess CurrentProcess { get; private set; } =
        WorkshopProcess.ShoeSelection;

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

        leather = FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);
        leather?.SetInteractionEnabled(false);

        TracingAssessmentPanel panel =
            FindFirstObjectByType<TracingAssessmentPanel>(FindObjectsInactive.Include);
        assessmentPanel = panel != null
            ? panel.gameObject
            : TracingAssessmentPanel.CreateDefaultPanel();
        assessmentPanel?.SetActive(false);

        if (availableShoes.Count == 0)
        {
            availableShoes.AddRange(Resources.LoadAll<ShoeDefinition>(
                "ShoeDefinitions"
            ));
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
        eventLogger.Record(
            "SessionStarted",
            $"Loaded {availableShoes.Count} available shoe definition(s).",
            CurrentProcess
        );
        ShoeSelectionPanel.Create(this);
    }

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
        assessmentPanel?.SetActive(true);
        assessmentPanel?.GetComponent<TracingAssessmentPanel>()
            ?.RefreshForShoe(shoe);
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
            TryCompleteCurrentProcess(true, result.Message);
    }

    private bool Evaluate(WorkshopRuleResult result)
    {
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
        PullingLastFirstPass,
        PullingLastSecondPass,
        ApplyingOutsoleGlue,
        WaitingForOutsole,
        LastingComplete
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
    private const float LastPullDistance = 0.11f;
    private const float OutsoleSnapDistance = 0.28f;

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel panel;
    private Stage stage = Stage.Dormant;
    private Transform lastingLeft;
    private Transform lastingRight;
    private Transform plainLast;
    private Transform installedMidsole;
    private Transform authoredMidsoleSource;
    private Transform finishedStretchContainer;
    private Transform midsoleSource;
    private Transform lastingTable;
    private Transform dryingZone;
    private Transform pullRoot;
    private Transform lastingPullOne;
    private Transform lastingPullTwo;
    private Transform outsoleSource;
    private XRGrabInteractable lastingGrab;
    private XRGrabInteractable midsoleGrab;
    private XRGrabInteractable testingUpperGrab;
    private XRGrabInteractable pullGrab;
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
    private Transform nailPlacementTemplate;
    private Transform pokedNailPlacementTemplate;
    private int activeNailTarget;
    private Transform activeNailVisual;
    private WorkshopHammerController hammer;
    private int hammerHits;
    private float nailAccuracyTotal;
    private bool hammerStrikeArmed;
    private float nextHammerHitTime;
    private GameObject nailGuide;
    private GameObject dryingGuide;
    private GameObject dryingBarBackground;
    private GameObject dryingBarFill;
    private Vector3 dryingBarCenter;
    private float dryingStartedAt;
    private float nextDryingPanelUpdate;
    private int activeRemovalNail;
    private bool clawLatched;
    private Vector3 clawLatchPosition;
    private Vector3 pullAuthoredPosition;
    private Quaternion pullAuthoredRotation;
    private Vector3 pullAuthoredScale;
    private Vector3 pullGrabStartedAt;
    private GameObject standGuide;
    private GameObject midsoleGuide;
    private GameObject outsoleGuide;
    private Vector3 authoredStandPosition;
    private Quaternion authoredStandRotation;
    private Vector3 authoredStandScale;
    private float nextUpperSearch;
    private float nextTestingUpperSearch;
    private bool configured;

    public void Configure(WorkshopSessionManager owner)
    {
        if (configured)
            return;

        configured = true;
        session = owner;
        CaptureSceneSetup();
        if (session != null)
        {
            session.ProcessChanged -= OnProcessChanged;
            session.ProcessChanged += OnProcessChanged;
            if (session.CurrentProcess == WorkshopProcess.Lasting)
                BeginLasting();
        }
    }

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
            else if (candidate.parent == null &&
                     candidate.name.Equals("Pull", StringComparison.OrdinalIgnoreCase))
                pullRoot = candidate;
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
        if (outsoleSource != null)
            SetBodyStationary(outsoleSource.gameObject);
        if (lastingRight != null)
            lastingRight.gameObject.SetActive(false);

        plainLast = FindRootStartingWith("SHOELAST_DIRECT");
        lastingTable = FindNearestNamedTransform(
            plainLast != null ? plainLast.position : Vector3.zero,
            "LastingTable");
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
        panel?.ShowHandoff(
            "START LASTING - LEFT SHOE",
            "The left Shoe Last is ready on the Lasting Table.",
            "Bring <b>Oxford_StitchedUpper</b> over the Shoe Last and release Grip to fit it.");
        session?.RecordEvent("LastingStarted", "Left-shoe testing workflow started.");
    }

    private void Update()
    {
        if (stage == Stage.ReadyToStretch)
            UpdateStretching();
        else if (stage == Stage.HammeringNail)
            UpdateHammering();
        else if (stage == Stage.Drying)
            UpdateDrying();
        else if (stage == Stage.RemovingNails)
            UpdateNailRemoval();

        if (testingUpperGrab == null && Time.unscaledTime >= nextTestingUpperSearch)
        {
            nextTestingUpperSearch = Time.unscaledTime + 0.5f;
            TryBindTestingUpper();
        }

        if (stage != Stage.WaitingForUpper || Time.unscaledTime < nextUpperSearch)
            return;

        nextUpperSearch = Time.unscaledTime + 0.12f;
        Transform upper = FindStitchedUpper();
        if (upper == null || IsHeld(upper))
            return;

        if (!TryGetRendererBounds(upper, out Bounds upperBounds) ||
            !TryGetRendererBounds(plainLast, out Bounds lastBounds))
            return;

        Bounds forgivingLastBounds = lastBounds;
        forgivingLastBounds.Expand(UpperFitDistance * 2f);
        if (forgivingLastBounds.Intersects(upperBounds) ||
            Vector3.Distance(upperBounds.center, lastBounds.center) <= UpperFitDistance)
        {
            FitUpper(upper, lastBounds);
        }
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
        lastingLeft.localScale = authoredStandScale;
        lastingLeft.rotation = plainLast.rotation;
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

    private void OnLastingReleased(SelectExitEventArgs args)
    {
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
        lastingGlueZone.Activate();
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
        stage = Stage.ReadyToStretch;
        BeginStretching();
        panel?.ShowHandoff(
            "READY TO STRETCH",
            "The Midsole is installed and the first rugby layer is complete.",
            "Get the Leather Pliers. Stretch UnstretchPoint1 toward its matching Midsole target.");
        session?.RecordEvent("LastingGlueComplete", "Lasting margin glue passed; stretching is unlocked.");
    }

    private void BeginStretching()
    {
        stretchPairs.Clear();
        activeStretchPair = 0;
        latchedStretchPoint = null;

        Transform unstretchedContainer = FindDescendant(lastingLeft, "UnstretchPoints");
        if (unstretchedContainer == null || finishedStretchContainer == null)
        {
            panel?.ShowHandoff(
                "STRETCH SETUP INCOMPLETE",
                "UnstretchPoints or StretchPointsFinished is missing.",
                "Both containers need matching numbered point objects.");
            return;
        }

        foreach (Transform unstretched in unstretchedContainer)
        {
            if (!TryReadTrailingNumber(unstretched.name, out int index))
                continue;
            Transform finished = FindNumberedChild(finishedStretchContainer, index);
            if (finished == null)
                continue;
            unstretched.gameObject.SetActive(true);
            finished.gameObject.SetActive(false);
            stretchPairs.Add(new StretchPair
            {
                Index = index,
                Unstretched = unstretched,
                Finished = finished
            });
        }
        stretchPairs.Sort((a, b) => a.Index.CompareTo(b.Index));

        lastingPlier = FindFirstObjectByType<LastingPlierController>(FindObjectsInactive.Include);
        if (lastingPlier == null)
        {
            panel?.ShowHandoff(
                "LASTING PLIER NOT FOUND",
                "No active LastingPlier controller was found.",
                "Confirm the tool is named LastingPlier and restart Play Mode.");
            return;
        }
        lastingPlier.Closed -= OnPlierClosed;
        lastingPlier.Opened -= OnPlierOpened;
        lastingPlier.Closed += OnPlierClosed;
        lastingPlier.Opened += OnPlierOpened;
        ShowActiveStretchInstruction();
    }

    private void UpdateStretching()
    {
        if (latchedStretchPoint == null || lastingPlier == null ||
            !lastingPlier.IsClosed || lastingPlier.JawPoint == null)
            return;

        Transform point = latchedStretchPoint.Unstretched;
        point.position = lastingPlier.JawPoint.position + jawToPointOffset;

        Bounds movingBounds = GetRendererBoundsOrDefault(point);
        Bounds targetBounds = GetRendererBoundsOrDefault(latchedStretchPoint.Finished);
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.06f);
        if (!forgivingTarget.Intersects(movingBounds) &&
            Vector3.Distance(movingBounds.center, targetBounds.center) > 0.055f)
            return;

        CompleteActiveStretchPoint();
    }

    private void OnPlierClosed(LastingPlierController plier)
    {
        if (stage != Stage.ReadyToStretch || latchedStretchPoint != null ||
            activeStretchPair >= stretchPairs.Count || plier.JawPoint == null)
            return;

        StretchPair current = stretchPairs[activeStretchPair];
        Bounds pointBounds = GetRendererBoundsOrDefault(current.Unstretched);
        float distance = Mathf.Sqrt(pointBounds.SqrDistance(plier.JawPoint.position));
        if (distance > 0.075f)
        {
            plier.SendHapticImpulse(0.18f, 0.05f);
            panel?.ShowHandoff(
                $"STRETCH POINT {current.Index}",
                "The plier closed outside the active leather point.",
                "Open the jaws, place JawPoint over the active point, then hold the Index Trigger.");
            return;
        }

        latchedStretchPoint = current;
        latchedStartPosition = current.Unstretched.position;
        latchedStartRotation = current.Unstretched.rotation;
        jawToPointOffset = current.Unstretched.position - plier.JawPoint.position;
        plier.SendHapticImpulse(0.35f, 0.08f);
        panel?.ShowHandoff(
            $"POINT {current.Index} HELD",
            "The lasting plier is gripping the leather point.",
            "Keep holding the Index Trigger and pull it toward the matching position on the Midsole.");
    }

    private void OnPlierOpened(LastingPlierController plier)
    {
        if (latchedStretchPoint == null)
            return;

        // An unfinished pull resets cleanly so the learner can retry without
        // leaving the leather in an invalid half-stretched state.
        latchedStretchPoint.Unstretched.SetPositionAndRotation(
            latchedStartPosition,
            latchedStartRotation);
        latchedStretchPoint = null;
        ShowActiveStretchInstruction();
    }

    private void CompleteActiveStretchPoint()
    {
        StretchPair completed = latchedStretchPoint;
        latchedStretchPoint = null;
        completed.Unstretched.gameObject.SetActive(false);
        completed.Finished.gameObject.SetActive(true);
        lastingPlier?.SendHapticImpulse(0.72f, 0.13f);
        session?.RecordEvent(
            "LastingPointStretched",
            $"StretchPoint{completed.Index} completed; requires nail: {LastingPointRules.RequiresNail(completed.Index)}.");
        activeStretchPair++;

        if (activeStretchPair >= stretchPairs.Count)
        {
            BeginNailing();
            return;
        }

        bool needsNail = LastingPointRules.RequiresNail(completed.Index);
        StretchPair next = stretchPairs[activeStretchPair];
        panel?.ShowHandoff(
            needsNail ? $"POINT {completed.Index} NEEDS A NAIL" : $"POINT {completed.Index} STRETCHED",
            needsNail
                ? "This prime-numbered point is marked for the nail-and-hammer stage."
                : "The leather point reached its final position.",
            $"For the current plier test, open the jaws and continue with UnstretchPoint{next.Index}.");
    }

    private void BeginNailing()
    {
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
        session?.RecordEvent(
            "LastingNailSecured",
            $"{GetNailTargetLabel()} secured with average accuracy {averageAccuracy * 100f:0}%.");
        SetNailVisualVisible(activeNailVisual, false);
        if (HasPokedNailPose)
            SetNailVisualVisible(pokedNailPoses[activeNailTarget], true);
        activeNailTarget++;
        activeNailVisual = null;
        if (activeNailTarget >= NailTargetCount)
        {
            FinishNailing();
            return;
        }

        stage = Stage.PlacingNail;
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

        lastingLeft.rotation = dryingZone.rotation;
        Bounds rotatedBounds = GetRendererBoundsOrDefault(lastingLeft);
        lastingLeft.position += zoneBounds.center - rotatedBounds.center;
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
        stage = Stage.Drying;
        dryingStartedAt = Time.time;
        nextDryingPanelUpdate = 0f;
        CreateDryingProgressBar();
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
        SetGuideColor(dryingBarFill, new Color(0.1f, 1f, 0.28f, 0.9f));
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
        panel?.ShowHandoff(
            "REMOVE THE HOLDING NAILS",
            $"Assembly locked on the stand. Nails remaining: <b>{pokedNailPoses.Count}</b>",
            "Place the Hammer claw around the first Nail, then pull the claw away from the shoe.");
        session?.RecordEvent("LastingNailRemovalStarted", "Dried assembly returned and locked to the stand.");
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
            BeginLastPullSequence();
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
            hammer.PlayImpactFeedback(0.24f, 0.035f, 0.84f);
            panel?.ShowHandoff(
                $"PULL NAIL {activeRemovalNail + 1}",
                "The Hammer claw is hooked under the Nail head.",
                "Keep holding the Hammer and pull the claw away from the shoe.");
            return;
        }

        if (Vector3.Distance(hammer.ClawPosition, clawLatchPosition) < ClawPullDistance)
            return;

        SetNailVisualVisible(targetNail, false);
        hammer.PlayImpactFeedback(0.5f, 0.07f, 0.72f);
        activeRemovalNail++;
        clawLatched = false;
        int remaining = Mathf.Max(0, pokedNailPoses.Count - activeRemovalNail);
        session?.RecordEvent("LastingNailRemoved", $"Removed holding Nail {activeRemovalNail}; {remaining} remaining.");
        if (remaining == 0)
        {
            BeginLastPullSequence();
            return;
        }
        panel?.ShowHandoff(
            "REMOVE THE HOLDING NAILS",
            $"Nail removed. Remaining: <b>{remaining}</b>",
            "Hook the Hammer claw under the next Nail and pull away from the shoe.");
    }

    private void CapturePullSetup()
    {
        if (pullRoot == null)
            return;

        pullAuthoredPosition = pullRoot.position;
        pullAuthoredRotation = pullRoot.rotation;
        pullAuthoredScale = pullRoot.localScale;
        foreach (Transform child in pullRoot.GetComponentsInChildren<Transform>(true))
        {
            string normalized = NormalizeObjectName(child.name);
            if (normalized.EndsWith("pull1", StringComparison.Ordinal))
                lastingPullOne = child;
            else if (normalized.EndsWith("pull2", StringComparison.Ordinal))
                lastingPullTwo = child;
        }
        pullRoot.gameObject.SetActive(false);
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
        panel?.ShowHandoff(
            "APPLY RUGBY FOR THE OUTSOLE",
            "The finished stretched upper is ready. Blue points mark the sole bonding margin.",
            "Dip the Glue Brush in Rugby and cover the blue points before attaching the Outsole.");
        session?.RecordEvent("LastingOutsoleGlueStarted", "Sole bonding glue guide activated after last removal.");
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
        if (installedMidsole != null)
        {
            outsoleGuide = CreateGuide(
                "Outsole Placement Guide",
                GetRendererBoundsOrDefault(installedMidsole),
                new Color(0.1f, 1f, 0.28f, 0.34f));
        }
        stage = Stage.WaitingForOutsole;
        panel?.ShowHandoff(
            "ATTACH THE OUTSOLE",
            "Rugby coverage is complete.",
            "Grab the Outsole, align it with the green sole guide, then release Grip.");
    }

    private void OnOutsoleReleased(SelectExitEventArgs args)
    {
        if (stage != Stage.WaitingForOutsole || outsoleSource == null || installedMidsole == null)
            return;

        Bounds outsoleBounds = GetRendererBoundsOrDefault(outsoleSource);
        Bounds targetBounds = GetRendererBoundsOrDefault(installedMidsole);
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
        outsoleSource.rotation = installedMidsole.rotation;
        Bounds alignedBounds = GetRendererBoundsOrDefault(outsoleSource);
        outsoleSource.position += targetBounds.center - alignedBounds.center;
        outsoleSource.SetParent(lastingLeft, true);
        SetBodyStationary(outsoleSource.gameObject);
        outsoleGrab.enabled = false;
        if (outsoleGuide != null)
            outsoleGuide.SetActive(false);
        FinishLastingWithShoe();
    }

    private void FinishLastingWithShoe()
    {
        stage = Stage.LastingComplete;
        lastingLeft.name = "Oxford Finished Shoe - Left";
        session?.RecordEvent("LastingCompleted", "Outsole glued; finished left Oxford shoe is ready for finishing and boxing.");
        if (session != null && session.CurrentProcess == WorkshopProcess.Lasting)
            session.TryCompleteCurrentProcess(true, "Outsole glued and the finished left shoe is ready for finishing and boxing.");
        panel?.ShowHandoff(
            "LASTING COMPLETE",
            "The Outsole is glued. The left Oxford shoe is finished.",
            "The shoe is ready for the Finishing and Boxing module.");
    }

    private void LockCompletedNailsToAssembly()
    {
        foreach (Transform unpoked in authoredNailPoses)
            SetNailVisualVisible(unpoked, false);
        foreach (Transform poked in pokedNailPoses)
        {
            SetNailVisualVisible(poked, true);
            foreach (Rigidbody body in poked.GetComponentsInChildren<Rigidbody>(true))
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.useGravity = false;
                body.isKinematic = true;
            }
            foreach (XRGrabInteractable nestedGrab in
                     poked.GetComponentsInChildren<XRGrabInteractable>(true))
                nestedGrab.enabled = false;
        }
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
        dryingBarCenter = dryingZone.position + Vector3.up * 0.32f;
        dryingBarBackground = CreateGuide(
            "Drying Progress Background",
            new Bounds(dryingBarCenter, new Vector3(0.34f, 0.045f, 0.025f)),
            new Color(0.08f, 0.08f, 0.08f, 0.72f));
        dryingBarFill = CreateGuide(
            "Drying Progress Fill",
            new Bounds(dryingBarCenter - Vector3.right * 0.165f, new Vector3(0.01f, 0.032f, 0.03f)),
            new Color(0.1f, 0.75f, 1f, 0.9f));
    }

    private void UpdateDryingProgressBar(float progress)
    {
        if (dryingBarFill == null)
            return;
        float width = Mathf.Max(0.01f, 0.33f * progress);
        dryingBarFill.transform.localScale = new Vector3(width, 0.032f, 0.03f);
        dryingBarFill.transform.position = dryingBarCenter + Vector3.right * (-0.165f + width * 0.5f);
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
        if (activeStretchPair >= stretchPairs.Count)
            return;
        StretchPair current = stretchPairs[activeStretchPair];
        panel?.ShowHandoff(
            $"STRETCH POINT {current.Index}",
            $"Active point: <b>UnstretchPoint{current.Index}</b>",
            "Place JawPoint over it, hold the Index Trigger to close the plier, then pull toward the Midsole.");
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
        Bounds bounds = GetRendererBoundsOrDefault(installedMidsole);
        midsoleGuide = CreateGuide("Left Midsole Placement Guide", bounds, new Color(0.10f, 1f, 0.28f, 0.38f));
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

    private static Transform FindStitchedUpper()
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (candidate.parent == null &&
                candidate.name.IndexOf("StitchedUpper", StringComparison.OrdinalIgnoreCase) >= 0)
                return candidate;
        }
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
            if (renderer == null || PatternGlueZone.IsGlueMarker(renderer.transform))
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
