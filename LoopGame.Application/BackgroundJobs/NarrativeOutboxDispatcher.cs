using Microsoft.Extensions.Logging;

namespace LoopGame.Application.BackgroundJobs;

/// <summary>Reliably schedules deferred narrative generation from persisted player-choice intent.</summary>
public sealed class NarrativeOutboxDispatcher(
    IUnitOfWork unitOfWork,
    IBackgroundJobClient backgroundJobs,
    ILogger<NarrativeOutboxDispatcher> logger)
{
    public async Task DispatchAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var messageIds = await unitOfWork.GetRepository<NarrativeOutboxMessage>()
            .FindAll(m => m.Status == "Pending" && m.NextAttemptAt <= now)
            .OrderBy(m => m.CreatedAt)
            .Select(m => m.MessageId)
            .Take(100)
            .ToListAsync(cancellationToken);

        foreach (var messageId in messageIds)
        {
            var message = unitOfWork.GetRepository<NarrativeOutboxMessage>()
                .FindWithTracking(m => m.MessageId == messageId);
            if (message is null) continue;

            try
            {
                backgroundJobs.Enqueue<GenerateDynamicConsequenceJob>(job =>
                    job.RunAsync(message.PlayerId, message.ChoiceId, CancellationToken.None));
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
                logger.LogError(ex, "Failed to dispatch narrative outbox {MessageId} on attempt {Attempt}",
                    message.MessageId, message.Attempts);
            }

            await unitOfWork.SaveAsync(cancellationToken);
        }
    }
}
