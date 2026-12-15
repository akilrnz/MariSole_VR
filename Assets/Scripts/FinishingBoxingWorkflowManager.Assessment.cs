using System;
using UnityEngine;

public sealed partial class FinishingBoxingWorkflowManager
{
    [Flags]
    private enum FinishingMilestone { Brushing = 1, Polishing = 2, Insole = 4, Lacing = 8 }

    private const float FinishingPassingScore = 50f;
    private const float FinishingFullTimeSeconds = 180f;
    private const float FinishingCheckpointSeconds = 240f;
    private const float FinishingWorkflowFloor = 25f;
    private readonly FinishingMilestone[] finishingMilestones = new FinishingMilestone[2];
    private int finishingWrongEyelets, finishingLacePasses;
    private bool finishingCheckpointUsed, finishingCheckpointOpen, finishingRetryUsed, finishingReviewOpen;
    private double finishingCheckpointOpenedAt;
    private FinishingResult firstFinishingResult, retryFinishingResult, bestFinishingResult;
    private bool useFirstFinishingPreview;
    internal bool FinishingCheckpointOpen => finishingCheckpointOpen;

    private sealed class FinishingResult
    {
        public float Workflow, Time;
        public int WrongEyelets;
        public string Breakdown;
        public bool Skipped;
        public float Score => WorkshopTimedStageRules.FinalScore(Workflow, Time, capRetry: false);
    }

    private void ResetFinishingAssessment()
    {
        finishingWrongEyelets = finishingLacePasses = 0;
        Array.Clear(finishingMilestones, 0, finishingMilestones.Length);
        latchedWrongEyelet = null;
        finishingCheckpointUsed = finishingCheckpointOpen = false;
    }

    private bool CheckFinishingTimeLimit()
    {
        if (finishingCheckpointOpen) return true;
        if (!finishingClockRunning || finishingCheckpointUsed ||
            WorkshopSettingsMenu.ActiveClock - finishingStartedAt < FinishingCheckpointSeconds) return false;

        finishingCheckpointUsed = finishingCheckpointOpen = true;
        finishingCheckpointOpenedAt = WorkshopSettingsMenu.ActiveClock;
        string footer = finishingRetryUsed
            ? $"Continue the retry, or keep your saved first result ({firstFinishingResult.Score:0.#}%)."
            : "Continue this attempt, or skip Finishing & Boxing for 0%.";
        if (WorkshopEditablePanels.Instance?.ShowTimedStage("FINISHING CHECKPOINT",
                "The pair is not boxed after 4:00.", footer,
                "Continue", ContinueFinishingAttempt, onSkip: SkipFinishingAttempt,
                skipLabel: finishingRetryUsed ? "Keep First Result" : "Skip Stage") != true)
            ContinueFinishingAttempt();
        return finishingCheckpointOpen;
    }

    private void ContinueFinishingAttempt()
    {
        if (!finishingCheckpointOpen) return;
        finishingStartedAt += WorkshopSettingsMenu.ActiveClock - finishingCheckpointOpenedAt;
        finishingCheckpointOpen = false;
        hasLastToolPosition = hasLaceTipSample = false;
        if (HasParallelFinishing)
            foreach (FinishingLane work in parallelFinishingLanes)
            {
                work.HasLastToolPosition = false;
                work.HasLaceTipSample = false;
            }
    }

    private void SkipFinishingAttempt()
    {
        if (!finishingCheckpointOpen) return;
        // Exclude checkpoint reading time from the attempt log as well.
        ContinueFinishingAttempt();
        StopUnguidedFinishingTiming(record: true);
        CleanUpParallelFinishing();
        StopShoeLacing();
        ClearFingerCream();
        StopShoeBrushSound();
        stage = Stage.InsoleComplete;
        if (leftWorkGuide != null) leftWorkGuide.SetActive(false);
        if (rightWorkGuide != null) rightWorkGuide.SetActive(false);
        if (finishingTray != null) finishingTray.ProductionItemAccepted -= OnFinishedShoeReturned;
        GetComponent<BoxingWorkflowManager>()?.StopBoxingAttempt();
        if (finishingRetryUsed)
        {
            bestFinishingResult = firstFinishingResult;
            useFirstFinishingPreview = true;
            session.RecordEvent("FinishingRetrySkipped", "First score and breakdown restored.");
        }
        else
        {
            bestFinishingResult = new FinishingResult { Skipped = true, Breakdown = "Skipped before the pair was boxed." };
            session.RecordEvent("FinishingSkipped", "First attempt skipped for 0%.");
        }
        ShowFinishingResult();
    }

    private void MarkFinishingMilestone(FinishingMilestone step)
    {
        if (!finishingClockRunning) return;
        int shoe = activeFinishingSide == WorkshopShoeSide.Right ? 1 : 0;
        finishingMilestones[shoe] |= step;
    }

    private float FinishingMilestonePoints(FinishingMilestone step, float maximum)
    {
        int done = ((finishingMilestones[0] & step) != 0 ? 1 : 0) +
                   ((finishingMilestones[1] & step) != 0 ? 1 : 0);
        return maximum * done / (finishingPair ? 2f : 1f);
    }

    private void RecordFinishingLacePass()
    {
        if (finishingClockRunning) finishingLacePasses++;
    }

    private void CheckFinishingWrongEyelet(Vector3 tip, Vector3 previous, float distanceToCorrect, float correctRadius)
    {
        if (latchedWrongEyelet != null)
        {
            // One deduction for one push, even if the lace remains at that hole.
            if ((tip - latchedWrongEyelet.position).sqrMagnitude < 0.018f * 0.018f) return;
            latchedWrongEyelet = null;
        }
        if (!finishingClockRunning || !HasSixRowRoute || !hasLaceTipSample || distanceToCorrect <= correctRadius ||
            previous.y - tip.y < 0.001f) return;

        Transform nearest = null;
        float nearestDistance = 0.007f;
        foreach (var row in laceRows)
        {
            TestEyelet(row.EyeletA);
            TestEyelet(row.EyeletB);
        }
        if (nearest == null) return;

        latchedWrongEyelet = nearest;
        finishingWrongEyelets++;
        session?.RecordEvent("FinishingWrongEyelet", $"{CurrentLaceLabel}: inserted toward the wrong eyelet.");
        FlashFinishingWrongEyelet(nearest.position);

        void TestEyelet(Transform target)
        {
            if (target == laceEyeletA || target == null) return;
            float distance = Vector3.Distance(tip, target.position);
            // Require an approach from above and real entry into the small zone.
            // Passing over the hole or moving within it does not count.
            if (distance >= nearestDistance || previous.y <= target.position.y + 0.004f ||
                Vector3.Distance(previous, target.position) <= 0.007f) return;
            nearest = target;
            nearestDistance = distance;
        }
    }

    private void FlashFinishingWrongEyelet(Vector3 position)
    {
        if (wrongEyeletFlash == null)
        {
            wrongEyeletFlash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            wrongEyeletFlash.name = "Wrong Eyelet Flash";
            Collider collider = wrongEyeletFlash.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            wrongEyeletFlash.transform.localScale = Vector3.one * 0.014f;
            GluingPatternSlot.SetGuideColor(wrongEyeletFlash.GetComponent<Renderer>(), new Color(1f, 0.10f, 0.08f, 0.72f));
        }
        wrongEyeletFlash.transform.position = position;
        wrongEyeletFlash.SetActive(true);
        wrongEyeletFlashUntil = Time.unscaledTime + 0.22f;
    }

    private void ClearFinishingEyeletFlash(bool dispose)
    {
        if (wrongEyeletFlash == null) return;
        if (!dispose && Time.unscaledTime < wrongEyeletFlashUntil) return;
        wrongEyeletFlash.SetActive(false);
        if (!dispose) return;
        Destroy(wrongEyeletFlash.GetComponent<Renderer>().sharedMaterial);
        Destroy(wrongEyeletFlash);
        wrongEyeletFlash = null;
    }

    internal bool ShowUnguidedFinishingAssessment()
    {
        if (WorkshopGuidanceMode.IsGuided || !finishingClockRunning ||
            session?.CurrentProcess != WorkshopProcess.FinishingAndBoxing) return false;

        float elapsed = Mathf.Max(0f, (float)(WorkshopSettingsMenu.ActiveClock - finishingStartedAt));
        StopUnguidedFinishingTiming(record: true);
        float brushing = FinishingMilestonePoints(FinishingMilestone.Brushing, 10f);
        float polishing = FinishingMilestonePoints(FinishingMilestone.Polishing, 10f);
        float insole = FinishingMilestonePoints(FinishingMilestone.Insole, 5f);
        float lacing = FinishingMilestonePoints(FinishingMilestone.Lacing, 15f);
        const float boxing = 10f; // This callback is reached only after a valid lid close.
        float earned = brushing + polishing + insole + lacing + boxing;
        // Keep the existing one-point deduction against the workflow subtotal,
        // rather than clipping it at the lacing category's 15-point value.
        float deduction = Mathf.Min(finishingWrongEyelets, Mathf.Max(0f, earned - FinishingWorkflowFloor));
        float workflow = (earned - deduction) * 2f;
        float time = WorkshopTimedStageRules.TimeScore(elapsed, FinishingFullTimeSeconds);
        int seconds = Mathf.FloorToInt(elapsed);
        string breakdown = $"Workflow: {workflow * 0.5f:0.#}/50  |  Time: {time * 0.5f:0.#}/50\n" +
            $"Brushing {brushing:0.#}/10  |  Polishing {polishing:0.#}/10  |  Insole {insole:0.#}/5\n" +
            $"Lacing {lacing:0.#}/15  |  Boxing {boxing:0.#}/10\n" +
            $"Elapsed: {seconds / 60}:{seconds % 60:00}  |  Wrong eyelets: {finishingWrongEyelets} (−{deduction:0.#} pts)";
        var result = new FinishingResult { Workflow = workflow, Time = time, WrongEyelets = finishingWrongEyelets, Breakdown = breakdown };
        if (!finishingRetryUsed) firstFinishingResult = bestFinishingResult = result;
        else
        {
            retryFinishingResult = result;
            useFirstFinishingPreview = firstFinishingResult.Score >= result.Score;
            bestFinishingResult = useFirstFinishingPreview ? firstFinishingResult : result;
        }
        session.RecordEvent("FinishingAttemptScored", $"{result.Score:0.#}%. {breakdown}\nLace passes: {finishingLacePasses}.");
        ShowFinishingResult();
        return true;
    }

    private bool CanRetryFinishing =>
        !finishingRetryUsed && firstFinishingResult != null && firstFinishingResult.Score < FinishingPassingScore &&
        CanRestoreFinishingInputs && GetComponent<BoxingWorkflowManager>()?.CanResetBoxingAttempt == true;

    private void ShowFinishingResult()
    {
        finishingReviewOpen = true;
        FinishingResult result = bestFinishingResult;
        float score = result.Score;
        bool passed = score >= FinishingPassingScore;
        // Don't round a below-passing score into a displayed passing score.
        float shownScore = passed ? score : Mathf.Floor(score * 10f) / 10f;
        string body = $"<b>{shownScore:0.#}% — {(result.Skipped ? "Skipped" : passed ? "Passed" : "Below passing")}</b>\n{result.Breakdown}";
        string footer = CanRetryFinishing ? "Retry once without a cap, or keep this result." :
            retryFinishingResult != null ? "The higher score and its original breakdown were kept." :
            finishingRetryUsed ? "The first score and breakdown were kept." : "View your results for the full workshop.";
        if (WorkshopEditablePanels.Instance?.ShowTimedStage("FINISHING & BOXING ASSESSMENT",
                body, footer, "View Overall", FinishScoredWorkshop,
                CanRetryFinishing ? RetryFinishingAttempt : null) != true)
            CuttingAssessmentPanel.ShowStageAction("FINISHING & BOXING ASSESSMENT",
                body, footer, "View Overall", FinishScoredWorkshop);
    }

    private void RetryFinishingAttempt()
    {
        if (!finishingReviewOpen || !CanRetryFinishing) return;
        finishingReviewOpen = false;
        finishingRetryUsed = true;
        SaveFirstBoxedPairPreview();
        GetComponent<BoxingWorkflowManager>().ResetBoxingAttempt();
        RestoreFinishingInputs();
        session.RecordEvent("FinishingRetryStarted", "The pair and finishing station were reset. First score retained.");
    }

    private void FinishScoredWorkshop()
    {
        if (!finishingReviewOpen || session?.CurrentProcess != WorkshopProcess.FinishingAndBoxing) return;
        finishingReviewOpen = false;
        FinishingResult result = bestFinishingResult;
        session.AssessmentTracker?.LockTimedStageScore(WorkshopProcess.FinishingAndBoxing, result.Workflow,
            result.Time, finishingRetryUsed ? 1 : 0, result.Skipped, result.Breakdown,
            capRetry: false, wrongActions: result.WrongEyelets);
        session.RecordEvent("FinishingAssessmentLocked", $"{result.Score:0.#}%. {result.Breakdown}");
        Transform left = result.Skipped ? null : useFirstFinishingPreview ? firstBoxedLeft : finishingShoeLeft;
        Transform right = result.Skipped ? null : useFirstFinishingPreview ? firstBoxedRight : finishingShoeRight;
        var boxing = GetComponent<BoxingWorkflowManager>() ?? gameObject.AddComponent<BoxingWorkflowManager>();
        boxing.ShowAssessedOverall(session, left, right, result.Skipped);
    }
}
