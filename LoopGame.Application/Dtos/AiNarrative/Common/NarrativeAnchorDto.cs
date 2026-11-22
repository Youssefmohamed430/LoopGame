namespace LoopGame.Application.Dtos.AiNarrative.Common;

public sealed record NarrativeAnchorDto
{
    public int? StoryBeatId { get; init; }

    public string? SelectedChoiceText { get; init; }
}
