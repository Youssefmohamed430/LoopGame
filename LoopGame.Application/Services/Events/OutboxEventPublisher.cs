using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace LoopGame.Application.Services.Events;

/// <summary>Persists assessment telemetry before requesting asynchronous delivery.</summary>
public sealed class OutboxEventPublisher(
    IUnitOfWork unitOfWork,
    IEnumerable<IEventHandler> handlers,
    ILogger<OutboxEventPublisher> logger) : IEventPublisher
{
    private static readonly HashSet<string> AssessmentEvents = new(AssessmentWeights.EventTypes.All, StringComparer.Ordinal);

    public void Publish(GameEventDto gameEvent)
    {
        var durableEvent = gameEvent with { EventKey = gameEvent.EventKey ?? Guid.NewGuid() };
        if (AssessmentEvents.Contains(durableEvent.EventType))
        {
            try
            {
                var now = DateTime.UtcNow;
                unitOfWork.GetRepository<AssessmentOutboxMessage>().AddAsync(new AssessmentOutboxMessage
                {
                    EventKey = durableEvent.EventKey.Value,
                    PayloadJson = JsonSerializer.Serialize(durableEvent),
                    Status = "Pending",
                    CreatedAt = now,
                    NextAttemptAt = now
                }).GetAwaiter().GetResult();
                unitOfWork.SaveAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to persist assessment outbox message for {EventType} and player {PlayerId}",
                    durableEvent.EventType, durableEvent.PlayerId);
                throw;
            }
        }

        foreach (var handler in handlers)
        {
            try { handler.Handle(durableEvent); }
            catch (Exception ex)
            {
                logger.LogError(ex, "Event handler {HandlerName} failed for {EventType} and player {PlayerId}",
                    handler.GetType().Name, durableEvent.EventType, durableEvent.PlayerId);
            }
        }
    }
}
