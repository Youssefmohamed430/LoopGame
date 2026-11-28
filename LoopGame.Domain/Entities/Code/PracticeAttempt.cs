namespace LoopGame.Domain.Entities.Code;

/// <summary>
/// Logs a code submission against a mandatory practice gate task.
/// test_results stored as a JSON array of TestCaseResult.
/// </summary>
public class PracticeAttempt
{
    public int        AttemptId      { get; set; }
    public int        PlayerId       { get; set; }
    public int        TaskId         { get; set; }
    public string     SubmittedCode  { get; set; } = string.Empty;
    public ChoiceTier Tier           { get; set; }
    public bool IsCompleted { get; set; } = false;

    /// <summary>JSON array of TestCaseResult records.</summary>
    public string     TestResults    { get; set; } = "[]";
    public int        TimeSpentSec   { get; set; } = 0;
    public bool       HintUsed       { get; set; } = false;
    public DateTime   SubmittedAt    { get; set; } = DateTime.UtcNow;
    public int AttemptNumber { get; set; }
    public Guid? SessionId { get; set; }
    public int TaskVersionId { get; set; }
    public bool IsCorrect { get; set; }
    public bool? IsFirstAttemptCorrect { get; set; }
    public string ErrorType { get; set; } = "Unknown";
    public string LearningCategory { get; set; } = "Unknown";
    public int TaxonomyVersion { get; set; } = 1;
    public string ClassificationSource { get; set; } = "RuleBased";
    public decimal ClassificationConfidence { get; set; }
    public bool IsClassificationConfirmed { get; set; }
    public string ClassificationExplanation { get; set; } = string.Empty;
    public DateTime ClassifiedAt { get; set; } = DateTime.UtcNow;
    public Guid? IdempotencyKey { get; set; }

    // Navigation
    public Player.Player  Player { get; set; } = null!;
    public PracticeTask   Task   { get; set; } = null!;
    public PracticeTaskVersion TaskVersion { get; set; } = null!;
    public PlayerSession? Session { get; set; }
}
