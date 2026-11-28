using LoopGame.Application.Dtos;
using LoopGame.Application.BackgroundJobs;
using LoopGame.Application.IServices.Events;
using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Application.Services.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using Hangfire;
using LoopGame.Domain.Entities.Assessment;

namespace LoopGame.Tests.Services;

public class EventPublishingTests
{
    [Fact]
    public void InProcessEventPublisher_DispatchesToAllRegisteredHandlers()
    {
        // Arrange
        var handler1 = new Mock<IEventHandler>();
        var handler2 = new Mock<IEventHandler>();
        var handlers = new List<IEventHandler> { handler1.Object, handler2.Object };

        var publisher = new InProcessEventPublisher(handlers, NullLogger<InProcessEventPublisher>.Instance);
        var gameEvent = new GameEventDto(1, "practice_attempt", Concept.Loops, "Ideal", null);

        // Act
        publisher.Publish(gameEvent);

        // Assert
        handler1.Verify(h => h.Handle(gameEvent), Times.Once);
        handler2.Verify(h => h.Handle(gameEvent), Times.Once);
    }

    [Fact]
    public void InProcessEventPublisher_IsolatesHandlerExceptions()
    {
        // Arrange
        var failingHandler = new Mock<IEventHandler>();
        failingHandler.Setup(h => h.Handle(It.IsAny<GameEventDto>()))
            .Throws(new InvalidOperationException("Handler error"));

        var succeedingHandler = new Mock<IEventHandler>();

        var handlers = new List<IEventHandler> { failingHandler.Object, succeedingHandler.Object };
        var publisher = new InProcessEventPublisher(handlers, NullLogger<InProcessEventPublisher>.Instance);
        var gameEvent = new GameEventDto(1, "choice_submission", Concept.Basics, "Ideal", null);

        // Act & Assert (Should not throw)
        publisher.Publish(gameEvent);

        succeedingHandler.Verify(h => h.Handle(gameEvent), Times.Once);
    }

    [Fact]
    public void OutboxEventPublisher_PersistsDurableAssessmentMessage()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new AppDbContext(options);
        var unitOfWork = new global::Infrastructure.UnitOfWork(db);
        var publisher = new OutboxEventPublisher(unitOfWork, [], NullLogger<OutboxEventPublisher>.Instance);
        var gameEvent = new GameEventDto(1, "hint_request", Concept.Loops, "Free", null);

        publisher.Publish(gameEvent);

        var message = Assert.Single(db.AssessmentOutboxMessages);
        Assert.Equal("Pending", message.Status);
        Assert.NotEqual(Guid.Empty, message.EventKey);
        Assert.Contains("hint_request", message.PayloadJson);
    }

    [Fact]
    public async Task OutboxDispatcher_MarksMessageDispatchedAfterHangfireAcceptsIt()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new AppDbContext(options);
        var eventKey = Guid.NewGuid();
        db.AssessmentOutboxMessages.Add(new AssessmentOutboxMessage
        {
            EventKey = eventKey,
            PayloadJson = System.Text.Json.JsonSerializer.Serialize(new GameEventDto(1, "hint_request", Concept.Loops, "Free", null)),
            Status = "Pending",
            CreatedAt = DateTime.UtcNow,
            NextAttemptAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        var jobs = new Mock<IBackgroundJobClient>();
        jobs.Setup(j => j.Create(It.IsAny<Hangfire.Common.Job>(), It.IsAny<Hangfire.States.IState>())).Returns("job-1");
        var dispatcher = new AssessmentOutboxDispatcher(new global::Infrastructure.UnitOfWork(db), jobs.Object,
            NullLogger<AssessmentOutboxDispatcher>.Instance);

        await dispatcher.DispatchAsync();

        Assert.Equal("Dispatched", (await db.AssessmentOutboxMessages.SingleAsync()).Status);
        Assert.NotNull((await db.AssessmentOutboxMessages.SingleAsync()).DispatchedAt);
    }

    [Fact]
    public async Task OutboxDispatcher_RetainsMessageAndSchedulesRetryWhenHangfireFails()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new AppDbContext(options);
        db.AssessmentOutboxMessages.Add(new AssessmentOutboxMessage
        {
            EventKey = Guid.NewGuid(),
            PayloadJson = System.Text.Json.JsonSerializer.Serialize(new GameEventDto(1, "hint_request", Concept.Loops, "Free", null)),
            Status = "Pending",
            CreatedAt = DateTime.UtcNow,
            NextAttemptAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        var jobs = new Mock<IBackgroundJobClient>();
        jobs.Setup(j => j.Create(It.IsAny<Hangfire.Common.Job>(), It.IsAny<Hangfire.States.IState>()))
            .Throws(new InvalidOperationException("Hangfire unavailable"));
        var dispatcher = new AssessmentOutboxDispatcher(new global::Infrastructure.UnitOfWork(db), jobs.Object,
            NullLogger<AssessmentOutboxDispatcher>.Instance);

        await dispatcher.DispatchAsync();

        var message = await db.AssessmentOutboxMessages.SingleAsync();
        Assert.Equal("Pending", message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Contains("Hangfire unavailable", message.LastError);
        Assert.True(message.NextAttemptAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task NarrativeOutboxDispatcher_SchedulesDeferredGenerationFromPersistedChoice()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new AppDbContext(options);
        db.NarrativeOutboxMessages.Add(new NarrativeOutboxMessage
        {
            MessageId = Guid.NewGuid(),
            ChoiceId = 55,
            PlayerId = 7,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow,
            NextAttemptAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        var jobs = new Mock<IBackgroundJobClient>();
        jobs.Setup(j => j.Create(It.IsAny<Hangfire.Common.Job>(), It.IsAny<Hangfire.States.IState>())).Returns("job-1");
        var dispatcher = new NarrativeOutboxDispatcher(new global::Infrastructure.UnitOfWork(db), jobs.Object,
            NullLogger<NarrativeOutboxDispatcher>.Instance);

        await dispatcher.DispatchAsync();

        var message = await db.NarrativeOutboxMessages.SingleAsync();
        Assert.Equal("Dispatched", message.Status);
        Assert.Equal(7, message.PlayerId);
        Assert.Equal(55, message.ChoiceId);
        Assert.NotNull(message.DispatchedAt);
    }
}
