using System;
using UnityEngine;

public sealed partial class FinishingBoxingWorkflowManager
{
    [Flags]
    private enum FinishingMilestone { Brushing = 1, Polishing = 2, Insole = 4, Lacing = 8 }

    private const float FinishingPassingScore = 50f;
    private const float FinishingFullTimeSeconds = 180f;
    private const float FinishingWorkflowFloor = 25f;
    private readonly FinishingMilestone[] finishingMilestones = new FinishingMilestone[2];
    private int finishingWrongEyelets, finishingLacePasses;
    private Transform latchedWrongEyelet;
    private GameObject wrongEyeletFlash;
    private float wrongEyeletFlashUntil;

    private void ResetFinishingAssessment()
    {
        finishingWrongEyelets = finishingLacePasses = 0;
        Array.Clear(finishingMilestones, 0, finishingMilestones.Length);
        latchedWrongEyelet = null;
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

    internal bool ShowUnguidedFinishingAssessment(Action showOverall)
    {
        if (WorkshopGuidanceMode.IsGuided || !finishingClockRunning ||
            session?.CurrentProcess != WorkshopProcess.FinishingAndBoxing) return false;

        float elapsed = Mathf.Max(0f, (float)(Time.unscaledTimeAsDouble - finishingStartedAt));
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
        float score = WorkshopTimedStageRules.FinalScore(workflow, time, capRetry: false);
        int seconds = Mathf.FloorToInt(elapsed);
        string breakdown = $"Workflow: {workflow * 0.5f:0.#}/50  |  Time: {time * 0.5f:0.#}/50\n" +
            $"Brushing {brushing:0.#}/10  |  Polishing {polishing:0.#}/10  |  Insole {insole:0.#}/5\n" +
            $"Lacing {lacing:0.#}/15  |  Boxing {boxing:0.#}/10\n" +
            $"Elapsed: {seconds / 60}:{seconds % 60:00}  |  Wrong eyelets: {finishingWrongEyelets} (−{deduction:0.#} pts)";
        bool passed = score >= FinishingPassingScore;
        // Don't round a below-passing score into a displayed passing score.
        float shownScore = passed ? score : Mathf.Floor(score * 10f) / 10f;
        session.AssessmentTracker?.LockTimedStageScore(WorkshopProcess.FinishingAndBoxing, workflow, time, 0,
            false, breakdown, capRetry: false, wrongActions: finishingWrongEyelets);
        session.RecordEvent("FinishingAssessmentLocked", $"{shownScore:0.#}%. {breakdown}\nLace passes: {finishingLacePasses}.");
        CuttingAssessmentPanel.ShowStageAction("FINISHING & BOXING ASSESSMENT",
            $"<b>{shownScore:0.#}% — {(passed ? "Passed" : "Below passing")}</b>\n{breakdown}",
            "Score locked. View your results for the full workshop.", "View Overall", showOverall);
        return true;
    }
}
