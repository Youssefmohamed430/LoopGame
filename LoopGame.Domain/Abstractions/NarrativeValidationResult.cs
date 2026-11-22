namespace LoopGame.Domain.Abstractions;

public sealed record NarrativeValidationResult
{
    public bool IsValid => Errors.Count == 0;

    public IReadOnlyList<NarrativeValidationError> Errors
    { get; init; } = [];
}
