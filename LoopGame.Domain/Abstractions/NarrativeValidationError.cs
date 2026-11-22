namespace LoopGame.Domain.Abstractions;


public sealed record NarrativeValidationError
{
    public required string Code { get; init; }

    public required string Path { get; init; }

    public required string Message { get; init; }
}
