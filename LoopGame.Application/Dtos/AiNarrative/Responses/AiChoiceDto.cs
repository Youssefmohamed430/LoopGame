namespace LoopGame.Application.Dtos.AiNarrative.Responses;

public sealed record AiChoiceDto
{
    public byte Index { get; init; }

    public required string Text { get; init; }

    public required ChoiceTier Tier { get; init; }

    public string? ImmediateFeedback { get; init; }
}
