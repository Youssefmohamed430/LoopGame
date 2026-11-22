using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;

namespace LoopGame.Application.Services.LearningAndContentServices.AiGenerationPipeline;

public class DeterministicNarrativeValidator
{
    public NarrativeValidationResult Validate(AiNarrativeGenerationResponse aiNarrativeGenerationResponse)
    {
        var errors = new List<NarrativeValidationError>();

        // Validate the content of the narrative
        ValidateTheContent(aiNarrativeGenerationResponse, errors);

        // Validate the choices associated with the narrative
        ValidateTheChoices(aiNarrativeGenerationResponse, errors);

        // Validate the Values Of Enums
        ValidateBeatsTypeEnum(aiNarrativeGenerationResponse, errors);

        ValidateBeatsAppEnum(aiNarrativeGenerationResponse, errors);

        //if (aiNarrativeGenerationResponse. == NarrativeTrigger.DeferredConsequence)
        //{
        //    var hasNegativeChoice = aiNarrativeGenerationResponse.Choices.Any(choice =>
        //        choice.Tier is "Debt" or "Mistake");

        //    if (!hasNegativeChoice)
        //    {
        //        AddError(
        //            "MISSING_NEGATIVE_CHOICE",
        //            "choices",
        //            "A deferred consequence requires at least one Debt or Mistake choice.");
        //    }
        //}

        ValidateExistingOfInjectPositionForNarrativeBeats(aiNarrativeGenerationResponse, errors);

        if (errors.Count == 0)
        {
            return new NarrativeValidationResult
            {
                Errors = Array.Empty<NarrativeValidationError>()
            };
        }
        return new NarrativeValidationResult
        {
            Errors = errors
        };
    }

    private static void ValidateExistingOfInjectPositionForNarrativeBeats(AiNarrativeGenerationResponse aiNarrativeGenerationResponse, List<NarrativeValidationError> errors)
    {
        if (aiNarrativeGenerationResponse.Beat.BeatType == BeatType.Narrative &&
                    aiNarrativeGenerationResponse.InjectPosition == null)
        {
            errors.Add(new NarrativeValidationError { Code = "MissingInjectPosition", Path = "injectPosition", Message = "Inject position is required for narrative beats." });
        }
    }

    private static void ValidateBeatsAppEnum(AiNarrativeGenerationResponse aiNarrativeGenerationResponse, List<NarrativeValidationError> errors)
    {
        if (aiNarrativeGenerationResponse.Beat.App != BeatApp.LoopCode ||
                    aiNarrativeGenerationResponse.Beat.App != BeatApp.MailLoop ||
                    aiNarrativeGenerationResponse.Beat.App != BeatApp.Notification ||
                    aiNarrativeGenerationResponse.Beat.App != BeatApp.System ||
                    aiNarrativeGenerationResponse.Beat.App != BeatApp.VideoCall ||
                    aiNarrativeGenerationResponse.Beat.App != BeatApp.WhatsUpp)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "InvalidBeatApp",
                Path = "beat.app",
                Message = $"The beat app {aiNarrativeGenerationResponse.Beat.App} is not valid."
            });
        }
    }

    private static void ValidateBeatsTypeEnum(AiNarrativeGenerationResponse aiNarrativeGenerationResponse, List<NarrativeValidationError> errors)
    {
        if (aiNarrativeGenerationResponse.Beat.BeatType != BeatType.Narrative || aiNarrativeGenerationResponse.Beat.BeatType != BeatType.Consequence)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "InvalidBeatType",
                Path = "beat.beatType",
                Message = $"The beat type {aiNarrativeGenerationResponse.Beat.BeatType} is not valid."
            });
        }
    }

    private static void ValidateTheChoices(AiNarrativeGenerationResponse aiNarrativeGenerationResponse, List<NarrativeValidationError> errors)
    {
        var choices = aiNarrativeGenerationResponse.Choices;

        if (choices is null || choices.Count == 0)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "MissingChoices",
                Path = "choices",
                Message = "At least one choice is required."
            });
        }
        else
        {
            ValidateTheCountOfChoices(errors, choices);

            for (int i = 0; i < choices.Count; i++)
            {
                var choice = choices[i];
                ValidateContentOfChoice(errors, i, choice);

                var expectedIndex = i + 1;

                ValidateTheIndex(errors, i, choice, expectedIndex);

                ValidateTheTier(errors, i, choice);
            }
        }
    }

    private static void ValidateTheCountOfChoices(List<NarrativeValidationError> errors, IReadOnlyList<AiChoiceDto> choices)
    {
        if (choices.Count > 4)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "TooManyChoices",
                Path = "choices",
                Message = "A maximum of 4 choices is allowed."
            });
        }
    }

    private static void ValidateContentOfChoice(List<NarrativeValidationError> errors, int i, AiChoiceDto choice)
    {
        if (string.IsNullOrWhiteSpace(choice.Text))
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "EmptyChoiceText",
                Path = $"choices[{i}].text",
                Message = $"Choice at index {i} has empty text."
            });
        }
    }

    private static void ValidateTheIndex(List<NarrativeValidationError> errors, int i, AiChoiceDto choice, int expectedIndex)
    {
        if (choice.Index != expectedIndex)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "NonSequentialChoiceIndex",
                Path = $"choices[{i}].index",
                Message = $"Expected choice index {expectedIndex}, but got {choice.Index}."
            });
        }
    }

    private static void ValidateTheTier(List<NarrativeValidationError> errors, int i, AiChoiceDto choice)
    {
        if (choice.Tier != ChoiceTier.Acceptable ||
                            choice.Tier != ChoiceTier.Ideal ||
                            choice.Tier != ChoiceTier.Debt ||
                            choice.Tier == ChoiceTier.Mistake)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "InvalidChoiceTier",
                Path = $"choices[{i}].tier",
                Message = $"Choice at index {i} has an invalid tier value: {choice.Tier}."
            });
        }
    }

    private static void ValidateTheContent(AiNarrativeGenerationResponse aiNarrativeGenerationResponse, List<NarrativeValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(aiNarrativeGenerationResponse.Beat.ContentJson.Text))
        {
            errors.Add(new NarrativeValidationError
            {
                Code = "EmptyNarrative",
                Path = "narrative",
                Message = "The narrative cannot be empty."
            });
        }
    }
}
