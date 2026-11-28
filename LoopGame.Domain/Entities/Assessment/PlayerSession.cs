using LoopGame.Domain.Entities.Player;

namespace LoopGame.Domain.Entities.Assessment;


public class PlayerSession
{
    public Guid Id { get; set; }

    public int PlayerId { get; set; }

    public int? ShiftId { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? LastActivityAt { get; set; }

    public DateTime? EndedAt { get; set; }
    public DateTime? PausedAt { get; set; }
    public long AccumulatedActiveSeconds { get; set; }

    public bool IsPaused { get; set; } = false;

    public string Status { get; set; } = "Active";

    public ICollection<AssessmentEvent> Events { get; set; }
        = new List<AssessmentEvent>();

    // Navigation

    public Player.Player? Player { get; set; }
    public Shift? Shift { get; set; }
    public ICollection<TaskTransitionEvent>? TaskTransitionEvents { get; set; }
}
