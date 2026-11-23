using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// First half of Finishing & Boxing: receives the lasted shoe, cleans it,
/// applies and buffs polish, then dispenses and attaches the insole.
/// Lacing and boxing intentionally remain locked for the next implementation pass.
/// </summary>
public sealed class FinishingBoxingWorkflowManager : MonoBehaviour
{
    private const string LeftIndexCreamAnchorName = "hands:b_l_index_ignore";
    private const string RightIndexCreamAnchorName = "hands:b_r_index_ignore";

    private enum Stage
    {
        Dormant,
        ReceiveShoe,
        Cleaning,
        RemovePolishLid,
        ApplyCream,
        BuffPolish,
        DispenseInsole,
        AttachInsole,
        InsoleComplete
    }

    private sealed class SurfaceSection
    {
        public string Name;
        public Transform Root;
        public Renderer[] Renderers;
        public Color[] OriginalColors;
        public float CleanProgress;
        public float PolishProgress;
        public GameObject CreamPatch;
    }

    [Header("Interaction tuning")]
    [SerializeField] private float cleaningDistanceRequired = 0.28f;
    [SerializeField] private float polishingDistanceRequired = 0.24f;
    [SerializeField] private float minimumRubMovement = 0.0015f;
    [SerializeField] private float maximumRubMovement = 0.045f;
    [SerializeField] private float shoePlacementTolerance = 0.30f;
    [SerializeField] private float insolePlacementTolerance = 0.16f;

    [Header("Shoe Brush Sound")]
    [Tooltip("Dry bristles brushing leather. Defaults to Resources/Audio/ShoeBrushBristles.")]
    [SerializeField] private AudioClip shoeBrushSound;
    [SerializeField, Range(0f, 1f)] private float shoeBrushSoundVolume = 0.6f;

    private AudioSource shoeBrushAudio;
    private bool brushSoundRequested;

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel panel;
    private Stage stage;

    private Transform finishingShoe;
    private Transform finishingShoeLeft;
    private Transform finishingShoeRight;
    private Transform installedInsole;
    private Transform laces;
    private Transform shoePlacementTarget;
    private Collider shoePlacementCollider;
    private Transform finishingTable;
    private Vector3 finishingPosition;
    private Quaternion finishingRotation;
    private Vector3 finishingScale;
    private GameObject shoePlacementGuide;

    private Transform shoeBrush;
    private XRGrabInteractable shoeBrushGrab;
    private Transform wipingCloth;
    private Transform wipingArrow;
    private XRGrabInteractable wipingClothGrab;
    private Transform polishRoot;
    private Transform polishSurface;
    private Transform polishLid;
    private XRGrabInteractable polishLidGrab;
    private Vector3 lidClosedPosition;
    private Transform insoleContainer;
    private XRSimpleInteractable insoleDispenser;
    private GameObject insolePlacementHighlight;

    private readonly List<SurfaceSection> sections = new();
    private readonly List<Transform> pokePoints = new();
    private readonly Dictionary<Transform, GameObject> fingerCreamIndicators = new();
    private readonly HashSet<Transform> loadedFingers = new();
    private int activeSectionIndex;
    private Vector3 lastToolPosition;
    private bool hasLastToolPosition;
    private Transform looseInsole;
    private XRGrabInteractable looseInsoleGrab;
    private int lastShownPercent = -1;
    private bool initialized;
    private bool handoffInProgress;

    public void Configure(WorkshopSessionManager owner)
    {
        session = owner;
        if (!isActiveAndEnabled)
            return;

        session.ProcessChanged -= OnProcessChanged;
        session.ProcessChanged += OnProcessChanged;
        InitializeSceneReferences();

#if UNITY_EDITOR
        Transform testMarker = FindTransform("FinishingStartForTesting");
        if (testMarker != null && testMarker.gameObject.activeInHierarchy)
            StartCoroutine(AutoStartAtLastingCompleteForTesting());
#endif

        if (session.CurrentProcess == WorkshopProcess.FinishingAndBoxing)
            BeginFinishing();
    }

    private void OnEnable()
    {
        if (session == null)
            session = WorkshopSessionManager.Instance;
        if (session != null)
        {
            session.ProcessChanged -= OnProcessChanged;
            session.ProcessChanged += OnProcessChanged;
        }
    }

    private void OnDisable()
    {
        StopShoeBrushSound();
        if (session != null)
            session.ProcessChanged -= OnProcessChanged;
        if (insoleDispenser != null)
            insoleDispenser.selectEntered.RemoveListener(OnInsoleContainerSelected);
        if (wipingClothGrab != null)
            wipingClothGrab.selectEntered.RemoveListener(OnWipingClothGrabbed);
        if (shoeBrushGrab != null)
            shoeBrushGrab.selectEntered.RemoveListener(OnShoeBrushGrabbed);
    }

    private void Update()
    {
        brushSoundRequested = false;
        switch (stage)
        {
            case Stage.ReceiveShoe:
                UpdateShoeHandoff();
                break;
            case Stage.Cleaning:
                UpdateCleaning();
                break;
            case Stage.RemovePolishLid:
                UpdatePolishLid();
                break;
            case Stage.ApplyCream:
                UpdateFingerCream();
                break;
            case Stage.BuffPolish:
                UpdatePolishing();
                break;
            case Stage.AttachInsole:
                UpdateInsoleAttachment();
                break;
        }

        if (!brushSoundRequested || stage != Stage.Cleaning)
            StopShoeBrushSound();
    }

    [ContextMenu("Start Finishing From Cleaning (Testing)")]
    public void StartFinishingForTesting()
    {
        BeginFinishing(true);
    }

#if UNITY_EDITOR
    private IEnumerator AutoStartAtLastingCompleteForTesting()
    {
        yield return null;

        session?.ForceFinishingProcessForTesting();
        if (stage == Stage.Dormant)
            BeginFinishing();

        Transform testShoe = FindTransform("OxfordFinalLeft") ?? FindTransform("OxfordFinalELeft") ?? FindTransform("OxfordFinal");
        if (testShoe == null)
        {
            Debug.LogError("FINISHING TEST: No OxfordFinal shoe was found in the scene.", this);
            yield break;
        }

        testShoe.gameObject.SetActive(true);
        Transform testSpawn = FindTransform("FinishingTestShoeSpawn");
        if (testSpawn != null)
        {
            testShoe.position = testSpawn.position;
            testShoe.rotation = testSpawn.rotation;
        }
        ConfigureGrab(testShoe.gameObject, false);

        Transform player = FindTransform("VR PLAYER");
        if (player != null)
        {
            Vector3 playerPosition = testShoe.position + new Vector3(0f, -0.87f, 1.20f);
            player.position = playerPosition;
            Vector3 lookDirection = testShoe.position - player.position;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.001f)
                player.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        }

        Show(
            "FINISHING TEST START",
            "OxfordFinal is ready at the end of the lasting station.",
            "Grab it, bring it to OxfordFinishingShoeLeft Placement, and release Grip to begin cleaning.");
    }
#endif

    private void OnProcessChanged(WorkshopProcess process)
    {
        if (process == WorkshopProcess.FinishingAndBoxing)
            BeginFinishing();
    }

    private void InitializeSceneReferences()
    {
        if (initialized)
            return;

        finishingShoeLeft = FindTransform("OxfordFinishingShoeLeft");
        finishingShoeRight = FindTransform("OxfordFinishingShoeRight");
        finishingShoe = finishingShoeLeft ?? finishingShoeRight;
        // The authored visible shoe brush model was originally named
        // BISECTEDBRUSH; the old ShoeBrush object is only an empty placeholder.
        shoeBrush = FindTransform("BISECTEDBRUSH") ?? FindTransform("ShoeBrush");
        wipingCloth = FindTransform("WipingCloth");
        wipingArrow = FindTransform("wiping arrow");
        if (wipingArrow != null)
        {
            WorkshopArrowUtility.Configure(wipingArrow.gameObject);
            WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
        }
        polishRoot = FindTransform("ShoePolish");
        insoleContainer = FindTransform("InsoleContainer");
        finishingTable = FindTransform("FinishingTable");
        panel = FindFirstObjectByType<CuttingAssessmentPanel>(FindObjectsInactive.Include)
            ?? CuttingAssessmentPanel.Create();

        if (finishingShoe == null)
        {
            Debug.LogError("Finishing workflow: OxfordFinishingShoeLeft was not found.", this);
            return;
        }

        SetupShoePlacementTarget();
        finishingPosition = shoePlacementTarget != null ? shoePlacementTarget.position : finishingShoe.position;
        finishingRotation = shoePlacementTarget != null ? shoePlacementTarget.rotation : finishingShoe.rotation;
        finishingScale = finishingShoe.localScale;
        installedInsole = FindDirectOrNested(finishingShoe, "Insole");
        laces = FindDirectOrNested(finishingShoe, "Laces");
        CreateInsolePlacementHighlight();
        ApplySelectedLeatherToFinishingSections();

        string[] names = { "Top", "Highmid", "LowMid", "Heel" };
        foreach (string sectionName in names)
        {
            Transform root = FindDirectOrNested(finishingShoe, sectionName);
            if (root == null)
            {
                Debug.LogWarning($"Finishing workflow: section '{sectionName}' was not found.", finishingShoe);
                continue;
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Color[] colors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
                colors[i] = GetRendererColor(renderers[i]);

            sections.Add(new SurfaceSection
            {
                Name = sectionName,
                Root = root,
                Renderers = renderers,
                OriginalColors = colors
            });
        }

        if (shoeBrush != null)
        {
            shoeBrushGrab = ConfigureGrab(shoeBrush.gameObject, false);
            shoeBrushGrab.selectEntered.RemoveListener(OnShoeBrushGrabbed);
            shoeBrushGrab.selectEntered.AddListener(OnShoeBrushGrabbed);
        }
        if (wipingCloth != null)
        {
            MakeRenderersDoubleSided(wipingCloth);
            wipingClothGrab = ConfigureGrab(wipingCloth.gameObject, false);
            wipingClothGrab.selectEntered.RemoveListener(OnWipingClothGrabbed);
            wipingClothGrab.selectEntered.AddListener(OnWipingClothGrabbed);
        }

        if (polishRoot != null)
        {
            polishSurface = FindDirectOrNested(polishRoot, "Polish");
            polishLid = FindDirectOrNested(polishRoot, "Lid");
            if (polishLid != null)
            {
                lidClosedPosition = polishLid.position;
                polishLidGrab = ConfigureGrab(polishLid.gameObject, true);
                polishLidGrab.enabled = false;
            }
        }

        foreach (XRPokeInteractor poke in FindObjectsByType<XRPokeInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string indexAnchorName = poke.handedness == InteractorHandedness.Left
                ? LeftIndexCreamAnchorName
                : RightIndexCreamAnchorName;
            Transform point = FindDirectOrNested(poke.transform.root, indexAnchorName) ??
                              FindTransform(indexAnchorName) ??
                              poke.attachTransform ??
                              poke.transform;
            if (!pokePoints.Contains(point))
                pokePoints.Add(point);
        }

        SetupInsoleDispenser();
        ResetVisualState();
        initialized = true;
    }

    private void ApplySelectedLeatherToFinishingSections()
    {
        Material leather = LeatherMaterialSelection.CurrentMaterial;
        if (leather == null && session?.SelectedShoe != null)
            leather = session.SelectedShoe.LeatherMaterial;
        if (leather == null || finishingShoe == null)
            return;

        string[] sectionNames = { "Top", "Highmid", "LowMid", "Heel" };
        foreach (string sectionName in sectionNames)
        {
            Transform section = FindDirectOrNested(finishingShoe, sectionName);
            if (section == null)
                continue;
            foreach (Renderer renderer in section.GetComponentsInChildren<Renderer>(true))
            {
                if (IsProtectedFinishingSurface(renderer.transform))
                    continue;
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    string materialName = materials[i] != null
                        ? materials[i].name.ToLowerInvariant()
                        : string.Empty;
                    if (materialName.Contains("outsole") || materialName.Contains("sole") ||
                        materialName.Contains("insole") || materialName.Contains("rubber") ||
                        materialName.Contains("lace") || materialName.Contains("metal"))
                        continue;
                    materials[i] = leather;
                }
                renderer.sharedMaterials = materials;
            }
        }
    }

    private bool IsProtectedFinishingSurface(Transform target)
    {
        for (Transform current = target;
             current != null && current != finishingShoe;
             current = current.parent)
        {
            string objectName = current.name.ToLowerInvariant();
            if (objectName.Contains("outsole") || objectName.Contains("midsole") ||
                objectName.Contains("insole") || objectName.Contains("sole target") ||
                objectName.Contains("lace") || objectName.Contains("eyelet") ||
                objectName.Contains("metal"))
                return true;
        }
        return false;
    }

    private void RefreshSectionOriginalColors()
    {
        foreach (SurfaceSection section in sections)
            for (int i = 0; i < section.Renderers.Length; i++)
                section.OriginalColors[i] = GetRendererColor(section.Renderers[i]);
    }

    private void ResetVisualState()
    {
        if (installedInsole != null)
            installedInsole.gameObject.SetActive(false);
        if (laces != null)
            laces.gameObject.SetActive(false);
        if (finishingShoeLeft != null)
            finishingShoeLeft.gameObject.SetActive(false);
        if (finishingShoeRight != null)
            finishingShoeRight.gameObject.SetActive(false);
        ClearFingerCream();
    }

    private void BeginFinishing(bool directTest = false)
    {
        InitializeSceneReferences();
        if (!initialized || sections.Count == 0)
            return;

        activeSectionIndex = 0;
        hasLastToolPosition = false;
        lastShownPercent = -1;
        foreach (SurfaceSection section in sections)
        {
            section.CleanProgress = 0f;
            section.PolishProgress = 0f;
            ApplySectionAppearance(section, 0f, false);
            if (section.CreamPatch != null)
                Destroy(section.CreamPatch);
        }

        if (installedInsole != null)
            installedInsole.gameObject.SetActive(false);
        if (laces != null)
            laces.gameObject.SetActive(false);

        if (directTest)
        {
            ActivateFinishingShoe();
            BeginCleaning();
            return;
        }

        stage = Stage.ReceiveShoe;
        handoffInProgress = false;
        finishingShoe.gameObject.SetActive(false);
        CreateShoePlacementGuide();
        Show("FINISHING", "Bring OxfordFinalLeft from the lasting station.", "Place and release it over OxfordFinishingShoeLeft Placement.");
    }

    private void UpdateShoeHandoff()
    {
        if (handoffInProgress)
            return;

        Transform source = FindFinishedLastedShoeInPlacement();
        if (source == null || IsHeld(source))
            return;

        handoffInProgress = true;
        StartCoroutine(CompleteShoeHandoff(source));
    }

    private IEnumerator CompleteShoeHandoff(Transform source)
    {
        source.position = finishingPosition;
        source.rotation = finishingRotation;
        Rigidbody body = source.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
        }

        // Keep the snapped OxfordFinal visible briefly so the placement feels intentional.
        yield return new WaitForSeconds(0.18f);
        source.gameObject.SetActive(false);
        ActivateFinishingShoe();
        if (shoePlacementGuide != null)
            shoePlacementGuide.SetActive(false);
        BeginCleaning();
    }

    private void ActivateFinishingShoe()
    {
        finishingShoe.gameObject.SetActive(true);
        // Reapply at handoff time: initialization can occur before the player
        // has chosen Black, Brown, or Tan leather.
        ApplySelectedLeatherToFinishingSections();
        RefreshSectionOriginalColors();
        finishingShoe.position = finishingPosition;
        finishingShoe.rotation = finishingRotation;
        finishingShoe.localScale = finishingScale;
        if (installedInsole != null)
            installedInsole.gameObject.SetActive(false);
        if (laces != null)
            laces.gameObject.SetActive(false);
    }

    private void BeginCleaning()
    {
        session?.RecordEvent("FinishingShoeReceived", "The shoe is positioned at the finishing station.");
        stage = Stage.Cleaning;
        activeSectionIndex = 0;
        hasLastToolPosition = false;
        HighlightActiveSection();
        GuidedToolCue.Show(shoeBrush);
        ShowCleaningProgress();
    }

    private void UpdateCleaning()
    {
        if (!ValidActiveSection() || shoeBrush == null || shoeBrushGrab == null || !shoeBrushGrab.isSelected)
        {
            hasLastToolPosition = false;
            return;
        }

        SurfaceSection section = sections[activeSectionIndex];
        Bounds sectionBounds = GetRendererBounds(section.Renderers);
        Bounds toolBounds = GetRendererBounds(shoeBrush.GetComponentsInChildren<Renderer>(true));
        sectionBounds.Expand(0.035f);
        if (!sectionBounds.Intersects(toolBounds))
        {
            hasLastToolPosition = false;
            return;
        }

        Vector3 toolPosition = toolBounds.center;
        float movement = hasLastToolPosition ? Vector3.Distance(toolPosition, lastToolPosition) : 0f;
        lastToolPosition = toolPosition;
        hasLastToolPosition = true;
        if (movement < minimumRubMovement || movement > maximumRubMovement)
            return;

        UpdateShoeBrushSound(toolPosition, movement);
        section.CleanProgress = Mathf.Clamp01(section.CleanProgress + movement / cleaningDistanceRequired);
        ApplySectionAppearance(section, section.CleanProgress, false);
        int percent = Mathf.RoundToInt(section.CleanProgress * 100f);
        if (percent / 10 != lastShownPercent / 10)
            ShowCleaningProgress();

        if (section.CleanProgress >= 1f)
            AdvanceCleaningSection();
    }

    private void UpdateShoeBrushSound(Vector3 position, float movement)
    {
        if (shoeBrushSoundVolume <= 0f)
            return;

        if (shoeBrushSound == null)
            shoeBrushSound = Resources.Load<AudioClip>("Audio/ShoeBrushBristles");
        if (shoeBrushSound == null)
            return;

        if (shoeBrushAudio == null)
        {
            GameObject emitter = new("Shoe Brush Sound");
            emitter.transform.SetParent(transform, false);
            shoeBrushAudio = emitter.AddComponent<AudioSource>();
            shoeBrushAudio.playOnAwake = false;
            shoeBrushAudio.loop = true;
            shoeBrushAudio.spatialBlend = 1f;
            shoeBrushAudio.rolloffMode = AudioRolloffMode.Logarithmic;
            shoeBrushAudio.minDistance = 0.4f;
            shoeBrushAudio.maxDistance = 8f;
            shoeBrushAudio.dopplerLevel = 0f;
        }

        brushSoundRequested = true;
        shoeBrushAudio.transform.position = position;
        shoeBrushAudio.clip = shoeBrushSound;
        float speed = movement / Mathf.Max(Time.deltaTime, 0.001f);
        float intensity = Mathf.InverseLerp(0.05f, 0.8f, speed);
        shoeBrushAudio.volume = shoeBrushSoundVolume * Mathf.Lerp(0.3f, 1f, intensity);
        shoeBrushAudio.pitch = Mathf.Lerp(0.88f, 1.12f, intensity);
        if (!shoeBrushAudio.isPlaying)
            shoeBrushAudio.Play();
    }

    private void StopShoeBrushSound()
    {
        if (shoeBrushAudio != null && shoeBrushAudio.isPlaying)
            shoeBrushAudio.Stop();
    }

    private void AdvanceCleaningSection()
    {
        activeSectionIndex++;
        hasLastToolPosition = false;
        lastShownPercent = -1;
        if (activeSectionIndex < sections.Count)
        {
            HighlightActiveSection();
            ShowCleaningProgress();
            return;
        }

        session?.RecordEvent("FinishingCleaningComplete", "Every shoe section has reached its cleaning target.");
        stage = Stage.RemovePolishLid;
        activeSectionIndex = 0;
        if (polishLidGrab != null)
            polishLidGrab.enabled = true;
        Show("CLEANING COMPLETE", "All four shoe sections are clean.", "Grip the ShoePolish lid and lift it away before taking cream.");
    }

    private void UpdatePolishLid()
    {
        if (polishLid == null)
        {
            BeginCreamApplication();
            return;
        }

        if (Vector3.Distance(polishLid.position, lidClosedPosition) < 0.055f)
            return;

        if (polishLidGrab != null)
            polishLidGrab.enabled = true;
        BeginCreamApplication();
    }

    private void BeginCreamApplication()
    {
        session?.RecordEvent("FinishingPolishOpened", "The polish container is ready for cream application.");
        stage = Stage.ApplyCream;
        activeSectionIndex = 0;
        HighlightActiveSection();
        GuidedToolCue.Show(polishRoot);
        ShowCreamInstruction();
    }

    private void UpdateFingerCream()
    {
        if (!ValidActiveSection() || polishSurface == null)
            return;

        Bounds polishBounds = GetRendererBounds(polishSurface.GetComponentsInChildren<Renderer>(true));
        polishBounds.Expand(0.035f);
        Bounds targetBounds = GetRendererBounds(sections[activeSectionIndex].Renderers);
        targetBounds.Expand(0.025f);

        foreach (Transform point in pokePoints)
        {
            if (point == null || !point.gameObject.activeInHierarchy)
                continue;

            if (!loadedFingers.Contains(point) && polishBounds.Contains(point.position))
            {
                LoadFinger(point);
                Show("POLISH CREAM READY", $"Cream is on your finger for <b>{sections[activeSectionIndex].Name}</b>.", "Touch the highlighted shoe section with the cream-covered fingertip.");
                continue;
            }

            if (!loadedFingers.Contains(point) || !targetBounds.Contains(point.position))
                continue;

            DepositCream(point, sections[activeSectionIndex]);
            stage = Stage.BuffPolish;
            if (wipingArrow != null)
                WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
            GuidedToolCue.Show(wipingCloth);
            hasLastToolPosition = false;
            lastShownPercent = -1;
            ShowPolishingProgress();
            break;
        }
    }

    private void UpdatePolishing()
    {
        if (!ValidActiveSection() || wipingCloth == null || wipingClothGrab == null || !wipingClothGrab.isSelected)
        {
            hasLastToolPosition = false;
            return;
        }

        SurfaceSection section = sections[activeSectionIndex];
        Bounds sectionBounds = GetRendererBounds(section.Renderers);
        Bounds clothBounds = GetRendererBounds(wipingCloth.GetComponentsInChildren<Renderer>(true));
        sectionBounds.Expand(0.035f);
        if (!sectionBounds.Intersects(clothBounds))
        {
            hasLastToolPosition = false;
            return;
        }

        Vector3 position = clothBounds.center;
        float movement = hasLastToolPosition ? Vector3.Distance(position, lastToolPosition) : 0f;
        lastToolPosition = position;
        hasLastToolPosition = true;
        if (movement < minimumRubMovement || movement > maximumRubMovement)
            return;

        section.PolishProgress = Mathf.Clamp01(section.PolishProgress + movement / polishingDistanceRequired);
        ApplySectionAppearance(section, section.PolishProgress, true);
        FadeCreamPatch(section, section.PolishProgress);
        int percent = Mathf.RoundToInt(section.PolishProgress * 100f);
        if (percent / 10 != lastShownPercent / 10)
            ShowPolishingProgress();

        if (section.PolishProgress >= 1f)
            AdvancePolishingSection();
    }

    private void AdvancePolishingSection()
    {
        if (wipingArrow != null)
            WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
        GuidedToolCue.Hide();
        SurfaceSection completed = sections[activeSectionIndex];
        if (completed.CreamPatch != null)
            completed.CreamPatch.SetActive(false);

        activeSectionIndex++;
        hasLastToolPosition = false;
        lastShownPercent = -1;
        if (activeSectionIndex < sections.Count)
        {
            stage = Stage.ApplyCream;
            HighlightActiveSection();
            GuidedToolCue.Show(polishRoot);
            ShowCreamInstruction();
            return;
        }

        session?.RecordEvent("FinishingPolishingComplete", "Every shoe section is polished.");
        stage = Stage.DispenseInsole;
        SetInsolePlacementHighlight(true);
        GuidedToolCue.Show(insoleContainer);
        Show("POLISHING COMPLETE", "The shoe is clean and polished.", "Grip/select the InsoleContainer to receive one insole automatically.");
    }

    private void OnWipingClothGrabbed(SelectEnterEventArgs args)
    {
        if (wipingArrow != null)
            WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
        GuidedToolCue.Hide();
    }

    private void OnShoeBrushGrabbed(SelectEnterEventArgs args) =>
        GuidedToolCue.Hide();

    private void SetupInsoleDispenser()
    {
        if (insoleContainer == null)
            return;

        Collider collider = insoleContainer.GetComponent<Collider>();
        if (collider == null)
            collider = AddBoundsCollider(insoleContainer.gameObject);
        insoleDispenser = insoleContainer.GetComponent<XRSimpleInteractable>();
        if (insoleDispenser == null)
            insoleDispenser = insoleContainer.gameObject.AddComponent<XRSimpleInteractable>();
        insoleDispenser.colliders.Clear();
        if (collider != null)
            insoleDispenser.colliders.Add(collider);
        insoleDispenser.selectEntered.RemoveListener(OnInsoleContainerSelected);
        insoleDispenser.selectEntered.AddListener(OnInsoleContainerSelected);
    }

    private void OnInsoleContainerSelected(SelectEnterEventArgs args)
    {
        if (stage != Stage.DispenseInsole && stage != Stage.AttachInsole)
            return;
        if (looseInsole != null)
            return;
        GuidedToolCue.Hide();
        StartCoroutine(DispenseInsoleToHand(args.interactorObject));
    }

    private IEnumerator DispenseInsoleToHand(IXRSelectInteractor interactor)
    {
        if (installedInsole == null || interactor == null)
            yield break;

        XRInteractionManager manager = insoleDispenser.interactionManager;
        manager?.SelectExit(interactor, insoleDispenser);
        yield return null;

        // Clone it under the same scaled shoe parent first, then detach while
        // preserving its world transform. Instantiating it directly at the
        // scene root incorrectly applies its very large authored local scale.
        GameObject clone = Instantiate(installedInsole.gameObject, installedInsole.parent);
        clone.name = "Oxford Insole (Dispensed)";
        clone.SetActive(true);
        looseInsole = clone.transform;
        looseInsole.SetParent(null, true);
        looseInsole.position = interactor.transform.position;
        looseInsole.rotation = interactor.transform.rotation;
        looseInsoleGrab = ConfigureGrab(clone, false);
        stage = Stage.AttachInsole;
        SetInsolePlacementHighlight(true);

        manager ??= FindFirstObjectByType<XRInteractionManager>();
        manager?.SelectEnter(interactor, looseInsoleGrab);
        Show("ATTACH INSOLE", "An insole has been dispensed into your hand.", "Place and release it inside the highlighted shoe opening.");
    }

    private void UpdateInsoleAttachment()
    {
        if (looseInsole == null || installedInsole == null || IsHeld(looseInsole))
            return;

        Bounds looseBounds = GetRendererBounds(looseInsole.GetComponentsInChildren<Renderer>(true));
        Renderer[] targetRenderers = insolePlacementHighlight != null
            ? insolePlacementHighlight.GetComponentsInChildren<Renderer>(true)
            : installedInsole.GetComponentsInChildren<Renderer>(true);
        Bounds targetBounds = GetRendererBounds(targetRenderers);
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.10f);
        if (!forgivingTarget.Intersects(looseBounds) &&
            Vector3.Distance(looseBounds.center, targetBounds.center) > Mathf.Max(insolePlacementTolerance, 0.22f))
            return;

        Destroy(looseInsole.gameObject);
        looseInsole = null;
        looseInsoleGrab = null;
        installedInsole.gameObject.SetActive(true);
        SetInsolePlacementHighlight(false);
        stage = Stage.InsoleComplete;
        session?.RecordEvent("FinishingInsoleAttached", "The insole snapped into its installed position.");
        Show(
            "INSOLE ATTACHED",
            "Cleaning, polishing, and insole attachment are complete. Shoelacing is deferred.",
            "Move the finished shoe to the highlighted side zone. The shoebox will move to the centre after the shoe is placed there.");

        BoxingWorkflowManager boxing = GetComponent<BoxingWorkflowManager>();
        if (boxing == null)
            boxing = gameObject.AddComponent<BoxingWorkflowManager>();
        boxing.Begin(session, finishingShoe, panel);
    }

    private void LoadFinger(Transform point)
    {
        loadedFingers.Add(point);
        if (!fingerCreamIndicators.TryGetValue(point, out GameObject indicator) || indicator == null)
        {
            indicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            indicator.name = "Polish Cream On " + point.name;
            Destroy(indicator.GetComponent<Collider>());
            indicator.transform.SetParent(point, false);
            indicator.transform.localPosition = Vector3.forward * 0.006f;
            SetWorldScale(indicator.transform, Vector3.one * 0.012f);
            Renderer renderer = indicator.GetComponent<Renderer>();
            renderer.material = CreateCreamMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            fingerCreamIndicators[point] = indicator;
        }
        indicator.SetActive(true);
    }

    private void DepositCream(Transform point, SurfaceSection section)
    {
        loadedFingers.Remove(point);
        if (fingerCreamIndicators.TryGetValue(point, out GameObject indicator) && indicator != null)
            indicator.SetActive(false);

        GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        patch.name = section.Name + " Polish Cream";
        Destroy(patch.GetComponent<Collider>());
        patch.transform.SetParent(section.Root, true);
        patch.transform.position = point.position;
        patch.transform.rotation = section.Root.rotation;
        Bounds bounds = GetRendererBounds(section.Renderers);
        Vector3 patchWorldSize = new(
            Mathf.Clamp(bounds.size.x * 0.16f, 0.014f, 0.030f),
            0.0025f,
            Mathf.Clamp(bounds.size.z * 0.22f, 0.018f, 0.040f));
        SetWorldScale(patch.transform, patchWorldSize);
        Renderer patchRenderer = patch.GetComponent<Renderer>();
        patchRenderer.material = CreateCreamMaterial();
        patchRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        patchRenderer.receiveShadows = false;
        section.CreamPatch = patch;
    }

    private void ClearFingerCream()
    {
        loadedFingers.Clear();
        foreach (GameObject indicator in fingerCreamIndicators.Values)
            if (indicator != null)
                indicator.SetActive(false);
    }

    private static Material CreateCreamMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                        Shader.Find("Unlit/Color") ??
                        Shader.Find("Universal Render Pipeline/Lit") ??
                        Shader.Find("Standard");
        Material material = new(shader);
        material.color = new Color(0.96f, 0.95f, 0.88f, 1f);
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", new Color(0.96f, 0.95f, 0.88f, 1f));
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.2f);
        return material;
    }

    private void CreateInsolePlacementHighlight()
    {
        if (installedInsole == null || insolePlacementHighlight != null)
            return;

        insolePlacementHighlight = Instantiate(installedInsole.gameObject, installedInsole.parent);
        insolePlacementHighlight.name = "Insole Placement Highlight";
        foreach (Collider collider in insolePlacementHighlight.GetComponentsInChildren<Collider>(true))
            Destroy(collider);
        foreach (Rigidbody body in insolePlacementHighlight.GetComponentsInChildren<Rigidbody>(true))
            Destroy(body);
        foreach (XRGrabInteractable grab in insolePlacementHighlight.GetComponentsInChildren<XRGrabInteractable>(true))
            Destroy(grab);

        Material highlightMaterial = CreateHighlightMaterial();
        foreach (Renderer renderer in insolePlacementHighlight.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
                renderer.sharedMaterial = highlightMaterial;
            else
            {
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = highlightMaterial;
                renderer.sharedMaterials = materials;
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        insolePlacementHighlight.SetActive(false);
    }

    private static Material CreateHighlightMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                        Shader.Find("Unlit/Color") ??
                        Shader.Find("Standard");
        Material material = new(shader);
        Color color = new(0.10f, 1f, 0.32f, 0.42f);
        material.color = color;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        return material;
    }

    private static void MakeRenderersDoubleSided(Transform root)
    {
        if (root == null)
            return;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.materials;
            foreach (Material material in materials)
            {
                if (material == null)
                    continue;
                if (material.HasProperty("_Cull"))
                    material.SetFloat("_Cull", 0f);
                if (material.HasProperty("_CullMode"))
                    material.SetFloat("_CullMode", 0f);
                if (material.HasProperty("_RenderFace"))
                    material.SetFloat("_RenderFace", 0f);
                material.doubleSidedGI = true;
            }
        }
    }

    private void SetInsolePlacementHighlight(bool visible)
    {
        if (insolePlacementHighlight != null)
            insolePlacementHighlight.SetActive(visible);
    }

    private static void SetWorldScale(Transform target, Vector3 desiredWorldScale)
    {
        if (target.parent == null)
        {
            target.localScale = desiredWorldScale;
            return;
        }

        Vector3 parentScale = target.parent.lossyScale;
        target.localScale = new Vector3(
            desiredWorldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            desiredWorldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
            desiredWorldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
    }

    private static void FadeCreamPatch(SurfaceSection section, float progress)
    {
        if (section.CreamPatch == null)
            return;
        section.CreamPatch.transform.localScale = Vector3.Lerp(section.CreamPatch.transform.localScale, Vector3.zero, progress * 0.12f);
    }

    private void ApplySectionAppearance(SurfaceSection section, float progress, bool polished)
    {
        for (int i = 0; i < section.Renderers.Length; i++)
        {
            Renderer renderer = section.Renderers[i];
            if (renderer == null)
                continue;
            Color original = section.OriginalColors[i];
            // Preserve the selected leather hue; uncleaned leather is only a
            // subtle darker version, never a near-monochrome replacement.
            Color dirty = new(
                original.r * 0.88f,
                original.g * 0.88f,
                original.b * 0.88f,
                original.a);
            Color color = polished ? original : Color.Lerp(dirty, original, progress);
            MaterialPropertyBlock block = new();
            renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            if (polished)
            {
                block.SetFloat("_Smoothness", Mathf.Lerp(0.25f, 0.82f, progress));
                block.SetFloat("_Glossiness", Mathf.Lerp(0.25f, 0.82f, progress));
            }
            renderer.SetPropertyBlock(block);
        }
    }

    private void HighlightActiveSection()
    {
        // Existing materials are preserved; a temporary emissive guide would be shader-dependent.
        // The assistant panel names the exact active authored section instead.
    }

    private void ShowCleaningProgress()
    {
        if (!ValidActiveSection())
            return;
        SurfaceSection section = sections[activeSectionIndex];
        int percent = Mathf.RoundToInt(section.CleanProgress * 100f);
        lastShownPercent = percent;
        Show("CLEANING: " + section.Name.ToUpperInvariant(), $"Section {activeSectionIndex + 1}/{sections.Count} | <b>{percent}%</b>", "Hold the ShoeBrush and buff this section. Progress only increases while the brush is moving on the surface.");
    }

    private void ShowCreamInstruction()
    {
        SurfaceSection section = sections[activeSectionIndex];
        Show("APPLY POLISH: " + section.Name.ToUpperInvariant(), $"Section {activeSectionIndex + 1}/{sections.Count}", "Touch the open polish with an XR index fingertip, then touch this shoe section.");
    }

    private void ShowPolishingProgress()
    {
        SurfaceSection section = sections[activeSectionIndex];
        int percent = Mathf.RoundToInt(section.PolishProgress * 100f);
        lastShownPercent = percent;
        Show("BUFF POLISH: " + section.Name.ToUpperInvariant(), $"Section {activeSectionIndex + 1}/{sections.Count} | <b>{percent}%</b>", "Hold the WipingCloth and rub over the cream until the section becomes polished.");
    }

    private void Show(string title, string status, string instruction)
    {
        panel ??= FindFirstObjectByType<CuttingAssessmentPanel>(FindObjectsInactive.Include)
            ?? CuttingAssessmentPanel.Create();
        panel?.ShowHandoff(title, status, instruction);
    }

    private bool ValidActiveSection() => activeSectionIndex >= 0 && activeSectionIndex < sections.Count;

    private void CreateShoePlacementGuide()
    {
        if (shoePlacementGuide == null)
        {
            shoePlacementGuide = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shoePlacementGuide.name = "Finishing Shoe Placement Guide";
            Destroy(shoePlacementGuide.GetComponent<Collider>());
            Renderer renderer = shoePlacementGuide.GetComponent<Renderer>();
            Material material = new(
                Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find("Universal Render Pipeline/Lit") ??
                Shader.Find("Standard"));
            material.color = new Color(0.08f, 1f, 0.35f, 0.35f);
            renderer.material = material;
        }
        shoePlacementGuide.transform.SetParent(shoePlacementTarget, false);
        shoePlacementGuide.transform.localPosition = Vector3.zero;
        shoePlacementGuide.transform.localRotation = Quaternion.identity;
        Bounds bounds = GetRendererBounds(finishingShoe.GetComponentsInChildren<Renderer>(true));
        shoePlacementGuide.transform.localScale = new Vector3(
            Mathf.Max(0.12f, bounds.size.x * 1.08f),
            0.008f,
            Mathf.Max(0.24f, bounds.size.z * 1.08f));
        shoePlacementGuide.SetActive(true);
    }

    private void SetupShoePlacementTarget()
    {
        shoePlacementTarget = FindTransform("OxfordFinishingShoeLeft Placement");
        if (shoePlacementTarget == null)
        {
            GameObject target = new("OxfordFinishingShoeLeft Placement");
            Transform finishingRoot = FindTransform("Finishing");
            if (finishingRoot != null)
                target.transform.SetParent(finishingRoot, true);
            target.transform.position = finishingShoe.position;
            target.transform.rotation = finishingShoe.rotation;
            shoePlacementTarget = target.transform;
        }

        shoePlacementCollider = shoePlacementTarget.GetComponent<Collider>();
        if (shoePlacementCollider == null)
        {
            BoxCollider box = shoePlacementTarget.gameObject.AddComponent<BoxCollider>();
            Bounds shoeBounds = GetRendererBounds(finishingShoe.GetComponentsInChildren<Renderer>(true));
            box.center = shoePlacementTarget.InverseTransformPoint(shoeBounds.center);
            Vector3 scale = shoePlacementTarget.lossyScale;
            box.size = new Vector3(
                Mathf.Max(0.18f, shoeBounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)) * 1.25f),
                Mathf.Max(0.12f, shoeBounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)) * 1.60f),
                Mathf.Max(0.30f, shoeBounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)) * 1.25f));
            shoePlacementCollider = box;
        }
        shoePlacementCollider.isTrigger = true;
        shoePlacementCollider.enabled = true;
    }

    private static XRGrabInteractable ConfigureGrab(GameObject target, bool keepParent)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body == null)
            body = target.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;
        body.detectCollisions = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        Collider collider = target.GetComponent<Collider>();
        if (collider == null)
            collider = AddBoundsCollider(target);
        if (collider != null)
        {
            collider.enabled = true;
            collider.isTrigger = false;
        }

        XRGrabInteractable grab = target.GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = target.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        if (collider != null)
            grab.colliders.Add(collider);
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = false;
        grab.snapToColliderVolume = true;
        grab.reinitializeDynamicAttachEverySingleGrab = true;
        grab.attachEaseInTime = 0f;
        return grab;
    }

    private static Collider AddBoundsCollider(GameObject target)
    {
        if (!TryGetRendererBounds(target.transform, out Bounds bounds))
            return target.AddComponent<BoxCollider>();
        BoxCollider box = target.AddComponent<BoxCollider>();
        box.center = target.transform.InverseTransformPoint(bounds.center);
        Vector3 scale = target.transform.lossyScale;
        box.size = new Vector3(
            bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            bounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
            bounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
        return box;
    }

    private static bool IsHeld(Transform target)
    {
        XRGrabInteractable grab = target.GetComponentInParent<XRGrabInteractable>();
        return grab != null && grab.isSelected;
    }

    private Transform FindFinishedLastedShoeInPlacement()
    {
        Bounds placementBounds = shoePlacementCollider != null
            ? shoePlacementCollider.bounds
            : new Bounds(finishingPosition, Vector3.one * shoePlacementTolerance * 2f);
        placementBounds.Expand(0.06f);

        Bounds tableBounds = finishingTable != null
            ? GetRendererBounds(finishingTable.GetComponentsInChildren<Renderer>(true))
            : placementBounds;
        Collider tableCollider = finishingTable != null ? finishingTable.GetComponent<Collider>() : null;
        if (tableCollider != null)
            tableBounds = tableCollider.bounds;
        tableBounds.Expand(new Vector3(0.20f, 0.35f, 0.20f));

        Transform closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            string normalized = candidate.name.Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();
            bool isLeftFinal = normalized.Equals("oxfordfinalleft", StringComparison.Ordinal) ||
                               normalized.Equals("oxfordfinaleleft", StringComparison.Ordinal) ||
                               normalized.Equals("oxfordfinal", StringComparison.Ordinal) ||
                               normalized.Contains("oxfordfinishedshoe-left") ||
                               normalized.Contains("finishedoxfordleft");
            if (isLeftFinal)
            {
                XRGrabInteractable rootGrab = candidate.GetComponentInParent<XRGrabInteractable>();
                Transform root = rootGrab != null ? rootGrab.transform : candidate;
                Bounds shoeBounds = GetRendererBounds(root.GetComponentsInChildren<Renderer>(true));
                float distance = Vector3.Distance(shoeBounds.center, finishingPosition);
                bool inside = placementBounds.Intersects(shoeBounds) ||
                              tableBounds.Intersects(shoeBounds) ||
                              distance <= shoePlacementTolerance;
                if (inside && distance < closestDistance)
                {
                    closest = root;
                    closestDistance = distance;
                }
            }
        }
        return closest;
    }

    private static Transform FindTransform(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Transform FindDirectOrNested(Transform root, string exactName)
    {
        if (root == null)
            return null;
        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Vector3 GetBoundsCenter(Transform root)
    {
        return TryGetRendererBounds(root, out Bounds bounds) ? bounds.center : root.position;
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            bounds = new Bounds(root.position, Vector3.one * 0.05f);
            return false;
        }
        bounds = GetRendererBounds(renderers);
        return true;
    }

    private static Bounds GetRendererBounds(Renderer[] renderers)
    {
        if (renderers == null || renderers.Length == 0)
            return new Bounds(Vector3.zero, Vector3.one * 0.02f);
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            if (renderers[i] != null)
                bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static Color GetRendererColor(Renderer renderer)
    {
        if (renderer == null || renderer.sharedMaterial == null)
            return Color.white;
        Material material = renderer.sharedMaterial;
        if (material.HasProperty("_BaseColor"))
            return material.GetColor("_BaseColor");
        if (material.HasProperty("_Color"))
            return material.GetColor("_Color");
        return Color.white;
    }
}
