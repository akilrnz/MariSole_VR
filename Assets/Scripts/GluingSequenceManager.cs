using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class GluingSequenceManager : MonoBehaviour
{
    private readonly List<CutPatternPiece> orderedPieces = new();
    private readonly List<string> orderedNames = new();
    private readonly List<GluingPatternSlot> slots = new();

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel assistantPanel;
    private Transform workSurface;
    private PatternGlueZone activeGlueZone;
    private string activeGluePieceName;
    private int activeIndex;
    private int assemblyStepIndex;
    private bool started;
    private Coroutine pendingStart;
    private Coroutine pendingAssemblyAdvance;
    private GameObject activeAssemblyOutput;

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

        Dictionary<string, CutPatternPiece> piecesById =
            new(StringComparer.OrdinalIgnoreCase);
        foreach (CutPatternPiece piece in tray.GetComponentsInChildren<CutPatternPiece>(true))
        {
            if (piece != null && !string.IsNullOrWhiteSpace(piece.PatternId))
                piecesById[piece.PatternId] = piece;
        }

        foreach (ShoePatternDefinition pattern in shoe.Patterns)
        {
            if (pattern == null)
                continue;

            string stableId = $"{shoe.ShoeId}_{pattern.PatternId}";
            if (!piecesById.TryGetValue(stableId, out CutPatternPiece piece))
            {
                Debug.LogError(
                    $"Gluing placement is missing cut piece '{stableId}'.",
                    this);
                assistantPanel ??= CuttingAssessmentPanel.Create();
                assistantPanel.ShowHandoff(
                    "GLUING SETUP INCOMPLETE",
                    $"Missing pattern: <b>{pattern.DisplayName}</b>",
                    "Check that every selected-shoe pattern was traced, cut, and placed in the tray.");
                return false;
            }

            orderedPieces.Add(piece);
            orderedNames.Add(pattern.DisplayName);
        }

        return orderedPieces.Count > 0;
    }

    private Transform FindOrCreateWorkSurface(Transform tray)
    {
        GameObject existing = GameObject.Find("Gluing Work Surface");
        if (existing != null)
            return existing.transform;

        GameObject surfaceObject = new("Gluing Work Surface");
        Transform surface = surfaceObject.transform;
        GluingTableTrayZone zone = FindFirstObjectByType<GluingTableTrayZone>(
            FindObjectsInactive.Include);
        Transform reference = zone != null ? zone.transform : tray;
        surface.SetPositionAndRotation(
            reference.position + reference.right * 0.75f,
            Quaternion.LookRotation(reference.forward, reference.up));
        return surface;
    }

    private void BuildSlots()
    {
        slots.Clear();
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

            GameObject slotObject = new($"{i + 1:00} - {orderedNames[i]} Slot");
            slotObject.transform.SetParent(root, false);
            slotObject.transform.localPosition = new Vector3(x, 0f, z);

            BoxCollider trigger = slotObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.04f, 0f);
            trigger.size = new Vector3(0.34f, 0.08f, 0.24f);

            Renderer guide = CreateGuide(slotObject.transform);
            GluingPatternSlot slot = slotObject.AddComponent<GluingPatternSlot>();
            slot.Configure(this, orderedPieces[i].PatternId, orderedNames[i], guide);
            slots.Add(slot);
        }
    }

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
        BeginCurrentAssemblyStep();
    }

    private void BeginCurrentAssemblyStep()
    {
        if (session?.SelectedShoe == null)
            return;

        IReadOnlyList<ShoeAssemblyStepDefinition> steps =
            session.SelectedShoe.AssemblySteps;
        if (assemblyStepIndex >= steps.Count)
        {
            CompleteBondingSequence();
            return;
        }

        ShoeAssemblyStepDefinition step = steps[assemblyStepIndex];
        if (step == null)
        {
            FailAssemblyStep("The current assembly step is missing.");
            return;
        }

        // The last recipe entry converts the finished bonded parts into the
        // Glued Upper and intentionally has no additional glue requirement.
        if (step.GlueRequirements.Count == 0)
        {
            pendingAssemblyAdvance = StartCoroutine(
                CompleteAssemblyStepAfterDelay(step));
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

        int flowStep = assemblyStepIndex == 0 ? 4 : 6;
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
        int flowStep = assemblyStepIndex == 0 ? 4 : 6;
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
        session?.RecordEvent(
            "GlueZoneCompleted",
            $"Completed {zone.ZoneId} on {activeGluePieceName} at " +
            $"{zone.CoveragePercent:0}% coverage.");
        UnsubscribeActiveGlueZone();

        if (pendingAssemblyAdvance == null &&
            assemblyStepIndex < session.SelectedShoe.AssemblySteps.Count)
        {
            pendingAssemblyAdvance = StartCoroutine(
                CompleteAssemblyStepAfterDelay(
                    session.SelectedShoe.AssemblySteps[assemblyStepIndex]));
        }
    }

    private IEnumerator CompleteAssemblyStepAfterDelay(
        ShoeAssemblyStepDefinition step)
    {
        int flowStep = assemblyStepIndex switch
        {
            0 => 5,
            1 => 7,
            _ => 8
        };
        assistantPanel?.ShowHandoff(
            $"STEP {flowStep} OF 8 - {step.DisplayName.ToUpperInvariant()}",
            assemblyStepIndex < 2
                ? "Glue coverage complete. Attaching the prepared parts."
                : "All prepared parts are bonded.",
            "Keep the assembled upper on the bonding surface.");

        yield return new WaitForSeconds(0.75f);
        SpawnAssemblyOutput(step);
        session?.RecordEvent(
            "AssemblyStepCompleted",
            $"Completed {step.StepId}: {step.DisplayName}.");

        yield return new WaitForSeconds(0.75f);
        assemblyStepIndex++;
        pendingAssemblyAdvance = null;
        BeginCurrentAssemblyStep();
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
        activeAssemblyOutput.transform.SetParent(workSurface, true);
        PlaceAssemblyOutput(activeAssemblyOutput.transform);

        foreach (Collider outputCollider in
                 activeAssemblyOutput.GetComponentsInChildren<Collider>(true))
        {
            outputCollider.enabled = false;
        }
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
        output.SetPositionAndRotation(workSurface.position, workSurface.rotation);
        output.localScale = Vector3.one;

        if (!TryGetRendererBounds(output, out Bounds bounds))
            return;

        float largestHorizontalSide = Mathf.Max(bounds.size.x, bounds.size.z);
        if (largestHorizontalSide > 0.0001f)
        {
            output.localScale *= targetFootprint / largestHorizontalSide;
            TryGetRendererBounds(output, out bounds);
        }

        Vector3 targetCenter = workSurface.position;
        Vector3 horizontalOffset = Vector3.ProjectOnPlane(
            targetCenter - bounds.center,
            workSurface.up);
        output.position += horizontalOffset;
        TryGetRendererBounds(output, out bounds);

        float surfaceHeight = Vector3.Dot(workSurface.position, workSurface.up);
        float outputBottom = float.PositiveInfinity;
        foreach (Renderer renderer in output.GetComponentsInChildren<Renderer>(true))
        {
            Vector3 center = renderer.bounds.center;
            Vector3 extents = renderer.bounds.extents;
            float projectedCenter = Vector3.Dot(center, workSurface.up);
            float projectedRadius =
                Mathf.Abs(workSurface.up.x) * extents.x +
                Mathf.Abs(workSurface.up.y) * extents.y +
                Mathf.Abs(workSurface.up.z) * extents.z;
            outputBottom = Mathf.Min(outputBottom, projectedCenter - projectedRadius);
        }
        if (!float.IsPositiveInfinity(outputBottom))
            output.position += workSurface.up * (surfaceHeight - outputBottom + 0.006f);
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
        assistantPanel?.ShowHandoff(
            "STEP 8 OF 8 - GLUED UPPER COMPLETE",
            "The Oxford Glued Upper is ready.",
            "Proceed to the Stitching process.");
        session?.RecordEvent(
            "BondingFlowCompleted",
            "Completed Oxford bonding Steps 4-8 and produced the Glued Upper.");
        session?.TryCompleteCurrentProcess(
            true,
            "All Oxford bonding and gluing steps were completed.");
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
