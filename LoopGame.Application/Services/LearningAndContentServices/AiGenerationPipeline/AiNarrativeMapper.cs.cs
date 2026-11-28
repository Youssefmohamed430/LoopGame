using LoopGame.Application.Dtos.AiNarrative.Responses;

namespace LoopGame.Application.Services.LearningAndContentServices.AiGenerationPipeline;

public sealed class AiNarrativeMapper
{
    public StoryBeat MapToStoryBeat(
        AiNarrativeGenerationResponse response,
        int playerId,
        int shiftId)
    {
        // Create Domain Entity
        return new StoryBeat
        {
            PlayerId = playerId,
            ShiftId = shiftId,
            IsAiGenerated = true,
            ContentJson = response.Beat.ContentJson,
            SenderName = response.Beat.SenderName,
            BeatType = response.Beat.BeatType,
            App = response.Beat.App,
            DelaySeconds = response.Beat.DelaySeconds,
            DesktopEvent = response.Beat.DesktopEvent
        };
    }

    public List<Choice> MapToChoices(
        AiNarrativeGenerationResponse response,
        int playerId,
        int beatId,
        bool IsEvaluateable)
    {
        return response.Choices.Select(c => new Choice
        {
            ChoiceText = c.Text,
            Tier = c.Tier,
            BeatId = beatId,
            ChoiceIndex = c.Index,
            ImmediateFeedback = c.ImmediateFeedback,
            IsEvaluateable = false,
        }).ToList();
    }
}
