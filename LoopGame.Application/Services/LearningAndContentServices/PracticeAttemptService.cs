using System.Text.Json;
using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Domain.Entities.Code;
using LoopGame.Domain.Enums;
using LoopGame.Domain.ValueObjects;

namespace LoopGame.Application.Services.LearningAndContentServices;

/// <summary>
/// Stages a PracticeAttempt entity in the repository.
/// Does NOT call SaveAsync — the orchestrator (PracticeService) commits
/// all staged changes (Attempt + Progress) together in one UoW transaction.
/// </summary>
public sealed class PracticeAttemptService(IUnitOfWork _uow, ErrorClassificationService? classifier = null) : IPracticeAttemptService
{
    public async Task<int> RecordAttemptAsync(
        int playerId,
        ChoiceTier tier,
        IReadOnlyList<TestCaseResult> testResults,
        CodeSubmitRequestDto code,
        int taskVersionId,
        CancellationToken ct = default)
    {
        var previousNumbers = _uow.GetRepository<PracticeAttempt>()
            .FindAll(a => a.PlayerId == playerId && a.TaskId == code.TaskId)
            .Select(a => a.AttemptNumber)
            .ToList();
        var previous = previousNumbers.Count == 0 ? 0 : previousNumbers.Max();
        var classification = (classifier ?? new ErrorClassificationService()).Classify(testResults);
        var attempt = new PracticeAttempt
        {
            PlayerId      = playerId,
            TaskId        = code.TaskId,
            SubmittedCode = code.SubmittedCode,
            Tier          = tier,
            TestResults   = JsonSerializer.Serialize(testResults),
            HintUsed      = code.HintUsed,
            TimeSpentSec  = code.TimeSpentSec,
            IsCompleted = tier == ChoiceTier.Ideal || tier == ChoiceTier.Acceptable ?  true : false,
            AttemptNumber = previous + 1,
            TaskVersionId = taskVersionId,
            SessionId = code.SessionId,
            IdempotencyKey = code.IdempotencyKey,
            IsCorrect = testResults.Count > 0 && testResults.All(r => r.Passed),
            IsFirstAttemptCorrect = previous == 0 ? testResults.Count > 0 && testResults.All(r => r.Passed) : null,
            ErrorType = classification.ErrorType.ToString(),
            LearningCategory = classification.Category.ToString(),
            TaxonomyVersion = classification.TaxonomyVersion,
            ClassificationSource = classification.Source,
            ClassificationConfidence = classification.Confidence,
            IsClassificationConfirmed = classification.IsConfirmed,
            ClassificationExplanation = classification.Explanation,
            ClassifiedAt = classification.ClassifiedAt,
        };

        await _uow.GetRepository<PracticeAttempt>().AddAsync(attempt);

        return attempt.AttemptId;
    }
}
