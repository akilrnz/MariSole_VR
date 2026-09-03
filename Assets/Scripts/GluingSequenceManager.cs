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
    private bool started;
    private Coroutine pendingStart;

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
        PatternGlueZone firstZone = null;
        float configuredCoverage = -1f;
        activeGluePieceName = string.Empty;

        for (int i = 0; i < orderedPieces.Count; i++)
        {
            List<PatternGlueZone> pieceZones =
                PatternGlueZone.EnsureForPiece(orderedPieces[i]);
            foreach (PatternGlueZone zone in pieceZones)
                zone.Deactivate();

            if (firstZone == null && pieceZones.Count > 0)
            {
                firstZone = pieceZones[0];
                activeGluePieceName = orderedNames[i];
            }
        }

        TryResolveConfiguredFirstGlueZone(
            ref firstZone,
            ref activeGluePieceName,
            ref configuredCoverage);

        if (firstZone == null)
        {
            Debug.LogError(
                "No GlueZone with GluePoint children was found on the arranged pattern pieces.",
                this);
            assistantPanel?.ShowHandoff(
                "GLUE ZONE SETUP REQUIRED",
                "No usable GluePoints were found.",
                "Add GluePoint children under a GlueZone on the pattern that must receive Rugby.");
            return;
        }

        activeGlueZone = firstZone;
        activeGlueZone.CoverageChanged += OnGlueCoverageChanged;
        activeGlueZone.Completed += OnGlueZoneCompleted;
        activeGlueZone.Activate(configuredCoverage);
        session?.RecordEvent(
            "GlueZoneActivated",
            $"Activated {activeGlueZone.ZoneId} on {activeGluePieceName}.");
    }

    private void TryResolveConfiguredFirstGlueZone(
        ref PatternGlueZone selectedZone,
        ref string selectedPieceName,
        ref float requiredCoverage)
    {
        if (session?.SelectedShoe == null ||
            session.SelectedShoe.AssemblySteps.Count == 0)
        {
            return;
        }

        ShoeAssemblyStepDefinition firstStep =
            session.SelectedShoe.AssemblySteps[0];
        if (firstStep == null || firstStep.GlueRequirements.Count == 0)
            return;

        foreach (ShoeGlueRequirement requirement in firstStep.GlueRequirements)
        {
            if (requirement == null ||
                string.IsNullOrWhiteSpace(requirement.TargetInputId) ||
                requirement.TargetInputId.Equals(
                    ShoeAssemblyStepDefinition.PreviousResultInputId,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string stablePatternId =
                $"{session.SelectedShoe.ShoeId}_{requirement.TargetInputId}";
            for (int i = 0; i < orderedPieces.Count; i++)
            {
                if (!orderedPieces[i].PatternId.Equals(
                    stablePatternId,
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (PatternGlueZone zone in
                         PatternGlueZone.EnsureForPiece(orderedPieces[i]))
                {
                    if (!zone.ZoneId.Equals(
                        requirement.GlueZoneId,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    selectedZone = zone;
                    selectedPieceName = orderedNames[i];
                    requiredCoverage = requirement.RequiredCoverage;
                    return;
                }
            }
        }

        Debug.LogWarning(
            $"Could not resolve the first configured GlueZone for " +
            $"'{firstStep.DisplayName}'. Using the first authored GlueZone instead.",
            this);
    }

    private void OnGlueCoverageChanged(
        PatternGlueZone zone,
        int covered,
        int total)
    {
        int required = zone.RequiredPointCount;
        string instruction = covered == 0
            ? "Dip the Glue Brush into the Rugby, then brush across the blue GluePoints."
            : "Continue brushing across the remaining blue GluePoints.";
        assistantPanel?.ShowHandoff(
            "APPLY THE RUGBY",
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
        assistantPanel?.ShowHandoff(
            "READY TO GLUE PARTS",
            $"<b>{activeGluePieceName}</b> glue coverage is complete.",
            "Part 1 and Part 2 are now ready to be glued together.");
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
