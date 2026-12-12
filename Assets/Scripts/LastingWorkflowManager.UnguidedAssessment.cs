using System;
using System.Linq;
using UnityEngine;

public sealed partial class LastingWorkflowManager
{
    private sealed class LastingAttemptResult
    {
        public float Left, Right, TimePoints, ActiveSeconds;
        public int Mistakes;
        public bool Skipped;
        public float Workflow => Left + Right;
        public float Score => Workflow + TimePoints;
        public string ActiveTime => $"{(int)ActiveSeconds / 60}:{(int)ActiveSeconds % 60:00}";
        public string Breakdown =>
            $"Workflow: {Workflow:0.#}/50  |  Time: {TimePoints:0.#}/50\n" +
            $"Left: {Left:0.#}/25  |  Right: {Right:0.#}/25\n" +
            $"Active time: {ActiveTime}  |  Rejected attempts: {Mistakes}";
    }

    private sealed class LastingRetrySide
    {
        public Transform AssemblyTemplate, FinalTemplate;
        public Transform Outsole, OutsoleParent;
        public Vector3 OutsolePosition, OutsoleScale;
        public Quaternion OutsoleRotation;
        public bool OutsoleActive;
    }

    private Transform lastingAssessmentStorage;
    private LastingRetrySide leftLastingRetry, rightLastingRetry;
    private PatternTray assessmentLastingTray;
    private Transform firstLastingLeft, firstLastingRight;
    private LastingAttemptResult firstLastingResult, bestLastingResult, retryLastingResult;
    private float lastingActiveSeconds, lastingCheckpointOpenedAt;
    private bool lastingClockRunning, lastingCheckpointUsed, lastingCheckpointOpen;
    private bool lastingRetryUsed, lastingReviewOpen, lastingHandoffAuthorized;
    private bool LastingAssessmentPaused => lastingCheckpointOpen || lastingReviewOpen;

    private void SetupUnguidedLastingAssessment()
    {
        if (lastingAssessmentStorage != null) return;
        var storage = new GameObject("Unguided Lasting Retry Templates");
        storage.SetActive(false);
        storage.transform.SetParent(transform, true);
        lastingAssessmentStorage = storage.transform;
        assessmentLastingTray = FindObjectsByType<PatternTray>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(candidate => candidate.CountItems(WorkshopTrayItemStage.StitchedUpper) >= 2)
            ?? FindFirstObjectByType<PatternTray>();
        leftLastingRetry = CaptureLastingRetrySide(lastingLeft, finalShoeAsset, false);
        rightLastingRetry = CaptureLastingRetrySide(lastingRight, finalRightShoeAsset, true);
    }

    private LastingRetrySide CaptureLastingRetrySide(Transform assembly, Transform final, bool right)
    {
        var result = new LastingRetrySide
        {
            AssemblyTemplate = CopyLastingTemplate(assembly),
            FinalTemplate = CopyLastingTemplate(final),
            Outsole = ResolveOutsolePickup(right, final)
        };
        if (result.Outsole != null)
        {
            result.OutsoleParent = result.Outsole.parent;
            result.OutsolePosition = result.Outsole.localPosition;
            result.OutsoleRotation = result.Outsole.localRotation;
            result.OutsoleScale = result.Outsole.localScale;
            result.OutsoleActive = result.Outsole.gameObject.activeSelf;
        }
        return result;
    }

    private Transform CopyLastingTemplate(Transform source)
    {
        if (source == null) return null;
        Transform copy = Instantiate(source, lastingAssessmentStorage, true);
        copy.name = source.name;
        copy.gameObject.SetActive(false);
        return copy;
    }

    private static Transform RestoreLastingTemplate(Transform template)
    {
        if (template == null) return null;
        Transform copy = Instantiate(template, (Transform)null, true);
        copy.name = template.name;
        return copy;
    }

    private void StartUnguidedLastingClock()
    {
        if (lastingAssessmentStorage == null || lastingClockRunning) return;
        lastingClockRunning = true;
        session?.RecordEvent("LastingTimerStarted", "First upper fit validated; active-time clock started.");
    }

    private bool UpdateUnguidedLastingAssessment()
    {
        if (lastingAssessmentStorage == null || session?.CurrentProcess != WorkshopProcess.Lasting)
            return false;
        if (LastingAssessmentPaused) return true;
        if (!lastingClockRunning || IsWaitingOnlyForDrying()) return false;
        lastingActiveSeconds += Time.unscaledDeltaTime;
        if (lastingCheckpointUsed || lastingActiveSeconds < UnguidedLastingScoreRules.CheckpointSeconds)
            return false;

        lastingCheckpointUsed = true;
        lastingCheckpointOpen = true;
        lastingCheckpointOpenedAt = Time.time;
        PauseLastingGlue(true);
        CancelUnguidedStretch();
        pairClawNail = null;
        clawOwner = null;
        string label = lastingRetryUsed ? "Keep Previous Result" : "Skip Stage";
        Action skip = lastingRetryUsed ? KeepPreviousLastingResult : CanSupplyLastingPair ? SkipFirstLastingAttempt : null;
        string footer = lastingRetryUsed
            ? $"Keep your saved {firstLastingResult.Score:0.#}% and original pair, or continue the retry."
            : skip != null ? "Continue, or skip for 0% and use a workshop-supplied pair."
            : "Continue Lasting. This shoe has no assisted pair available.";
        if (WorkshopEditablePanels.Instance?.ShowTimedStage("LASTING CHECKPOINT",
                "The pair is not complete after 4:30 of active work.", footer,
                "Continue Lasting", ContinueLastingAttempt, onSkip: skip, skipLabel: label) != true)
            ContinueLastingAttempt();
        return lastingCheckpointOpen;
    }

    private bool CanSupplyLastingPair =>
        assessmentLastingTray != null && leftLastingRetry?.FinalTemplate != null && rightLastingRetry?.FinalTemplate != null;

    private bool IsWaitingOnlyForDrying()
    {
        UnguidedPreparation left = unguidedLeftMount?.Preparation;
        UnguidedPreparation right = unguidedRightMount?.Preparation;
        return (left?.RackState == PairRackState.Drying || right?.RackState == PairRackState.Drying) &&
            IsDryingOrFinished(left) && IsDryingOrFinished(right);
    }

    private static bool IsDryingOrFinished(UnguidedPreparation prep) =>
        prep?.RackState == PairRackState.Drying || prep?.Finish?.Step == PairFinishStep.Done;

    private void PauseLastingGlue(bool paused)
    {
        unguidedLeftMount?.Preparation?.Glue?.SetFreeBondingPaused(paused);
        unguidedRightMount?.Preparation?.Glue?.SetFreeBondingPaused(paused);
        LeftFinish?.Glue?.SetFreeBondingPaused(paused);
        RightFinish?.Glue?.SetFreeBondingPaused(paused);
        if (dryingTickSource != null)
        {
            if (paused) dryingTickSource.Pause();
            else dryingTickSource.UnPause();
        }
    }

    private void ContinueLastingAttempt()
    {
        if (!lastingCheckpointOpen) return;
        float pausedSeconds = Time.time - lastingCheckpointOpenedAt;
        OffsetDryingForCheckpoint(unguidedLeftMount?.Preparation, pausedSeconds);
        OffsetDryingForCheckpoint(unguidedRightMount?.Preparation, pausedSeconds);
        lastingCheckpointOpen = false;
        PauseLastingGlue(false);
    }

    private static void OffsetDryingForCheckpoint(UnguidedPreparation prep, float seconds)
    {
        if (prep?.RackState == PairRackState.Drying) prep.RackStarted += seconds;
    }

    internal void NoteLastingMistake(WorkshopShoeSide side, int checkpoint)
    {
        if (lastingAssessmentStorage == null || LastingAssessmentPaused ||
            session?.CurrentProcess != WorkshopProcess.Lasting || checkpoint < 0 || checkpoint >= 5)
            return;
        UnguidedMount mount = side == WorkshopShoeSide.Left ? unguidedLeftMount :
            side == WorkshopShoeSide.Right ? unguidedRightMount : null;
        if (mount == null) return;
        mount.AssessmentMistakes[checkpoint]++;
        session.RecordEvent("LastingValidatedMistake", $"{side}, checkpoint {checkpoint + 1}.");
    }

    private static float ScoreLastingSide(UnguidedMount mount)
    {
        if (mount == null) return 0f;
        UnguidedPreparation prep = mount.Preparation;
        UnguidedFinish finish = prep?.Finish;
        float points = 0f;
        if (mount.MidsoleInstalled) points += ScoreLastingCheckpoint(mount, 0);
        if (prep?.CanNail == true) points += ScoreLastingCheckpoint(mount, 1);
        if (prep?.IsReady == true) points += ScoreLastingCheckpoint(mount, 2);
        if (finish != null && finish.Step != PairFinishStep.Nails) points += ScoreLastingCheckpoint(mount, 3);
        if (finish?.Step == PairFinishStep.Done) points += ScoreLastingCheckpoint(mount, 4);
        return points;
    }

    private static float ScoreLastingCheckpoint(UnguidedMount mount, int checkpoint) =>
        UnguidedLastingScoreRules.WorkflowPoints(mount.AssessmentMistakes[checkpoint]);

    private void ReviewUnguidedLastingAttempt()
    {
        lastingClockRunning = false;
        WorkshopUnguidedAssist.PairLastingHint(null, null, null);
        var attempt = new LastingAttemptResult
        {
            Left = ScoreLastingSide(unguidedLeftMount),
            Right = ScoreLastingSide(unguidedRightMount),
            TimePoints = UnguidedLastingScoreRules.TimePoints(lastingActiveSeconds),
            ActiveSeconds = lastingActiveSeconds,
            Mistakes = unguidedLeftMount.AssessmentMistakes.Sum() + unguidedRightMount.AssessmentMistakes.Sum()
        };
        if (!lastingRetryUsed)
            firstLastingResult = bestLastingResult = attempt;
        else
        {
            retryLastingResult = attempt;
            if (UnguidedLastingScoreRules.UseRetry(firstLastingResult.Score, attempt.Score, retrySkipped: false))
                bestLastingResult = attempt;
            else
            {
                RestoreOriginalLastedPair();
                bestLastingResult = firstLastingResult;
            }
        }
        ShowLastingResult();
    }

    private bool CanRetryLasting =>
        bestLastingResult != null &&
        UnguidedLastingScoreRules.CanRetry(bestLastingResult.Score, bestLastingResult.Skipped, lastingRetryUsed) &&
        CanSupplyLastingPair &&
        LeftFinish?.Output != null && RightFinish?.Output != null &&
        unguidedLeftMount.ConsumedUpper != null && unguidedRightMount.ConsumedUpper != null &&
        leftLastingRetry.AssemblyTemplate != null && rightLastingRetry.AssemblyTemplate != null;

    private void ShowLastingResult()
    {
        lastingReviewOpen = true;
        LastingAttemptResult result = bestLastingResult;
        bool canRetry = CanRetryLasting;
        bool passed = result.Score >= UnguidedLastingScoreRules.PassingScore;
        float shownScore = passed ? result.Score : Mathf.Floor(result.Score * 10f) / 10f;
        string body = result.Skipped ? "<b>0% — Skipped</b>" :
            $"<b>{shownScore:0.#}% — {(passed ? "Passed" : "Below passing")}</b>\n{result.Breakdown}";
        string footer = result.Skipped ? "Next Stage sends a workshop-supplied pair in the tray." :
            canRetry ? "Retry both shoes once, or keep this result. The higher score counts." :
            retryLastingResult != null
                ? $"First: {firstLastingResult.Score:0.#}%  |  Retry: {retryLastingResult.Score:0.#}%  |  Best kept."
                : lastingRetryUsed ? "Retry ended. Original score and pair restored." :
            "Score locked. Next Stage opens the tray handoff.";
        var panels = WorkshopEditablePanels.Instance;
        if (panels?.ShowTimedStage("LASTING ASSESSMENT", body, footer, "Next Stage", AuthorizeLastingHandoff,
                canRetry ? RetryUnguidedLasting : null) != true &&
            panels?.ShowTimedStage("LASTING ASSESSMENT", body, footer, "Next Stage", AuthorizeLastingHandoff) != true)
            AuthorizeLastingHandoff();
    }

    private void RetryUnguidedLasting()
    {
        if (!CanRetryLasting) return;
        Transform leftInput = unguidedLeftMount.ConsumedUpper;
        Transform rightInput = unguidedRightMount.ConsumedUpper;
        firstLastingLeft = LeftFinish.Output;
        firstLastingRight = RightFinish.Output;
        ArchiveFirstLastedShoe(firstLastingLeft);
        ArchiveFirstLastedShoe(firstLastingRight);
        ClearLastingAttemptWorkpieces(keepLeft: firstLastingLeft, keepRight: firstLastingRight);

        lastingLeft = RestoreLastingTemplate(leftLastingRetry.AssemblyTemplate);
        lastingRight = RestoreLastingTemplate(rightLastingRetry.AssemblyTemplate);
        ConfigureFinalShoeReference(RestoreLastingTemplate(leftLastingRetry.FinalTemplate));
        finalRightShoeAsset = RestoreLastingTemplate(rightLastingRetry.FinalTemplate);
        installedMidsole = FindDescendant(lastingLeft, "Midsole");
        finishedStretchContainer = FindDescendant(lastingLeft, "StretchPointsFinished");
        BindLastingAssemblyDetails(lastingLeft);
        RestoreLastingOutsolePickup(leftLastingRetry);
        RestoreLastingOutsolePickup(rightLastingRetry);
        RestoreStitchedInput(leftInput);
        RestoreStitchedInput(rightInput);
        assessmentLastingTray.SnapTo(assessmentLastingTray.transform, assessmentLastingTray.transform.position,
            unlockStitchedUppers: true, keepExactPose: true);

        lastingRetryUsed = true;
        lastingReviewOpen = false;
        lastingClockRunning = lastingCheckpointOpen = lastingCheckpointUsed = false;
        lastingActiveSeconds = 0f;
        pairOutsoleSlotAxis = Vector3.zero;
        nextPairHintRefresh = 0f;
        session.RecordEvent("StageRetried", "Lasting restarted with both stitched uppers and a fresh timer.");
        session.RecordEvent("LastingAttemptReset", "Lasting checklist reset for the retry.");
        BeginUnguidedPairFitting();
    }

    private void RestoreStitchedInput(Transform upper)
    {
        var accessory = upper.GetComponent<WorkshopTrayAccessory>();
        accessory.DetachForWorkshopRetry(null);
        upper.gameObject.SetActive(true);
        assessmentLastingTray.AcceptAccessory(accessory);
    }

    private void ArchiveFirstLastedShoe(Transform shoe)
    {
        var accessory = shoe.GetComponent<WorkshopTrayAccessory>();
        accessory.DetachForWorkshopRetry(lastingAssessmentStorage);
        shoe.gameObject.SetActive(false);
    }

    private static void RestoreLastingOutsolePickup(LastingRetrySide side)
    {
        if (side.Outsole == null) return;
        side.Outsole.SetParent(side.OutsoleParent, false);
        side.Outsole.SetLocalPositionAndRotation(side.OutsolePosition, side.OutsoleRotation);
        side.Outsole.localScale = side.OutsoleScale;
        side.Outsole.gameObject.SetActive(side.OutsoleActive);
        ConfigureGrab(side.Outsole.gameObject).enabled = side.OutsoleActive;
    }

    private void KeepPreviousLastingResult()
    {
        if (!lastingCheckpointOpen || !lastingRetryUsed || firstLastingResult == null) return;
        lastingClockRunning = lastingCheckpointOpen = false;
        RestoreOriginalLastedPair();
        bestLastingResult = firstLastingResult;
        ShowLastingResult();
    }

    private void RestoreOriginalLastedPair()
    {
        ClearLastingAttemptWorkpieces(firstLastingLeft, firstLastingRight);
        ParkAssessmentShoe(firstLastingLeft);
        ParkAssessmentShoe(firstLastingRight);
        firstLastingLeft = firstLastingRight = null;
    }

    private void ParkAssessmentShoe(Transform shoe)
    {
        shoe.SetParent(null, true);
        shoe.gameObject.SetActive(true);
        assessmentLastingTray.AcceptAccessory(shoe.GetComponent<WorkshopTrayAccessory>());
    }

    private void SkipFirstLastingAttempt()
    {
        if (!lastingCheckpointOpen || lastingRetryUsed || !CanSupplyLastingPair) return;
        lastingClockRunning = lastingCheckpointOpen = false;
        ClearLastingAttemptWorkpieces(null, null);
        bestLastingResult = new LastingAttemptResult { Skipped = true, ActiveSeconds = lastingActiveSeconds };
        ShowLastingResult();
    }

    private void ClearLastingAttemptWorkpieces(Transform keepLeft, Transform keepRight)
    {
        Transform leftOutput = LeftFinish?.Output;
        Transform rightOutput = RightFinish?.Output;
        Transform leftShoe = unguidedLeftMount?.Assembly;
        Transform rightShoe = unguidedRightMount?.Assembly;
        HideStitchedInput(unguidedLeftMount);
        HideStitchedInput(unguidedRightMount);
        UnbindUnguidedFitting();
        AttachActiveLastingGrab(null);
        if (dryingTickSource != null) dryingTickSource.Stop();
        if (midsoleDispenser != null) midsoleDispenser.enabled = false;
        if (midsoleGrab != null) midsoleGrab.selectExited.RemoveListener(OnMidsoleReleased);
        if (midsoleSource != null && midsoleSource != authoredMidsoleSource)
        {
            midsoleSource.gameObject.SetActive(false);
            Destroy(midsoleSource.gameObject);
        }
        midsoleSource = null;
        midsoleGrab = null;
        midsoleDispensing = unguidedMidsoleDropQueued = false;
        foreach (Transform item in new[] { leftOutput, rightOutput, leftShoe, rightShoe, finalShoeAsset, finalRightShoeAsset }.Distinct())
        {
            if (item == null || item == keepLeft || item == keepRight) continue;
            if (item.TryGetComponent(out WorkshopTrayAccessory accessory)) accessory.DetachForWorkshopRetry(null);
            item.gameObject.SetActive(false);
            Destroy(item.gameObject);
        }
        unguidedLeftMount = unguidedRightMount = null;
    }

    private void HideStitchedInput(UnguidedMount mount)
    {
        if (mount == null) return;
        Transform upper = mount.ConsumedUpper != null
            ? mount.ConsumedUpper
            : FindTaggedStitchedUpper(mount.Side, includeTray: true);
        if (upper == null) return;
        if (upper.TryGetComponent(out WorkshopTrayAccessory accessory))
            accessory.DetachForWorkshopRetry(null);
        upper.gameObject.SetActive(false);
    }

    private void AuthorizeLastingHandoff()
    {
        if (lastingHandoffAuthorized || bestLastingResult == null ||
            session?.CurrentProcess != WorkshopProcess.Lasting) return;
        lastingHandoffAuthorized = true;
        LastingAttemptResult result = bestLastingResult;
        if (result.Skipped)
        {
            Transform left = RestoreLastingTemplate(leftLastingRetry.FinalTemplate);
            Transform right = RestoreLastingTemplate(rightLastingRetry.FinalTemplate);
            assessmentLastingTray.AcceptAccessory(RegisterLastedShoe(left, WorkshopShoeSide.Left));
            assessmentLastingTray.AcceptAccessory(RegisterLastedShoe(right, WorkshopShoeSide.Right));
        }

        string details = result.Skipped ? "Lasting skipped. Workshop-supplied pair in the Pattern Tray." :
            result.Breakdown.Replace("\n", "; ");
        session.AssessmentTracker.LockTimedStageScore(WorkshopProcess.Lasting, result.Workflow * 2f,
            result.TimePoints * 2f, lastingRetryUsed ? 1 : 0, result.Skipped, details,
            capRetry: false, wrongActions: result.Mistakes);
        session.RecordEvent("StageScoreLocked", $"Lasting: {result.Score:0.#}%. {details}");
        stage = Stage.LastingComplete;
        lastingReviewOpen = false;
        WorkshopUnguidedAssist.PairLastingHint(null, null, null);
        if (result.Skipped)
            session.TryAdvanceSkippedProcess(WorkshopProcess.Lasting, details);
        else
            session.TryCompleteCurrentProcess(true, "Bring both lasted shoes in the Pattern Tray to Finishing.");
    }

    private void DisposeUnguidedLastingAssessment()
    {
        if (lastingAssessmentStorage == null) return;
        Destroy(lastingAssessmentStorage.gameObject);
        lastingAssessmentStorage = null;
        lastingClockRunning = lastingCheckpointOpen = lastingReviewOpen = false;
    }
}
