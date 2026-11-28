using LoopGame.Application.Dtos;
using LoopGame.Application.IServices.LearningAndContentServices;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace LoopGame.Application.BackgroundJobs;

/// <summary>Moves durable telemetry messages to Hangfire with bounded retries.</summary>
public sealed class AssessmentOutboxDispatcher(
    IUnitOfWork unitOfWork,
    IBackgroundJobClient backgroundJobs,
    ILogger<AssessmentOutboxDispatcher> logger)
{
    public async Task DispatchAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var eventKeys = await unitOfWork.GetRepository<AssessmentOutboxMessage>()
            .FindAll(m => m.Status == "Pending" && m.NextAttemptAt <= now)
            .OrderBy(m => m.CreatedAt)
            .Select(m => m.EventKey)
            .Take(100)
            .ToListAsync(cancellationToken);

        foreach (var eventKey in eventKeys)
        {
            var message = unitOfWork.GetRepository<AssessmentOutboxMessage>()
                .FindWithTracking(m => m.EventKey == eventKey);
            if (message is null) continue;
            try
            {
                var gameEvent = JsonSerializer.Deserialize<GameEventDto>(message.PayloadJson)
                    ?? throw new InvalidOperationException("Outbox payload could not be deserialized.");
                var assessmentEvent = gameEvent with { EventKey = message.EventKey };
                backgroundJobs.Enqueue<IAssessmentService>(service =>
                    service.RecordEventAsync(assessmentEvent.ToAssessmentDto(), CancellationToken.None));
                message.Status = "Dispatched";
                message.DispatchedAt = DateTime.UtcNow;
                message.LastError = null;
            }
            catch (Exception ex)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                message.Status = message.Attempts >= 10 ? "DeadLetter" : "Pending";
                message.NextAttemptAt = DateTime.UtcNow.AddSeconds(Math.Min(3600, Math.Pow(2, message.Attempts) * 5));
                logger.LogError(ex, "Failed to dispatch assessment outbox {EventKey} on attempt {Attempt}",
                    message.EventKey, message.Attempts);
            }
            await unitOfWork.SaveAsync(cancellationToken);
        }
    }
}
