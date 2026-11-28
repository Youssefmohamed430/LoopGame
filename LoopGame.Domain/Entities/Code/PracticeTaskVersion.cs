namespace LoopGame.Domain.Entities.Code;

/// <summary>Immutable snapshot of a practice task and its evaluator at authoring time.</summary>
public class PracticeTaskVersion
{
    public int TaskVersionId { get; set; }
    public int TaskId { get; set; }
    public int VersionNumber { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? StarterCode { get; set; }
    public Concept ConceptTag { get; set; }
    public string Difficulty { get; set; } = "Standard";
    public short MaxAttempts { get; set; }
    public decimal EgpReward { get; set; }
    public string TestCasesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; }

    public PracticeTask Task { get; set; } = null!;
    public ICollection<PracticeAttempt> Attempts { get; set; } = [];
}
