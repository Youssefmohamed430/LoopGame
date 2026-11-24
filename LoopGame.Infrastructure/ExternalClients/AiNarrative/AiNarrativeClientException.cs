namespace LoopGame.Infrastructure.ExternalClients.AiNarrative;

public class AiNarrativeClientException : Exception
{
    public AiNarrativeClientException(string message) : base(message) { }
    public AiNarrativeClientException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class AiNarrativeTimeoutException : TimeoutException
{
    public AiNarrativeTimeoutException()
        : base("AI Narrative request timed out.")
    {
    }
}
