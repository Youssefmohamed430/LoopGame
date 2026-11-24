using Hangfire;
using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.IServices.LearningAndContentServices;
using Microsoft.Extensions.Logging;

namespace LoopGame.Application.BackgroundJobs;

public sealed class GenerateDynamicConsequenceJob(
    INarrativeRuntimeOrchestrator orchestrator,
    ILogger<GenerateDynamicConsequenceJob> logger)
{
    [JobDisplayName("Generate narrative consequence for player {0}, choice {1}")]
    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [30, 120, 300], OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task RunAsync(int playerId, int choiceId, CancellationToken cancellationToken = default)
    {
        var result = await orchestrator.GenerateAsync(
            playerId,
            choiceId,
            NarrativeTrigger.DeferredConsequence,
            cancellationToken);

        if (result.IsFailure)
        {
            logger.LogWarning(
                "Dynamic consequence generation failed for player {PlayerId}, choice {ChoiceId}; code {ErrorCode}",
                playerId,
                choiceId,
                result.Error.Code);
            throw new InvalidOperationException($"Dynamic consequence generation failed ({result.Error.Code}).");
        }
    }
}
