namespace LoopGame.Application.Dtos.AiNarrative.Common;

public sealed record PlayerContextDto
{
    public required int PlayerId { get; init; }

    public required int Rank { get; init; }
}
