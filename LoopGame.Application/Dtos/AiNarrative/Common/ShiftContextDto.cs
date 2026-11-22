namespace LoopGame.Application.Dtos.AiNarrative.Common;

public sealed record ShiftContextDto
{
    public required int ShiftId { get; init; }

    public required string Concept { get; init; }
}
