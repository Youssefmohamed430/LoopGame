namespace LoopGame.Application.Dtos;

/// <summary>
/// Durable telemetry payload dispatched from the assessment outbox.
/// </summary>
public record AssessmentEventDto(
    int PlayerId,
    string EventType,
    Concept? ConceptTag,
    string? Tier,
    string? PayloadJson,
    Guid? SessionId = null,
    DateTime? RecordedAt = null,
    int? ShiftId = null,
    int? TaskId = null,
    Guid? EventKey = null);
