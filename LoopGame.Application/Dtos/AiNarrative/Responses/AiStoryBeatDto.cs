
using System.Text.Json;

namespace LoopGame.Application.Dtos.AiNarrative.Responses;

public sealed record AiStoryBeatDto
{
    public required BeatType BeatType { get; init; }

    public required BeatApp App { get; init; }

    public string? SenderName { get; init; }

    public decimal DelaySeconds { get; init; }

    public required StoryBeatContent ContentJson { get; init; }

    public DesktopEvent? DesktopEvent { get; init; }
}
