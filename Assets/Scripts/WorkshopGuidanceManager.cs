using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// The Start Scene selects this mode; replay keeps it without carrying along
// any stage progress. Stages can use it for mode-specific interaction rules.
public static class WorkshopGuidanceMode
{
    public const string PreferenceKey = "SimulationGuidance";
    public static bool IsGuided
    {
        get
        {
#if UNITY_EDITOR
            if (IsUnguidedEditorTest) return false;
#endif
            return !string.Equals(PlayerPrefs.GetString(PreferenceKey, "Guided"),
                "Unguided", StringComparison.OrdinalIgnoreCase);
        }
    }
    public static string Name => IsGuided ? "Guided" : "Unguided";

    public static void Select(bool guided) =>
        PlayerPrefs.SetString(PreferenceKey, guided ? "Guided" : "Unguided");

#if UNITY_EDITOR
    private const string TestMenu = "MariSole/Workshop/Test Unguided from Shoe Selection";
    private const string PendingTestKey = "MariSole.Test.UnguidedOnce.Pending";
    private const string ActiveTestKey = "MariSole.Test.UnguidedOnce.Active";
    internal static bool IsUnguidedEditorTest => Application.isPlaying &&
        UnityEditor.SessionState.GetBool(ActiveTestKey, false);

    internal static void QueueUnguidedEditorTest() => UnityEditor.SessionState.SetBool(PendingTestKey, true);

    [UnityEditor.InitializeOnLoadMethod]
    private static void TrackEditorPlayMode()
    {
        UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
    {
        if (state == UnityEditor.PlayModeStateChange.ExitingEditMode)
        {
            UnityEditor.SessionState.SetBool(ActiveTestKey, UnityEditor.SessionState.GetBool(PendingTestKey, false));
            UnityEditor.SessionState.EraseBool(PendingTestKey);
        }
        else if (state == UnityEditor.PlayModeStateChange.EnteredEditMode)
        {
            UnityEditor.SessionState.EraseBool(ActiveTestKey);
        }
    }

    [UnityEditor.MenuItem(TestMenu, true)]
    private static bool CanTestUnguided() =>
        !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode &&
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Workshop Module";

    [UnityEditor.MenuItem(TestMenu)]
    private static void TestUnguided()
    {
        if (!CanTestUnguided()) return;
        QueueUnguidedEditorTest();
        UnityEditor.EditorApplication.EnterPlaymode();
    }
#endif
}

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

    [Header("Step Navigation Arrows")]
    [SerializeField] private GameObject leatherArrow;
    [SerializeField] private GameObject chalkArrow;
    [SerializeField] private GameObject scissorsArrow;
    [SerializeField] private GameObject gluingArrow;
    [SerializeField, Min(0f)] private float arrowBobDistance = 0.06f;
    [SerializeField, Min(0.2f)] private float arrowBobCycleSeconds = 1.8f;

    [Header("Optional Voice-over Clips")]
    [SerializeField] private AudioClip shoeSelectedVoice;
    [SerializeField] private AudioClip grabLeatherVoice;
    [SerializeField] private AudioClip bringLeatherVoice;
    [SerializeField] private AudioClip leatherPlacedVoice;
    [SerializeField] private AudioClip tracingStartedVoice;
    [SerializeField] private AudioClip cuttingStartedVoice;

    private WorkshopSessionManager session;
    private WorkshopAssistantAnchor assistantAnchor;
    private LeatherRespawn leather;
    private LeatherWorkflow leatherWorkflow;
    private AudioSource voiceSource;
    private XRGrabInteractable chalkGrab;
    private XRGrabInteractable scissorsGrab;
    private XRGrabInteractable brushGrab;
    private XRGrabInteractable rugbyGrab;
    private bool brushCollectedForGluing;
    private bool rugbyCollectedForGluing;
    private bool guidedBondingNeedsTools;
    private PatternManager patternManager;
    private GameObject activeStepArrow;
    private float nextArrowStateRefresh;

    private void Awake()
    {
        voiceSource = GetComponent<AudioSource>();
        voiceSource.playOnAwake = false;
        voiceSource.spatialBlend = 0f;
        assistantAnchor = GetComponent<WorkshopAssistantAnchor>();
        assistantAnchor ??= gameObject.AddComponent<WorkshopAssistantAnchor>();

        session = WorkshopSessionManager.Instance ??
                  FindFirstObjectByType<WorkshopSessionManager>(FindObjectsInactive.Include);
        leatherWorkflow = FindFirstObjectByType<LeatherWorkflow>(FindObjectsInactive.Include);
        leather = leatherWorkflow != null ? leatherWorkflow.leather :
            FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);
        patternManager = FindFirstObjectByType<PatternManager>(FindObjectsInactive.Include);

        ResolveShoeSelectionBoard();
        ResolveNavigationArrows();
        ConfigureNavigationArrows();
        AttachAssistantPanels();
        SetOptionalObject(materialsTableHighlight, false);
        SetOptionalObject(tracingAreaHighlight, false);
        SetOptionalObject(navigationArrow, false);
        ShowOnlyStepArrow(null);
    }

    private void Start()
    {
        session ??= WorkshopSessionManager.Instance ??
                    FindFirstObjectByType<WorkshopSessionManager>(FindObjectsInactive.Include);
        leatherWorkflow ??= FindFirstObjectByType<LeatherWorkflow>(FindObjectsInactive.Include);
        leather ??= leatherWorkflow != null ? leatherWorkflow.leather :
            FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);
        ResolveShoeSelectionBoard();
        ResolveNavigationArrows();
        ConfigureNavigationArrows();
        AttachAssistantPanels();
        Subscribe();
        StartCoroutine(BindToolGrabEvents());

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
        UnbindToolGrabEvents();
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

        if (patternManager != null)
        {
            patternManager.CurrentPatternChanged -= OnCurrentPatternChanged;
            patternManager.CurrentPatternChanged += OnCurrentPatternChanged;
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
        if (patternManager != null)
            patternManager.CurrentPatternChanged -= OnCurrentPatternChanged;
    }

    private void OnShoeSelected(ShoeDefinition shoe)
    {
        if (shoeSelectionBoard != null)
            shoeSelectionBoard.SetActive(false);

        SetOptionalObject(materialsTableHighlight, GuidanceEnabled);
        SetOptionalObject(navigationArrow, GuidanceEnabled);
        ShowOnlyStepArrow(leatherArrow);
        // Keep Black/Brown/Tan visibly distinct. The arrow still points to
        // the table; individual leather hover handles identification glow.
        GuidedToolCue.ShowByNameWithoutGlow("LeatherMaterialTable");
        SetInstruction(
            $"Nice! You selected {shoe.DisplayName}. Proceed to the Leather Material Table, choose Black, Brown, or Tan leather, then grab your choice.");
        PlayVoice(shoeSelectedVoice != null ? shoeSelectedVoice : grabLeatherVoice);
    }

    private void OnLeatherGrabbed()
    {
        GuidedToolCue.ShowByName("LeatherSnapZone", "TracingTable", "Tracing Table");
        ShowOnlyStepArrow(null);
        SetOptionalObject(materialsTableHighlight, false);
        SetOptionalObject(tracingAreaHighlight, GuidanceEnabled);
        SetOptionalObject(navigationArrow, GuidanceEnabled);
        SetInstruction(
            "Hold the Grip button and bring the leather to the highlighted tracing area.");
        PlayVoice(bringLeatherVoice);
    }

    private void OnLeatherPlaced()
    {
        SetOptionalObject(tracingAreaHighlight, false);
        SetOptionalObject(navigationArrow, false);
        ShowOnlyStepArrow(chalkArrow);
        if (chalkGrab != null)
            GuidedToolCue.Show(chalkGrab.transform);
        else
            GuidedToolCue.ShowByName("Chalk");
        SetInstruction("Leather placed. Grab the chalk to start tracing.");
        PlayVoice(leatherPlacedVoice);
    }

    private void OnTracingStarted()
    {
        GuidedToolCue.Hide();
        ShowOnlyStepArrow(null);
        ShowCurrentTracingPart(
            patternManager != null ? patternManager.CurrentPatternIndex : 0,
            patternManager != null ? patternManager.CurrentPatternDisplayName : "Pattern");
        PlayVoice(tracingStartedVoice);
    }

    private void OnCurrentPatternChanged(int index, string displayName) =>
        ShowCurrentTracingPart(index, displayName);

    private void ShowCurrentTracingPart(int index, string displayName)
    {
        if (session == null || session.CurrentProcess != WorkshopProcess.PatternMaking)
            return;

        int total = patternManager != null ? patternManager.TotalPatterns : 0;
        int finished = patternManager != null ? patternManager.CompletedPatternCount : 0;
        WorkshopEditablePanels.TryShowGuide(
            "TRACING",
            $"Current Part: {displayName}",
            total > 0
                ? $"Touch all dots on this outline in any order. {finished}/{total} patterns complete."
                : "Touch all visible dots on the current pattern in any order.");
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        AttachAssistantPanels();

        if (process == WorkshopProcess.Cutting)
        {
            // CuttingManager owns the cue for the live tool it actually accepts.
            ShowOnlyStepArrow(null);
            SetInstruction(
                "Grab the scissors. Move the CutPoint near the yellow outline and press the index trigger.");
            PlayVoice(cuttingStartedVoice);
        }
        else if (process == WorkshopProcess.BondingAndGluing)
        {
            brushCollectedForGluing = false;
            rugbyCollectedForGluing = false;
            guidedBondingNeedsTools = false;
            ShowOnlyStepArrow(WorkshopGuidanceMode.IsGuided ? null : gluingArrow);
            if (!WorkshopGuidanceMode.IsGuided)
                ShowNextGluingToolCue();
        }
        else if (process != WorkshopProcess.PatternMaking)
        {
            ShowOnlyStepArrow(null);
            GuidedToolCue.Hide();
        }
    }

    private IEnumerator BindToolGrabEvents()
    {
        for (int attempt = 0; attempt < 60; attempt++)
        {
            ResolveToolGrabs();
            if (chalkGrab != null && scissorsGrab != null &&
                brushGrab != null && rugbyGrab != null)
                yield break;

            yield return null;
        }

        Debug.LogWarning(
            "Workshop navigation arrows could not bind to every workshop tool. " +
            "Any resolved arrow guidance will continue to work.",
            this);
    }

    private void ResolveToolGrabs()
    {
        if (chalkGrab == null)
        {
            ChalkGrabDetector detector = FindFirstObjectByType<ChalkGrabDetector>(
                FindObjectsInactive.Include);
            if (detector != null)
            {
                chalkGrab = detector.GetComponent<XRGrabInteractable>();
                if (chalkGrab != null)
                    chalkGrab.selectEntered.AddListener(OnChalkGrabbed);
            }
        }

        if (scissorsGrab == null)
        {
            ScissorsPrimaryButton scissors = FindFirstObjectByType<ScissorsPrimaryButton>(
                FindObjectsInactive.Include);
            if (scissors != null)
            {
                scissorsGrab = scissors.GetComponent<XRGrabInteractable>();
                if (scissorsGrab != null)
                    scissorsGrab.selectEntered.AddListener(OnScissorsGrabbed);
            }
        }

        if (brushGrab == null)
        {
            brushGrab = FindToolGrab(IsBrushName);
            if (brushGrab != null)
                brushGrab.selectEntered.AddListener(OnBrushGrabbed);
        }

        if (rugbyGrab == null)
        {
            rugbyGrab = FindToolGrab(IsRugbyName);
            if (rugbyGrab != null)
                rugbyGrab.selectEntered.AddListener(OnRugbyGrabbed);
        }
    }

    private void UnbindToolGrabEvents()
    {
        if (chalkGrab != null)
            chalkGrab.selectEntered.RemoveListener(OnChalkGrabbed);
        if (scissorsGrab != null)
            scissorsGrab.selectEntered.RemoveListener(OnScissorsGrabbed);
        if (brushGrab != null)
            brushGrab.selectEntered.RemoveListener(OnBrushGrabbed);
        if (rugbyGrab != null)
            rugbyGrab.selectEntered.RemoveListener(OnRugbyGrabbed);
    }

    private void OnChalkGrabbed(SelectEnterEventArgs args)
    {
        if (session == null || session.CurrentProcess != WorkshopProcess.PatternMaking) return;
        ShowOnlyStepArrow(null);
        if (chalkGrab != null) GuidedToolCue.HideFor(chalkGrab.transform);
    }

    private void OnScissorsGrabbed(SelectEnterEventArgs args)
    {
        if (scissorsGrab != null)
            GuidedToolCue.HideFor(scissorsGrab.transform);
    }

    private void OnBrushGrabbed(SelectEnterEventArgs args)
    {
        if (session == null ||
            session.CurrentProcess != WorkshopProcess.BondingAndGluing)
            return;

        brushCollectedForGluing = true;
        if (WorkshopGuidanceMode.IsGuided && !guidedBondingNeedsTools)
            return;
        RefreshGluingArrow();
        ShowNextGluingToolCue();
    }

    private void OnRugbyGrabbed(SelectEnterEventArgs args)
    {
        if (session == null ||
            session.CurrentProcess != WorkshopProcess.BondingAndGluing)
            return;

        rugbyCollectedForGluing = true;
        if (WorkshopGuidanceMode.IsGuided && !guidedBondingNeedsTools)
            return;
        RefreshGluingArrow();
        ShowNextGluingToolCue();
    }

    private void RefreshGluingArrow()
    {
        ShowOnlyStepArrow(
            brushCollectedForGluing && rugbyCollectedForGluing
                ? null
                : gluingArrow);
    }

    internal void SetGuidedBondingToolCue(bool needed)
    {
        if (session == null || session.CurrentProcess != WorkshopProcess.BondingAndGluing ||
            !WorkshopGuidanceMode.IsGuided || guidedBondingNeedsTools == needed)
            return;
        guidedBondingNeedsTools = needed;
        if (needed)
        {
            ResolveToolGrabs();
            RefreshGluingArrow();
            ShowNextGluingToolCue();
        }
        else
        {
            ShowOnlyStepArrow(null);
            if (brushGrab != null) GuidedToolCue.HideFor(brushGrab.transform);
            if (rugbyGrab != null) GuidedToolCue.HideFor(rugbyGrab.transform);
        }
    }

    private void ShowNextGluingToolCue()
    {
        if (brushCollectedForGluing && rugbyCollectedForGluing)
        {
            GuidedToolCue.Hide();
            return;
        }
        if (!brushCollectedForGluing && brushGrab != null)
            GuidedToolCue.Show(brushGrab.transform);
        else if (!rugbyCollectedForGluing && rugbyGrab != null)
            GuidedToolCue.Show(rugbyGrab.transform);
    }

    private static XRGrabInteractable FindToolGrab(Func<string, bool> nameMatch)
    {
        foreach (XRGrabInteractable grab in FindObjectsByType<XRGrabInteractable>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (grab == null)
                continue;

            foreach (Transform item in grab.GetComponentsInChildren<Transform>(true))
                if (item != null && nameMatch(item.name))
                    return grab;
        }

        return null;
    }

    private static bool IsBrushName(string objectName) =>
        objectName.IndexOf("paintbrush", StringComparison.OrdinalIgnoreCase) >= 0 ||
        objectName.IndexOf("gluebrush", StringComparison.OrdinalIgnoreCase) >= 0 ||
        objectName.IndexOf("glue brush", StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool IsRugbyName(string objectName) =>
        objectName.IndexOf("rugby", StringComparison.OrdinalIgnoreCase) >= 0 &&
        objectName.IndexOf("liquid", StringComparison.OrdinalIgnoreCase) < 0 &&
        objectName.IndexOf("label", StringComparison.OrdinalIgnoreCase) < 0;

    private void ResolveNavigationArrows()
    {
        leatherArrow ??= FindSceneObject("leather arrow");
        chalkArrow ??= FindSceneObject("chalk arrow");
        scissorsArrow ??= FindSceneObject("scissors arrow");
        gluingArrow ??= FindSceneObject("gluing arrow");
    }

    private void ConfigureNavigationArrows()
    {
        ConfigureNavigationArrow(leatherArrow);
        ConfigureNavigationArrow(chalkArrow);
        ConfigureNavigationArrow(scissorsArrow);
        ConfigureNavigationArrow(gluingArrow);
    }

    private void ConfigureNavigationArrow(GameObject arrow)
    {
        if (arrow == null)
            return;

        WorkshopArrowUtility.Configure(
            arrow,
            arrowBobDistance,
            arrowBobCycleSeconds);
    }

    private void ShowOnlyStepArrow(GameObject arrowToShow)
    {
        activeStepArrow = arrowToShow;
        ApplyStepArrowVisibility();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextArrowStateRefresh)
            return;
        nextArrowStateRefresh = Time.unscaledTime + 0.25f;
        ApplyStepArrowVisibility();
    }

    private void ApplyStepArrowVisibility()
    {
        WorkshopArrowUtility.SetVisible(leatherArrow, GuidanceEnabled && leatherArrow == activeStepArrow);
        WorkshopArrowUtility.SetVisible(chalkArrow, GuidanceEnabled && chalkArrow == activeStepArrow);
        WorkshopArrowUtility.SetVisible(scissorsArrow, GuidanceEnabled && scissorsArrow == activeStepArrow);
        WorkshopArrowUtility.SetVisible(gluingArrow, GuidanceEnabled && gluingArrow == activeStepArrow);
    }

    private static GameObject FindSceneObject(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (candidate != null && candidate.name.Equals(
                    exactName,
                    StringComparison.OrdinalIgnoreCase))
                return candidate.gameObject;
        }

        return null;
    }

    private void AttachAssistantPanels()
    {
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

    private bool GuidanceEnabled => guidedMode && WorkshopGuidanceMode.IsGuided;

    private void SetInstruction(string instruction)
    {
        if (!WorkshopGuidanceMode.IsGuided)
        {
            WorkshopUnguidedAssist.Context(instruction);
            return;
        }
        if (!GuidanceEnabled)
            return;

        WorkshopEditablePanels.TryShowGuide(
            "WORKSHOP GUIDE",
            session?.SelectedShoe?.DisplayName ?? "",
            instruction);
    }

    private void PlayVoice(AudioClip clip)
    {
        if (!GuidanceEnabled || clip == null || voiceSource == null)
            return;

        voiceSource.Stop();
        voiceSource.clip = clip;
        voiceSource.Play();
    }

    public void ReplayCurrentVoice()
    {
        if (GuidanceEnabled && voiceSource != null && voiceSource.clip != null)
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
