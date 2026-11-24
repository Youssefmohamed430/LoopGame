using LoopGame.Application.Dtos.NarrativeDtos;

namespace LoopGame.Application.Dtos;

public class ChoiceDto
{
    public int ChoiceId { get; set; }
    public int BeatId { get; set; }
    public byte ChoiceIndex { get; set; }
    public string ChoiceText { get; set; } = string.Empty;
    public ChoiceTier Tier { get; set; }
    public int? ConsequenceId { get; set; }
    public string? ImmediateFeedback { get; set; }
    public BeatDto? FollowUpBeat { get; set; }
}
