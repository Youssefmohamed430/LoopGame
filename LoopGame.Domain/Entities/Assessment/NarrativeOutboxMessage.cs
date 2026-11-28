namespace LoopGame.Domain.Entities.Assessment;

/// <summary>Durable request to generate a deferred narrative consequence for a submitted choice.</summary>
public class NarrativeOutboxMessage
{
    public Guid MessageId { get; set; }
    public int ChoiceId { get; set; }
    public int PlayerId { get; set; }
    public string Status { get; set; } = "Pending";
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public string? LastError { get; set; }
    public Choice Choice { get; set; } = null!;
}
