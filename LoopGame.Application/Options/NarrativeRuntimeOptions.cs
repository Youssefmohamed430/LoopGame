namespace LoopGame.Application.Options;

public sealed class NarrativeRuntimeOptions
{
    public const string SectionName = "AiNarrative";
    public string Provider { get; init; } = "default";
    public int ImmediateTimeoutSeconds { get; init; } = 8;
    public int DeferredTimeoutSeconds { get; init; } = 30;
}
