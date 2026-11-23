using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public sealed class GluingSequenceManager : MonoBehaviour
{
    private sealed class UpperBatch
    {
        public WorkshopShoeSide Side;
        public readonly List<CutPatternPiece> Pieces = new();
        public readonly List<string> Names = new();
    }

    private const string EditableGuideRootName =
        "Editable Pattern Placement Guides";

    private readonly List<CutPatternPiece> orderedPieces = new();
    private readonly List<string> orderedNames = new();
    private readonly List<GluingPatternSlot> slots = new();
    private readonly List<UpperBatch> upperBatches = new();
    private readonly List<GameObject> completedGluedUppers = new();

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel assistantPanel;
    private Transform workSurface;
    private Transform assemblySurface;
    private PatternGlueZone activeGlueZone;
    private string activeGluePieceName;
    private int activeIndex;
    private int assemblyStepIndex;
    private bool started;
    private Coroutine pendingStart;
    private Coroutine pendingAssemblyAdvance;
    private GameObject activeAssemblyOutput;
    private CutPatternPiece assemblyPiece;
    private BoxCollider assemblyDropZone;
    private Renderer assemblyGuide;
    private float completedGlueCoverageTotal;
    private int completedGlueZoneCount;
    private int activeUpperBatchIndex;
    private BoxCollider upperSetAsideZone;
    private Renderer upperSetAsideGuide;
    private WorkshopTrayAccessory pendingSetAsideUpper;

    public void Configure(WorkshopSessionManager owner)
    {
        if (session != null)
            session.ProcessChanged -= OnProcessChanged;

        session = owner;
        if (session != null)
            session.ProcessChanged += OnProcessChanged;
    }

    private void Start()
    {
        SetEditableGuidePreviewVisible(false);
        if (session != null &&
            session.CurrentProcess == WorkshopProcess.BondingAndGluing)
        {
            ScheduleBegin();
        }
    }

    private void OnDestroy()
    {
        if (session != null)
            session.ProcessChanged -= OnProcessChanged;
        UnsubscribeActiveGlueZone();
        ClearAssemblyTarget();
        ClearUpperSetAsideZone();
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        if (process == WorkshopProcess.BondingAndGluing)
            ScheduleBegin();
    }

    private void ScheduleBegin()
    {
        if (started || pendingStart != null)
            return;
        pendingStart = StartCoroutine(BeginAfterCurrentWorkflow());
    }

    private IEnumerator BeginAfterCurrentWorkflow()
    {
        // CuttingManager hides its handoff message immediately after changing
        // process. Wait one frame so this process owns the assistant panel.
        yield return null;
        pendingStart = null;
        BeginSequence();
    }

    private void BeginSequence()
    {
        if (started || session == null || session.SelectedShoe == null)
            return;

        PatternTray tray = FindFirstObjectByType<PatternTray>(
            FindObjectsInactive.Include);
        if (tray == null || !tray.AllCollected)
        {
            Debug.LogError(
                "Gluing placement cannot start without a complete PatternTray.",
                this);
            return;
        }

        if (!BuildOrderedPieceList(tray, session.SelectedShoe))
            return;

        workSurface = FindOrCreateWorkSurface(tray.transform);
        BuildSlots();
        assistantPanel = CuttingAssessmentPanel.Create();
        activeIndex = 0;
        completedGlueCoverageTotal = 0f;
        completedGlueZoneCount = 0;
        started = true;
        ActivateCurrentStep();
        session.RecordEvent(
            "GluingPlacementStarted",
            $"Started ordered placement for {orderedPieces.Count} pattern piece(s).");
    }

    private bool BuildOrderedPieceList(PatternTray tray, ShoeDefinition shoe)
    {
        orderedPieces.Clear();
        orderedNames.Clear();
        upperBatches.Clear();
        completedGluedUppers.Clear();
        activeUpperBatchIndex = 0;

        CutPatternPiece[] trayPieces =
            tray.GetComponentsInChildren<CutPatternPiece>(true);
        foreach (WorkshopShoeSide side in new[]
                 { WorkshopShoeSide.Left, WorkshopShoeSide.Right })
        {
            List<CutPatternPiece> sidePieces = new();
            foreach (CutPatternPiece piece in trayPieces)
            {
                if (piece == null)
                    continue;
                WorkshopTrayItemIdentity identity =
                    piece.GetComponent<WorkshopTrayItemIdentity>();
                WorkshopShoeSide pieceSide = identity != null
                    ? identity.ShoeSide
                    : InferSideFromName(piece.name);
                if (pieceSide == side)
                    sidePieces.Add(piece);
            }

            if (sidePieces.Count == 0)
                continue;

            UpperBatch batch = new() { Side = side };
            HashSet<CutPatternPiece> used = new();
            foreach (ShoePatternDefinition pattern in shoe.Patterns)
            {
                if (pattern == null)
                    continue;
                string stableId = $"{shoe.ShoeId}_{pattern.PatternId}";
                CutPatternPiece match = sidePieces.Find(piece =>
                    !used.Contains(piece) &&
                    string.Equals(
                        piece.PatternId,
                        stableId,
                        StringComparison.OrdinalIgnoreCase));
                if (match == null)
                {
                    Debug.LogWarning(
                        $"The {side} tray set has no exact match for '{stableId}'. " +
                        "The available cut pieces will remain usable.",
                        this);
                    continue;
                }

                used.Add(match);
                batch.Pieces.Add(match);
                batch.Names.Add(pattern.DisplayName);
            }
            foreach (CutPatternPiece remaining in sidePieces)
            {
                if (remaining == null || used.Contains(remaining))
                    continue;
                used.Add(remaining);
                batch.Pieces.Add(remaining);
                batch.Names.Add(remaining.name);
            }

            if (batch.Pieces.Count > 0)
                upperBatches.Add(batch);
        }

        if (upperBatches.Count == 0)
            return false;

        // The tray can contain both left and right sets. Keep every piece
        // locked first, then ActivateCurrentStep enables only the exact piece
        // required by the current upper. Otherwise a matching piece from the
        // second shoe can be grabbed and visually appear correct but fail the
        // reference-based sequence validation.
        foreach (CutPatternPiece piece in trayPieces)
            piece?.SetGluingSelectionEnabled(false);

        LoadUpperBatch(0);
        return orderedPieces.Count > 0;
    }

    private void LoadUpperBatch(int index)
    {
        orderedPieces.Clear();
        orderedNames.Clear();
        if (index < 0 || index >= upperBatches.Count)
            return;
        orderedPieces.AddRange(upperBatches[index].Pieces);
        orderedNames.AddRange(upperBatches[index].Names);
    }

    private static WorkshopShoeSide InferSideFromName(string objectName)
    {
        return !string.IsNullOrWhiteSpace(objectName) &&
               (objectName.Contains("(1)", StringComparison.OrdinalIgnoreCase) ||
                objectName.Contains("right", StringComparison.OrdinalIgnoreCase))
            ? WorkshopShoeSide.Right
            : WorkshopShoeSide.Left;
    }

    private Transform FindOrCreateWorkSurface(Transform tray)
    {
        GameObject existing = GameObject.Find("Gluing Work Surface");
        if (existing != null)
            return existing.transform;

        GameObject surfaceObject = new("Gluing Work Surface");
        Transform surface = surfaceObject.transform;
        GluingTableTrayZone zone =
            GameObject.Find("GluingTableTrayZone")?
                .GetComponent<GluingTableTrayZone>();
        Transform reference = zone != null ? zone.transform : tray;
        surface.SetPositionAndRotation(
            reference.position + reference.right * 0.75f,
            Quaternion.LookRotation(reference.forward, reference.up));
        return surface;
    }

    private void BuildSlots()
    {
        slots.Clear();
        Transform editableGuides = ResolveSelectedShoeGuideRoot();
        if (editableGuides != null)
            editableGuides.gameObject.SetActive(false);

        Transform oldRoot = workSurface.Find("Runtime Pattern Placement Slots");
        if (oldRoot != null)
            Destroy(oldRoot.gameObject);

        Transform root = new GameObject("Runtime Pattern Placement Slots").transform;
        root.SetParent(workSurface, false);

        const int columns = 2;
        const float spacingX = 0.39f;
        const float spacingZ = 0.29f;
        int rows = Mathf.CeilToInt(orderedPieces.Count / (float)columns);

        for (int i = 0; i < orderedPieces.Count; i++)
        {
            int column = i % columns;
            int row = i / columns;
            float x = (column - 0.5f) * spacingX;
            float z = ((rows - 1) * 0.5f - row) * spacingZ;
            Vector3 slotPosition = new(x, 0f, z);
            if (editableGuides != null && i < editableGuides.childCount)
                slotPosition = editableGuides.GetChild(i).localPosition;

            GameObject slotObject = new($"{i + 1:00} - {orderedNames[i]} Slot");
            slotObject.transform.SetParent(root, false);
            slotObject.transform.localPosition = slotPosition;

            BoxCollider trigger = slotObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            // A forgiving volume above the work surface lets the player
            // release a thin, kinematic leather piece naturally instead of
            // having to push it through an almost-flat trigger.
            trigger.center = new Vector3(0f, 0.18f, 0f);
            trigger.size = new Vector3(0.56f, 0.38f, 0.46f);

            Renderer guide = CreateGuide(slotObject.transform);
            GluingPatternSlot slot = slotObject.AddComponent<GluingPatternSlot>();
            slot.Configure(this, orderedPieces[i].PatternId, orderedNames[i], guide);
            slots.Add(slot);
        }
    }

    private Transform ResolveSelectedShoeGuideRoot()
    {
        if (workSurface == null || session?.SelectedShoe == null)
            return null;

        string shoeId = session.SelectedShoe.ShoeId;
        Transform layouts = workSurface.Find("Bonding Layouts");
        if (layouts != null)
        {
            foreach (Transform candidate in layouts)
            {
                if (NormalizeLayoutName(candidate.name).Contains(
                        NormalizeLayoutName(shoeId)))
                    return candidate;
            }
        }

        // Preserve the existing authored Oxford layout. Other shoes use their
        // own child under Bonding Layouts, or receive a safe generated grid;
        // they can no longer accidentally inherit Oxford's placement poses.
        if (shoeId.Equals("oxford", StringComparison.OrdinalIgnoreCase))
            return workSurface.Find(EditableGuideRootName);

        return null;
    }

    private static string NormalizeLayoutName(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty)
                .ToLowerInvariant();

    private static Renderer CreateGuide(Transform parent)
    {
        GameObject guideObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        guideObject.name = "Placement Guide";
        guideObject.transform.SetParent(parent, false);
        guideObject.transform.localPosition = new Vector3(0f, 0.002f, 0f);
        guideObject.transform.localScale = new Vector3(0.34f, 0.004f, 0.24f);
        Collider collider = guideObject.GetComponent<Collider>();
        if (collider != null)
            UnityEngine.Object.Destroy(collider);

        Renderer guide = guideObject.GetComponent<Renderer>();
        GluingPatternSlot.SetGuideColor(
            guide,
            new Color(0.10f, 0.75f, 1f, 0.38f));
        return guide;
    }

    private void ActivateCurrentStep()
    {
        if (activeIndex >= orderedPieces.Count)
        {
            foreach (CutPatternPiece piece in orderedPieces)
                piece?.SetGluingSelectionEnabled(false);

            assistantPanel?.ShowHandoff(
                "GLUING LAYOUT READY",
                $"All <b>{orderedPieces.Count}</b> patterns are correctly positioned.",
                "The ordered layout is complete. Glue application will begin in the next stage.");
            session?.RecordEvent(
                "GluingPlacementCompleted",
                "All pattern pieces were placed in the required sequence.");
            BeginFirstGlueApplication();
            return;
        }

        for (int i = 0; i < orderedPieces.Count; i++)
        {
            orderedPieces[i]?.SetGluingSelectionEnabled(i == activeIndex);
            slots[i].SetAccepting(i == activeIndex);
        }

        assistantPanel?.ShowHandoff(
            "ARRANGE PATTERNS FOR GLUING",
            $"Next pattern: <b>{orderedNames[activeIndex]}</b>\n" +
            $"Sequence: {activeIndex + 1}/{orderedPieces.Count}",
            "Grab the required piece from the tray and release it over the blue highlighted slot.");
    }

    public void TryPlacePiece(CutPatternPiece piece, GluingPatternSlot slot)
    {
        if (!started || activeIndex >= orderedPieces.Count ||
            piece == null || slot == null)
        {
            return;
        }

        CutPatternPiece requiredPiece = orderedPieces[activeIndex];
        GluingPatternSlot requiredSlot = slots[activeIndex];
        if (piece != requiredPiece || slot != requiredSlot ||
            !string.Equals(piece.PatternId, slot.ExpectedPatternId,
                StringComparison.OrdinalIgnoreCase))
        {
            session?.RecordEvent(
                "GluingSequenceViolation",
                $"Expected {requiredPiece.PatternId}, received {piece.PatternId}.");
            assistantPanel?.ShowHandoff(
                "WRONG PATTERN",
                $"Required: <b>{orderedNames[activeIndex]}</b>",
                "Return this piece to the tray and use the currently required pattern.");
            return;
        }

        piece.LockToGluingSlot(slot.transform, slot.SnapPosition);
        slot.MarkCompleted();
        session?.RecordEvent(
            "GluingPatternPlaced",
            $"Placed {orderedNames[activeIndex]} at sequence {activeIndex + 1}.");
        activeIndex++;
        ActivateCurrentStep();
    }

    private void BeginFirstGlueApplication()
    {
        foreach (CutPatternPiece piece in orderedPieces)
        foreach (PatternGlueZone zone in PatternGlueZone.EnsureForPiece(piece))
            zone.Deactivate();

        if (!session.SelectedShoe.IsAssemblyRecipeValid(out string reason))
        {
            Debug.LogError(reason, this);
            assistantPanel?.ShowHandoff(
                "BONDING RECIPE INCOMPLETE",
                reason,
                "Complete the selected shoe's ordered assembly recipe.");
            return;
        }

        assemblyStepIndex = 0;
        BeginNextGlueStage();
    }

    private void BeginNextGlueStage()
    {
        if (session?.SelectedShoe == null)
            return;

        IReadOnlyList<ShoeAssemblyStepDefinition> steps =
            session.SelectedShoe.AssemblySteps;
        if (assemblyStepIndex >= steps.Count ||
            steps[assemblyStepIndex].GlueRequirements.Count == 0)
        {
            assemblyStepIndex = 0;
            if (pendingAssemblyAdvance == null)
            {
                pendingAssemblyAdvance = StartCoroutine(
                    BeginAssemblyTransition());
            }
            return;
        }

        ShoeAssemblyStepDefinition step = steps[assemblyStepIndex];
        if (step == null)
        {
            FailAssemblyStep("The current assembly step is missing.");
            return;
        }

        ShoeGlueRequirement requirement = step.GlueRequirements[0];
        if (!TryResolveGlueZone(
                requirement,
                out PatternGlueZone zone,
                out activeGluePieceName))
        {
            FailAssemblyStep(
                $"Could not find GlueZone '{requirement?.GlueZoneId}' " +
                $"for '{requirement?.TargetInputId}'.");
            return;
        }

        activeGlueZone = zone;
        activeGlueZone.CoverageChanged += OnGlueCoverageChanged;
        activeGlueZone.Completed += OnGlueZoneCompleted;
        activeGlueZone.Activate(requirement.RequiredCoverage);

        int flowStep = 4 + assemblyStepIndex;
        assistantPanel?.ShowHandoff(
            $"STEP {flowStep} OF 8 - APPLY THE RUGBY",
            $"Pattern: <b>{activeGluePieceName}</b>",
            "Dip the Glue Brush into the Rugby, then brush across every blue GluePoint.");
        session.RecordEvent(
            "GlueZoneActivated",
            $"Activated {activeGlueZone.ZoneId} on {activeGluePieceName}.");
    }

    private bool TryResolveGlueZone(
        ShoeGlueRequirement requirement,
        out PatternGlueZone selectedZone,
        out string selectedPieceName)
    {
        selectedZone = null;
        selectedPieceName = string.Empty;
        if (requirement == null ||
            string.IsNullOrWhiteSpace(requirement.TargetInputId) ||
            string.IsNullOrWhiteSpace(requirement.GlueZoneId))
        {
            return false;
        }

        CutPatternPiece piece = FindOrderedPiece(requirement.TargetInputId);
        if (piece == null)
            return false;

        foreach (PatternGlueZone zone in PatternGlueZone.EnsureForPiece(piece))
        {
            if (!zone.ZoneId.Equals(
                    requirement.GlueZoneId,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            selectedZone = zone;
            int pieceIndex = orderedPieces.IndexOf(piece);
            selectedPieceName = pieceIndex >= 0 && pieceIndex < orderedNames.Count
                ? orderedNames[pieceIndex]
                : piece.name;
            return true;
        }

        return false;
    }

    private CutPatternPiece FindOrderedPiece(string recipePatternId)
    {
        if (string.IsNullOrWhiteSpace(recipePatternId) ||
            recipePatternId.Equals(
                ShoeAssemblyStepDefinition.PreviousResultInputId,
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string stableId = $"{session.SelectedShoe.ShoeId}_{recipePatternId}";
        foreach (CutPatternPiece piece in orderedPieces)
        {
            if (piece != null &&
                piece.PatternId.Equals(stableId, StringComparison.OrdinalIgnoreCase))
            {
                return piece;
            }
        }
        return null;
    }

    private void OnGlueCoverageChanged(
        PatternGlueZone zone,
        int covered,
        int total)
    {
        int flowStep = 4 + assemblyStepIndex;
        int required = zone.RequiredPointCount;
        string instruction = covered == 0
            ? "Dip the Glue Brush into the Rugby, then brush across the blue GluePoints."
            : "Continue brushing across the remaining blue GluePoints.";
        assistantPanel?.ShowHandoff(
            $"STEP {flowStep} OF 8 - APPLY THE RUGBY",
            $"Pattern: <b>{activeGluePieceName}</b>\n" +
            $"Coverage: <b>{covered}/{total}</b> points " +
            $"({zone.CoveragePercent:0}%)\nRequired: {required}/{total}",
            instruction);
    }

    private void OnGlueZoneCompleted(PatternGlueZone zone)
    {
        completedGlueCoverageTotal += zone.CoveragePercent;
        completedGlueZoneCount++;
        session?.RecordEvent(
            "GlueZoneCompleted",
            $"Completed {zone.ZoneId} on {activeGluePieceName} at " +
            $"{zone.CoveragePercent:0}% coverage.");
        zone.Deactivate();
        UnsubscribeActiveGlueZone();

        if (pendingAssemblyAdvance == null &&
            assemblyStepIndex < session.SelectedShoe.AssemblySteps.Count)
        {
            pendingAssemblyAdvance = StartCoroutine(
                AdvanceToNextGlueStageAfterDelay());
        }
    }

    private void SetEditableGuidePreviewVisible(bool visible)
    {
        if (workSurface == null)
            workSurface = GameObject.Find("Gluing Work Surface")?.transform;
        Transform preview = workSurface != null
            ? workSurface.Find(EditableGuideRootName)
            : null;
        if (preview != null)
            preview.gameObject.SetActive(visible);
    }

    private IEnumerator AdvanceToNextGlueStageAfterDelay()
    {
        assistantPanel?.ShowHandoff(
            "GLUE COVERAGE COMPLETE",
            $"<b>{activeGluePieceName}</b> is fully prepared.",
            "Finish applying Rugby to all required parts before assembly.");

        yield return new WaitForSeconds(0.75f);
        assemblyStepIndex++;
        pendingAssemblyAdvance = null;
        BeginNextGlueStage();
    }

    private IEnumerator BeginAssemblyTransition()
    {
        assistantPanel?.ShowHandoff(
            "GLUE APPLICATION COMPLETE",
            "All required GluePoints are covered.",
            "Keep the parts on the Gluing Table. Assembly will begin next.");
        FlashPlacementGuides();
        session?.RecordEvent(
            "GlueApplicationCompleted",
            "Completed all required Oxford glue coverage before assembly.");

        yield return new WaitForSeconds(0.65f);
        HidePlacementGuides();
        yield return new WaitForSeconds(0.35f);

        pendingAssemblyAdvance = null;
        BeginManualAssemblyStep();
    }

    private void BeginManualAssemblyStep()
    {
        if (session?.SelectedShoe == null)
            return;

        if (assemblyStepIndex == 0 && !PreparePartsOnCurrentTable())
            return;

        IReadOnlyList<ShoeAssemblyStepDefinition> steps =
            session.SelectedShoe.AssemblySteps;
        int finalStepIndex = steps.Count - 1;
        if (assemblyStepIndex >= finalStepIndex)
        {
            pendingAssemblyAdvance = StartCoroutine(
                CreateFinalGluedUpperAfterDelay(steps[finalStepIndex]));
            return;
        }

        ShoeAssemblyStepDefinition step = steps[assemblyStepIndex];
        CutPatternPiece nextPiece = FindOrderedPiece(step.SecondaryInputId);
        if (nextPiece == null)
        {
            FailAssemblyStep(
                $"Could not find assembly part '{step.SecondaryInputId}'.");
            return;
        }

        Transform target = assemblyStepIndex == 0
            ? FindOrderedPiece(step.PrimaryInputId)?.transform
            : activeAssemblyOutput?.transform;
        if (target == null)
        {
            FailAssemblyStep("The previous assembly target is missing.");
            return;
        }

        CreateAssemblyTarget(target, step.DisplayName);
        assemblyPiece = nextPiece;
        assemblyPiece.Released -= OnAssemblyPieceReleased;
        assemblyPiece.Released += OnAssemblyPieceReleased;
        assemblyPiece.SetBondingAssemblyEnabled(true);

        int flowStep = 6 + assemblyStepIndex;
        assistantPanel?.ShowHandoff(
            $"STEP {flowStep} OF 8 - ASSEMBLE THE PARTS",
            $"Attach <b>{GetPieceDisplayName(assemblyPiece)}</b> to the highlighted area.",
            "Grab the prepared part, align it with the blue guide, then release the Grip button.");
        session.RecordEvent(
            "AssemblyPlacementStarted",
            $"Waiting for {assemblyPiece.PatternId} to complete {step.StepId}.");
    }

    private void OnAssemblyPieceReleased(CutPatternPiece piece)
    {
        if (piece != assemblyPiece || pendingAssemblyAdvance != null)
            return;
        pendingAssemblyAdvance = StartCoroutine(
            EvaluateAssemblyPlacementAfterRelease(piece));
    }

    private IEnumerator EvaluateAssemblyPlacementAfterRelease(
        CutPatternPiece piece)
    {
        yield return null;
        if (piece == null || assemblyDropZone == null || piece.IsHeld)
        {
            pendingAssemblyAdvance = null;
            yield break;
        }

        if (!IsInsideAssemblyTarget(piece))
        {
            if (assemblyGuide != null)
                GluingPatternSlot.SetGuideColor(
                    assemblyGuide,
                    new Color(1f, 0.18f, 0.12f, 0.55f));
            assistantPanel?.ShowHandoff(
                "ALIGN THE HIGHLIGHTED EDGES",
                $"{GetPieceDisplayName(piece)} is outside the assembly guide.",
                "Grab the part again and release it inside the highlighted area.");
            yield return new WaitForSeconds(0.5f);
            if (assemblyGuide != null)
                GluingPatternSlot.SetGuideColor(
                    assemblyGuide,
                    new Color(0.10f, 0.75f, 1f, 0.38f));
            pendingAssemblyAdvance = null;
            yield break;
        }

        piece.SetBondingAssemblyEnabled(false);
        piece.Released -= OnAssemblyPieceReleased;
        piece.SnapToBondingTarget(
            assemblySurface,
            assemblyDropZone.bounds.center);
        if (assemblyGuide != null)
            GluingPatternSlot.SetGuideColor(
                assemblyGuide,
                new Color(0.10f, 1f, 0.28f, 0.48f));

        ShoeAssemblyStepDefinition step =
            session.SelectedShoe.AssemblySteps[assemblyStepIndex];
        assistantPanel?.ShowHandoff(
            "ASSEMBLY POSITION ACCEPTED",
            $"Creating <b>{step.DisplayName}</b>.",
            "Keep the completed assembly on the bonding surface.");
        yield return new WaitForSeconds(0.6f);

        SpawnAssemblyOutput(step);
        session.RecordEvent(
            "AssemblyStepCompleted",
            $"Completed {step.StepId}: {step.DisplayName}.");
        ClearAssemblyTarget();

        yield return new WaitForSeconds(0.5f);
        assemblyStepIndex++;
        pendingAssemblyAdvance = null;
        BeginManualAssemblyStep();
    }

    private bool PreparePartsOnCurrentTable()
    {
        assemblySurface = workSurface != null
            ? workSurface
            : GameObject.Find("Gluing Work Surface")?.transform;
        if (assemblySurface == null)
        {
            FailAssemblyStep(
                "The Gluing Work Surface could not be found.");
            return false;
        }

        foreach (CutPatternPiece piece in orderedPieces)
        {
            if (piece != null)
                piece.SetBondingAssemblyEnabled(false);
        }

        HidePlacementGuides();
        session.RecordEvent(
            "AssemblyStartedOnGluingTable",
            "Hid the placement guides and started assembly on the original Gluing Table.");
        return true;
    }

    private void FlashPlacementGuides()
    {
        foreach (GluingPatternSlot slot in slots)
        {
            if (slot == null)
                continue;

            Transform guide = slot.transform.Find("Placement Guide");
            Renderer guideRenderer = guide != null
                ? guide.GetComponent<Renderer>()
                : null;
            if (guideRenderer == null)
                continue;

            guideRenderer.enabled = true;
            GluingPatternSlot.SetGuideColor(
                guideRenderer,
                new Color(0.12f, 1f, 0.30f, 0.78f));
        }
    }

    private void HidePlacementGuides()
    {
        foreach (GluingPatternSlot slot in slots)
        {
            if (slot == null)
                continue;

            Transform guide = slot.transform.Find("Placement Guide");
            Renderer guideRenderer = guide != null
                ? guide.GetComponent<Renderer>()
                : null;
            if (guideRenderer != null)
                guideRenderer.enabled = false;
        }

        SetEditableGuidePreviewVisible(false);
    }

    private void CreateAssemblyTarget(Transform target, string stepName)
    {
        ClearAssemblyTarget();
        if (!TryGetRendererBounds(target, out Bounds targetBounds))
            targetBounds = new Bounds(target.position, new Vector3(0.3f, 0.05f, 0.3f));

        GameObject zoneObject = new($"Assembly Snap Zone - {stepName}");
        zoneObject.transform.SetPositionAndRotation(
            targetBounds.center,
            assemblySurface.rotation);
        assemblyDropZone = zoneObject.AddComponent<BoxCollider>();
        assemblyDropZone.isTrigger = true;
        assemblyDropZone.size = new Vector3(
            Mathf.Max(0.30f, targetBounds.size.x + 0.10f),
            Mathf.Max(0.16f, targetBounds.size.y + 0.12f),
            Mathf.Max(0.30f, targetBounds.size.z + 0.10f));

        GameObject guideObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        guideObject.name = "Assembly Placement Guide";
        guideObject.transform.SetParent(zoneObject.transform, false);
        guideObject.transform.localPosition = Vector3.zero;
        guideObject.transform.localScale = new Vector3(
            assemblyDropZone.size.x,
            0.006f,
            assemblyDropZone.size.z);
        Collider guideCollider = guideObject.GetComponent<Collider>();
        if (guideCollider != null)
            Destroy(guideCollider);
        assemblyGuide = guideObject.GetComponent<Renderer>();
        GluingPatternSlot.SetGuideColor(
            assemblyGuide,
            new Color(0.10f, 0.75f, 1f, 0.38f));
    }

    private bool IsInsideAssemblyTarget(CutPatternPiece piece)
    {
        if (assemblyDropZone == null || piece == null)
            return false;

        foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.enabled &&
                !PatternGlueZone.IsGlueMarker(renderer.transform) &&
                assemblyDropZone.bounds.Intersects(renderer.bounds))
            {
                return true;
            }
        }
        return false;
    }

    private string GetPieceDisplayName(CutPatternPiece piece)
    {
        int index = orderedPieces.IndexOf(piece);
        return index >= 0 && index < orderedNames.Count
            ? orderedNames[index]
            : piece.name;
    }

    private void ClearAssemblyTarget()
    {
        if (assemblyPiece != null)
            assemblyPiece.Released -= OnAssemblyPieceReleased;
        assemblyPiece = null;
        assemblyGuide = null;
        if (assemblyDropZone != null)
        {
            GameObject zoneObject = assemblyDropZone.gameObject;
            assemblyDropZone = null;
            if (Application.isPlaying)
                Destroy(zoneObject);
            else
                DestroyImmediate(zoneObject);
        }
    }

    private IEnumerator CreateFinalGluedUpperAfterDelay(
        ShoeAssemblyStepDefinition finalStep)
    {
        assistantPanel?.ShowHandoff(
            "STEP 8 OF 8 - FINAL BONDING",
            "All individual Oxford parts have been assembled.",
            "Finalizing the complete Glued Upper.");
        yield return new WaitForSeconds(0.8f);
        SpawnAssemblyOutput(finalStep);
        session.RecordEvent(
            "AssemblyStepCompleted",
            $"Completed {finalStep.StepId}: {finalStep.DisplayName}.");
        yield return new WaitForSeconds(0.5f);
        pendingAssemblyAdvance = null;
        CompleteBondingSequence();
    }

    private void SpawnAssemblyOutput(ShoeAssemblyStepDefinition step)
    {
        if (step.OutputPrefab == null)
        {
            FailAssemblyStep($"{step.DisplayName} has no output model.");
            return;
        }

        HideRecipeInput(step.PrimaryInputId);
        HideRecipeInput(step.SecondaryInputId);
        if (activeAssemblyOutput != null)
        {
            activeAssemblyOutput.SetActive(false);
            Destroy(activeAssemblyOutput);
        }

        activeAssemblyOutput = Instantiate(step.OutputPrefab);
        activeAssemblyOutput.name = $"Assembly Result - {step.DisplayName}";
        ApplyAssemblyLeatherMaterial(
            activeAssemblyOutput,
            ResolveAssemblyLeatherMaterial());
        DisableAssemblyLights(activeAssemblyOutput);
        activeAssemblyOutput.transform.SetParent(assemblySurface, true);
        PlaceAssemblyOutput(activeAssemblyOutput.transform);

        if (step.ProducesGluedUpper)
        {
            PrepareFinalUpperForStitching(activeAssemblyOutput);
        }
        else
        {
            foreach (Collider outputCollider in
                     activeAssemblyOutput.GetComponentsInChildren<Collider>(true))
            {
                outputCollider.enabled = false;
            }
        }
    }

    private static void ApplyAssemblyLeatherMaterial(
        GameObject assemblyOutput,
        Material leatherMaterial)
    {
        if (assemblyOutput == null || leatherMaterial == null)
            return;

        foreach (Renderer renderer in
                 assemblyOutput.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null)
                continue;

            Material[] materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
            {
                renderer.sharedMaterial = leatherMaterial;
                continue;
            }

            for (int i = 0; i < materials.Length; i++)
                materials[i] = leatherMaterial;
            renderer.sharedMaterials = materials;
        }
    }

    private Material ResolveAssemblyLeatherMaterial()
    {
        if (LeatherMaterialSelection.CurrentMaterial != null)
            return LeatherMaterialSelection.CurrentMaterial;

        Material configured = session?.SelectedShoe?.LeatherMaterial;
        if (configured != null)
            return configured;

        // Cut pieces already use either the configured shoe leather or the
        // physical leather sheet's material. Reuse that exact material so the
        // assembled result visually matches what the player cut.
        foreach (CutPatternPiece piece in orderedPieces)
        {
            if (piece == null)
                continue;
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null && renderer.sharedMaterial != null &&
                    !PatternGlueZone.IsGlueMarker(renderer.transform))
                {
                    return renderer.sharedMaterial;
                }
            }
        }

        LeatherRespawn leather = FindFirstObjectByType<LeatherRespawn>(
            FindObjectsInactive.Include);
        Renderer leatherRenderer = leather != null
            ? leather.GetComponentInChildren<Renderer>(true)
            : null;
        return leatherRenderer != null ? leatherRenderer.sharedMaterial : null;
    }

    private static void DisableAssemblyLights(GameObject assemblyOutput)
    {
        if (assemblyOutput == null)
            return;

        foreach (Light embeddedLight in
                 assemblyOutput.GetComponentsInChildren<Light>(true))
        {
            if (embeddedLight != null)
                embeddedLight.enabled = false;
        }
    }

    private static void PrepareFinalUpperForStitching(GameObject finalUpper)
    {
        finalUpper.name = "Oxford_GluedUpper";
        foreach (Collider existing in finalUpper.GetComponentsInChildren<Collider>(true))
            existing.enabled = true;

        BoxCollider grabCollider = finalUpper.GetComponent<BoxCollider>();
        if (grabCollider == null)
            grabCollider = finalUpper.AddComponent<BoxCollider>();
        if (TryGetRendererBounds(finalUpper.transform, out Bounds bounds))
        {
            grabCollider.center = finalUpper.transform.InverseTransformPoint(bounds.center);
            Vector3 scale = finalUpper.transform.lossyScale;
            grabCollider.size = new Vector3(
                bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                bounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                bounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
        }
        grabCollider.enabled = true;
        grabCollider.isTrigger = false;

        Rigidbody body = finalUpper.GetComponent<Rigidbody>();
        if (body == null) body = finalUpper.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;
        body.detectCollisions = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        XRGrabInteractable grab = finalUpper.GetComponent<XRGrabInteractable>();
        if (grab == null) grab = finalUpper.AddComponent<XRGrabInteractable>();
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
    }

    private void HideRecipeInput(string recipeInputId)
    {
        if (string.IsNullOrWhiteSpace(recipeInputId) ||
            recipeInputId.Equals(
                ShoeAssemblyStepDefinition.PreviousResultInputId,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        CutPatternPiece piece = FindOrderedPiece(recipeInputId);
        if (piece != null)
            piece.gameObject.SetActive(false);
    }

    private void PlaceAssemblyOutput(Transform output)
    {
        const float targetFootprint = 0.42f;
        output.SetPositionAndRotation(
            assemblySurface.position,
            assemblySurface.rotation);
        output.localScale = Vector3.one;

        if (!TryGetRendererBounds(output, out Bounds bounds))
            return;

        float largestHorizontalSide = Mathf.Max(bounds.size.x, bounds.size.z);
        if (largestHorizontalSide > 0.0001f)
        {
            output.localScale *= targetFootprint / largestHorizontalSide;
            TryGetRendererBounds(output, out bounds);
        }

        Vector3 targetCenter = assemblySurface.position;
        Vector3 horizontalOffset = Vector3.ProjectOnPlane(
            targetCenter - bounds.center,
            assemblySurface.up);
        output.position += horizontalOffset;
        TryGetRendererBounds(output, out bounds);

        float surfaceHeight = Vector3.Dot(
            assemblySurface.position,
            assemblySurface.up);
        float outputBottom = float.PositiveInfinity;
        foreach (Renderer renderer in output.GetComponentsInChildren<Renderer>(true))
        {
            Vector3 center = renderer.bounds.center;
            Vector3 extents = renderer.bounds.extents;
            float projectedCenter = Vector3.Dot(center, assemblySurface.up);
            float projectedRadius =
                Mathf.Abs(assemblySurface.up.x) * extents.x +
                Mathf.Abs(assemblySurface.up.y) * extents.y +
                Mathf.Abs(assemblySurface.up.z) * extents.z;
            outputBottom = Mathf.Min(outputBottom, projectedCenter - projectedRadius);
        }
        if (!float.IsPositiveInfinity(outputBottom))
            output.position += assemblySurface.up *
                (surfaceHeight - outputBottom + 0.006f);
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.enabled)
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

    private void CompleteBondingSequence()
    {
        if (activeAssemblyOutput == null ||
            activeUpperBatchIndex >= upperBatches.Count)
        {
            FailAssemblyStep("The completed glued upper could not be found.");
            return;
        }

        WorkshopShoeSide completedSide =
            upperBatches[activeUpperBatchIndex].Side;
        WorkshopTrayAccessory completedAccessory =
            ConfigureCompletedUpper(activeAssemblyOutput, completedSide);
        if (!completedGluedUppers.Contains(activeAssemblyOutput))
            completedGluedUppers.Add(activeAssemblyOutput);

        bool hasAnotherUpper =
            activeUpperBatchIndex + 1 < upperBatches.Count;
        if (hasAnotherUpper)
        {
            session?.RecordEvent(
                "FirstGluedUpperCompleted",
                $"Completed the {completedSide} glued upper.");
            BeginUpperSetAside(activeAssemblyOutput, completedAccessory);
            return;
        }

        PatternTray tray = FindFirstObjectByType<PatternTray>(
            FindObjectsInactive.Include);
        StitchingTableTrayZone stitchingZone =
            FindFirstObjectByType<StitchingTableTrayZone>(
                FindObjectsInactive.Include);

        foreach (GameObject upper in completedGluedUppers)
        {
            XRGrabInteractable grab =
                upper != null ? upper.GetComponent<XRGrabInteractable>() : null;
            if (grab != null)
                grab.enabled = true;
        }

        assistantPanel?.ShowHandoff(
            "BOTH GLUED UPPERS COMPLETE",
            "The Left and Right Oxford Glued Uppers are ready.",
            "Place both uppers in the PatternTray, then carry the tray to the highlighted zone on the Stitching Table.");
        session?.RecordEvent(
            "BondedUpperReadyForTray",
            $"Completed {completedGluedUppers.Count} Oxford glued upper(s) for tray transfer.");
        float bondingScore = completedGlueZoneCount > 0
            ? completedGlueCoverageTotal / completedGlueZoneCount
            : 100f;
        session?.ReportStageScore(
            WorkshopProcess.BondingAndGluing,
            bondingScore,
            $"Average required glue-zone coverage {bondingScore:0.0}% across {completedGlueZoneCount} zone(s).");
        if (tray == null || stitchingZone == null)
        {
            Debug.LogError(
                "Bonding handoff requires PatternTray and StitchingTableTrayZone.",
                this);
            assistantPanel?.ShowHandoff(
                "TRAY HANDOFF SETUP INCOMPLETE",
                "PatternTray or StitchingTableTrayZone is missing.",
                "Check both objects in the Workshop Module hierarchy.");
            return;
        }

        tray.PrepareForNextDelivery();
        stitchingZone.SetRequiredGluedUpperCount(completedGluedUppers.Count);
        stitchingZone.SetReady(true);
    }

    private WorkshopTrayAccessory ConfigureCompletedUpper(
        GameObject upper,
        WorkshopShoeSide side)
    {
        upper.name = $"Oxford_GluedUpper_{side}";
        WorkshopTrayItemIdentity identity =
            upper.GetComponent<WorkshopTrayItemIdentity>() ??
            upper.AddComponent<WorkshopTrayItemIdentity>();
        identity.Configure(
            session?.SelectedShoe?.ShoeId,
            side,
            WorkshopTrayItemStage.GluedUpper);

        XRGrabInteractable grab = upper.GetComponent<XRGrabInteractable>();
        WorkshopTrayAccessory accessory =
            upper.GetComponent<WorkshopTrayAccessory>() ??
            upper.AddComponent<WorkshopTrayAccessory>();
        accessory.Configure(grab);
        return accessory;
    }

    private void BeginUpperSetAside(
        GameObject completedUpper,
        WorkshopTrayAccessory accessory)
    {
        ClearUpperSetAsideZone();
        if (completedUpper == null || accessory == null || assemblySurface == null)
        {
            FailAssemblyStep("The first upper cannot be prepared for set-aside.");
            return;
        }

        GameObject zoneObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        zoneObject.name = "First Glued Upper Set Aside Zone";
        zoneObject.transform.SetPositionAndRotation(
            assemblySurface.position + assemblySurface.right * 0.48f +
                assemblySurface.up * 0.08f,
            assemblySurface.rotation);
        zoneObject.transform.localScale = new Vector3(0.42f, 0.16f, 0.34f);
        upperSetAsideZone = zoneObject.GetComponent<BoxCollider>();
        upperSetAsideZone.isTrigger = true;
        upperSetAsideGuide = zoneObject.GetComponent<Renderer>();
        GluingPatternSlot.SetGuideColor(
            upperSetAsideGuide,
            new Color(0.10f, 1f, 0.28f, 0.45f));

        pendingSetAsideUpper = accessory;
        pendingSetAsideUpper.Released -= OnSetAsideUpperReleased;
        pendingSetAsideUpper.Released += OnSetAsideUpperReleased;
        assistantPanel?.ShowHandoff(
            "FIRST GLUED UPPER COMPLETE",
            "Set the completed upper aside before assembling the second shoe.",
            "Grab the upper and release it inside the highlighted green set-aside zone.");
    }

    private void OnSetAsideUpperReleased(WorkshopTrayAccessory accessory)
    {
        if (accessory != pendingSetAsideUpper || pendingAssemblyAdvance != null)
            return;
        pendingAssemblyAdvance = StartCoroutine(
            EvaluateUpperSetAsideAfterRelease(accessory));
    }

    private IEnumerator EvaluateUpperSetAsideAfterRelease(
        WorkshopTrayAccessory accessory)
    {
        yield return null;
        if (accessory == null || accessory.IsHeld || upperSetAsideZone == null)
        {
            pendingAssemblyAdvance = null;
            yield break;
        }

        bool inside = false;
        foreach (Renderer renderer in accessory.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer != null && renderer.enabled &&
                upperSetAsideZone.bounds.Intersects(renderer.bounds))
            {
                inside = true;
                break;
            }
        }

        if (!inside)
        {
            GluingPatternSlot.SetGuideColor(
                upperSetAsideGuide,
                new Color(1f, 0.18f, 0.12f, 0.55f));
            assistantPanel?.ShowHandoff(
                "PLACE THE UPPER IN THE GREEN ZONE",
                "The first upper is not yet in its set-aside area.",
                "Move it inside the highlighted zone and release Grip.");
            yield return new WaitForSeconds(0.45f);
            if (upperSetAsideGuide != null)
                GluingPatternSlot.SetGuideColor(
                    upperSetAsideGuide,
                    new Color(0.10f, 1f, 0.28f, 0.45f));
            pendingAssemblyAdvance = null;
            yield break;
        }

        GameObject firstUpper = accessory.gameObject;
        SnapUpperToSetAside(firstUpper);
        XRGrabInteractable grab = firstUpper.GetComponent<XRGrabInteractable>();
        if (grab != null)
            grab.enabled = false;

        session?.RecordEvent(
            "FirstGluedUpperSetAside",
            "The first glued upper was placed in the set-aside zone.");
        ClearUpperSetAsideZone();
        activeAssemblyOutput = null;
        activeUpperBatchIndex++;
        LoadUpperBatch(activeUpperBatchIndex);
        activeIndex = 0;
        assemblyStepIndex = 0;
        BuildSlots();
        pendingAssemblyAdvance = null;
        ActivateCurrentStep();
        assistantPanel?.ShowHandoff(
            "START THE SECOND UPPER",
            "The first upper is safely set aside.",
            "Take the highlighted pieces for the second upper from the tray and repeat the bonding sequence.");
    }

    private void SnapUpperToSetAside(GameObject upper)
    {
        if (upper == null || upperSetAsideZone == null)
            return;
        upper.transform.SetPositionAndRotation(
            upperSetAsideZone.bounds.center,
            assemblySurface.rotation);
        if (!TryGetRendererBounds(upper.transform, out Bounds bounds))
            return;
        upper.transform.position += assemblySurface.up *
            (Vector3.Dot(upperSetAsideZone.bounds.min, assemblySurface.up) -
             Vector3.Dot(bounds.min, assemblySurface.up) + 0.004f);
    }

    private void ClearUpperSetAsideZone()
    {
        if (pendingSetAsideUpper != null)
            pendingSetAsideUpper.Released -= OnSetAsideUpperReleased;
        pendingSetAsideUpper = null;
        upperSetAsideGuide = null;
        if (upperSetAsideZone == null)
            return;
        GameObject zoneObject = upperSetAsideZone.gameObject;
        upperSetAsideZone = null;
        if (Application.isPlaying)
            Destroy(zoneObject);
        else
            DestroyImmediate(zoneObject);
    }

    private void FailAssemblyStep(string reason)
    {
        Debug.LogError(reason, this);
        assistantPanel?.ShowHandoff(
            "BONDING FLOW STOPPED",
            reason,
            "Check the Oxford assembly recipe and GluePoint hierarchy.");
    }

    private void UnsubscribeActiveGlueZone()
    {
        if (activeGlueZone == null)
            return;
        activeGlueZone.CoverageChanged -= OnGlueCoverageChanged;
        activeGlueZone.Completed -= OnGlueZoneCompleted;
        activeGlueZone = null;
    }
}
