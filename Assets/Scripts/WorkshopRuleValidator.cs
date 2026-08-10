public readonly struct WorkshopRuleResult
{
    public bool IsValid { get; }
    public string Message { get; }

    private WorkshopRuleResult(bool isValid, string message)
    {
        IsValid = isValid;
        Message = message;
    }

    public static WorkshopRuleResult Pass(string message) => new(true, message);
    public static WorkshopRuleResult Fail(string message) => new(false, message);
}

public static class WorkshopRuleValidator
{
    public static WorkshopRuleResult ValidatePatternMaking(
        ShoeDefinition shoe,
        PatternManager patternManager
    )
    {
        if (shoe == null)
            return WorkshopRuleResult.Fail("No shoe has been selected.");

        if (patternManager == null)
            return WorkshopRuleResult.Fail("The Pattern Manager is unavailable.");

        if (patternManager.CompletedPatternCount < patternManager.TotalPatterns)
        {
            return WorkshopRuleResult.Fail(
                $"Complete all {patternManager.TotalPatterns} required patterns before Cutting."
            );
        }

        return WorkshopRuleResult.Pass(
            $"All required {shoe.DisplayName} patterns are complete."
        );
    }

    public static WorkshopRuleResult ValidateSequence(
        WorkshopProcess current,
        WorkshopProcess requested
    )
    {
        if (current != requested)
        {
            return WorkshopRuleResult.Fail(
                $"{requested} is locked. Complete {current} first."
            );
        }

        return WorkshopRuleResult.Pass($"{requested} action accepted.");
    }

    public static WorkshopRuleResult ValidateCutting(
        bool allPatternsCut,
        float score,
        float passingScore
    )
    {
        if (!allPatternsCut)
        {
            return WorkshopRuleResult.Fail(
                "Complete every required pattern outline before continuing."
            );
        }

        if (score < passingScore)
        {
            return WorkshopRuleResult.Fail(
                $"Cutting score {score:0.0}% is below the required " +
                $"{passingScore:0.0}%. Retry the cutting process."
            );
        }

        return WorkshopRuleResult.Pass(
            $"Cutting completed with a score of {score:0.0}%."
        );
    }
}
