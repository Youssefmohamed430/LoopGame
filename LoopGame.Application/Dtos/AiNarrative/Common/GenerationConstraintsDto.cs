namespace LoopGame.Application.Dtos.AiNarrative.Common;

public sealed record GenerationConstraintsDto
{
    public int MinChoices { get; init; } = 1;

    public int MaxChoices { get; init; } = 4;

    public IReadOnlyCollection<string> AllowedTiers { get; init; } =
    [
        nameof(ChoiceTier.Ideal),
    nameof(ChoiceTier.Acceptable),
    nameof(ChoiceTier.Debt),
    nameof(ChoiceTier.Mistake)
    ];
    public IReadOnlyCollection<string> AllowedApps { get; init; }
        = [nameof(BeatApp.LoopCode),
       nameof(BeatApp.MailLoop),
       nameof(BeatApp.Notification),
       nameof(BeatApp.System),
       nameof(BeatApp.VideoCall),
       nameof(BeatApp.WhatsUpp),
        ];
}
