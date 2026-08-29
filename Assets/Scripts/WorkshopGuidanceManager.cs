using UnityEngine;

/// <summary>
/// Guided-mode coordinator through Cutting. The dedicated shoe-selection board
/// stays fixed; reusable assistant panels are hosted by WorkshopAssistantAnchor.
/// Voice clips and visual highlights are optional Inspector assignments.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class WorkshopGuidanceManager : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureGuidanceExists()
    {
        if (FindFirstObjectByType<LeatherWorkflow>(FindObjectsInactive.Include) == null)
            return;

        WorkshopAssistantAnchor anchor = WorkshopAssistantAnchor.FindOrCreate();
        if (anchor.GetComponent<WorkshopGuidanceManager>() == null)
            anchor.gameObject.AddComponent<WorkshopGuidanceManager>();
    }

    [Header("Mode")]
    [SerializeField] private bool guidedMode = true;

    [Header("Dedicated Shoe Selection")]
    [SerializeField] private GameObject shoeSelectionBoard;

    [Header("Optional Guidance Visuals")]
    [SerializeField] private GameObject materialsTableHighlight;
    [SerializeField] private GameObject tracingAreaHighlight;
    [SerializeField] private GameObject navigationArrow;

    [Header("Optional Voice-over Clips")]
    [SerializeField] private AudioClip shoeSelectedVoice;
    [SerializeField] private AudioClip grabLeatherVoice;
    [SerializeField] private AudioClip bringLeatherVoice;
    [SerializeField] private AudioClip leatherPlacedVoice;
    [SerializeField] private AudioClip tracingStartedVoice;
    [SerializeField] private AudioClip cuttingStartedVoice;

    private WorkshopSessionManager session;
    private WorkshopAssistantAnchor assistantAnchor;
    private TracingAssessmentPanel tracingPanel;
    private LeatherRespawn leather;
    private LeatherWorkflow leatherWorkflow;
    private AudioSource voiceSource;

    private void Awake()
    {
        voiceSource = GetComponent<AudioSource>();
        voiceSource.playOnAwake = false;
        voiceSource.spatialBlend = 0f;
        assistantAnchor = GetComponent<WorkshopAssistantAnchor>();
        assistantAnchor ??= gameObject.AddComponent<WorkshopAssistantAnchor>();

        session = WorkshopSessionManager.Instance ??
                  FindFirstObjectByType<WorkshopSessionManager>(FindObjectsInactive.Include);
        tracingPanel = FindFirstObjectByType<TracingAssessmentPanel>(FindObjectsInactive.Include);
        leatherWorkflow = FindFirstObjectByType<LeatherWorkflow>(FindObjectsInactive.Include);
        leather = leatherWorkflow != null ? leatherWorkflow.leather :
            FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);

        ResolveShoeSelectionBoard();
        AttachAssistantPanels();
        SetOptionalObject(materialsTableHighlight, false);
        SetOptionalObject(tracingAreaHighlight, false);
        SetOptionalObject(navigationArrow, false);
    }

    private void Start()
    {
        session ??= WorkshopSessionManager.Instance ??
                    FindFirstObjectByType<WorkshopSessionManager>(FindObjectsInactive.Include);
        tracingPanel ??= FindFirstObjectByType<TracingAssessmentPanel>(FindObjectsInactive.Include);
        leatherWorkflow ??= FindFirstObjectByType<LeatherWorkflow>(FindObjectsInactive.Include);
        leather ??= leatherWorkflow != null ? leatherWorkflow.leather :
            FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);
        ResolveShoeSelectionBoard();
        AttachAssistantPanels();
        Subscribe();

        if (session == null || session.CurrentProcess == WorkshopProcess.ShoeSelection)
        {
            if (shoeSelectionBoard != null)
                shoeSelectionBoard.SetActive(true);
            return;
        }

        OnProcessChanged(session.CurrentProcess);
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (session != null)
        {
            session.ShoeSelected -= OnShoeSelected;
            session.ProcessChanged -= OnProcessChanged;
            session.ShoeSelected += OnShoeSelected;
            session.ProcessChanged += OnProcessChanged;
        }

        if (leather != null)
        {
            leather.LeatherGrabbed -= OnLeatherGrabbed;
            leather.LeatherPlaced -= OnLeatherPlaced;
            leather.LeatherGrabbed += OnLeatherGrabbed;
            leather.LeatherPlaced += OnLeatherPlaced;
        }

        if (leatherWorkflow != null)
        {
            leatherWorkflow.TracingStarted -= OnTracingStarted;
            leatherWorkflow.TracingStarted += OnTracingStarted;
        }
    }

    private void Unsubscribe()
    {
        if (session != null)
        {
            session.ShoeSelected -= OnShoeSelected;
            session.ProcessChanged -= OnProcessChanged;
        }

        if (leather != null)
        {
            leather.LeatherGrabbed -= OnLeatherGrabbed;
            leather.LeatherPlaced -= OnLeatherPlaced;
        }

        if (leatherWorkflow != null)
            leatherWorkflow.TracingStarted -= OnTracingStarted;
    }

    private void OnShoeSelected(ShoeDefinition shoe)
    {
        if (shoeSelectionBoard != null)
            shoeSelectionBoard.SetActive(false);

        SetOptionalObject(materialsTableHighlight, guidedMode);
        SetOptionalObject(navigationArrow, guidedMode);
        SetInstruction(
            $"Nice! You selected {shoe.DisplayName}. Proceed to the materials table and grab the leather.");
        PlayVoice(shoeSelectedVoice != null ? shoeSelectedVoice : grabLeatherVoice);
    }

    private void OnLeatherGrabbed()
    {
        SetOptionalObject(materialsTableHighlight, false);
        SetOptionalObject(tracingAreaHighlight, guidedMode);
        SetOptionalObject(navigationArrow, guidedMode);
        SetInstruction(
            "Hold the Grip button and bring the leather to the highlighted tracing area.");
        PlayVoice(bringLeatherVoice);
    }

    private void OnLeatherPlaced()
    {
        SetOptionalObject(tracingAreaHighlight, false);
        SetOptionalObject(navigationArrow, false);
        SetInstruction("Leather placed. Grab the chalk to start tracing.");
        PlayVoice(leatherPlacedVoice);
    }

    private void OnTracingStarted()
    {
        SetInstruction("Follow the active trace points around each shoe pattern.");
        PlayVoice(tracingStartedVoice);
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        AttachAssistantPanels();

        if (process == WorkshopProcess.Cutting)
        {
            SetInstruction(
                "Grab the scissors. Move the CutPoint near the yellow outline and press the index trigger.");
            PlayVoice(cuttingStartedVoice);
        }
    }

    private void AttachAssistantPanels()
    {
        tracingPanel ??= FindFirstObjectByType<TracingAssessmentPanel>(FindObjectsInactive.Include);
        if (tracingPanel != null)
            assistantAnchor.AttachPanel(tracingPanel.transform);

        CuttingAssessmentPanel cuttingPanel =
            FindFirstObjectByType<CuttingAssessmentPanel>(FindObjectsInactive.Include);
        if (cuttingPanel != null)
            assistantAnchor.AttachPanel(cuttingPanel.transform);
    }

    private void ResolveShoeSelectionBoard()
    {
        if (shoeSelectionBoard != null)
            return;

        GameObject exactBoard = GameObject.Find("ShoeSelectionBoard");
        if (exactBoard != null)
        {
            shoeSelectionBoard = exactBoard;
            return;
        }

        ShoeSelectionPanel selectionPanel =
            FindFirstObjectByType<ShoeSelectionPanel>(FindObjectsInactive.Include);
        if (selectionPanel != null)
            shoeSelectionBoard = selectionPanel.gameObject;
    }

    private void SetInstruction(string instruction)
    {
        if (!guidedMode)
            return;

        tracingPanel ??= FindFirstObjectByType<TracingAssessmentPanel>(FindObjectsInactive.Include);
        tracingPanel?.SetGuidancePrompt(instruction);
    }

    private void PlayVoice(AudioClip clip)
    {
        if (!guidedMode || clip == null || voiceSource == null)
            return;

        voiceSource.Stop();
        voiceSource.clip = clip;
        voiceSource.Play();
    }

    public void ReplayCurrentVoice()
    {
        if (guidedMode && voiceSource != null && voiceSource.clip != null)
        {
            voiceSource.Stop();
            voiceSource.Play();
        }
    }

    private static void SetOptionalObject(GameObject target, bool active)
    {
        if (target != null)
            target.SetActive(active);
    }
}
