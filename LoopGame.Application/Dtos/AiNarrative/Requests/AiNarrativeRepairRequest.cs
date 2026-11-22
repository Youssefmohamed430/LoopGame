using LoopGame.Application.Dtos.AiNarrative.Responses;

namespace LoopGame.Application.Dtos.AiNarrative.Requests;

public class AiNarrativeRepairRequest
{
    public AiNarrativeGenerationRequest OriginalRequest { get; set; }
    public AiNarrativeGenerationResponse Candidate { get; set; }
    public List<NarrativeValidationError> ValidationErrors {  get; set; }
}
