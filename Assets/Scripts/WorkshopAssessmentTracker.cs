using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Serialization;

internal static class WorkshopTimedStageRules
{
    public const float FullTimeScoreSeconds = 120f;
    public const float CheckpointSeconds = 180f;
    public const float RetryMaximum = 50f;

    public static float TimeScore(float seconds, float fullTimeScoreSeconds = FullTimeScoreSeconds) =>
        Mathf.Clamp(100f - Mathf.Max(0f, seconds - fullTimeScoreSeconds) * (20f / 30f), 0f, 100f);

    public static float FinalScore(float workflow, float time, bool capRetry) =>
        capRetry ? Mathf.Min((workflow + time) * 0.5f, RetryMaximum) : (workflow + time) * 0.5f;
}

[Serializable]
public sealed class WorkshopStageAssessmentResult
{
    public WorkshopProcess process;
    public string displayName;
    [Range(0f, 100f)] public float rawScore;
    [Range(0f, 100f)] public float finalScore;
    public int retryCount;
    public int ruleViolationCount;
    public float retryPenalty;
    public float rulePenalty;
    public bool hasDetailedScore;
    public bool completed;
    [FormerlySerializedAs("usesTimedTracingRules")] public bool usesTimedStageRules;
    public bool skipped;
    [TextArea] public string details;

    public int AttemptCount => retryCount + 1;
}

/// <summary>
/// Collects normalized assessment results from every workshop stage. Raw
/// performance remains visible, while retries and rejected rule actions apply
/// transparent, capped deductions to the final stage score.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorkshopAssessmentTracker : MonoBehaviour
{
    public const float RetryPenaltyPerAttempt = 5f;
    public const float MaximumRetryPenalty = 25f;
    public const float RuleViolationPenalty = 2f;
    public const float MaximumRulePenalty = 15f;

    [SerializeField] private List<WorkshopStageAssessmentResult> stageResults = new();

    public IReadOnlyList<WorkshopStageAssessmentResult> StageResults => stageResults;

    public void BeginStage(WorkshopProcess process)
    {
        if (!IsScoredProductionStage(process))
            return;
        GetOrCreate(process);
    }

    public void ReportStageScore(WorkshopProcess process, float rawScore, string details)
    {
        if (!IsScoredProductionStage(process))
            return;

        WorkshopStageAssessmentResult result = GetOrCreate(process);
        if (result.usesTimedStageRules) return;
        result.rawScore = Mathf.Clamp(rawScore, 0f, 100f);
        result.hasDetailedScore = true;
        if (!string.IsNullOrWhiteSpace(details))
            result.details = details;
        Recalculate(result);
    }

    public void RegisterRetry(WorkshopProcess process, string reason = null)
    {
        if (!IsScoredProductionStage(process))
            return;

        WorkshopStageAssessmentResult result = GetOrCreate(process);
        if (result.usesTimedStageRules) return;
        result.retryCount++;
        if (!string.IsNullOrWhiteSpace(reason))
            result.details = reason;
        Recalculate(result);
    }

    public void RecordRuleViolation(WorkshopProcess process, string reason = null)
    {
        if (!IsScoredProductionStage(process))
            return;

        WorkshopStageAssessmentResult result = GetOrCreate(process);
        if (result.usesTimedStageRules) return;
        result.ruleViolationCount++;
        if (!string.IsNullOrWhiteSpace(reason))
            result.details = reason;
        Recalculate(result);
    }

    public void CompleteStage(WorkshopProcess process, string details = null)
    {
        if (!IsScoredProductionStage(process))
            return;

        WorkshopStageAssessmentResult result = GetOrCreate(process);
        if (result.usesTimedStageRules) return;
        result.completed = true;
        if (!result.hasDetailedScore)
            result.rawScore = 100f;
        if (!string.IsNullOrWhiteSpace(details))
            result.details = details;
        Recalculate(result);
    }

    internal WorkshopStageAssessmentResult LockTimedStageScore(
        WorkshopProcess process, float workflow, float time, int retries, bool skipped, string details,
        bool? capRetry = null, int? wrongActions = null)
    {
        WorkshopStageAssessmentResult result = GetOrCreate(process);
        if (result.usesTimedStageRules) return result;
        result.usesTimedStageRules = true;
        result.skipped = skipped;
        result.completed = !skipped;
        result.hasDetailedScore = true;
        result.retryCount = retries;
        if (wrongActions.HasValue)
            result.ruleViolationCount = wrongActions.Value;
        result.retryPenalty = result.rulePenalty = 0f;
        result.rawScore = skipped ? 0f : (workflow + time) * 0.5f;
        result.finalScore = skipped ? 0f : WorkshopTimedStageRules.FinalScore(workflow, time, capRetry ?? (retries > 0));
        result.details = details;
        return result;
    }

    public WorkshopStageAssessmentResult GetResult(WorkshopProcess process)
    {
        foreach (WorkshopStageAssessmentResult result in stageResults)
            if (result != null && result.process == process)
                return result;
        return null;
    }

    public float GetOverallScore()
    {
        float weightedScore = 0f;
        float totalWeight = 0f;
        foreach (WorkshopStageAssessmentResult result in stageResults)
        {
            if (result == null || (!result.completed && !result.skipped))
                continue;
            float weight = GetWeight(result.process);
            weightedScore += result.finalScore * weight;
            totalWeight += weight;
        }
        return totalWeight > 0f ? weightedScore / totalWeight : 0f;
    }

    public bool TryGetMeasuredOverallScore(out float score)
    {
        float weightedScore = 0f;
        float totalWeight = 0f;
        foreach (WorkshopStageAssessmentResult result in stageResults)
        {
            if (result == null || (!result.completed && !result.skipped) || !result.hasDetailedScore)
                continue;
            float weight = GetWeight(result.process);
            weightedScore += result.finalScore * weight;
            totalWeight += weight;
        }
        score = totalWeight > 0f ? weightedScore / totalWeight : 0f;
        return totalWeight > 0f;
    }

    public string BuildOverallSummary()
    {
        WorkshopProcess[] stages =
        {
            WorkshopProcess.PatternMaking,
            WorkshopProcess.Cutting,
            WorkshopProcess.BondingAndGluing,
            WorkshopProcess.Stitching,
            WorkshopProcess.Lasting,
            WorkshopProcess.FinishingAndBoxing
        };

        StringBuilder summary = new();
        foreach (WorkshopProcess process in stages)
        {
            WorkshopStageAssessmentResult result = GetResult(process);
            summary.Append(GetDisplayName(process)).Append(": <b>");
            if (result?.skipped == true)
            {
                summary.Append("0%</b> (Skipped)");
            }
            else if (result == null || !result.completed)
            {
                summary.Append("N/A</b>");
            }
            else
            {
                summary.Append(result.finalScore.ToString("0.0")).Append("%</b>");
                if (result.retryPenalty > 0f || result.rulePenalty > 0f)
                {
                    summary.Append("  (Raw ").Append(result.rawScore.ToString("0.0")).Append('%');
                    if (result.retryPenalty > 0f)
                        summary.Append(", Retry -").Append(result.retryPenalty.ToString("0"));
                    if (result.rulePenalty > 0f)
                        summary.Append(", Rule -").Append(result.rulePenalty.ToString("0"));
                    summary.Append(')');
                }
            }
            summary.AppendLine();
        }
        summary.Append("\nOverall Score: <b>")
            .Append(GetOverallScore().ToString("0.0"))
            .Append("%</b>");
        return summary.ToString();
    }

    private WorkshopStageAssessmentResult GetOrCreate(WorkshopProcess process)
    {
        WorkshopStageAssessmentResult existing = GetResult(process);
        if (existing != null)
            return existing;

        WorkshopStageAssessmentResult created = new()
        {
            process = process,
            displayName = GetDisplayName(process),
            rawScore = 100f,
            finalScore = 100f
        };
        stageResults.Add(created);
        return created;
    }

    private static void Recalculate(WorkshopStageAssessmentResult result)
    {
        result.retryPenalty = Mathf.Min(
            result.retryCount * RetryPenaltyPerAttempt,
            MaximumRetryPenalty);
        result.rulePenalty = Mathf.Min(
            result.ruleViolationCount * RuleViolationPenalty,
            MaximumRulePenalty);
        result.finalScore = Mathf.Clamp(
            result.rawScore - result.retryPenalty - result.rulePenalty,
            0f,
            100f);
    }

    private static bool IsScoredProductionStage(WorkshopProcess process) =>
        process >= WorkshopProcess.PatternMaking &&
        process <= WorkshopProcess.FinishingAndBoxing;

    private static string GetDisplayName(WorkshopProcess process) => process switch
    {
        WorkshopProcess.PatternMaking => "Tracing",
        WorkshopProcess.Cutting => "Cutting",
        WorkshopProcess.BondingAndGluing => "Bonding & Gluing",
        WorkshopProcess.Stitching => "Stitching",
        WorkshopProcess.Lasting => "Lasting",
        WorkshopProcess.FinishingAndBoxing => "Finishing & Boxing",
        _ => process.ToString()
    };

    private static float GetWeight(WorkshopProcess process) => process switch
    {
        WorkshopProcess.PatternMaking => 0.15f,
        WorkshopProcess.Cutting => 0.20f,
        WorkshopProcess.BondingAndGluing => 0.15f,
        WorkshopProcess.Stitching => 0.20f,
        WorkshopProcess.Lasting => 0.20f,
        WorkshopProcess.FinishingAndBoxing => 0.10f,
        _ => 0f
    };
}
