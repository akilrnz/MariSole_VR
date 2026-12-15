using UnityEngine;

/// <summary>Controls the timer, the inactivity decision, and the scored handoff to Cutting.</summary>
[DisallowMultipleComponent]
public sealed class UnguidedTracingAssessment : MonoBehaviour
{
    private WorkshopSessionManager session;
    private PatternManager patterns;
    private double attemptStarted;
    private double decisionOpened;
    private bool running;
    private bool checkpointUsed;
    private bool awaitingDecision;
    private bool resultLocked;
    private int retries;

    private float Elapsed => (float)((awaitingDecision ? decisionOpened : WorkshopSettingsMenu.ActiveClock) - attemptStarted);

    internal void Configure(WorkshopSessionManager owner, PatternManager patternManager)
    {
        session = owner;
        patterns = patternManager;
        patterns.TracingBegan += OnTracingBegan;
    }

    private void OnDestroy()
    {
        if (patterns != null) patterns.TracingBegan -= OnTracingBegan;
    }

    private void OnTracingBegan()
    {
        if (WorkshopGuidanceMode.IsGuided || resultLocked ||
            session.CurrentProcess != WorkshopProcess.PatternMaking) return;
        attemptStarted = WorkshopSettingsMenu.ActiveClock;
        running = true;
        checkpointUsed = false;
        awaitingDecision = false;
    }

    private void Update()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (!running || checkpointUsed || session.CurrentProcess != WorkshopProcess.PatternMaking ||
            Elapsed < WorkshopTimedStageRules.CheckpointSeconds) return;
        checkpointUsed = true;
        if (patterns.HasTracingProgress) return;

        decisionOpened = WorkshopSettingsMenu.ActiveClock;
        awaitingDecision = true;
        patterns.SetTracingPaused(true);
        if (WorkshopEditablePanels.Instance?.ShowTimedStage(
                "TRACING CHECKPOINT",
                "No tracing points completed after 3:00.",
                "Continue this attempt, restart (maximum 50%), or skip for 0%.",
                "Continue", ContinueAttempt, Retry, Skip) != true)
        {
            Debug.LogWarning("Tracing checkpoint UI is not wired. Continuing the active attempt.", this);
            ContinueAttempt();
        }
    }

    private void ContinueAttempt()
    {
        if (!awaitingDecision) return;
        attemptStarted += WorkshopSettingsMenu.ActiveClock - decisionOpened;
        awaitingDecision = false;
        patterns.SetTracingPaused(false);
    }

    private void Retry()
    {
        if (!awaitingDecision) return;
        retries++;
        session.RecordEvent("StageRetried", "Tracing restarted with a fresh timer and a 50% score cap.");
        patterns.RestartTracing();
    }

    private void Skip()
    {
        if (!awaitingDecision) return;
        float elapsed = Elapsed;
        if (!patterns.TryBuildAssistedOutlines())
        {
            ContinueAttempt();
            WorkshopEditablePanels.Instance?.ShowToast("Cannot skip: this shoe is missing an outline. Continue tracing.");
            return;
        }
        LockAndShowResult(true, elapsed, 0f, 0f,
            "Tracing skipped. Workshop-supplied outlines are used for Cutting.");
    }

    internal void FinishTracing(string details)
    {
        if (resultLocked || awaitingDecision) return;
        float elapsed = running ? Elapsed : 0f;
        float time = WorkshopTimedStageRules.TimeScore(elapsed);
        LockAndShowResult(false, elapsed, 100f, time, details);
    }

    private void LockAndShowResult(bool skipped, float elapsed, float workflow, float time, string details)
    {
        running = awaitingDecision = false;
        resultLocked = true;
        WorkshopStageAssessmentResult result = session.AssessmentTracker.LockTimedStageScore(
            WorkshopProcess.PatternMaking, workflow, time, retries, skipped, details);
        int seconds = Mathf.FloorToInt(elapsed);
        string body = skipped ? "<b>0% — Skipped</b>" :
            $"<b>{result.finalScore:0.#}% — Passed</b>\n" +
            $"Workflow: {workflow * 0.5f:0.#}/50 pts   |   Time: {time * 0.5f:0.#}/50 pts\n" +
            $"Elapsed: {seconds / 60}:{seconds % 60:00}";
        string footer = skipped ? "Cutting will use workshop-supplied outlines." :
            retries > 0 ? "Retry score capped at 50%. Score locked." : "Score locked.";
        session.RecordEvent("StageScoreLocked", $"Tracing: {result.finalScore:0.#}%. {details}");
        if (WorkshopEditablePanels.Instance?.ShowTimedStage("TRACING ASSESSMENT", body, footer,
                "Next Stage", () => session.AdvanceAfterTimedTracing(skipped, details)) != true)
        {
            Debug.LogError("Tracing assessment UI is not wired. Advancing with the locked score.", this);
            session.AdvanceAfterTimedTracing(skipped, details);
        }
    }
}
