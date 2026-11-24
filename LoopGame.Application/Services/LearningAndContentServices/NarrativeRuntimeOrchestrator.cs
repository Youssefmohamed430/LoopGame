using System.Diagnostics;
using System.Globalization;
using LoopGame.Application.Dtos.AiNarrative.Common;
using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;
using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Application.Services.LearningAndContentServices.AiGenerationPipeline;
using LoopGame.Domain.Abstractions;
using LoopGame.Domain.Entities.Assessment;
using LoopGame.Domain.Entities.Audit;
using LoopGame.Domain.Entities.Narrative;
using LoopGame.Domain.Entities.Player;
using LoopGame.Domain.Enums;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace LoopGame.Application.Services.LearningAndContentServices;

/// <summary>
/// Orchestrates both immediate branches and deferred consequences. Deferred calls are
/// intended to be invoked by Hangfire; this service never enqueues its own job.
/// </summary>
public sealed class NarrativeRuntimeOrchestrator(
    IUnitOfWork unitOfWork,
    IAiNarrativeClient aiClient,
    DeterministicNarrativeValidator validator,
    AiNarrativeMapper mapper,
    INarrativeFallbackProvider fallbackProvider,
    NarrativeGenerationMetrics metrics,
    ILogger<NarrativeRuntimeOrchestrator> logger,
    IOptions<NarrativeRuntimeOptions> options) : INarrativeRuntimeOrchestrator
{
    private const string ImmediateFallbackKey = "fallback.immediate_branch.v1";
    private const string ConsequenceFallbackKey = "fallback.deferred_consequence.v1";

    public async Task<Result<NarrativeRuntimeResult>> GenerateAsync(
        int playerId,
        int choiceId,
        NarrativeTrigger trigger,
        CancellationToken cancellationToken = default)
    {
        if (playerId <= 0 || choiceId <= 0 || !Enum.IsDefined(trigger))
            return Result.Failure<NarrativeRuntimeResult>(ChoiceErrors.InvalidId);

        var player = await unitOfWork.GetRepository<Player>()
            .FindAsync(p => p.PlayerId == playerId);
        if (player is null)
            return Result.Failure<NarrativeRuntimeResult>(ChoiceErrors.PlayerNotFound);

        var choice = await unitOfWork.GetRepository<Choice>()
            .FindAsync(c => c.ChoiceId == choiceId, ["Beat", "Beat.Shift", "Consequence"]);
        if (choice is null || choice.Beat is null)
            return Result.Failure<NarrativeRuntimeResult>(ChoiceErrors.ChoiceNotFound);

        if (choice.Beat.PlayerId.HasValue && choice.Beat.PlayerId != playerId)
            return Result.Failure<NarrativeRuntimeResult>(ChoiceErrors.ForbiddenAccess);

        var submittedChoice = await unitOfWork.GetRepository<PlayerChoice>()
            .FindAsync(pc => pc.PlayerId == playerId && pc.ChoiceId == choiceId && pc.BeatId == choice.BeatId);
        if (submittedChoice is null)
            return Result.Failure<NarrativeRuntimeResult>(ChoiceErrors.ChoiceNotSubmitted);

        if (trigger == NarrativeTrigger.ImmediateBranch &&
            (!choice.Beat.IsAnchorBeat || choice.Beat.IsAiGenerated || choice.Beat.PlayerId.HasValue ||
             choice.Beat.ShiftId != player.CurrentShiftId))
            return Result.Failure<NarrativeRuntimeResult>(NarrativeErrors.NotEligibleAnchor);

        if (trigger == NarrativeTrigger.DeferredConsequence &&
            choice.Tier is not (ChoiceTier.Debt or ChoiceTier.Mistake))
            return Result.Failure<NarrativeRuntimeResult>(NarrativeErrors.NotEligibleConsequence);

        var targetShift = trigger == NarrativeTrigger.ImmediateBranch
            ? choice.Beat.Shift
            : unitOfWork.GetRepository<Shift>().FindAll(s =>
                    s.ChapterNumber > choice.Beat.Shift.ChapterNumber ||
                    (s.ChapterNumber == choice.Beat.Shift.ChapterNumber &&
                    s.ShiftNumber > choice.Beat.Shift.ShiftNumber))
                .OrderBy(s => s.ChapterNumber)
                .ThenBy(s => s.ShiftNumber)
                .FirstOrDefault();

        if (targetShift is null)
            return Result.Failure<NarrativeRuntimeResult>(NarrativeErrors.ShiftNotFound);

        var beatKey = $"runtime:{playerId}:{(int)trigger}:{choiceId}";
        var existing = unitOfWork.GetRepository<StoryBeat>()
            .FindAll(b => b.BeatKey == beatKey && b.PlayerId == playerId, ["Choices", "GenerationLog"])
            .FirstOrDefault();
        if (existing is not null)
            return Result.Success(new NarrativeRuntimeResult(
                existing,
                existing.Choices.OrderBy(c => c.ChoiceIndex).ToList(),
                existing.GenerationLog?.UsedFallback ?? false,
                existing.GenerationLog?.RepairAttempted ?? false,
                existing.GenerationLog?.RepairSucceeded ?? false));

        if (trigger == NarrativeTrigger.DeferredConsequence && choice.ConsequenceId.HasValue)
            return Result.Failure<NarrativeRuntimeResult>(NarrativeErrors.ConsequenceAlreadyLinked);

        var progress = await unitOfWork.GetRepository<PlayerShiftProgress>()
            .FindAsync(p => p.PlayerId == playerId && p.ShiftId == choice.Beat.ShiftId);

        var mastery = unitOfWork.GetRepository<ConceptMasterySnapshot>()
            .FindAll(s => s.PlayerId == playerId)
            .OrderBy(s => s.MasteryScore)
            .Take(3)
            .Select(s => $"{s.ConceptTag}:{s.MasteryScore.ToString("0.00", CultureInfo.InvariantCulture)}")
            .ToArray();
        var contextSummary = BuildContextSummary(progress?.SessionContext, mastery);
        var fallbackKey = trigger == NarrativeTrigger.ImmediateBranch
            ? ImmediateFallbackKey
            : ConsequenceFallbackKey;

        var request = new AiNarrativeGenerationRequest
        {
            Trigger = trigger,
            Player = new PlayerContextDto { PlayerId = playerId, Rank = (int)player.Rank },
            Shift = new ShiftContextDto { ShiftId = targetShift.ShiftId, Concept = targetShift.ConceptTag.ToString() },
            Anchor = new NarrativeAnchorDto
            {
                StoryBeatId = choice.BeatId,
                SelectedChoiceText = choice.ChoiceText
            },
            ContextSummary = contextSummary,
            FallbackKey = fallbackKey,
            Constraints = new GenerationConstraintsDto()
        };

        var timer = Stopwatch.StartNew();
        AiNarrativeGenerationResponse? candidate = null;
        var validationPassed = false;
        var repairAttempted = false;
        bool? repairSucceeded = null;
        var usedFallback = false;
        string? failureReason = null;

        try
        {
            var generationBudget = trigger == NarrativeTrigger.ImmediateBranch
                ? TimeSpan.FromSeconds(options.Value.ImmediateTimeoutSeconds)
                : TimeSpan.FromSeconds(options.Value.DeferredTimeoutSeconds);
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(generationBudget);

            candidate = await aiClient.GenerateAsync(request, budget.Token);
            var validation = validator.Validate(candidate, trigger);
            if (!validation.IsValid)
            {
                repairAttempted = true;
                candidate = await aiClient.RepairAsync(new AiNarrativeRepairRequest
                {
                    OriginalRequest = request,
                    Candidate = candidate,
                    ValidationErrors = validation.Errors.ToList()
                }, budget.Token);
                validation = validator.Validate(candidate, trigger);
                repairSucceeded = validation.IsValid;
                metrics.RecordRepair(trigger, repairSucceeded.Value);
            }

            validationPassed = validation.IsValid;
            if (!validationPassed)
                failureReason = "validation_failed_after_single_repair";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            timer.Stop();
            metrics.RecordOperation(trigger, "caller_cancelled", timer.Elapsed.TotalMilliseconds);
            throw;
        }
        catch (OperationCanceledException)
        {
            failureReason = "provider_timeout";
        }
        catch (TimeoutException)
        {
            failureReason = "provider_timeout";
        }
        catch (Exception)
        {
            failureReason = "provider_or_contract_failure";
        }

        if (!validationPassed)
        {
            if (repairAttempted && !repairSucceeded.HasValue)
                metrics.RecordRepair(trigger, succeeded: false);
            metrics.RecordFailure(trigger, failureReason ?? "generation_failed");
            usedFallback = true;
            candidate = fallbackProvider.GetFallback(trigger);
            var fallbackValidation = validator.Validate(candidate, trigger);
            if (!fallbackValidation.IsValid)
                throw new InvalidOperationException("The configured curated narrative fallback failed deterministic validation.");
            metrics.RecordFallback(trigger, failureReason ?? "generation_failed");
            logger.LogWarning("Narrative generation used curated fallback for {Trigger}; reason {Reason}", trigger, failureReason);
        }

        timer.Stop();
        try
        {
            var result = await PersistAsync(
                playerId, submittedChoice, targetShift, trigger, beatKey, candidate!, usedFallback,
                repairAttempted, repairSucceeded, validationPassed, (int)Math.Min(timer.ElapsedMilliseconds, int.MaxValue),
                failureReason, cancellationToken);
            metrics.RecordOperation(trigger, usedFallback ? "fallback" : "success", timer.Elapsed.TotalMilliseconds);
            return result;
        }
        catch (Exception)
        {
            metrics.RecordOperation(trigger, "persistence_failure", timer.Elapsed.TotalMilliseconds);
            logger.LogError("Narrative persistence failed for {Trigger}; no generated rows were committed", trigger);
            throw;
        }
    }

    private async Task<Result<NarrativeRuntimeResult>> PersistAsync(
        int playerId,
        PlayerChoice submittedChoice,
        Shift shift,
        NarrativeTrigger trigger,
        string beatKey,
        AiNarrativeGenerationResponse response,
        bool usedFallback,
        bool repairAttempted,
        bool? repairSucceeded,
        bool validationPassed,
        int elapsedMs,
        string? failureReason,
        CancellationToken cancellationToken)
    {
        var beat = mapper.MapToStoryBeat(response, playerId, shift.ShiftId);
        beat.BeatKey = beatKey;
        beat.IsAiGenerated = !usedFallback;
        beat.HasChoices = response.Choices.Count > 0;
        beat.IsAnchorBeat = false;
        beat.SequenceOrder = trigger == NarrativeTrigger.DeferredConsequence
            ? null
            : (unitOfWork.GetRepository<StoryBeat>().FindAll(b => b.ShiftId == shift.ShiftId)
                .Select(b => (int?)b.SequenceOrder).Max() ?? 0) + 1;

        var log = new NarrativeGenerationLog
        {
            PlayerId = playerId,
            ShiftId = shift.ShiftId,
            OperationType = trigger.ToString(),
            ModelName = options.Value.Provider,
            ResponseTimeMs = elapsedMs,
            ValidationPassed = validationPassed,
            RepairAttempted = repairAttempted,
            RepairSucceeded = repairSucceeded,
            UsedFallback = usedFallback,
            StoryBeat = beat
        };
        log.SetFailureReason(failureReason);
        beat.GenerationLog = log;

        var generatedChoices = mapper.MapToChoices(response, playerId, beat.BeatId);
        beat.Choices = generatedChoices;

        Consequence? consequence = null;
        ConsequenceQueue? queue = null;
        if (trigger == NarrativeTrigger.DeferredConsequence)
        {
            consequence = new Consequence
            {
                Beat = beat,
                SourcePlayerChoice = submittedChoice,
                InjectPosition = response.InjectPosition ?? "start"
            };
            beat.Consequence = consequence;
            queue = new ConsequenceQueue { PlayerId = playerId, Consequence = consequence };
        }

        PlayerSave? branchSave = null;
        if (trigger == NarrativeTrigger.ImmediateBranch)
        {
            branchSave = await unitOfWork.GetRepository<PlayerSave>()
                .FindAsync(save => save.PlayerId == playerId);
            if (branchSave is null)
            {
                branchSave = new PlayerSave
                {
                    PlayerId = playerId,
                    Beat = beat,
                    SaveLabel = "Auto-save after dynamic branch",
                    SavedAt = DateTime.UtcNow
                };
            }
            else
            {
                branchSave.Beat = beat;
                branchSave.SaveLabel = "Auto-save after dynamic branch";
                branchSave.SavedAt = DateTime.UtcNow;
            }
        }

        var ownsTransaction = !unitOfWork.HasActiveTransaction;
        try
        {
            if (ownsTransaction)
                await unitOfWork.BeginTransactionAsync(cancellationToken);
            await unitOfWork.GetRepository<StoryBeat>().AddAsync(beat);
            await unitOfWork.GetRepository<NarrativeGenerationLog>().AddAsync(log);
            foreach (var generatedChoice in generatedChoices)
                await unitOfWork.GetRepository<Choice>().AddAsync(generatedChoice);
            if (consequence is not null)
                await unitOfWork.GetRepository<Consequence>().AddAsync(consequence);
            if (queue is not null)
                await unitOfWork.GetRepository<ConsequenceQueue>().AddAsync(queue);
            if (branchSave is not null && branchSave.SaveId == 0)
                await unitOfWork.GetRepository<PlayerSave>().AddAsync(branchSave);

            await unitOfWork.SaveAsync(cancellationToken);
            if (ownsTransaction)
                await unitOfWork.CommitAsync(cancellationToken);
        }
        catch
        {
            if (ownsTransaction)
                await unitOfWork.RollbackAsync(CancellationToken.None);
            throw;
        }

        return Result.Success(new NarrativeRuntimeResult(beat, generatedChoices, usedFallback, repairAttempted, repairSucceeded ?? false));
    }

    private static string BuildContextSummary(string? sessionContext, IReadOnlyCollection<string> weakestConcepts)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(sessionContext))
            parts.Add(sessionContext.Trim());
        if (weakestConcepts.Count > 0)
            parts.Add("Mastery focus: " + string.Join(", ", weakestConcepts));

        var summary = string.Join(" ", parts);
        return summary.Length <= PlayerShiftProgress.MaxSessionContextLength
            ? summary
            : summary[..PlayerShiftProgress.MaxSessionContextLength];
    }
}
