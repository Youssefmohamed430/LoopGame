namespace LoopGame.Application.Dtos.AiNarrative.Responses;


public sealed record AiNarrativeGenerationResponse
{
    public int ContractVersion { get; init; }

    public required string GenerationId { get; init; }

    public required AiStoryBeatDto Beat { get; init; }

    public required IReadOnlyList<AiChoiceDto> Choices { get; init; }

    public string? InjectPosition { get; init; }
}


