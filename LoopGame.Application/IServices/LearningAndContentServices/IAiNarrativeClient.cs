using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;

namespace LoopGame.Application.IServices.LearningAndContentServices;

public interface IAiNarrativeClient
{
    Task<AiNarrativeGenerationResponse> GenerateAsync(
        AiNarrativeGenerationRequest request,
        CancellationToken cancellationToken);

    Task<AiNarrativeGenerationResponse> RepairAsync(
        AiNarrativeRepairRequest request,
        CancellationToken cancellationToken);
}
