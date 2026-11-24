using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;
using LoopGame.Domain.Abstractions;
using LoopGame.Domain.Entities.Narrative;

namespace LoopGame.Application.IServices.LearningAndContentServices;

public interface INarrativeRuntimeOrchestrator
{
    Task<Result<NarrativeRuntimeResult>> GenerateAsync(
        int playerId,
        int choiceId,
        NarrativeTrigger trigger,
        CancellationToken cancellationToken = default);
}

public sealed record NarrativeRuntimeResult(
    StoryBeat Beat,
    IReadOnlyList<Choice> Choices,
    bool UsedFallback,
    bool RepairAttempted,
    bool RepairSucceeded);

public interface INarrativeFallbackProvider
{
    AiNarrativeGenerationResponse GetFallback(NarrativeTrigger trigger);
}
