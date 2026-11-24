using System.Text.Json;
using Infrastructure;
using LoopGame.Application.BackgroundJobs;
using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;
using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Application.Services.LearningAndContentServices;
using LoopGame.Application.Services.LearningAndContentServices.AiGenerationPipeline;
using LoopGame.Domain.Entities.Assessment;
using LoopGame.Domain.Entities.Audit;
using LoopGame.Domain.Entities.Narrative;
using LoopGame.Domain.Entities.Player;
using LoopGame.Domain.Enums;
using LoopGame.Domain.ValueObjects;
using LoopGame.Infrastructure.ExternalClients.AiNarrative;
using LoopGame.Infrastructure.Identity;
using LoopGame.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace LoopGame.Tests.Services;

[Trait("Category", "PostgresAcceptance")]
public sealed class NarrativeRuntimePostgresAcceptanceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Deferred_job_is_atomic_idempotent_and_player_scoped_at_next_shift_start()
    {
        var connectionString = GetTestConnectionString();
        if (connectionString is null)
        {
            output.WriteLine("Skipped: set LOOPGAME_TEST_POSTGRES to a dedicated PostgreSQL test database.");
            return;
        }

        var fixture = await CreateFixtureAsync(connectionString);
        try
        {
            await using var db = CreateDb(connectionString);
            var uow = new UnitOfWork(db);
            var ai = new Mock<IAiNarrativeClient>();
            ai.Setup(client => client.GenerateAsync(
                    It.Is<AiNarrativeGenerationRequest>(request => request.Trigger == NarrativeTrigger.DeferredConsequence),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(BuildResponse(NarrativeTrigger.DeferredConsequence));
            ai.Setup(client => client.GenerateAsync(
                    It.Is<AiNarrativeGenerationRequest>(request => request.Trigger == NarrativeTrigger.ImmediateBranch),
                    It.IsAny<CancellationToken>()))
                .ThrowsAsync(new HttpRequestException("simulated FastAPI outage"));
            var orchestrator = CreateOrchestrator(uow, ai.Object);
            var job = new GenerateDynamicConsequenceJob(orchestrator, NullLogger<GenerateDynamicConsequenceJob>.Instance);

            await job.RunAsync(fixture.PlayerId, fixture.DebtChoiceId);
            await job.RunAsync(fixture.PlayerId, fixture.DebtChoiceId); // Hangfire retry/replay

            var immediate = await orchestrator.GenerateAsync(
                fixture.PlayerId,
                fixture.DebtChoiceId,
                NarrativeTrigger.ImmediateBranch);
            Assert.True(immediate.IsSuccess);
            Assert.True(immediate.Value.UsedFallback);
            Assert.False(immediate.Value.Beat.IsAiGenerated);

            await using (var verify = CreateDb(connectionString))
            {
                var runtimeKey = $"runtime:{fixture.PlayerId}:{(int)NarrativeTrigger.DeferredConsequence}:{fixture.DebtChoiceId}";
                var generatedBeat = await verify.StoryBeats.SingleAsync(beat => beat.BeatKey == runtimeKey);
                Assert.Equal(fixture.PlayerId, generatedBeat.PlayerId);
                Assert.True(generatedBeat.IsAiGenerated);
                Assert.Null(generatedBeat.SequenceOrder);

                var consequence = await verify.Consequences.SingleAsync(item => item.BeatId == generatedBeat.BeatId);
                Assert.Equal(fixture.PlayerChoiceId, consequence.SourcePlayerChoiceId);
                var queue = await verify.ConsequenceQueues.SingleAsync(item => item.ConsequenceId == consequence.ConsequenceId);
                Assert.Equal(fixture.PlayerId, queue.PlayerId);
                Assert.Equal(1, await verify.StoryBeats.CountAsync(beat => beat.BeatKey == runtimeKey));
                Assert.Equal(1, await verify.ConsequenceQueues.CountAsync(item => item.ConsequenceId == consequence.ConsequenceId));
                Assert.Equal((short)3, (await verify.PlayerShiftProgresses.SingleAsync(p => p.PlayerId == fixture.PlayerId && p.ShiftId == fixture.SourceShiftId)).GateAttempts);
                Assert.Equal(0, await verify.ConceptMasterySnapshots.CountAsync(snapshot => snapshot.PlayerId == fixture.PlayerId));
            }

            await using (var playerOneDb = CreateDb(connectionString))
            {
                var playerOne = await playerOneDb.Players.SingleAsync(player => player.PlayerId == fixture.PlayerId);
                playerOne.CurrentShiftId = fixture.TargetShiftId;
                await playerOneDb.SaveChangesAsync();
                var flow = await new NarrativeService(new UnitOfWork(playerOneDb)).StartShift(fixture.PlayerId);
                Assert.True(flow.IsSuccess);
                var expectedBeatId = await GetGeneratedBeatIdAsync(connectionString, fixture.PlayerId, fixture.DebtChoiceId);
                Assert.Contains(flow.Value.Beats, beat => beat.BeatId == expectedBeatId);
            }

            await using (var playerTwoDb = CreateDb(connectionString))
            {
                var playerTwo = await playerTwoDb.Players.SingleAsync(player => player.PlayerId == fixture.OtherPlayerId);
                playerTwo.CurrentShiftId = fixture.TargetShiftId;
                await playerTwoDb.SaveChangesAsync();
                var flow = await new NarrativeService(new UnitOfWork(playerTwoDb)).StartShift(fixture.OtherPlayerId);
                Assert.True(flow.IsSuccess);
                Assert.DoesNotContain(flow.Value.Beats, beat => beat.PlayerId == fixture.PlayerId);
                Assert.Equal(0, await playerTwoDb.ConsequenceQueues.CountAsync(queue => queue.PlayerId == fixture.OtherPlayerId));
            }

            await using var firedDb = CreateDb(connectionString);
            var delivered = await firedDb.ConsequenceQueues.SingleAsync(queue => queue.PlayerId == fixture.PlayerId);
            Assert.Equal(ConsequenceStatus.fired, delivered.Status);
            Assert.NotNull(delivered.FiredAt);
        }
        finally
        {
            await CleanupFixtureAsync(connectionString, fixture);
        }
    }

    [Fact]
    public async Task Database_constraint_failure_rolls_back_all_dynamic_consequence_rows()
    {
        var connectionString = GetTestConnectionString();
        if (connectionString is null)
        {
            output.WriteLine("Skipped: set LOOPGAME_TEST_POSTGRES to a dedicated PostgreSQL test database.");
            return;
        }

        var fixture = await CreateFixtureAsync(connectionString);
        try
        {
            await using (var db = CreateDb(connectionString))
            {
                var sourceChoice = await db.PlayerChoices.SingleAsync(item => item.PlayerChoiceId == fixture.PlayerChoiceId);
                var collisionBeat = new StoryBeat
                {
                    ShiftId = fixture.TargetShiftId,
                    BeatKey = fixture.Prefix + ":constraint-collision",
                    BeatType = BeatType.Consequence,
                    SequenceOrder = null,
                    App = BeatApp.MailLoop,
                    ContentJson = new StoryBeatContent("Existing consequence", null, null, null),
                    PlayerId = fixture.PlayerId,
                    IsAiGenerated = true
                };
                db.StoryBeats.Add(collisionBeat);
                db.SaveChanges();
                db.Consequences.Add(new Consequence
                {
                    BeatId = collisionBeat.BeatId,
                    SourcePlayerChoice = sourceChoice,
                    InjectPosition = "start"
                });
                await db.SaveChangesAsync();
            }

            await using (var db = CreateDb(connectionString))
            {
                var ai = new Mock<IAiNarrativeClient>();
                ai.Setup(client => client.GenerateAsync(It.IsAny<AiNarrativeGenerationRequest>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(BuildResponse(NarrativeTrigger.DeferredConsequence));
                var orchestrator = CreateOrchestrator(new UnitOfWork(db), ai.Object);
                await Assert.ThrowsAnyAsync<DbUpdateException>(() => orchestrator.GenerateAsync(
                    fixture.PlayerId,
                    fixture.DebtChoiceId,
                    NarrativeTrigger.DeferredConsequence));
            }

            await using var verify = CreateDb(connectionString);
            var runtimeKey = $"runtime:{fixture.PlayerId}:{(int)NarrativeTrigger.DeferredConsequence}:{fixture.DebtChoiceId}";
            Assert.False(await verify.StoryBeats.AnyAsync(beat => beat.BeatKey == runtimeKey));
            Assert.False(await verify.ConsequenceQueues.AnyAsync(queue => queue.PlayerId == fixture.PlayerId));
        }
        finally
        {
            await CleanupFixtureAsync(connectionString, fixture);
        }
    }

    [Fact]
    public async Task Provider_timeout_persists_curated_fallback_without_partial_rows()
    {
        var connectionString = GetTestConnectionString();
        if (connectionString is null)
        {
            output.WriteLine("Skipped: set LOOPGAME_TEST_POSTGRES to a dedicated PostgreSQL test database.");
            return;
        }

        var fixture = await CreateFixtureAsync(connectionString);
        try
        {
            await using var db = CreateDb(connectionString);
            var ai = new Mock<IAiNarrativeClient>();
            ai.Setup(client => client.GenerateAsync(
                    It.IsAny<AiNarrativeGenerationRequest>(),
                    It.IsAny<CancellationToken>()))
                .Returns(async (AiNarrativeGenerationRequest _, CancellationToken token) =>
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return BuildResponse(NarrativeTrigger.DeferredConsequence);
                });

            var orchestrator = new NarrativeRuntimeOrchestrator(
                new UnitOfWork(db),
                ai.Object,
                new DeterministicNarrativeValidator(),
                new AiNarrativeMapper(),
                new CuratedNarrativeFallbackProvider(),
                new NarrativeGenerationMetrics(),
                NullLogger<NarrativeRuntimeOrchestrator>.Instance,
                Options.Create(new NarrativeRuntimeOptions
                {
                    ImmediateTimeoutSeconds = 1,
                    DeferredTimeoutSeconds = 1
                }));

            var result = await orchestrator.GenerateAsync(
                fixture.PlayerId,
                fixture.DebtChoiceId,
                NarrativeTrigger.DeferredConsequence);

            Assert.True(result.IsSuccess);
            Assert.True(result.Value.UsedFallback);
            Assert.False(result.Value.Beat.IsAiGenerated);
            Assert.NotNull(await db.Consequences.SingleOrDefaultAsync(item => item.BeatId == result.Value.Beat.BeatId));
            Assert.NotNull(await db.ConsequenceQueues.SingleOrDefaultAsync(item => item.PlayerId == fixture.PlayerId));
        }
        finally
        {
            await CleanupFixtureAsync(connectionString, fixture);
        }
    }

    private NarrativeRuntimeOrchestrator CreateOrchestrator(IUnitOfWork uow, IAiNarrativeClient client) =>
        new(uow,
            client,
            new DeterministicNarrativeValidator(),
            new AiNarrativeMapper(),
            new CuratedNarrativeFallbackProvider(),
            new NarrativeGenerationMetrics(),
            NullLogger<NarrativeRuntimeOrchestrator>.Instance,
            Options.Create(new NarrativeRuntimeOptions { ImmediateTimeoutSeconds = 2, DeferredTimeoutSeconds = 5 }));

    private static AiNarrativeGenerationResponse BuildResponse(NarrativeTrigger trigger)
    {
        var isConsequence = trigger == NarrativeTrigger.DeferredConsequence;
        return new AiNarrativeGenerationResponse
        {
            ContractVersion = 1,
            GenerationId = Guid.NewGuid().ToString("N"),
            Beat = new AiStoryBeatDto
            {
                BeatType = isConsequence ? BeatType.Consequence : BeatType.Narrative,
                App = isConsequence ? BeatApp.MailLoop : BeatApp.WhatsUpp,
                SenderName = "Sarah",
                ContentJson = new StoryBeatContent("A validated generated response.", null, null, null)
            },
            Choices = isConsequence
                ? [new AiChoiceDto { Index = 1, Text = "Defer the fix", Tier = ChoiceTier.Debt }]
                : [new AiChoiceDto { Index = 1, Text = "Continue", Tier = ChoiceTier.Acceptable }],
            InjectPosition = isConsequence ? "start" : null
        };
    }

    private static AppDbContext CreateDb(string connectionString) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);

    private static string? GetTestConnectionString() =>
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOOPGAME_TEST_POSTGRES"))
            ? null
            : Environment.GetEnvironmentVariable("LOOPGAME_TEST_POSTGRES");

    private static async Task<Fixture> CreateFixtureAsync(string connectionString)
    {
        await using var db = CreateDb(connectionString);
        await db.Database.MigrateAsync();
        var prefix = "narrative-it-" + Guid.NewGuid().ToString("N");
        var sourceShift = new Shift
        {
            ChapterNumber = Random.Shared.Next(10000, 20000),
            ShiftNumber = 1,
            Title = prefix + " source",
            ConceptTag = Concept.Loops,
            NumberOfTasks = 0
        };
        var targetShift = new Shift
        {
            ChapterNumber = sourceShift.ChapterNumber,
            ShiftNumber = 2,
            Title = prefix + " target",
            ConceptTag = Concept.Loops,
            NumberOfTasks = 0
        };
        db.Shifts.AddRange(sourceShift, targetShift);
        await db.SaveChangesAsync();

        var user = new ApplicationUser
        {
            UserName = prefix,
            NormalizedUserName = prefix.ToUpperInvariant(),
            Email = prefix + "@example.test",
            NormalizedEmail = (prefix + "@example.test").ToUpperInvariant(),
            DisplayName = prefix
        };
        var otherUser = new ApplicationUser
        {
            UserName = prefix + "-other",
            NormalizedUserName = (prefix + "-other").ToUpperInvariant(),
            Email = prefix + "-other@example.test",
            NormalizedEmail = (prefix + "-other@example.test").ToUpperInvariant(),
            DisplayName = prefix + " other"
        };
        db.Users.AddRange(user, otherUser);
        await db.SaveChangesAsync();

        var player = new Player { PlayerId = user.Id, PlayerName = prefix, CurrentShiftId = sourceShift.ShiftId };
        var otherPlayer = new Player { PlayerId = otherUser.Id, PlayerName = prefix + " other", CurrentShiftId = sourceShift.ShiftId };
        db.Players.AddRange(player, otherPlayer);
        db.PlayerShiftProgresses.Add(new PlayerShiftProgress
        {
            PlayerId = player.PlayerId,
            ShiftId = sourceShift.ShiftId,
            GateAttempts = 3,
            StartedAt = DateTime.UtcNow
        });

        var sourceBeat = new StoryBeat
        {
            ShiftId = sourceShift.ShiftId,
            BeatKey = prefix + ":anchor",
            BeatType = BeatType.Narrative,
            SequenceOrder = 1,
            App = BeatApp.WhatsUpp,
            ContentJson = new StoryBeatContent("Choose how to handle the issue.", null, null, null),
            HasChoices = true,
            IsAnchorBeat = true
        };
        var debtChoice = new Choice
        {
            Beat = sourceBeat,
            ChoiceIndex = 1,
            ChoiceText = "Defer the bug fix",
            Tier = ChoiceTier.Debt,
            IsEvaluateable = false
        };
        db.StoryBeats.Add(sourceBeat);
        db.Choices.Add(debtChoice);
        await db.SaveChangesAsync();

        var playerChoice = new PlayerChoice
        {
            PlayerId = player.PlayerId,
            BeatId = sourceBeat.BeatId,
            ChoiceId = debtChoice.ChoiceId,
            Tier = ChoiceTier.Debt
        };
        db.PlayerChoices.Add(playerChoice);
        await db.SaveChangesAsync();

        return new Fixture(prefix, player.PlayerId, otherPlayer.PlayerId, sourceShift.ShiftId,
            targetShift.ShiftId, sourceBeat.BeatId, debtChoice.ChoiceId, playerChoice.PlayerChoiceId,
            user.Id, otherUser.Id);
    }

    private static async Task CleanupFixtureAsync(string connectionString, Fixture fixture)
    {
        await using var db = CreateDb(connectionString);
        var beatIds = await db.StoryBeats.Where(beat => EF.Functions.Like(beat.BeatKey, fixture.Prefix + "%"))
            .Select(beat => beat.BeatId).ToListAsync();
        await db.ConsequenceQueues.Where(queue => queue.PlayerId == fixture.PlayerId || queue.PlayerId == fixture.OtherPlayerId).ExecuteDeleteAsync();
        await db.PlayerSaves.Where(save => save.PlayerId == fixture.PlayerId || save.PlayerId == fixture.OtherPlayerId).ExecuteDeleteAsync();
        await db.Consequences.Where(item => beatIds.Contains(item.BeatId) || item.SourcePlayerChoiceId == fixture.PlayerChoiceId).ExecuteDeleteAsync();
        await db.PlayerChoices.Where(item => item.PlayerId == fixture.PlayerId || item.PlayerId == fixture.OtherPlayerId).ExecuteDeleteAsync();
        await db.Choices.Where(choice => beatIds.Contains(choice.BeatId)).ExecuteDeleteAsync();
        await db.StoryBeats.Where(beat => beatIds.Contains(beat.BeatId)).ExecuteDeleteAsync();
        await db.NarrativeGenerationLogs.Where(log => log.PlayerId == fixture.PlayerId || log.PlayerId == fixture.OtherPlayerId).ExecuteDeleteAsync();
        await db.PlayerShiftProgresses.Where(progress => progress.PlayerId == fixture.PlayerId || progress.PlayerId == fixture.OtherPlayerId).ExecuteDeleteAsync();
        await db.Players.Where(player => player.PlayerId == fixture.PlayerId || player.PlayerId == fixture.OtherPlayerId).ExecuteDeleteAsync();
        await db.Users.Where(user => user.Id == fixture.UserId || user.Id == fixture.OtherUserId).ExecuteDeleteAsync();
        await db.Shifts.Where(shift => shift.ShiftId == fixture.SourceShiftId || shift.ShiftId == fixture.TargetShiftId).ExecuteDeleteAsync();
    }

    private static async Task<int> GetGeneratedBeatIdAsync(string connectionString, int playerId, int choiceId)
    {
        await using var db = CreateDb(connectionString);
        var key = $"runtime:{playerId}:{(int)NarrativeTrigger.DeferredConsequence}:{choiceId}";
        return await db.StoryBeats.Where(beat => beat.BeatKey == key).Select(beat => beat.BeatId).SingleAsync();
    }

    private sealed record Fixture(
        string Prefix,
        int PlayerId,
        int OtherPlayerId,
        int SourceShiftId,
        int TargetShiftId,
        int AnchorBeatId,
        int DebtChoiceId,
        int PlayerChoiceId,
        int UserId,
        int OtherUserId);
}
