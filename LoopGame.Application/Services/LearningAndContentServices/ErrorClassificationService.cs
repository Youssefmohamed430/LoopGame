namespace LoopGame.Application.Services.LearningAndContentServices;

/// <summary>Deterministically classifies execution outcomes. Learning misconceptions are never inferred here.</summary>
public sealed class ErrorClassificationService
{
    public ErrorClassificationResult Classify(
        IReadOnlyList<TestCaseResult> results)
    {
        if (results.Count == 0)
            return new(TechnicalErrorType.Unknown, LearningCategory.Unknown, 1, "RuleBased", 0m, false,
                "No execution result was available to classify.", DateTime.UtcNow);

        var statuses = results.Select(r => r.Status).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var type = statuses.Any(s => s.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase) || s is "ServiceError" or "Unavailable")
            ? TechnicalErrorType.ExecutionInfrastructureError
            : statuses.Any(s => s.Contains("Compilation", StringComparison.OrdinalIgnoreCase) || s is "CompileError")
                ? TechnicalErrorType.CompilationError
                : statuses.Any(s => s.Contains("Timeout", StringComparison.OrdinalIgnoreCase) || s is "TimeLimitExceeded")
                    ? TechnicalErrorType.TimeoutError
                    : statuses.Any(s => s.Contains("Runtime", StringComparison.OrdinalIgnoreCase) || s is "MemoryLimitExceeded" or "OutputLimitExceeded")
                        ? TechnicalErrorType.RuntimeError
                        : results.All(r => r.Passed)
                            ? TechnicalErrorType.Success
                            : results.Any(r => !r.Passed && (r.Status is "Unknown" or ""))
                                ? TechnicalErrorType.Unknown
                                : TechnicalErrorType.WrongAnswer;

        return new(type, LearningCategory.Unknown, 1, "RuleBased", type == TechnicalErrorType.Unknown ? 0m : 1m,
            type != TechnicalErrorType.Unknown,
            type == TechnicalErrorType.Unknown
                ? "Execution status did not provide sufficient evidence for a technical classification."
                : $"Technical outcome was classified from authoritative execution status '{string.Join(",", statuses)}'.",
            DateTime.UtcNow);
    }
}

public sealed record ErrorClassificationResult(
    TechnicalErrorType ErrorType,
    LearningCategory Category,
    int TaxonomyVersion,
    string Source,
    decimal Confidence,
    bool IsConfirmed,
    string Explanation,
    DateTime ClassifiedAt);
