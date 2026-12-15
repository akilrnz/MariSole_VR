using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed partial class GluingSequenceManager
{
    private sealed class FreeUpper
    {
        public UpperBatch Batch;
        public int Step;
        public FreePart Result;
        public bool Complete;
        public readonly Dictionary<string, FreePart> Inputs = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class FreePart
    {
        public FreeUpper Upper;
        public XRGrabInteractable Grab;
        public CutPatternPiece Cutout;
        public WorkshopTrayAccessory FinishedUpper;
        public bool HasRestPose;
        public Pose RestPose;
        public string DisplayName;
        public bool Busy;
        public bool ReleaseQueued;
        public readonly Dictionary<string, PatternGlueZone> Zones = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class FreeBondingResult
    {
        public float Elapsed;
        public int GlueZones;
        public int ValidJoins;
        public int WrongJoins;
        public bool CheckpointCapped;
        public bool Skipped;
        public int RawPenalty => Skipped ? 0 : RawBondingJoinPenalty(WrongJoins);
        public float Workflow => Skipped ? 0f : 100f - RawPenalty;
        public float Time => Skipped ? 0f : WorkshopTimedStageRules.TimeScore(Elapsed);
        public float Score => WorkshopTimedStageRules.FinalScore(Workflow, Time, CheckpointCapped);
        public string ElapsedText
        {
            get
            {
                int seconds = Mathf.FloorToInt(Elapsed);
                return $"{seconds / 60}:{seconds % 60:00}";
            }
        }
        public string Breakdown => $"Workflow: {Workflow * 0.5f:0.#}/50 pts  |  Time: {Time * 0.5f:0.#}/50 pts\n" +
            $"Elapsed: {ElapsedText}  |  Glue zones: {GlueZones}  |  Valid joins: {ValidJoins}\n" +
            $"Wrong joins: {WrongJoins} (−{RawPenalty} raw workflow pts)";
    }

    private readonly List<FreePart> freeParts = new();
    private readonly List<FreeUpper> freeUppers = new();
    private readonly HashSet<PatternGlueZone> freeGlueZones = new();
    private readonly HashSet<CutPatternPiece> placedFreeCutouts = new();
    private readonly Dictionary<CutPatternPiece, Pose> freeInitialTrayPoses = new();
    private readonly List<(FreeUpper upper, WorkshopTrayAccessory accessory)> freeArchivedUppers = new();
    private PatternTray freeTray;
    private Bounds freeZoneBounds;
    private bool freeBonding;
    private bool freeGuided;
    private bool freeGluePointsRevealed;
    private int freeCutoutCount;
    private Material freeGluePointMaterial;
    private double freeAttemptStarted;
    private double freeDecisionOpened;
    private bool freeTimerRunning;
    private bool freeCheckpointUsed;
    private bool freeCheckpointOpen;
    private bool freeScoreLocked;
    private bool freeHasGlueProgress;
    private int freeWrongJoins;
    private int freeValidJoins;
    private int freeRetries;
    private int freeAttemptVersion;
    private bool freeImprovementUsed;
    private FreeBondingResult freeFirstResult;
    private FreeBondingResult freeBestResult;
    private FreeBondingResult freeImprovementResult;
    private Transform freeGuidedZone;
    private Material freeGuidedBorderMaterial;
    private WorkshopGuidanceManager freeToolGuidance;
    private bool freeGuidedStartedGlue;
    private bool freeAllUppersCollected;
    private bool freeTrayHandoffOpen;
    private static readonly Color FreeGuideGreen = new(0.28f, 1f, 0.43f);

    private float FreeElapsed => (float)((freeCheckpointOpen ?
        freeDecisionOpened : WorkshopSettingsMenu.ActiveClock) - freeAttemptStarted);

    private void StartFreeBondingAttempt()
    {
        freeAttemptVersion++;
        freeAttemptStarted = WorkshopSettingsMenu.ActiveClock;
        freeTimerRunning = true;
        freeCheckpointUsed = freeCheckpointOpen = false;
        freeWrongJoins = freeValidJoins = 0;
        freeHasGlueProgress = false;
        freeScoreLocked = false;
    }

    private void Update()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (!freeBonding || !freeTimerRunning || freeCheckpointUsed ||
            FreeElapsed < WorkshopTimedStageRules.CheckpointSeconds)
            return;
        freeCheckpointUsed = true;
        if (freeHasGlueProgress || freeValidJoins > 0)
            return;

        freeDecisionOpened = WorkshopSettingsMenu.ActiveClock;
        freeCheckpointOpen = true;
        PauseFreeGlue(true);
        bool shown = freeImprovementUsed
            ? WorkshopEditablePanels.Instance?.ShowTimedStage("BONDING RETRY CHECKPOINT",
                "No glue points or valid joins completed after 3:00.",
                $"Continue the retry or keep your saved {freeBestResult.Score:0.#}% score.",
                "Continue", ContinueFreeBonding, onSkip: KeepPreviousBondingResult, skipLabel: "Keep Best") == true
            : WorkshopEditablePanels.Instance?.ShowTimedStage("BONDING CHECKPOINT",
                "No glue points or valid joins completed after 3:00.",
                "Continue this attempt, restart (maximum 50%), or skip for 0%.",
                "Continue", ContinueFreeBonding, RetryFreeBonding, SkipFreeBonding) == true;
        if (!shown)
        {
            Debug.LogWarning("Bonding checkpoint UI is not wired. Continuing the active attempt.", this);
            ContinueFreeBonding();
        }
    }

    private void OnFreeGlueProgress(PatternGlueZone zone, int covered, int total)
    {
        if (covered > 0)
            freeHasGlueProgress = true;
    }

    private void PauseFreeGlue(bool paused)
    {
        foreach (PatternGlueZone zone in freeGlueZones)
            if (zone != null)
                zone.SetFreeBondingPaused(paused);
    }

    private void ContinueFreeBonding()
    {
        if (!freeCheckpointOpen)
            return;
        freeAttemptStarted += WorkshopSettingsMenu.ActiveClock - freeDecisionOpened;
        freeCheckpointOpen = false;
        PauseFreeGlue(false);
    }

    private void RetryFreeBonding()
    {
        if (!freeCheckpointOpen)
            return;

        freeRetries++;
        session.RecordEvent("StageRetried", "Bonding restarted with a fresh timer and a 50% score cap.");
        ResetFreeBondingWork(archiveCompleted: false);
    }

    private void RetryFreeBondingForImprovement()
    {
        if (!freeBonding || !freeScoreLocked || !CanImproveFreeBondingResult())
            return;
        freeImprovementUsed = true;
        freeRetries++;
        session.RecordEvent("StageRetried", "Started one uncapped Bonding improvement attempt.");
        ResetFreeBondingWork(archiveCompleted: true);
    }

    private bool CanImproveFreeBondingResult() =>
        !freeImprovementUsed && freeBestResult != null && !freeBestResult.Skipped && freeBestResult.Score < 50f;

    private void ResetFreeBondingWork(bool archiveCompleted)
    {
        WorkshopUnguidedAssist.RestoreFreeBondingMeshColors();
        for (int i = freeParts.Count - 1; i >= 0; i--)
            ForgetFreePart(freeParts[i]);
        foreach (FreeUpper upper in freeUppers)
        {
            if (archiveCompleted && upper.Result?.FinishedUpper != null)
            {
                WorkshopTrayAccessory accessory = upper.Result.FinishedUpper;
                accessory.gameObject.SetActive(false);
                accessory.DetachForWorkshopRetry(workSurface);
                freeArchivedUppers.Add((upper, accessory));
            }
            upper.Result = null;
            upper.Step = 0;
            upper.Complete = false;
            upper.Inputs.Clear();
            RegisterFreeCutouts(upper, restoreTrayPose: true);
        }
        completedGluedUppers.Clear();
        completedGlueCoverageTotal = 0f;
        completedGlueZoneCount = 0;
        placedFreeCutouts.Clear();
        freeGluePointsRevealed = false;
        session.RecordEvent("BondingAttemptReset", "Returned the original cutouts to the PatternTray.");
        StartFreeBondingAttempt();
    }

    private void KeepPreviousBondingResult()
    {
        if (!freeBonding || !freeCheckpointOpen || !freeImprovementUsed)
            return;

        freeScoreLocked = true;
        freeTimerRunning = freeCheckpointOpen = false;
        for (int i = freeParts.Count - 1; i >= 0; i--)
        {
            FreePart part = freeParts[i];
            ForgetFreePart(part);
            if (part.Cutout != null)
                part.Cutout.gameObject.SetActive(false);
        }
        foreach (var saved in freeArchivedUppers)
        {
            WorkshopTrayAccessory accessory = saved.accessory;
            accessory.gameObject.SetActive(true);
            FreePart part = RegisterFreePart(saved.upper, accessory.gameObject);
            part.FinishedUpper = accessory;
            saved.upper.Result = part;
            saved.upper.Complete = true;
            // Restore the completed uppers to the tray, not the positions of
            // any unassembled retry cutouts.
            freeTray.AcceptAccessory(accessory);
            completedGluedUppers.Add(accessory.gameObject);
        }
        freeArchivedUppers.Clear();
        ShowFreeBondingResult();
    }

    private void SkipFreeBonding()
    {
        if (freeCheckpointOpen)
            LockFreeBondingScore(skipped: true);
    }

    private void LockFreeBondingScore(bool skipped)
    {
        if (freeScoreLocked)
            return;
        float elapsed = FreeElapsed;
        freeScoreLocked = true;
        freeTimerRunning = freeCheckpointOpen = false;
        PauseFreeGlue(true);

        FreeBondingResult attempt = new()
        {
            Elapsed = elapsed,
            GlueZones = completedGlueZoneCount,
            ValidJoins = freeValidJoins,
            WrongJoins = freeWrongJoins,
            CheckpointCapped = freeRetries > 0 && !freeImprovementUsed,
            Skipped = skipped
        };
        if (freeImprovementUsed)
        {
            freeImprovementResult = attempt;
            DestroyArchivedFreeUppers();
        }
        else
        {
            freeFirstResult = attempt;
        }
        if (freeBestResult == null || attempt.Score > freeBestResult.Score)
            freeBestResult = attempt;
        ShowFreeBondingResult();
    }

    private void ShowFreeBondingResult()
    {
        FreeBondingResult best = freeBestResult;
        bool canRetry = CanImproveFreeBondingResult();
        string outcome = best.Score >= 50f ? "Passed" : "Below passing score";
        string body = best.Skipped ? "<b>0% — Skipped</b>" :
            $"<b>{best.Score:0.#}% — {outcome}</b>\n{best.Breakdown}";
        string footer;
        if (best.Skipped)
            footer = "Next Stage supplies glued uppers for the tray handoff.";
        else if (canRetry)
            footer = "Retry once with a fresh timer, or keep this score. The higher score counts.";
        else if (freeImprovementResult != null)
            footer = $"First: {freeFirstResult.Score:0.#}%  |  Retry: {freeImprovementResult.Score:0.#}%  |  Best score saved.";
        else if (freeImprovementUsed)
            footer = "Retry ended without a new score. Your first result was saved.";
        else
            footer = "Score locked. Next Stage opens the tray handoff.";
        if (best.CheckpointCapped && !best.Skipped)
            footer += "\nThe saved attempt used the 50% checkpoint-retry cap.";
        if (!canRetry)
            CommitFreeBondingResult();
        if (WorkshopEditablePanels.Instance?.ShowTimedStage("BONDING ASSESSMENT", body, footer,
                "Next Stage", OpenFreeBondingHandoff,
                onRetry: canRetry ? RetryFreeBondingForImprovement : null) != true)
        {
            Debug.LogWarning("Bonding assessment controls are not wired. Saving the result and opening the tray handoff.", this);
            OpenFreeBondingHandoff();
        }
    }

    internal static int RawBondingJoinPenalty(int wrongJoins) => 2 * Mathf.Clamp(wrongJoins, 0, 25);

    private void CommitFreeBondingResult()
    {
        FreeBondingResult best = freeBestResult;
        if (best == null || session.AssessmentTracker.GetResult(WorkshopProcess.BondingAndGluing)?.usesTimedStageRules == true)
            return;
        string details = best.Skipped ? "Bonding skipped. Workshop-supplied uppers used for the tray handoff." :
            best.Breakdown.Replace("\n", "; ") +
            (best.CheckpointCapped ? "; checkpoint retry capped at 50%." : ".");
        session.AssessmentTracker.LockTimedStageScore(WorkshopProcess.BondingAndGluing,
            best.Workflow, best.Time, freeRetries, best.Skipped, details,
            capRetry: best.CheckpointCapped, wrongActions: best.WrongJoins);
        session.RecordEvent("StageScoreLocked", $"Bonding: {best.Score:0.#}%. {details}");
    }

    private void OpenFreeBondingHandoff()
    {
        if (!freeBonding || freeTrayHandoffOpen || freeBestResult == null)
            return;
        CommitFreeBondingResult();
        if (freeBestResult.Skipped)
            SupplyAssistedBondingUppers();
        FinishBondingHandoff(timedAssessmentLocked: true);
        freeTrayHandoffOpen = true;
        CheckFreeBondedTray();
    }

    private void DestroyArchivedFreeUppers()
    {
        foreach (var saved in freeArchivedUppers)
            if (saved.accessory != null)
                Destroy(saved.accessory.gameObject);
        freeArchivedUppers.Clear();
    }

    private void SupplyAssistedBondingUppers()
    {
        ShoeAssemblyStepDefinition finalStep = null;
        foreach (ShoeAssemblyStepDefinition step in session.SelectedShoe.AssemblySteps)
            if (step.ProducesGluedUpper)
                finalStep = step;
        if (finalStep == null)
            return; // The recipe is validated before starting the timer.

        for (int i = 0; i < freeUppers.Count; i++)
        {
            FreeUpper upper = freeUppers[i];
            if (upper.Complete)
                continue;
            Vector3 center = freeZoneBounds.center;
            center.x = Mathf.Lerp(freeZoneBounds.min.x, freeZoneBounds.max.x,
                (i + 0.5f) / freeUppers.Count);
            if (ReplaceFreeInputs(upper, finalStep, center, assisted: true) == null)
                continue;
            foreach (CutPatternPiece cutout in upper.Batch.Pieces)
            {
                if (cutout == null)
                    continue;
                if (upper.Inputs.TryGetValue(cutout.PatternId, out FreePart part))
                    ForgetFreePart(part);
                cutout.gameObject.SetActive(false);
            }
        }
    }

    private void BeginFreeBonding(PatternTray tray)
    {
        if (!session.SelectedShoe.IsAssemblyRecipeValid(out string reason))
        {
            FailAssemblyStep(reason);
            return;
        }
        Transform zone = workSurface.Find($"{EditableGuideRootName}/BondingZone");
        if (!TryGetZoneBounds(zone, out freeZoneBounds))
        {
            FailAssemblyStep("Bonding requires the authored BondingZone mesh.");
            return;
        }

        freeTray = tray;
        freeTray.ProductionItemAccepted += OnFreeBondedTrayItemAccepted;
        assemblySurface = workSurface;
        freeBonding = true;
        freeGuided = WorkshopGuidanceMode.IsGuided;
        started = true;
        completedGlueCoverageTotal = 0f;
        completedGlueZoneCount = 0;
        HidePlacementGuides();
        if (freeGuided)
        {
            freeGuidedZone = CreateGuidedBondingBorder(zone);
            freeToolGuidance = FindFirstObjectByType<WorkshopGuidanceManager>();
        }
        Shader markerShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (markerShader != null)
            freeGluePointMaterial = new Material(markerShader) { name = "Bonding Glue Points" };

        foreach (UpperBatch batch in upperBatches)
        {
            FreeUpper upper = new() { Batch = batch };
            freeUppers.Add(upper);
            RegisterFreeCutouts(upper, restoreTrayPose: false);
        }

        freeCutoutCount = freeParts.Count;
        if (!freeGuided)
            StartFreeBondingAttempt();
        session.RecordEvent("GluingPlacementStarted",
            $"Started free placement for {freeParts.Count} cutouts in BondingZone.");
        RefreshGuidedFreeBonding();
    }

    private Transform CreateGuidedBondingBorder(Transform authoredZone)
    {
        // Follow the authored mesh's edges and rotation. The original filled
        // guide stays hidden; the placement volume still uses its same bounds.
        Bounds mesh = authoredZone.GetComponent<MeshFilter>().sharedMesh.bounds;
        GameObject border = new("BondingZone Border");
        border.transform.SetParent(workSurface, false);
        LineRenderer line = border.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = 4;
        line.widthMultiplier = 0.009f;
        line.numCornerVertices = 2;
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        Vector3 lift = workSurface.up * 0.005f;
        Vector3 min = mesh.min;
        Vector3 max = mesh.max;
        line.SetPositions(new[]
        {
            workSurface.InverseTransformPoint(authoredZone.TransformPoint(new Vector3(min.x, max.y, min.z)) + lift),
            workSurface.InverseTransformPoint(authoredZone.TransformPoint(new Vector3(max.x, max.y, min.z)) + lift),
            workSurface.InverseTransformPoint(authoredZone.TransformPoint(new Vector3(max.x, max.y, max.z)) + lift),
            workSurface.InverseTransformPoint(authoredZone.TransformPoint(new Vector3(min.x, max.y, max.z)) + lift)
        });
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader != null)
        {
            freeGuidedBorderMaterial = new Material(shader) { name = "Guided Bonding Border" };
            freeGuidedBorderMaterial.SetColor("_BaseColor", FreeGuideGreen);
            line.sharedMaterial = freeGuidedBorderMaterial;
        }
        else if (authoredZone.TryGetComponent(out Renderer original))
            line.sharedMaterial = original.sharedMaterial;
        border.SetActive(false);
        return border.transform;
    }

    private void RegisterFreeCutouts(FreeUpper upper, bool restoreTrayPose)
    {
        UpperBatch batch = upper.Batch;
        for (int i = 0; i < batch.Pieces.Count; i++)
        {
            CutPatternPiece cutout = batch.Pieces[i];
            if (restoreTrayPose)
            {
                cutout.gameObject.SetActive(true);
                cutout.ReturnToBondingTrayForRetry(freeTray.transform, freeInitialTrayPoses[cutout]);
            }
            else
            {
                freeInitialTrayPoses.Add(cutout, new Pose(cutout.transform.localPosition, cutout.transform.localRotation));
                cutout.EnableRemovalFromTray();
            }
            FreePart part = RegisterFreePart(upper, cutout.gameObject);
            part.Cutout = cutout;
            part.DisplayName = batch.Names[i];
            upper.Inputs[cutout.PatternId] = part;
        }
    }

    private FreePart RegisterFreePart(FreeUpper upper, GameObject item)
    {
        FreePart part = new() { Upper = upper, Grab = item.GetComponent<XRGrabInteractable>() };
        part.Grab.selectExited.AddListener(OnFreePartReleased);
        freeParts.Add(part);
        return part;
    }

    private void RefreshGuidedFreeBonding(string feedback = null)
    {
        if (!freeBonding || !freeGuided)
            return;
        ClearAssemblyHighlights();
        foreach (PatternGlueZone zone in freeGlueZones)
        {
            if (zone == null)
                continue;
            zone.HideFreeBondingPoints();
            zone.SetFreeBondingPaused(true);
        }

        FreeUpper upper = freeUppers.Find(candidate => !candidate.Complete);
        var recipe = session.SelectedShoe.AssemblySteps;
        if (upper == null || upper.Step >= recipe.Count)
        {
            ClearGuidedFreeBonding();
            return;
        }

        ShoeAssemblyStepDefinition step = recipe[upper.Step];
        FreePart primary = ResolveFreeInput(upper, step.PrimaryInputId);
        FreePart secondary = ResolveFreeInput(upper, step.SecondaryInputId);
        string status = $"{upper.Batch.Side} upper · {step.DisplayName}";
        if (!string.IsNullOrWhiteSpace(feedback))
            status = $"{feedback}\n{status}";

        FreePart nextCutout = primary != null && !primary.HasRestPose ? primary :
                              secondary != null && !secondary.HasRestPose ? secondary : null;
        if (nextCutout != null)
        {
            freeGuidedZone?.gameObject.SetActive(true);
            freeToolGuidance?.SetGuidedBondingToolCue(false);
            HighlightAssemblyPart(nextCutout.Grab.transform, FreeGuideGreen);
            assistantPanel?.ShowHandoff("PLACE A PATTERN", status,
                $"Grab {nextCutout.DisplayName} and release it anywhere in the green BondingZone.");
            return;
        }

        freeGuidedZone?.gameObject.SetActive(false);
        HashSet<FreePart> glueTargets = new();
        foreach (ShoeGlueRequirement requirement in step.GlueRequirements)
        {
            FreePart part = ResolveFreeInput(upper, requirement.TargetInputId);
            if (part == null || !part.Zones.TryGetValue(requirement.GlueZoneId, out PatternGlueZone zone) ||
                zone.IsComplete)
                continue;
            glueTargets.Add(part);
            zone.RevealFreeBondingPoints(freeGluePointMaterial, guided: true);
            zone.SetFreeBondingPaused(false);
        }

        if (!freeGuidedStartedGlue && primary != null && primary.HasRestPose &&
            (secondary == null || secondary.HasRestPose))
        {
            freeGuidedStartedGlue = true;
            session.RecordEvent("GluingFirstPartsReady", "The first required parts are on the BondingZone.");
        }

        if (glueTargets.Count > 0)
        {
            freeToolGuidance?.SetGuidedBondingToolCue(true);
            var labels = new List<string>();
            foreach (FreePart target in glueTargets)
            {
                HighlightAssemblyPart(target.Grab.transform, FreeGuideGreen);
                labels.Add(target.DisplayName);
            }
            assistantPanel?.ShowHandoff("APPLY RUGBY", status,
                $"Dip the Glue Brush into the Rugby. Brush the green glue dots on {string.Join(" and ", labels)}.");
            return;
        }

        freeToolGuidance?.SetGuidedBondingToolCue(false);
        if (primary != null && secondary != null && FreeGlueReady(upper, step))
        {
            HighlightAssemblyPart(primary.Grab.transform, FreeGuideGreen);
            HighlightAssemblyPart(secondary.Grab.transform, FreeGuideGreen);
            assistantPanel?.ShowHandoff("JOIN THE HIGHLIGHTED PARTS", status,
                $"Grab {secondary.DisplayName}, move it over {primary.DisplayName}, then release to join.");
        }
        else if (primary != null && secondary == null && FreeGlueReady(upper, step))
        {
            assistantPanel?.ShowHandoff("FINISHING THE UPPER", status, "Release the assembly onto the table.");
        }
    }

    private void ClearGuidedFreeBonding()
    {
        if (!freeGuided)
            return;
        if (freeGuidedZone != null)
            freeGuidedZone.gameObject.SetActive(false);
        freeToolGuidance?.SetGuidedBondingToolCue(false);
        ClearAssemblyHighlights();
    }

    private void OnFreeBondedTrayItemAccepted(WorkshopTrayItemIdentity item)
    {
        if (item != null && item.Stage == WorkshopTrayItemStage.GluedUpper)
            CheckFreeBondedTray();
    }

    private void CheckFreeBondedTray()
    {
        if (!freeTrayHandoffOpen || freeAllUppersCollected || freeTray == null || freeUppers.Count == 0 ||
            freeTray.CountItems(WorkshopTrayItemStage.GluedUpper) < freeUppers.Count)
            return;
        freeAllUppersCollected = true;
        session.RecordEvent("AllBondedUppersInTray", "All required glued uppers are in the PatternTray.");
        if (freeGuided && !session.StopAfterBondingTrayForTesting)
            assistantPanel?.ShowHandoff("DELIVER THE PATTERN TRAY", "The glued uppers are in the tray.",
                "Grab the PatternTray and release it in the green tray zone on the Stitching Table.");
    }

    private void OnFreePartReleased(SelectExitEventArgs args)
    {
        if (!freeBonding || args.isCanceled || args.interactableObject is not XRGrabInteractable grab ||
            grab.isSelected)
            return;

        FreePart part = freeParts.Find(candidate => candidate.Grab == grab);
        if (part != null && !part.Busy && !part.ReleaseQueued)
        {
            part.ReleaseQueued = true;
            StartCoroutine(ResolveFreePartRelease(part, freeAttemptVersion));
        }
    }

    private IEnumerator ResolveFreePartRelease(FreePart part, int attemptVersion)
    {
        // Let XRI commit its detach pose, and let the tray's ordinary release
        // handler claim a finished upper before we move it onto the worktop.
        yield return null;
        if (attemptVersion != freeAttemptVersion)
            yield break;
        part.ReleaseQueued = false;
        if (!CanRestFreePart(part))
            yield break;
        Transform item = part.Grab.transform;
        if (!TryGetFreeFootprint(item, out Bounds footprint))
            yield break;

        if (part.FinishedUpper != null)
        {
            if (part.FinishedUpper.IsInTray)
                yield break;
            if (freeTray != null && freeTray.IsAboveCollectionZone(workSurface.TransformPoint(footprint.center)))
            {
                freeTray.AcceptAccessory(part.FinishedUpper);
                yield break;
            }
        }
        else if (footprint.center.x >= freeZoneBounds.min.x && footprint.center.x <= freeZoneBounds.max.x &&
                 footprint.center.z >= freeZoneBounds.min.z && footprint.center.z <= freeZoneBounds.max.z)
        {
            FreePart target = FindFreeContact(part, footprint);
            if (target != null && !freeCheckpointOpen && !freeScoreLocked)
            {
                if (TryCombineFreeParts(part, target, out bool wrongJoin))
                    yield break;

                // A first drop is staging, not an attempted join. A correct
                // pair with missing glue is feedback-only, too.
                if (!freeGuided && wrongJoin && part.HasRestPose)
                    freeWrongJoins++;
                if (freeGuided)
                    RefreshGuidedFreeBonding("These parts aren't ready to join yet.");
                else
                    WorkshopUnguidedAssist.FlashFreeBondingRejection(item);
                if (part.HasRestPose)
                {
                    item.SetPositionAndRotation(part.RestPose.position, part.RestPose.rotation);
                    yield break;
                }

                // A first drop has no earlier rest pose. Keep the piece
                // reachable without burying it in the part it was dropped on.
                TryGetFreeFootprint(target.Grab.transform, out Bounds targetFootprint);
                RestPartInBondingZone(part, Mathf.Max(freeZoneBounds.max.y, targetFootprint.max.y));
                yield break;
            }
        }
        RestPartInBondingZone(part, freeZoneBounds.max.y);
    }

    private bool CanRestFreePart(FreePart part) =>
        freeBonding && !part.Busy && part.Grab != null && part.Grab.isActiveAndEnabled &&
        !part.Grab.isSelected;

    private FreePart FindFreeContact(FreePart moving, Bounds footprint)
    {
        // Compare drops in the tabletop's own coordinates, before clamping.
        // Require a meaningful overlap (not a graze or high drop) and check
        // the closest actual contact, not whichever part the recipe expects.
        FreePart nearest = null;
        float bestDistance = float.PositiveInfinity;
        Vector3 scale = workSurface.lossyScale;
        float heightTolerance = 0.075f / Mathf.Max(0.001f, Mathf.Abs(scale.y));
        foreach (FreePart candidate in freeParts)
        {
            if (candidate == moving || !candidate.HasRestPose || !CanRestFreePart(candidate) ||
                (candidate.FinishedUpper != null && candidate.FinishedUpper.IsInTray) ||
                !TryGetFreeFootprint(candidate.Grab.transform, out Bounds target))
                continue;
            if (footprint.min.y > target.max.y + heightTolerance ||
                footprint.max.y < target.min.y - heightTolerance)
                continue;

            float width = Mathf.Min(footprint.max.x, target.max.x) - Mathf.Max(footprint.min.x, target.min.x);
            float depth = Mathf.Min(footprint.max.z, target.max.z) - Mathf.Max(footprint.min.z, target.min.z);
            float smallerArea = Mathf.Min(footprint.size.x * footprint.size.z, target.size.x * target.size.z);
            if (width <= 0f || depth <= 0f || width * depth < smallerArea * 0.30f)
                continue;

            float distance = (workSurface.TransformVector(target.center - footprint.center)).sqrMagnitude;
            if (distance >= bestDistance)
                continue;
            bestDistance = distance;
            nearest = candidate;
        }
        return nearest;
    }

    private bool TryCombineFreeParts(FreePart moving, FreePart target, out bool wrongJoin)
    {
        FreeUpper upper = moving.Upper;
        var recipe = session.SelectedShoe.AssemblySteps;
        wrongJoin = false;
        if (upper.Complete || upper.Step >= recipe.Count)
            return false;
        ShoeAssemblyStepDefinition step = recipe[upper.Step];
        FreePart primary = ResolveFreeInput(upper, step.PrimaryInputId);
        FreePart secondary = ResolveFreeInput(upper, step.SecondaryInputId);
        bool ready = !string.IsNullOrWhiteSpace(step.SecondaryInputId) && FreeGlueReady(upper, step);
        if (!((moving == primary && target == secondary) || (moving == secondary && target == primary)))
        {
            wrongJoin = ready || (upper != target.Upper && IsFreeManualJoinReady(target.Upper));
            return false;
        }
        if (!ready)
            return false;

        Transform anchor = target.Grab.transform;
        TryGetFreeFootprint(anchor, out Bounds contact);
        MarkFreeCutoutPlaced(moving.Cutout);
        freeValidJoins++;
        return ReplaceFreeInputs(upper, step, contact.center) != null;
    }

    private bool IsFreeManualJoinReady(FreeUpper upper)
    {
        var recipe = session.SelectedShoe.AssemblySteps;
        return !upper.Complete && upper.Step < recipe.Count &&
               !string.IsNullOrWhiteSpace(recipe[upper.Step].SecondaryInputId) &&
               FreeGlueReady(upper, recipe[upper.Step]);
    }

    private FreePart ResolveFreeInput(FreeUpper upper, string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;
        if (string.Equals(input, ShoeAssemblyStepDefinition.PreviousResultInputId,
                StringComparison.OrdinalIgnoreCase))
            return upper.Result;
        return upper.Inputs.TryGetValue($"{session.SelectedShoe.ShoeId}_{input}", out FreePart part) ? part : null;
    }

    private bool FreeGlueReady(FreeUpper upper, ShoeAssemblyStepDefinition step)
    {
        foreach (ShoeGlueRequirement requirement in step.GlueRequirements)
        {
            FreePart part = ResolveFreeInput(upper, requirement.TargetInputId);
            if (part == null || !part.Zones.TryGetValue(requirement.GlueZoneId, out PatternGlueZone zone) ||
                !zone.IsComplete)
                return false;
        }
        return true;
    }

    private void ArmFreeGlueOn(FreePart part)
    {
        var recipe = session.SelectedShoe.AssemblySteps;
        for (int i = part.Upper.Step; i < recipe.Count; i++)
        foreach (ShoeGlueRequirement requirement in recipe[i].GlueRequirements)
        {
            // A 'previous_result' requirement belongs to the result of its
            // immediately preceding step, not every intermediate model.
            if ((string.Equals(requirement.TargetInputId, ShoeAssemblyStepDefinition.PreviousResultInputId,
                     StringComparison.OrdinalIgnoreCase) && i != part.Upper.Step) ||
                ResolveFreeInput(part.Upper, requirement.TargetInputId) != part ||
                part.Zones.ContainsKey(requirement.GlueZoneId))
                continue;
            PatternGlueZone zone = PatternGlueZone.EnsureOn(part.Grab.transform).Find(candidate =>
                string.Equals(candidate.ZoneId, requirement.GlueZoneId, StringComparison.OrdinalIgnoreCase));
            if (zone == null || zone.PointCount == 0)
            {
                Debug.LogError($"No usable '{requirement.GlueZoneId}' glue zone on {part.Grab.name}.", part.Grab);
                continue;
            }
            part.Zones.Add(requirement.GlueZoneId, zone);
            freeGlueZones.Add(zone);
            zone.Completed += OnFreeGlueCompleted;
            zone.CoverageChanged += OnFreeGlueProgress;
            zone.ActivateForFreeBonding(requirement.RequiredCoverage);
            zone.SetFreeBondingPaused(freeGuided || freeCheckpointOpen || freeScoreLocked);
            if (!freeGuided && freeGluePointsRevealed)
                zone.RevealFreeBondingPoints(freeGluePointMaterial);
        }
    }

    private void MarkFreeCutoutPlaced(CutPatternPiece cutout)
    {
        if (cutout == null || !placedFreeCutouts.Add(cutout) ||
            freeGluePointsRevealed || placedFreeCutouts.Count < freeCutoutCount)
            return;

        freeGluePointsRevealed = true;
        if (!freeGuided)
        {
            foreach (PatternGlueZone zone in freeGlueZones)
                if (zone != null)
                    zone.RevealFreeBondingPoints(freeGluePointMaterial);
            WorkshopUnguidedAssist.Context("Apply Rugby");
        }
        session.RecordEvent("GluingPlacementCompleted",
            "All cutouts reached the work area.");
    }

    private void OnFreeGlueCompleted(PatternGlueZone zone)
    {
        completedGlueCoverageTotal += zone.CoveragePercent;
        completedGlueZoneCount++;
        session.RecordEvent("GlueZoneCompleted", $"Completed {zone.ZoneId} at {zone.CoveragePercent:0}% coverage.");
        FreePart part = freeParts.Find(candidate => candidate.Zones.ContainsValue(zone));
        if (part != null && part == part.Upper.Result)
            AdvanceFreeFinalSwap(part.Upper);
        RefreshGuidedFreeBonding();
    }

    private void AdvanceFreeFinalSwap(FreeUpper upper)
    {
        var recipe = session.SelectedShoe.AssemblySteps;
        FreePart previous = upper.Result;
        if (upper.Complete || upper.Step >= recipe.Count || previous == null ||
            !CanRestFreePart(previous))
            return;
        ShoeAssemblyStepDefinition step = recipe[upper.Step];
        if (!step.ProducesGluedUpper || !string.IsNullOrWhiteSpace(step.SecondaryInputId) ||
            ResolveFreeInput(upper, step.PrimaryInputId) != previous || !FreeGlueReady(upper, step))
            return;
        previous.Busy = true;
        StartCoroutine(FinishFreeUpperAfterFrame(upper, previous, step));
    }

    private IEnumerator FinishFreeUpperAfterFrame(FreeUpper upper, FreePart previous,
        ShoeAssemblyStepDefinition step)
    {
        // Briefly show the last assembled asset before swapping to the
        // stitch-ready one; never replace a workpiece while it is held.
        yield return new WaitForSeconds(0.35f);
        previous.Busy = false;
        if (CanRestFreePart(previous) && upper.Result == previous &&
            TryGetFreeFootprint(previous.Grab.transform, out Bounds bounds))
            ReplaceFreeInputs(upper, step, bounds.center);
    }

    private GameObject ReplaceFreeInputs(FreeUpper upper, ShoeAssemblyStepDefinition step, Vector3 center,
        bool assisted = false)
    {
        FreePart primary = ResolveFreeInput(upper, step.PrimaryInputId);
        FreePart secondary = ResolveFreeInput(upper, step.SecondaryInputId);
        ForgetFreePart(primary);
        ForgetFreePart(secondary);

        // Reuse the Guided asset/material/scale preparation, not its placement
        // or progression. Each side still owns a separate recipe cursor.
        LoadUpperBatch(upperBatches.IndexOf(upper.Batch));
        WorkshopUnguidedAssist.RestoreFreeBondingMeshColors();
        activeAssemblyOutput = upper.Result != null ? upper.Result.Grab.gameObject : null;
        SpawnAssemblyOutput(step);
        GameObject output = activeAssemblyOutput;
        activeAssemblyOutput = null;
        if (output == null)
            return null;
        if (!step.ProducesGluedUpper)
            PrepareFinalUpperForStitching(output, enableExistingColliders: false);

        FreePart result = RegisterFreePart(upper, output);
        result.DisplayName = $"the {upper.Batch.Side.ToString().ToLowerInvariant()} assembly";
        upper.Result = result;
        upper.Step++;
        if (TryGetFreeFootprint(output.transform, out Bounds outputBounds))
            output.transform.position += workSurface.TransformVector(
                new Vector3(center.x - outputBounds.center.x, 0f, center.z - outputBounds.center.z));

        if (step.ProducesGluedUpper)
        {
            result.FinishedUpper = ConfigureCompletedUpper(output, upper.Batch.Side);
            upper.Complete = true;
            completedGluedUppers.Add(output);
            if (completedGluedUppers.Count == 1 && freeUppers.Count > 1)
                session.RecordEvent("FirstGluedUpperCompleted",
                    $"Completed the {upper.Batch.Side} upper; no set-aside is required.");
        }
        RestPartInBondingZone(result, freeZoneBounds.max.y);
        session.RecordEvent(assisted ? "AssistedBondedUpperSupplied" : "AssemblyStepCompleted",
            $"{step.DisplayName} ({upper.Batch.Side}).");

        if (step.ProducesGluedUpper && freeUppers.TrueForAll(batch => batch.Complete))
        {
            if (freeGuided)
            {
                FinishBondingHandoff();
                freeTrayHandoffOpen = true;
                CheckFreeBondedTray();
            }
            else
                LockFreeBondingScore(skipped: false);
        }
        return output;
    }

    private void RestPartInBondingZone(FreePart part, float surfaceY)
    {
        Transform item = part.Grab.transform;
        // Correct the face and height only. Preserve the user's heading and
        // the drop position anywhere the full footprint already fits.
        if (part.Cutout != null)
            part.Cutout.FlattenForFreeBonding(workSurface);
        if (!TryGetFreeFootprint(item, out Bounds footprint))
            return;
        float scaleY = Mathf.Max(0.001f, Mathf.Abs(workSurface.lossyScale.y));
        Vector3 correction = new(
            NearestInBoundsOffset(footprint.min.x, footprint.max.x, freeZoneBounds.min.x, freeZoneBounds.max.x),
            surfaceY + 0.003f / scaleY - footprint.min.y,
            NearestInBoundsOffset(footprint.min.z, footprint.max.z, freeZoneBounds.min.z, freeZoneBounds.max.z));
        item.position += workSurface.TransformVector(correction);
        part.RestPose = new Pose(item.position, item.rotation);
        part.HasRestPose = true;
        if (part.FinishedUpper == null)
            ArmFreeGlueOn(part);
        MarkFreeCutoutPlaced(part.Cutout);
        if (part == part.Upper.Result && part.FinishedUpper == null)
            AdvanceFreeFinalSwap(part.Upper);
        RefreshGuidedFreeBonding();
    }

    internal static float NearestInBoundsOffset(float min, float max, float zoneMin, float zoneMax)
    {
        float smallest = zoneMin - min;
        float largest = zoneMax - max;
        // An oversize mesh cannot fit; center that axis without rescaling.
        return smallest <= largest ? Mathf.Clamp(0f, smallest, largest) : (smallest + largest) * 0.5f;
    }

    private bool TryGetFreeFootprint(Transform item, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || renderer is LineRenderer || PatternGlueZone.IsGlueMarker(renderer.transform))
                continue;
            Matrix4x4 toSurface = workSurface.worldToLocalMatrix * renderer.localToWorldMatrix;
            Bounds local = renderer.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 point = toSurface.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!found)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    found = true;
                }
                else
                    bounds.Encapsulate(point);
            }
        }
        return found;
    }

    private void ForgetFreePart(FreePart part)
    {
        if (part == null || !freeParts.Remove(part))
            return;
        if (part.Grab != null)
            part.Grab.selectExited.RemoveListener(OnFreePartReleased);
        ClearFreePartGlue(part);
    }

    private void ClearFreePartGlue(FreePart part)
    {
        foreach (PatternGlueZone zone in part.Zones.Values)
        {
            if (zone == null || !freeGlueZones.Remove(zone))
                continue;
            zone.Completed -= OnFreeGlueCompleted;
            zone.CoverageChanged -= OnFreeGlueProgress;
            zone.Deactivate();
        }
        part.Zones.Clear();
    }

    private void EndFreeBonding()
    {
        if (freeTray != null)
            freeTray.ProductionItemAccepted -= OnFreeBondedTrayItemAccepted;
        ClearGuidedFreeBonding();
        if (freeGuidedZone != null)
            Destroy(freeGuidedZone.gameObject);
        if (freeGuidedBorderMaterial != null)
            Destroy(freeGuidedBorderMaterial);
        freeBonding = false;
        freeTimerRunning = freeCheckpointOpen = false;
        for (int i = freeParts.Count - 1; i >= 0; i--)
            ForgetFreePart(freeParts[i]);
        freeUppers.Clear();
        freeInitialTrayPoses.Clear();
        DestroyArchivedFreeUppers();
        freeGlueZones.Clear();
        placedFreeCutouts.Clear();
        freeGluePointsRevealed = false;
        if (freeGluePointMaterial != null)
        {
            Destroy(freeGluePointMaterial);
            freeGluePointMaterial = null;
        }
    }
}
