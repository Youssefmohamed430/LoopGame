namespace LoopGame.Infrastructure.ExternalClients.AiNarrative;

public sealed class AiNarrativeOptions
{
    public const string SectionName = "AiNarrative";

    public required string BaseUrl { get; init; }

    public string Provider { get; init; } = "default";

    public int ImmediateTimeoutSeconds { get; init; } = 8;

    public int DeferredTimeoutSeconds { get; init; } = 30;

    public int MaxRequestSizeBytes { get; init; } = 64 * 1024;

    public int MaxResponseSizeBytes { get; init; } = 128 * 1024;
}
