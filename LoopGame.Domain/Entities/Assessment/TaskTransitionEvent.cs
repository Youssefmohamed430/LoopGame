namespace LoopGame.Domain.Entities.Assessment;

public class TaskTransitionEvent
{
    public int PlayerId { get; set; }

    public Guid SessionId { get; set; }

    public int? FromTaskId { get; set; }

    public int ToTaskId { get; set; }

    public DateTime RecordedAt { get; set; }

    // Navigation 
    public PlayerSession? session { get; set; }
    public PracticeTask? FromTask { get; set; }
    public PracticeTask? ToTask { get; set; }
    public Player.Player? player { get; set; }

}
