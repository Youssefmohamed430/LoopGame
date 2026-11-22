namespace LoopGame.Infrastructure.ExternalClients.AiNarrative;

public class AiNarrativeClientException : Exception
{
    
}

public sealed class AiNarrativeTimeoutException : Exception
{
    public AiNarrativeTimeoutException()
        : base("AI Narrative request timed out.")
    {
    }
}
