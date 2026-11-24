using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;

namespace LoopGame.Application.Services.LearningAndContentServices.AiGenerationPipeline;

public class DeterministicNarrativeValidator
{
    public NarrativeValidationResult Validate(
        AiNarrativeGenerationResponse aiNarrativeGenerationResponse,
        NarrativeTrigger? trigger = null)
    {
        var errors = new List<NarrativeValidationError>();

        if (aiNarrativeGenerationResponse is null || aiNarrativeGenerationResponse.Beat is null)
        {
            errors.Add(new NarrativeValidationError { Code = "MissingBeat", Path = "beat", Message = "A beat is required." });
            return new NarrativeValidationResult { Errors = errors };
        }

        if (aiNarrativeGenerationResponse.Beat.ContentJson is null)
        {
            errors.Add(new NarrativeValidationError { Code = "MissingContent", Path = "beat.contentJson", Message = "Beat content is required." });
            return new NarrativeValidationResult { Errors = errors };
        }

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

        ValidateInjectPosition(aiNarrativeGenerationResponse, errors);

        ValidateDesktopEvent(aiNarrativeGenerationResponse, errors);

        if (trigger == NarrativeTrigger.ImmediateBranch && aiNarrativeGenerationResponse.Beat.BeatType != BeatType.Narrative)
            errors.Add(new NarrativeValidationError { Code = "InvalidTriggerBeatType", Path = "beat.beatType", Message = "Immediate branches must produce narrative beats." });
        if (trigger == NarrativeTrigger.DeferredConsequence && aiNarrativeGenerationResponse.Beat.BeatType != BeatType.Consequence)
            errors.Add(new NarrativeValidationError { Code = "InvalidTriggerBeatType", Path = "beat.beatType", Message = "Deferred generation must produce consequence beats." });
        if (trigger == NarrativeTrigger.DeferredConsequence &&
            aiNarrativeGenerationResponse.Choices?.Any(choice => choice.Tier is ChoiceTier.Debt or ChoiceTier.Mistake) != true)
            errors.Add(new NarrativeValidationError { Code = "MissingDeferredChoice", Path = "choices", Message = "Deferred consequence beats require a Debt or Mistake follow-up choice." });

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

    private static void ValidateInjectPosition(AiNarrativeGenerationResponse aiNarrativeGenerationResponse, List<NarrativeValidationError> errors)
    {
        if (aiNarrativeGenerationResponse.Beat.BeatType == BeatType.Consequence &&
            aiNarrativeGenerationResponse.InjectPosition is not ("start" or "end"))
        {
            errors.Add(new NarrativeValidationError { Code = "InvalidInjectPosition", Path = "injectPosition", Message = "Consequence beats require injectPosition 'start' or 'end'." });
        }
    }

    private static void ValidateBeatsAppEnum(AiNarrativeGenerationResponse aiNarrativeGenerationResponse, List<NarrativeValidationError> errors)
    {
        if (!Enum.IsDefined(aiNarrativeGenerationResponse.Beat.App))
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
        if (!Enum.IsDefined(aiNarrativeGenerationResponse.Beat.BeatType))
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
        if (string.IsNullOrWhiteSpace(choice.Text) || choice.Text.Length > 500)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = string.IsNullOrWhiteSpace(choice.Text) ? "EmptyChoiceText" : "ChoiceTextTooLong",
                Path = $"choices[{i}].text",
                Message = $"Choice at index {i} must contain 1 to 500 characters."
            });
        }

        if (choice.ImmediateFeedback?.Length > 500)
            errors.Add(new NarrativeValidationError { Code = "FeedbackTooLong", Path = $"choices[{i}].immediateFeedback", Message = "Immediate feedback must be 500 characters or fewer." });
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
        if (!Enum.IsDefined(choice.Tier))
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
        if (string.IsNullOrWhiteSpace(aiNarrativeGenerationResponse.Beat.ContentJson.Text) ||
            aiNarrativeGenerationResponse.Beat.ContentJson.Text.Length > 4000)
        {
            errors.Add(new NarrativeValidationError
            {
                Code = string.IsNullOrWhiteSpace(aiNarrativeGenerationResponse.Beat.ContentJson.Text) ? "EmptyNarrative" : "NarrativeTooLong",
                Path = "beat.contentJson.text",
                Message = "Narrative text must contain 1 to 4000 characters."
            });
        }

        if (aiNarrativeGenerationResponse.Beat.SenderName?.Length > 100)
            errors.Add(new NarrativeValidationError { Code = "SenderNameTooLong", Path = "beat.senderName", Message = "Sender name must be 100 characters or fewer." });

        if (aiNarrativeGenerationResponse.Beat.DelaySeconds is < 0 or > 60)
            errors.Add(new NarrativeValidationError { Code = "InvalidDelay", Path = "beat.delaySeconds", Message = "Delay must be between 0 and 60 seconds." });
    }

    private static void ValidateDesktopEvent(AiNarrativeGenerationResponse response, List<NarrativeValidationError> errors)
    {
        var desktopEvent = response.Beat.DesktopEvent;
        if (desktopEvent is null)
            return;

        if (string.IsNullOrWhiteSpace(desktopEvent.EventType) || desktopEvent.EventType.Length > 50)
            errors.Add(new NarrativeValidationError { Code = "InvalidDesktopEventType", Path = "beat.desktopEvent.event_type", Message = "Desktop event type must contain 1 to 50 characters." });
        if (desktopEvent.AppName?.Length > 50)
            errors.Add(new NarrativeValidationError { Code = "InvalidDesktopEventApp", Path = "beat.desktopEvent.app_name", Message = "Desktop event app name must be 50 characters or fewer." });
        if (desktopEvent.NotificationTitle?.Length > 120)
            errors.Add(new NarrativeValidationError { Code = "InvalidNotificationTitle", Path = "beat.desktopEvent.notification_title", Message = "Notification title must be 120 characters or fewer." });
        if (desktopEvent.Payload?.Count > 20)
            errors.Add(new NarrativeValidationError { Code = "DesktopEventPayloadTooLarge", Path = "beat.desktopEvent.payload", Message = "Desktop event payload may contain at most 20 fields." });
    }
}
