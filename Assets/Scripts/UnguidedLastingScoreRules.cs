using System;

internal static class UnguidedLastingScoreRules
{
    public const float TargetSeconds = 210f;
    public const float CheckpointSeconds = 270f;
    public const float PassingScore = 50f;

    public static float TimePoints(float activeSeconds) =>
        Math.Clamp(50f - Math.Max(0f, activeSeconds - TargetSeconds) / 3f, 0f, 50f);

    public static float WorkflowPoints(int mistakes) =>
        Math.Max(2.5f, 5f - Math.Max(0, mistakes));

    public static bool CanRetry(float score, bool skipped, bool alreadyRetried) =>
        !alreadyRetried && !skipped && score < PassingScore;

    public static bool UseRetry(float originalScore, float retryScore, bool retrySkipped) =>
        !retrySkipped && retryScore > originalScore;
}
