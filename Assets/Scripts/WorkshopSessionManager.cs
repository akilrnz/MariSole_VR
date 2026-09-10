using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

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
