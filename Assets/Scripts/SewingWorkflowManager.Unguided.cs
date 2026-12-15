using System.Collections.Generic;
using UnityEngine;

public sealed partial class SewingWorkflowManager
{
    private sealed class StitchingResult
    {
        public float Elapsed;
        public int Uppers, Stitches, OffPath;
        public bool CheckpointCapped, Skipped;
        public int Penalty => 2 * Mathf.Clamp(OffPath, 0, 25);
        public float Workflow => Skipped ? 0f : 100f - Penalty;
        public float TimePoints => Skipped ? 0f : WorkshopTimedStageRules.TimeScore(Elapsed);
        public float Score => WorkshopTimedStageRules.FinalScore(Workflow, TimePoints, CheckpointCapped);
        public string Breakdown
        {
            get
            {
                int seconds = Mathf.FloorToInt(Elapsed);
                return $"Workflow: {Workflow * 0.5f:0.#}/50 pts  |  Time: {TimePoints * 0.5f:0.#}/50 pts\n" +
                    $"Elapsed: {seconds / 60}:{seconds % 60:00}  |  Uppers: {Uppers}  |  Stitches: {Stitches}\n" +
                    $"Off-path attempts: {OffPath} (−{Penalty} raw workflow pts)";
            }
        }
    }

    private bool timedStitching, timedStitchingRunning, timedStitchingPaused, timedCheckpointUsed;
    private bool timedHasFeedSample, timedImprovementUsed, timedSupplyingUppers;
    private bool timedLastUpperCollected, timedHandoffAuthorized;
    private Vector3 timedFeedAnchor;
    private float timedRedUntil, timedCompletedElapsed;
    private float timedLastMotion = float.NegativeInfinity;
    private readonly OffPathEpisodeCounter timedOffPath = new();
    private double timedStarted, timedDecisionStarted;
    private int timedValidStitches, timedOffPathAttempts, timedRetryCount;
    private StitchingResult timedFirstResult, timedBestResult, timedImprovedResult;
    private Transform timedSnapshotRoot;
    private readonly List<GameObject> timedOriginals = new();
    private readonly List<GameObject> timedFinishedUppers = new();
    private readonly List<GameObject> timedArchivedUppers = new();

    private void SnapshotTimedStitchingUppers()
    {
        if (handoffTray == null) return;
        timedSnapshotRoot = new GameObject("Stitching Attempt Storage").transform;
        timedSnapshotRoot.gameObject.SetActive(false);
        foreach (GameObject workpiece in pairUppers)
            timedOriginals.Add(Instantiate(workpiece, timedSnapshotRoot, true));
        machineController?.SetIndicatorVisible(false);
    }

    private void StartTimedStitchingClock()
    {
        timedStarted = WorkshopSettingsMenu.ActiveClock;
        timedCompletedElapsed = 0f;
        timedStitchingRunning = true;
        timedCheckpointUsed = false;
    }

    private void FreezeTimedStitchingClock()
    {
        if (!timedStitchingRunning) return;
        timedCompletedElapsed = (float)((timedStitchingPaused ? timedDecisionStarted : WorkshopSettingsMenu.ActiveClock) - timedStarted);
        timedStitchingRunning = false;
    }

    private bool UpdateTimedStitchingCheckpoint()
    {
        if (!timedStitching || !timedStitchingRunning) return false;
        if (timedStitchingPaused) return true;
        if (timedCheckpointUsed || WorkshopSettingsMenu.ActiveClock - timedStarted < WorkshopTimedStageRules.CheckpointSeconds)
            return false;
        timedCheckpointUsed = true;
        if (timedValidStitches > 0) return false;

        timedStitchingPaused = true;
        timedDecisionStarted = WorkshopSettingsMenu.ActiveClock;
        machineController?.SetOperating(false);
        machineController?.SetIndicatorVisible(false);
        stationPreparation?.SetAssessmentPaused(true);
        ResetNeedleContactProgress();
        InterruptTimedFeed();
        bool shown = timedImprovementUsed
            ? WorkshopEditablePanels.Instance?.ShowTimedStage("STITCHING RETRY CHECKPOINT",
                "No stitches completed after 3:00.", $"Continue or keep your saved {timedBestResult.Score:0.#}% score.",
                "Continue", ResumeTimedStitching, onSkip: KeepPreviousStitchingResult, skipLabel: "Keep Best") == true
            : WorkshopEditablePanels.Instance?.ShowTimedStage("STITCHING CHECKPOINT",
                "No stitches completed after 3:00.", "Continue, restart (maximum 50%), or skip for 0%.",
                "Continue", ResumeTimedStitching, RestartTimedStitchingAtCheckpoint, SkipTimedStitching) == true;
        if (!shown)
            ResumeTimedStitching();
        return timedStitchingPaused;
    }

    private void ResumeTimedStitching()
    {
        if (!timedStitchingPaused) return;
        timedStarted += WorkshopSettingsMenu.ActiveClock - timedDecisionStarted;
        timedStitchingPaused = false;
        stationPreparation?.SetAssessmentPaused(false);
    }

    private void UpdateUnguidedNeedleFeedback(bool trigger, bool handsClear)
    {
        if (!trigger)
            timedOffPath.ResetPass();
        bool red = !handsClear || Time.unscaledTime < timedRedUntil;
        machineController.SetIndicatorVisible(red);
        if (red)
            machineController.SetIndicatorColor(new Color(1f, 0.12f, 0.08f, 0.85f));
    }

    private void SampleTimedSewingPass()
    {
        StitchPathZone path = activePath;
        Vector3 needle = machineController.NeedleContactPosition;
        Vector3 needleLocal = upper.transform.InverseTransformPoint(needle);
        float now = Time.unscaledTime;
        if (!timedHasFeedSample)
        {
            timedHasFeedSample = true;
            timedFeedAnchor = needleLocal;
        }
        else if (upper.transform.TransformVector(needleLocal - timedFeedAnchor).sqrMagnitude >= 0.0015f * 0.0015f)
        {
            timedFeedAnchor = needleLocal;
            timedLastMotion = now;
        }
        bool accepted = RegisterSeamPass();
        if (activePath != path || path.IsComplete || path.CompletedCount == 0)
            return;

        // The existing stitch validator stays unchanged. For penalties, the
        // space between the previous and next marks is also part of the seam.
        bool onSeam = accepted || path.IsInsideCurrentFeedSpan(needle, PointRadius, NeedleVerticalTolerance);
        bool moving = now - timedLastMotion <= 0.10f;
        if (!timedOffPath.Sample(now, onSeam, moving))
            return;
        timedOffPathAttempts++;
        timedRedUntil = now + 0.22f;
        session.RecordEvent("OffPathStitchEpisode", $"Off-path sewing attempt {timedOffPathAttempts}.");
    }

    private void InterruptTimedFeed()
    {
        timedHasFeedSample = false;
        timedLastMotion = float.NegativeInfinity;
        timedOffPath.Interrupt();
    }

    internal sealed class OffPathEpisodeCounter
    {
        private const float OffPathSeconds = 0.40f;
        private const float StableReturnSeconds = 0.18f;
        private float departedAt = -1f;
        private float returnedAt = -1f;
        private bool counted;

        internal bool Sample(float now, bool onSeam, bool moving)
        {
            if (onSeam)
            {
                departedAt = -1f;
                if (returnedAt < 0f) returnedAt = now;
                if (now - returnedAt >= StableReturnSeconds) counted = false;
                return false;
            }

            returnedAt = -1f;
            if (!moving)
            {
                departedAt = -1f;
                return false;
            }
            if (counted) return false;
            if (departedAt < 0f) departedAt = now;
            if (now - departedAt < OffPathSeconds) return false;
            counted = true;
            return true;
        }

        // Losing contact, letting go of the upper, or a safety stop breaks
        // the pending drift, but does not forgive an already counted episode.
        internal void Interrupt() => departedAt = returnedAt = -1f;

        internal void ResetPass()
        {
            Interrupt();
            counted = false;
        }
    }

    private void RestartTimedStitchingAtCheckpoint()
    {
        if (!timedStitchingPaused || timedOriginals.Count == 0) return;
        timedRetryCount++;
        session.RecordEvent("StageRetried", "Stitching restarted with a 50% checkpoint-retry cap.");
        ResetTimedStitchingWork(archiveCompleted: false);
    }

    private bool CanImproveTimedStitching() =>
        !timedImprovementUsed && timedBestResult != null && !timedBestResult.Skipped &&
        timedBestResult.Score < 50f && timedOriginals.Count > 0;

    private void RetryTimedStitchingForImprovement()
    {
        if (!CanImproveTimedStitching()) return;
        timedImprovementUsed = true;
        timedRetryCount++;
        session.RecordEvent("StageRetried", "Started one uncapped Stitching improvement attempt.");
        ResetTimedStitchingWork(archiveCompleted: true);
    }

    private void RemoveTimedWorkpieces(bool archiveCompleted)
    {
        RemoveUpperListener();
        var discard = new HashSet<GameObject>(pairUppers);
        discard.UnionWith(timedFinishedUppers);
        foreach (GameObject item in discard)
        {
            if (item == null) continue;
            item.SetActive(false);
            if (item.TryGetComponent(out WorkshopTrayAccessory accessory))
                accessory.DetachForWorkshopRetry(timedSnapshotRoot);
            if (archiveCompleted && timedFinishedUppers.Contains(item))
                timedArchivedUppers.Add(item);
            else
                Destroy(item);
        }
        pairUppers.Clear();
        timedFinishedUppers.Clear();
    }

    private void ResetTimedStitchingWork(bool archiveCompleted)
    {
        machineController?.SetOperating(false);
        machineController?.SetIndicatorVisible(false);
        UnlockPlayer();
        RemoveTimedWorkpieces(archiveCompleted);
        stage = Stage.WaitingForPlacement;
        foreach (GameObject snapshot in timedOriginals)
        {
            GameObject workpiece = Instantiate(snapshot, timedSnapshotRoot, true);
            workpiece.name = snapshot.name;
            workpiece.transform.SetParent(null, true);
            workpiece.SetActive(true);
            if (workpiece.TryGetComponent(out WorkshopTrayAccessory accessory))
                handoffTray.AcceptAccessory(accessory);
            pairUppers.Add(workpiece);
        }

        activePairUpperIndex = 0;
        completedStitchedUpperCount = 0;
        accumulatedStitchingScore = 0f;
        timedValidStitches = timedOffPathAttempts = 0;
        InterruptTimedFeed();
        timedOffPath.ResetPass();
        timedStitchingPaused = timedStitchingRunning = timedCheckpointUsed = false;
        timedHandoffAuthorized = timedLastUpperCollected = false;
        timedRedUntil = 0f;
        spoolInstalledForPair = false;
        stationPreparation?.ResetStation();
        PrepareNextPairUpper();
        machineController?.SetIndicatorVisible(false);
        session.RecordEvent("StitchingAttemptReset", "Restored the original glued uppers and reset the spool.");
    }

    private void KeepPreviousStitchingResult()
    {
        if (!timedStitchingPaused || !timedImprovementUsed || timedArchivedUppers.Count == 0) return;
        FreezeTimedStitchingClock();
        timedStitchingPaused = false;
        stationPreparation?.SetAssessmentPaused(false);
        RemoveTimedWorkpieces(archiveCompleted: false);
        // Restoring to the tray must not fire the normal second-upper callback
        // before the player confirms the saved assessment.
        stage = Stage.Assessment;
        foreach (GameObject saved in timedArchivedUppers)
        {
            saved.transform.SetParent(null, true);
            saved.SetActive(true);
            handoffTray.AcceptAccessory(saved.GetComponent<WorkshopTrayAccessory>());
            timedFinishedUppers.Add(saved);
        }
        timedArchivedUppers.Clear();
        completedStitchedUpperCount = timedFinishedUppers.Count;
        timedLastUpperCollected = true;
        stage = Stage.WaitingForTray;
        ShowTimedStitchingResult();
    }

    private void SkipTimedStitching()
    {
        if (!timedStitchingPaused || timedImprovementUsed) return;
        FreezeTimedStitchingClock();
        timedStitchingPaused = false;
        stationPreparation?.SetAssessmentPaused(false);
        ReviewTimedStitchingAttempt(skipped: true);
    }

    private void ReviewTimedStitchingAttempt(bool skipped)
    {
        FreezeTimedStitchingClock();
        StitchingResult attempt = new()
        {
            Elapsed = timedCompletedElapsed, Uppers = completedStitchedUpperCount,
            Stitches = timedValidStitches, OffPath = timedOffPathAttempts,
            CheckpointCapped = timedRetryCount > 0 && !timedImprovementUsed,
            Skipped = skipped
        };
        if (timedImprovementUsed)
        {
            timedImprovedResult = attempt;
            foreach (GameObject old in timedArchivedUppers)
                if (old != null) Destroy(old);
            timedArchivedUppers.Clear();
        }
        else
            timedFirstResult = attempt;
        if (timedBestResult == null || attempt.Score > timedBestResult.Score)
            timedBestResult = attempt;
        ShowTimedStitchingResult();
    }

    private void ShowTimedStitchingResult()
    {
        StitchingResult best = timedBestResult;
        bool retry = CanImproveTimedStitching();
        string label = best.Score >= 50f ? "Passed" : "Below passing score";
        string body = best.Skipped ? "<b>0% — Skipped</b>" : $"<b>{best.Score:0.#}% — {label}</b>\n{best.Breakdown}";
        string footer = best.Skipped ? "Next Stage supplies stitched uppers for Lasting." :
            retry ? "Retry once with a fresh timer, or keep this score. The higher score counts." :
            timedImprovedResult != null ? $"First: {timedFirstResult.Score:0.#}%  |  Retry: {timedImprovedResult.Score:0.#}%  |  Best score saved." :
            timedImprovementUsed ? "Retry ended without a new score. Your first result was saved." :
            "Score locked. Next Stage opens the tray handoff.";
        if (best.CheckpointCapped && !best.Skipped)
            footer += "\nThe saved attempt used the 50% checkpoint-retry cap.";
        if (!retry) CommitTimedStitchingResult();
        if (WorkshopEditablePanels.Instance?.ShowTimedStage("STITCHING ASSESSMENT", body, footer,
                "Next Stage", AuthorizeTimedStitchingHandoff,
                onRetry: retry ? RetryTimedStitchingForImprovement : null) != true)
            AuthorizeTimedStitchingHandoff();
    }

    private void CommitTimedStitchingResult()
    {
        if (timedBestResult == null || session.AssessmentTracker.GetResult(WorkshopProcess.Stitching)?.usesTimedStageRules == true)
            return;
        var best = timedBestResult;
        string details = best.Skipped ? "Stitching skipped; workshop-supplied uppers." : best.Breakdown.Replace("\n", "; ");
        session.AssessmentTracker.LockTimedStageScore(WorkshopProcess.Stitching, best.Workflow, best.TimePoints,
            timedRetryCount, best.Skipped, details, capRetry: best.CheckpointCapped, wrongActions: best.OffPath);
        session.RecordEvent("StageScoreLocked", $"Stitching: {best.Score:0.#}%. {details}");
    }

    private void AuthorizeTimedStitchingHandoff()
    {
        if (timedHandoffAuthorized || timedBestResult == null) return;
        CommitTimedStitchingResult();
        // A skipped attempt still needs valid stamped production items for the
        // normal Lasting gate. Do not advance directly past the tray handoff.
        if (timedBestResult.Skipped && !SupplyTimedStitchedUppers())
        {
            Debug.LogError("Could not provide stitched uppers for the skipped stitching attempt.", this);
            return;
        }
        timedHandoffAuthorized = true;
        if (timedLastUpperCollected)
            FinishPairStitchingHandoff();
    }

    private bool SupplyTimedStitchedUppers()
    {
        if (handoffTray == null) return false;
        timedSupplyingUppers = true;
        try
        {
            for (int i = 0; i < pairUppers.Count; i++)
            {
                // The player may have opened the checkpoint while holding the
                // workpiece. Detach it before placing the supplied result.
                if (upperGrab != null) upperGrab.enabled = false;
                if (upper.TryGetComponent(out WorkshopTrayAccessory existing) && existing.IsInTray)
                    existing.DetachForWorkshopRetry(null);
                // The spool step may already have disabled interaction layers.
                SetUpperInteractionEnabled(true);
                if (leftPath == null)
                {
                    SnapUpper();
                    PrepareImportedStitchingUpper();
                    if (!BuildPaths()) return false;
                }
                stage = Stage.Assessment;
                CompleteStitching();
                handoffTray.AcceptAccessory(upper.GetComponent<WorkshopTrayAccessory>());
            }
            return timedLastUpperCollected;
        }
        finally { timedSupplyingUppers = false; }
    }

    private void CancelTimedStitching()
    {
        timedStitchingPaused = timedStitchingRunning = false;
        if (timedStitching)
            stationPreparation?.SetAssessmentPaused(false);
    }

    private void DisposeTimedStitching()
    {
        CancelTimedStitching();
        if (timedSnapshotRoot != null) Destroy(timedSnapshotRoot.gameObject);
    }
}
