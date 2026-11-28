using LoopGame.Application.IServices.EconomyAndProgressionServices;
using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Domain.Constants;
using LoopGame.Domain.Entities.Player;
using System.Text.Json;
using System.Text.Json.Serialization;
using UglyToad.PdfPig.Fonts.Standard14Fonts;

namespace LoopGame.Application.Services.LearningAndContentServices;

/// <summary>
/// Application-layer orchestrator for the Practice / Gate submission use case.
///
/// Responsibility: coordinate the SubmitCode workflow without owning any
/// individual business rule. All detailed logic is delegated to focused
/// specialist components.
///
/// Also handles task/test-case CRUD (Admin operations). If the project grows,
/// those can be split into a dedicated PracticeTaskAdminService.
/// </summary>
public class PracticeService(
    IUnitOfWork                _uow,
    IPracticeAccessService     _accessService,
    IAttemptPolicy             _attemptPolicy,
    ICodeExecutionService      _codeExecutor,
    ITierCalculationPolicy     _tierPolicy,
    IPracticeAttemptService    _attemptService,
    IProgressionService        _progressionService,
    IEventPublisher            _eventPublisher,
    IAssessmentJobScheduler    _assessmentJobScheduler,
    IEconomyService            _economyService)
    : IPracticeService
{
    // ══════════════════════════════════════════════════════════════════════════
    // Player-facing: get task (visible test cases only)
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<Result<List<PracticeDto>>> GetTasks()
    {
        var tasks = _uow.GetRepository<PracticeTask>()
            .FindAll<PracticeDto>(pt => true, new[] { "TestCases", "Shift" })
            .OrderBy(t => t.ShiftId)
            .ThenBy(t => t.TaskOrder)
            .ToList();

        return Result.Success(tasks);
    }

    public async Task<Result<PracticeDto>> GetTaskAsync(int ShiftId, int PlayerId)
    {
        var practiceTasks = _uow.GetRepository<PracticeAttempt>()
            .FindAll(pa => pa.PlayerId == PlayerId &&
                           pa.Task.ShiftId == ShiftId &&
                           pa.IsCompleted,
                           ["Task"])
            .OrderBy(pa => pa.SubmittedAt)
            .Select(pa => pa.Task)
            .ToList();

        var taskOrder = practiceTasks.LastOrDefault()?.TaskOrder;

        var task = await _uow.GetRepository<PracticeTask>()
            .FindAsync<PracticeDto>(p => p.ShiftId == ShiftId && p.TaskOrder == taskOrder + 1);

        if (task is null)
            return Result.Failure<PracticeDto>(PracticeErrors.TasksCompleted);

        // Filter out hidden test cases for the player-facing view.
        task.TestCases = task.TestCases?.Where(t => !t.IsHidden).ToList();

        return Result.Success(task);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Player-facing: submit code (main use-case orchestration)
    // ══════════════════════════════════════════════════════════════════════════

    public async Task<Result<CodeSubmitResponseDto>> SubmitCode(int PlayerId, CodeSubmitRequestDto code)
    {
        // ── 1. Validate access ─────────────────────────────────────────────────
        var accessResult = await _accessService.ValidateAccessAsync(PlayerId, code.TaskId);
        if (accessResult.IsFailure)
            return Result.Failure<CodeSubmitResponseDto>(accessResult.Error);

        var ctx = accessResult.Value;

        // ── 2. Load task with ALL test cases (including hidden) ────────────────
        var task = _uow.GetRepository<PracticeTask>()
            .Find(t => t.TaskId == code.TaskId, new[] { "TestCases", "Shift" });

        if (task is null)
            return Result.Failure<CodeSubmitResponseDto>(PracticeErrors.TaskNotFound);

        var taskVersion = _uow.GetRepository<PracticeTaskVersion>()
            .FindAll(v => v.TaskId == task.TaskId)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefault();
        if (taskVersion is null)
            return Result.Failure<CodeSubmitResponseDto>(PracticeErrors.TaskNotFound);

        if (code.IdempotencyKey is { } idempotencyKey)
        {
            var priorAttempt = await _uow.GetRepository<PracticeAttempt>().FindAsync(a =>
                a.PlayerId == PlayerId && a.IdempotencyKey == idempotencyKey);
            if (priorAttempt is not null)
            {
                if (priorAttempt.TaskId != code.TaskId)
                    return Result.Failure<CodeSubmitResponseDto>(new Error("Practice.IdempotencyKeyConflict", "This idempotency key was already used for another task."));
                return Result.Success(new CodeSubmitResponseDto
                {
                    Tier = priorAttempt.Tier,
                    TestResults = priorAttempt.TestResults,
                    GateCleared = ctx.ShiftProgress.IsGateCleared,
                    StruggleDetected = ctx.Player.PracticeAttempts.Count(a => a.TaskId == code.TaskId) > 4
                });
            }
        }

        if (code.SessionId.HasValue)
        {
            var session = await _uow.GetRepository<PlayerSession>().FindAsync(s =>
                s.Id == code.SessionId.Value && s.PlayerId == PlayerId);
            if (session is null || session.Status != "Active" || session.IsPaused || session.ShiftId != ctx.ShiftId)
                return Result.Failure<CodeSubmitResponseDto>(new Error("Session.InvalidContext", "The session is not active for this player and shift."));
        }

        // ── 3. Validate MaxAttempts ────────────────────────────────────────────
        var attemptCheck = _attemptPolicy.CheckCanAttempt(PlayerId, code.TaskId, taskVersion.MaxAttempts);
        if (attemptCheck.IsFailure)
            return Result.Failure<CodeSubmitResponseDto>(attemptCheck.Error);

        // ── 4. Execute submitted code against all test cases ───────────────────
        var versionedTestCases = JsonSerializer.Deserialize<List<VersionedTestCase>>(taskVersion.TestCasesJson) ?? [];
        var testResults = (await _codeExecutor.ExecuteAsync(code.SubmittedCode, versionedTestCases.Select(tc => new TestCase
        {
            TestCaseId = tc.TestCaseId,
            TaskId = task.TaskId,
            TestInput = tc.TestInput,
            ExpectedOutput = tc.ExpectedOutput,
            IsHidden = tc.IsHidden,
            Description = tc.Description
        }).ToList()))
            .AsReadOnly();

        // ── 5. Calculate tier ──────────────────────────────────────────────────
        var tier = _tierPolicy.Calculate(testResults);

        var ownsTransaction = !_uow.HasActiveTransaction;
        if (ownsTransaction)
            await _uow.BeginTransactionAsync();

        try
        {
        // ── 6. Record PracticeAttempt (staged, not yet committed) ──────────────
        var attemptId = await _attemptService.RecordAttemptAsync(PlayerId, tier,testResults, code, taskVersion.TaskVersionId);

        _eventPublisher.Publish(new GameEventDto(
            PlayerId,
            EventType: AssessmentWeights.EventTypes.PracticeAttempt,
            ConceptTag: taskVersion.ConceptTag,
            Tier: tier.ToString(),
            PayloadJson: JsonSerializer.Serialize(new { taskId = code.TaskId, attemptId, taskVersionId = taskVersion.TaskVersionId, timeSpentSec = code.TimeSpentSec, testResults }),
            ShiftId: ctx.ShiftId,
            TaskId: code.TaskId,
            SessionId: code.SessionId));
        
        // ── احفظ الـ Attempt الأول عشان ProgressionService يلاقيه ──
        await _uow.SaveAsync();
        
        // ── 7. Process PlayerShiftProgress / Gate (staged, not yet committed) ──
        var progressResult = await _progressionService.ProcessSubmissionAsync(ctx.ShiftProgress, tier, code.TaskId);
        if (progressResult.IsFailure)
        {
            if (ownsTransaction) await _uow.RollbackAsync();
            return Result.Failure<CodeSubmitResponseDto>(progressResult.Error);
        }

        var gateProgress = progressResult.Value;

        // ── 8. Apply EGP reward (staged, not yet committed) ─────────────────────
        if (taskVersion.EgpReward > 0)
        {
            var rewardResult = await _economyService.ApplyEgpDeltaAsync(PlayerId, taskVersion.EgpReward, TransactionType.Bonus, $"Practice Task {task.TaskId} Attempt {attemptId}");
            if (rewardResult.IsFailure)
            {
                if (ownsTransaction) await _uow.RollbackAsync();
                return Result.Failure<CodeSubmitResponseDto>(rewardResult.Error);
            }
        }

        // ── 9. Commit all staged changes atomically ────────────────────────────
        await _uow.SaveAsync();

        // ── 10. If gate was cleared: emit telemetry + schedule mastery ─────────
        if (gateProgress.GateCleared)
        {
            _eventPublisher.Publish(new GameEventDto(
                PlayerId,
                EventType:   AssessmentWeights.EventTypes.GateCleared,
                ConceptTag:  null,
                Tier:        null,
                PayloadJson: JsonSerializer.Serialize(new { shiftId = ctx.ShiftId, taskId = code.TaskId }),
                ShiftId: ctx.ShiftId,
                TaskId: code.TaskId));

            _eventPublisher.Publish(new GameEventDto(
                PlayerId,
                EventType:   AssessmentWeights.EventTypes.ShiftCompleted,
                ConceptTag:  null,
                Tier:        null,
                PayloadJson: JsonSerializer.Serialize(new { shiftId = ctx.ShiftId }),
                ShiftId: ctx.ShiftId));

        }

        // Persist progression and any emitted gate telemetry together.
        await _uow.SaveAsync();
        if (ownsTransaction)
            await _uow.CommitAsync();
        if (gateProgress.GateCleared && ownsTransaction)
            _assessmentJobScheduler.EnqueueMasteryComputation(PlayerId, ctx.ShiftId);

        // ── 12. Build and return response ──────────────────────────────────────
        bool struggleDetected = ctx.Player.PracticeAttempts
            .Count(p => p.TaskId == code.TaskId) > 4;

        return Result.Success(new CodeSubmitResponseDto
        {
            Tier             = tier,
            TestResults      = JsonSerializer.Serialize(testResults),
            GateCleared      = gateProgress.GateCleared,
            StruggleDetected = struggleDetected,
        });
        }
        catch
        {
            if (ownsTransaction && _uow.HasActiveTransaction)
                await _uow.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Admin / Task management operations
    // ══════════════════════════════════════════════════════════════════════════

    public Result<PracticeDto> AddPracticeTask(CreatePracticeDto practice)
    {
        var shift = _uow.GetRepository<Shift>()
            .Find(s => s.ShiftId == practice.ShiftId);

        if (shift == null)
            return Result.Failure<PracticeDto>(PracticeErrors.ShiftNotFound);

        if (practice.TaskOrder is <= 0 or > byte.MaxValue)
            return Result.Failure<PracticeDto>(PracticeErrors.InvalidTaskOrder);

        if (string.IsNullOrWhiteSpace(practice.Title))
            return Result.Failure<PracticeDto>(PracticeErrors.InvalidTitle);

        if (string.IsNullOrWhiteSpace(practice.Description))
            return Result.Failure<PracticeDto>(PracticeErrors.InvalidDescription);

        if (!Enum.IsDefined(typeof(Concept), practice.ConceptTag))
            return Result.Failure<PracticeDto>(PracticeErrors.InvalidConceptTag);

        if(practice.EgpReward <= 0)
            return Result.Failure<PracticeDto>(PracticeErrors.NegativeEgpReward);

        if (practice.MaxAttempts is < 0 or > short.MaxValue)
            return Result.Failure<PracticeDto>(PracticeErrors.MaxAttemptsInvalid);

        var task = practice.Adapt<PracticeTask>();
        return ExecuteAtomically(() =>
        {
            _uow.GetRepository<PracticeTask>().AddAsync(task).GetAwaiter().GetResult();
            _uow.SaveAsync().GetAwaiter().GetResult();
            AddTaskVersion(task);
            _uow.SaveAsync().GetAwaiter().GetResult();
            var dto = task.Adapt<PracticeDto>();
            dto.ShiftNumber = shift.ShiftNumber;
            return Result.Success(dto);
        });
    }

    public Result<PracticeDto> UpdatePracticeTask(int TaskId, UpdatePracticeDto practice)
    {
        var task = _uow.GetRepository<PracticeTask>()
            .FindWithTracking(pt => pt.TaskId == TaskId, new[] { "TestCases", "Shift", "Attempts" });

        if (task is null)
            return Result.Failure<PracticeDto>(PracticeErrors.TaskNotFound);

        if (practice.ConceptTag is { } conceptTag && !Enum.IsDefined(typeof(Concept), conceptTag))
            return Result.Failure<PracticeDto>(PracticeErrors.InvalidConceptTag);

        return ExecuteAtomically(() =>
        {
            ApplyTaskUpdates(practice, task);
            AddTaskVersion(task);
            _uow.GetRepository<PracticeTask>().UpdateAsync(task).GetAwaiter().GetResult();
            _uow.SaveAsync().GetAwaiter().GetResult();
            return Result.Success(task.Adapt<PracticeDto>());
        });
    }

    public Result<TestCaseDto> UpdateTestCasesAtPracticeTask(int TestId, TestCaseDto testCaseDto)
    {
        var testCase = _uow.GetRepository<TestCase>()
            .FindWithTracking(tc => tc.TestCaseId == TestId);

        if (testCase is null)
            return Result.Failure<TestCaseDto>(PracticeErrors.TestCaseNotFound);

        return ExecuteAtomically(() =>
        {
            testCase.TestInput = testCaseDto.TestInput ?? testCase.TestInput;
            testCase.Description = testCaseDto.Description ?? testCase.Description;
            testCase.ExpectedOutput = testCaseDto.ExpectedOutput ?? testCase.ExpectedOutput;
            testCase.IsHidden = testCaseDto.IsHidden;
            if (testCase.TaskId is { } taskId)
            {
                var task = _uow.GetRepository<PracticeTask>().FindWithTracking(t => t.TaskId == taskId, ["TestCases"]);
                if (task is not null) AddTaskVersion(task, [testCase]);
            }
            _uow.GetRepository<TestCase>().UpdateAsync(testCase).GetAwaiter().GetResult();
            _uow.SaveAsync().GetAwaiter().GetResult();
            return Result.Success(testCaseDto);
        });
    }

    public Result<List<TestCaseDto>> AddTestCasesAtPracticeTask(List<TestCaseDto> testCaseDtos)
    {
        if (testCaseDtos is null || testCaseDtos.Count == 0)
            return Result.Failure<List<TestCaseDto>>(PracticeErrors.TestCasesEmpty);

        var validatedTaskIds = new HashSet<int>();

        foreach (var testCase in testCaseDtos)
        {
            if (testCase.TaskId is null or <= 0)
                return Result.Failure<List<TestCaseDto>>(PracticeErrors.InvalidTestCaseTaskId);

            if (testCase.TestInput is null)
                return Result.Failure<List<TestCaseDto>>(PracticeErrors.InvalidTestInput);

            if (string.IsNullOrWhiteSpace(testCase.ExpectedOutput))
                return Result.Failure<List<TestCaseDto>>(PracticeErrors.InvalidExpectedOutput);

            if(testCase.TaskId is not null && testCase.SideTaskId is not null)
                return Result.Failure<List<TestCaseDto>>(PracticeErrors.TestCaseDuplicate);

            if (validatedTaskIds.Add(testCase.TaskId.Value))
            {
                var task = _uow.GetRepository<PracticeTask>()
                    .Find(t => t.TaskId == testCase.TaskId.Value);

                if (task is null)
                    return Result.Failure<List<TestCaseDto>>(PracticeErrors.TaskNotFound);
            }

        }

        return ExecuteAtomically(() =>
        {
            foreach (var testCase in testCaseDtos)
            {
                var entity = testCase.Adapt<TestCase>();
                entity.SideTaskId = null;
                _uow.GetRepository<TestCase>().AddAsync(entity).GetAwaiter().GetResult();
            }
            _uow.SaveAsync().GetAwaiter().GetResult();
            foreach (var taskId in validatedTaskIds)
            {
                var task = _uow.GetRepository<PracticeTask>().FindWithTracking(t => t.TaskId == taskId, ["TestCases"]);
                if (task is not null) AddTaskVersion(task);
            }
            _uow.SaveAsync().GetAwaiter().GetResult();
            return Result.Success(testCaseDtos);
        });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Private helpers
    // ══════════════════════════════════════════════════════════════════════════

    private static void ApplyTaskUpdates(UpdatePracticeDto practice, PracticeTask task)
    {
        task.MaxAttempts = practice.MaxAttempts ?? task.MaxAttempts;
        task.StarterCode = practice.StarterCode ?? task.StarterCode;
        task.ConceptTag  = practice.ConceptTag ?? task.ConceptTag;
        task.Description = !string.IsNullOrWhiteSpace(practice.Description) ? practice.Description : task.Description;
        task.Difficulty  = !string.IsNullOrWhiteSpace(practice.Difficulty)  ? practice.Difficulty  : task.Difficulty;
        task.TaskOrder   = practice.TaskOrder ?? task.TaskOrder;
        task.Title       = !string.IsNullOrWhiteSpace(practice.Title) ? practice.Title : task.Title;
        task.EgpReward   = practice.EgpReward ?? task.EgpReward;
    }

    private void AddTaskVersion(PracticeTask task, IEnumerable<TestCase>? pendingTestCases = null)
    {
        var versionNumber = _uow.GetRepository<PracticeTaskVersion>()
            .FindAll(v => v.TaskId == task.TaskId)
            .Select(v => v.VersionNumber)
            .DefaultIfEmpty(0)
            .Max() + 1;
        var testCases = _uow.GetRepository<TestCase>()
            .FindAll(tc => tc.TaskId == task.TaskId)
            .OrderBy(tc => tc.TestCaseId)
            .ToDictionary(tc => tc.TestCaseId);
        if (pendingTestCases is not null)
            foreach (var testCase in pendingTestCases)
                testCases[testCase.TestCaseId] = testCase;
        var testCaseSnapshot = testCases.Values.OrderBy(tc => tc.TestCaseId).Select(tc => new
        {
            tc.TestCaseId,
            tc.TestInput,
            tc.ExpectedOutput,
            tc.IsHidden,
            tc.Description
        }).ToArray();
        _uow.GetRepository<PracticeTaskVersion>().AddAsync(new PracticeTaskVersion
        {
            TaskId = task.TaskId,
            VersionNumber = versionNumber,
            Title = task.Title,
            Description = task.Description,
            StarterCode = task.StarterCode,
            ConceptTag = task.ConceptTag,
            Difficulty = task.Difficulty,
            MaxAttempts = task.MaxAttempts,
            EgpReward = task.EgpReward,
            TestCasesJson = JsonSerializer.Serialize(testCaseSnapshot),
            CreatedAt = DateTime.UtcNow
        }).GetAwaiter().GetResult();
    }

    private T ExecuteAtomically<T>(Func<T> operation)
    {
        var ownsTransaction = !_uow.HasActiveTransaction;
        if (ownsTransaction) _uow.BeginTransactionAsync().GetAwaiter().GetResult();
        try
        {
            var result = operation();
            if (ownsTransaction) _uow.CommitAsync().GetAwaiter().GetResult();
            return result;
        }
        catch
        {
            if (ownsTransaction) _uow.RollbackAsync().GetAwaiter().GetResult();
            throw;
        }
    }

    private sealed record VersionedTestCase(int TestCaseId, string TestInput, string ExpectedOutput, bool IsHidden, string? Description);

}
