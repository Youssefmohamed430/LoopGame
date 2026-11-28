namespace LoopGame.Domain.Entities.Assessment;

/// <summary>Durable assessment-event delivery intent; delivery is at least once and consumers deduplicate by EventKey.</summary>
public class AssessmentOutboxMessage
{
    public Guid EventKey { get; set; }
    public string PayloadJson { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public string? LastError { get; set; }
}
