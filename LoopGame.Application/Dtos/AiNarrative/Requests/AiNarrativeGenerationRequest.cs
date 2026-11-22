using LoopGame.Application.Dtos.AiNarrative.Common;

namespace LoopGame.Application.Dtos.AiNarrative.Requests;

public enum NarrativeTrigger
{
    ImmediateBranch = 1,
    DeferredConsequence = 2
}
public class AiNarrativeGenerationRequest
{
    public int ContractVersion { get; init; } = 1;

    public required NarrativeTrigger Trigger { get; init; }

    public required PlayerContextDto Player { get; init; }

    public required ShiftContextDto Shift { get; init; }

    public required NarrativeAnchorDto Anchor { get; init; }

    public required string ContextSummary { get; init; }

    public required string FallbackKey { get; init; }

    public GenerationConstraintsDto Constraints { get; init; }
}
