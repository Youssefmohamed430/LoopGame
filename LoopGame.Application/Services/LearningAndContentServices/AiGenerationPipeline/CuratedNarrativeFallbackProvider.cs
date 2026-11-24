using LoopGame.Application.Dtos.AiNarrative.Responses;
using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Domain.Entities.Narrative;
using LoopGame.Domain.Enums;
using LoopGame.Domain.ValueObjects;

namespace LoopGame.Application.Services.LearningAndContentServices.AiGenerationPipeline;

/// <summary>Small, authored fallback beats used when the model is unavailable.</summary>
public sealed class CuratedNarrativeFallbackProvider : INarrativeFallbackProvider
{
    public AiNarrativeGenerationResponse GetFallback(NarrativeTrigger trigger)
    {
        var isConsequence = trigger == NarrativeTrigger.DeferredConsequence;
        var text = isConsequence
            ? "A follow-up issue has surfaced from the earlier decision. The team has recorded it and needs to agree on the next step."
            : "Your decision is recorded. The team is ready to continue with a clear next step.";

        return new AiNarrativeGenerationResponse
        {
            ContractVersion = 1,
            GenerationId = $"curated-fallback-{trigger}",
            Beat = new AiStoryBeatDto
            {
                BeatType = isConsequence ? BeatType.Consequence : BeatType.Narrative,
                App = isConsequence ? BeatApp.MailLoop : BeatApp.WhatsUpp,
                SenderName = "Sarah, Tech Lead",
                DelaySeconds = 0,
                ContentJson = new StoryBeatContent(
                    text,
                    Avatar: null,
                    SoundEffect: null,
                    Choices: null),
                DesktopEvent = null
            },
            Choices =
            [
                new AiChoiceDto
                {
                    Index = 1,
                    Text = isConsequence ? "Investigate the issue" : "Continue with the plan",
                    Tier = isConsequence ? ChoiceTier.Debt : ChoiceTier.Acceptable,
                    ImmediateFeedback = "The team has recorded your response."
                },
                new AiChoiceDto
                {
                    Index = 2,
                    Text = isConsequence ? "Ask the team for more details" : "Ask the team for an update",
                    Tier = ChoiceTier.Ideal,
                    ImmediateFeedback = "The team will share the next update."
                }
            ],
            InjectPosition = isConsequence ? "start" : null
        };
    }
}
