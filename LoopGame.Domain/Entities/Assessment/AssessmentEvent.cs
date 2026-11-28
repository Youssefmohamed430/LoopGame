namespace LoopGame.Domain.Entities.Assessment;

/// <summary>
/// Central telemetry log for stealth assessment.
/// event_id is BIGINT (long) to support high-volume inserts.
/// payload is a JSON string containing event-specific telemetry.
/// </summary>
public class AssessmentEvent
{
    public long     EventId     { get; set; }
    public Guid? EventKey { get; set; }
    public int      PlayerId    { get; set; }

    /// <summary>
    /// choice_submission | practice_attempt | hint_request | side_task_submission |
    /// desktop_interaction | consequence_trigger | gate_cleared | shift_completed
    /// </summary>
    public string   EventType   { get; set; } = string.Empty;

    public Concept?  ConceptTag  { get; set; }
    public string?  Tier        { get; set; }

    /// <summary>JSON telemetry payload (event-specific).</summary>
    public string?  Payload     { get; set; }

    public DateTime RecordedAt  { get; set; } = DateTime.UtcNow;
    public Guid? SessionId { get; set; }
    public int? ShiftId { get; set; }
    public int? TaskId { get; set; }

    // Navigation
    public Shift? Shift { get; set; }
    public PracticeTask? PracticeTask { get; set; }
    public PlayerSession? Session { get; set; }
    public Player.Player Player { get; set; } = null!;
}
