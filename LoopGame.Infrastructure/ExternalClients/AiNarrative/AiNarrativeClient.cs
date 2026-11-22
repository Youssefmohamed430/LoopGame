using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;
using LoopGame.Application.IServices.LearningAndContentServices;

namespace LoopGame.Infrastructure.ExternalClients.AiNarrative;

public class AiNarrativeClient : IAiNarrativeClient
{
    public Task<AiNarrativeGenerationResponse> GenerateAsync(AiNarrativeGenerationRequest request, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    public Task<AiNarrativeGenerationResponse> RepairAsync(AiNarrativeRepairRequest request, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    private async Task<T> SendWithTimeoutAsync<T>(
    Func<CancellationToken, Task<T>> operation,
    TimeSpan timeout,
    CancellationToken cancellationToken)
    {
        using var timeoutCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        timeoutCts.CancelAfter(timeout);

        try
        {
            return await operation(timeoutCts.Token);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new AiNarrativeTimeoutException();
        }
    }
}
