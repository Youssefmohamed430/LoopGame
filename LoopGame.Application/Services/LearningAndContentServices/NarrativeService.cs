using LoopGame.Application.Dtos.NarrativeDtos;
using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Domain.Abstractions;
using LoopGame.Domain.Entities.Narrative;
using LoopGame.Domain.Entities.Player;
using LoopGame.Domain.Enums;
using Mapster;

namespace LoopGame.Application.Services.LearningAndContentServices;

public class NarrativeService(IUnitOfWork unitOfWork) : INarrativeService
{
    // ═══════════════════════════════════════════════════════════════════════
    // Runtime
    // ═══════════════════════════════════════════════════════════════════════

    public async Task<Result<NarrativeFlowDto>> StartShift(int playerId)
    {
        // 1. Validate Player and current Shift
        var (player, playerError) = await ValidatePlayerAccess(playerId);
        if (playerError != null)
            return playerError;

        var (shift, shiftError) = await GetShiftEntityForRuntime(player!);
        if (shiftError != null)
            return shiftError;

        // 2. Fetch canonical and player-owned narrative beats for this shift (ordered by sequence_order)
        var narrativeBeats = GetNarrativeBeats(shift!.ShiftId, playerId);

        // 3. Check whether this player already has progress on this shift
        var playerShiftProgress = await unitOfWork.GetRepository<PlayerShiftProgress>()
            .FindAsync(p => p.PlayerId == playerId && p.ShiftId == shift.ShiftId);

        // Load pending queues for this player on both first start and resume. This also
        // covers a Hangfire job that finishes after the player's shift was opened.
        var pendingConsequences = GetPendingConsequences(playerId, shift.ShiftId);
        var (startConsequenceBeats, endConsequenceBeats) =
            CategorizeConsequencesByInjectPosition(pendingConsequences);

        List<BeatDto> resultBeats;

        if (playerShiftProgress == null)
        {
            resultBeats = MergeBeats(startConsequenceBeats, narrativeBeats, endConsequenceBeats);

            var newProgress = new PlayerShiftProgress
            {
                PlayerId  = playerId,
                ShiftId   = shift.ShiftId,
                Status    = ShiftProgressStatus.InProgress,
                StartedAt = DateTime.UtcNow
            };
            await unitOfWork.GetRepository<PlayerShiftProgress>().AddAsync(newProgress);

            if (resultBeats.Count > 0)
            {
                var existingSave = await unitOfWork.GetRepository<PlayerSave>()
                    .FindAsync(ps => ps.PlayerId == playerId);

                if (existingSave == null)
                {
                    var playerSave = new PlayerSave
                    {
                        PlayerId  = playerId,
                        BeatId    = resultBeats[0].BeatId,
                        SaveLabel = "Auto-save at shift start",
                        SavedAt   = DateTime.UtcNow
                    };
                    await unitOfWork.GetRepository<PlayerSave>().AddAsync(playerSave);
                }
                else
                {
                    existingSave.BeatId    = resultBeats[0].BeatId;
                    existingSave.SaveLabel = "Auto-save at shift start";
                    existingSave.SavedAt   = DateTime.UtcNow;
                }
            }

        }
        else
        {
            // Mid-shift resume: do not fire new consequences; resume from saved beat within this shift
            var savedBeatId = unitOfWork.GetRepository<PlayerSave>()
                .FindAll(ps => ps.PlayerId == playerId &&
                               ps.Beat != null &&
                               ps.Beat.ShiftId == shift.ShiftId &&
                               (ps.Beat.PlayerId == null || ps.Beat.PlayerId == playerId))
                .OrderByDescending(ps => ps.SavedAt)
                .ThenByDescending(ps => ps.SaveId)
                .Select(ps => (int?)ps.BeatId)
                .FirstOrDefault();

            var savedBeat = savedBeatId.HasValue
                ? unitOfWork.GetRepository<StoryBeat>()
                    .FindAll(b => b.BeatId == savedBeatId.Value, ["Choices", "Consequence"])
                    .FirstOrDefault()
                : null;

            resultBeats = savedBeat != null
                ? BuildResumeBeats(savedBeat, narrativeBeats)
                : narrativeBeats;
            resultBeats = MergeBeats(startConsequenceBeats, resultBeats, endConsequenceBeats);
        }

        var narrativeFlowDto = new NarrativeFlowDto
        {
            ShiftId = shift.ShiftId,
            Shift   = shift.Adapt<ShiftDto>(),
            Beats   = resultBeats
        };

        // Queue rows are marked fired only after the response payload has been fully
        // assembled. Queue ownership is rechecked on the tracked update.
        foreach (var queued in pendingConsequences)
        {
            var trackedQueue = await unitOfWork.GetRepository<ConsequenceQueue>()
                .FindAsync(q => q.QueueId == queued.QueueId && q.PlayerId == playerId &&
                                q.Status == ConsequenceStatus.pending);
            if (trackedQueue is null)
                continue;
            trackedQueue.Status = ConsequenceStatus.fired;
            trackedQueue.FiredAt = DateTime.UtcNow;
        }

        await unitOfWork.SaveAsync();
        return Result.Success(narrativeFlowDto);
    }

    public async Task<Result<NarrativeFlowDto>> Save(int playerId, int beatId)
    {
        if (beatId <= 0)
            return ChoiceErrors.InvalidId;

        // 1. Validate Player and current Shift
        var (player, playerError) = await ValidatePlayerAccess(playerId);
        if (playerError != null)
            return playerError;

        var (shift, shiftError) = await GetShiftEntityForRuntime(player!);
        if (shiftError != null)
            return shiftError;

        // 2. Validate Beat exists, is accessible to this player, and belongs to the current shift
        var beat = unitOfWork.GetRepository<StoryBeat>()
            .FindAll(b => b.BeatId == beatId, ["Choices", "Consequence"])
            .FirstOrDefault();

        if (beat == null)
            return Result.Failure<NarrativeFlowDto>(NarrativeErrors.BeatNotFound);

        if (beat.PlayerId.HasValue && beat.PlayerId.Value != playerId)
            return Result.Failure<NarrativeFlowDto>(NarrativeErrors.BeatAccessForbidden);

        if (beat.ShiftId != shift!.ShiftId)
            return Result.Failure<NarrativeFlowDto>(ChoiceErrors.ShiftMismatch);

        // 3. Upsert PlayerSave on tracked scalar entity
        var playerSave = await unitOfWork.GetRepository<PlayerSave>()
            .FindAsync(ps => ps.PlayerId == playerId);
        var now = DateTime.UtcNow;

        if (playerSave == null)
        {
            playerSave = new PlayerSave
            {
                PlayerId  = playerId,
                BeatId    = beatId,
                SaveLabel = "Auto-save",
                SavedAt   = now
            };
            await unitOfWork.GetRepository<PlayerSave>().AddAsync(playerSave);
        }
        else
        {
            playerSave.BeatId    = beatId;
            playerSave.SaveLabel = "Auto-save";
            playerSave.SavedAt   = now;
        }
        await unitOfWork.SaveAsync();

        // 4. Return remaining narrative flow from the saved beat
        var narrativeBeats = GetNarrativeBeats(shift.ShiftId, playerId);
        var resumeBeats = BuildResumeBeats(beat, narrativeBeats);

        var narrativeFlowDto = new NarrativeFlowDto
        {
            ShiftId = shift.ShiftId,
            Shift   = shift.Adapt<ShiftDto>(),
            Beats   = resumeBeats
        };
        return Result.Success(narrativeFlowDto);
    }

    public async Task<Result<object>> EndShift(int playerId)
    {
        // 1. Validate Player and current Shift
        var (player, playerError) = await ValidatePlayerAccess(playerId);
        if (playerError != null)
            return Result.Failure<object>(playerError);

        if (!player!.CurrentShiftId.HasValue || player.CurrentShiftId.Value <= 0)
            return Result.Failure<object>(NarrativeErrors.ShiftNotFound);

        int currentShiftId = player.CurrentShiftId.Value;

        var currentShift = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ShiftId == currentShiftId);

        if (currentShift == null)
            return Result.Failure<object>(NarrativeErrors.ShiftNotFound);

        var shiftProgress = await unitOfWork.GetRepository<PlayerShiftProgress>()
            .FindAsync(ps => ps.PlayerId == playerId && ps.ShiftId == currentShiftId);

        if (shiftProgress == null)
            return Result.Failure<object>(NarrativeErrors.ShiftNotFound);

        if (!shiftProgress.IsGateCleared)
            return Result.Failure<object>(NarrativeErrors.ShiftNotCompleted);

        // 2. Advance to the next shift ordered by (ChapterNumber, ShiftNumber), or clear on final shift
        var nextShiftId = unitOfWork.GetRepository<Shift>()
            .FindAll(s => s.ChapterNumber > currentShift.ChapterNumber ||
                          (s.ChapterNumber == currentShift.ChapterNumber && s.ShiftNumber > currentShift.ShiftNumber))
            .OrderBy(s => s.ChapterNumber)
            .ThenBy(s => s.ShiftNumber)
            .Select(s => (int?)s.ShiftId)
            .FirstOrDefault();

        if (nextShiftId.HasValue)
        {
            player.CurrentShiftId = nextShiftId.Value;

            var nextFirstBeatId = unitOfWork.GetRepository<StoryBeat>()
                .FindAll(b => b.ShiftId == nextShiftId.Value &&
                              b.BeatType == BeatType.Narrative &&
                              (b.PlayerId == null || b.PlayerId == playerId))
                .OrderBy(b => b.SequenceOrder)
                .ThenBy(b => b.BeatId)
                .Select(b => (int?)b.BeatId)
                .FirstOrDefault();

            var playerSave = await unitOfWork.GetRepository<PlayerSave>()
                .FindAsync(ps => ps.PlayerId == playerId);

            if (playerSave != null)
            {
                if (nextFirstBeatId.HasValue)
                {
                    playerSave.BeatId    = nextFirstBeatId.Value;
                    playerSave.SaveLabel = "Auto-save at shift transition";
                    playerSave.SavedAt   = DateTime.UtcNow;
                }
                else
                {
                    unitOfWork.GetRepository<PlayerSave>().Delete(playerSave);
                }
            }
        }
        else
        {
            player.CurrentShiftId = null;
        }

        await unitOfWork.SaveAsync();
        return Result.Success<object>(new { msg = "End Shift Success!" });
    }
    // ═══════════════════════════════════════════════════════════════════════
    // Shift Management (Admin)
    // ═══════════════════════════════════════════════════════════════════════

    public async Task<Result<ShiftDetailDto>> CreateShift(CreateShiftDto dto)
    {
        // Validate required fields
        if (string.IsNullOrWhiteSpace(dto.Title))
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.ShiftTitleRequired);

        if (dto.ChapterNumber <= 0)
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.InvalidChapterNumber);

        if (dto.ShiftNumber <= 0)
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.InvalidShiftNumber);

        // Enforce unique (ChapterNumber, ShiftNumber)
        var duplicate = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ChapterNumber == dto.ChapterNumber &&
                            s.ShiftNumber   == dto.ShiftNumber);

        if (duplicate != null)
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.DuplicateShiftNumber);

        var shift = dto.Adapt<Shift>();
        shift.Title       = dto.Title.Trim();           // Trim before persisting
        shift.Description = dto.Description?.Trim();
        shift.CreatedAt   = DateTime.UtcNow;

        await unitOfWork.GetRepository<Shift>().AddAsync(shift);
        await unitOfWork.SaveAsync();

        return Result.Success(MapToShiftDetailDto(shift));
    }

    public async Task<Result<ShiftDetailDto>> GetShift(int shiftId)
    {
        var shift = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ShiftId == shiftId, ["StoryBeats", "StoryBeats.Choices"]);

        if (shift == null)
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.ShiftNotFound);

        return Result.Success(MapToShiftDetailDto(shift));
    }

    public Task<Result<List<ShiftDto>>> GetAllShifts()
    {
        var shifts = unitOfWork.GetRepository<Shift>()
            .FindAll(s => true)
            .OrderBy(s => s.ChapterNumber)
            .ThenBy(s => s.ShiftNumber)
            .ToList();

        var dtos = shifts.Adapt<List<ShiftDto>>();
        return Task.FromResult(Result.Success(dtos));
    }

    public async Task<Result<ShiftDetailDto>> UpdateShift(int shiftId, UpdateShiftDto dto)
    {
        var shift = unitOfWork.GetRepository<Shift>()
            .FindWithTracking(s => s.ShiftId == shiftId);

        if (shift == null)
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.ShiftNotFound);

        // Validate title
        if (dto.Title != null && string.IsNullOrWhiteSpace(dto.Title))
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.ShiftTitleRequired);

        // Validate chapter/shift numbers
        if (dto.ChapterNumber.HasValue && dto.ChapterNumber.Value <= 0)
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.InvalidChapterNumber);

        if (dto.ShiftNumber.HasValue && dto.ShiftNumber.Value <= 0)
            return Result.Failure<ShiftDetailDto>(NarrativeErrors.InvalidShiftNumber);

        // Check uniqueness if either number is changing
        int targetChapter = dto.ChapterNumber ?? shift.ChapterNumber;
        int targetShift   = dto.ShiftNumber   ?? shift.ShiftNumber;

        bool numberChanging = targetChapter != shift.ChapterNumber ||
                              targetShift   != shift.ShiftNumber;

        if (numberChanging)
        {
            var conflicting = await unitOfWork.GetRepository<Shift>()
                .FindAsync(s => s.ChapterNumber == targetChapter &&
                                s.ShiftNumber   == targetShift   &&
                                s.ShiftId       != shiftId);

            if (conflicting != null)
                return Result.Failure<ShiftDetailDto>(NarrativeErrors.DuplicateShiftNumber);
        }

        // Apply changes
        if (dto.Title != null)
            shift.Title = dto.Title.Trim();

        if (dto.Description != null)
            shift.Description = dto.Description.Trim();

        if (dto.ChapterNumber.HasValue)
            shift.ChapterNumber = dto.ChapterNumber.Value;

        if (dto.ShiftNumber.HasValue)
            shift.ShiftNumber = dto.ShiftNumber.Value;

        if (dto.IsCapstone.HasValue)
            shift.IsCapstone = dto.IsCapstone.Value;

        if (dto.ClearUnlockCondition)
            shift.UnlockCondition = null;
        else if (dto.UnlockCondition != null)
            shift.UnlockCondition = dto.UnlockCondition;

        await unitOfWork.GetRepository<Shift>().UpdateAsync(shift);
        await unitOfWork.SaveAsync();

        // Re-load beats for the response
        var refreshed = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ShiftId == shiftId, ["StoryBeats", "StoryBeats.Choices"]);

        return Result.Success(MapToShiftDetailDto(refreshed!));
    }

    public async Task<Result> DeleteShift(int shiftId)
    {
        var shift = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ShiftId == shiftId, ["StoryBeats", "ShiftProgresses"]);

        if (shift == null)
            return Result.Failure(NarrativeErrors.ShiftNotFound);

        // Guard: cannot delete if players have progress history on this shift
        if (shift.ShiftProgresses.Count > 0)
            return Result.Failure(NarrativeErrors.ShiftHasPlayerProgress);

        // Guard: cannot delete if beats are still assigned (Restrict FK)
        if (shift.StoryBeats.Count > 0)
            return Result.Failure(NarrativeErrors.ShiftHasStoryBeats);

        unitOfWork.GetRepository<Shift>().Delete(shift);
        await unitOfWork.SaveAsync();

        return Result.Success();
    }

    // ═══════════════════════════════════════════════════════════════════════
    // StoryBeat Management (Admin)
    // ═══════════════════════════════════════════════════════════════════════

    public async Task<Result<BeatDto>> CreateStoryBeat(CreateStoryBeatDto dto)
    {
        // Validate shift exists
        var shift = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ShiftId == dto.ShiftId);

        if (shift == null)
            return Result.Failure<BeatDto>(NarrativeErrors.ShiftNotFound);

        // Validate BeatKey uniqueness
        if (string.IsNullOrWhiteSpace(dto.BeatKey))
            return Result.Failure<BeatDto>(NarrativeErrors.BeatKeyRequired);

        var existingKey = await unitOfWork.GetRepository<StoryBeat>()
            .FindAsync(b => b.BeatKey == dto.BeatKey.Trim());

        if (existingKey != null)
            return Result.Failure<BeatDto>(NarrativeErrors.DuplicateBeatKey);

        // Validate content
        if (dto.ContentJson == null || string.IsNullOrWhiteSpace(dto.ContentJson.Text))
            return Result.Failure<BeatDto>(NarrativeErrors.ContentTextRequired);

        if (dto.IsAnchorBeat && (dto.BeatType != BeatType.Narrative || !dto.HasChoices))
            return Result.Failure<BeatDto>(NarrativeErrors.InvalidAnchorDefinition);

        // Type-specific rules
        if (dto.BeatType == BeatType.Narrative)
        {
            if (!dto.SequenceOrder.HasValue)
                return Result.Failure<BeatDto>(NarrativeErrors.SequenceOrderRequiredForNarrativeBeat);

            // Check for sequence order conflict in the target shift among canonical beats only
            var seqConflict = await unitOfWork.GetRepository<StoryBeat>()
                .FindAsync(b => b.ShiftId       == dto.ShiftId &&
                                b.BeatType      == BeatType.Narrative &&
                                b.SequenceOrder == dto.SequenceOrder.Value &&
                                b.PlayerId      == null &&
                                !b.IsAiGenerated);

            if (seqConflict != null)
                return Result.Failure<BeatDto>(NarrativeErrors.SequenceOrderConflict);
        }
        else // Consequence
        {
            if (dto.SequenceOrder.HasValue)
                return Result.Failure<BeatDto>(NarrativeErrors.SequenceOrderNotRequiredForConsequenceBeat);

            if (string.IsNullOrWhiteSpace(dto.InjectPosition) ||
                (dto.InjectPosition != "start" && dto.InjectPosition != "end"))
                return Result.Failure<BeatDto>(NarrativeErrors.InvalidInjectPosition);
        }

        await unitOfWork.BeginTransactionAsync();
        try
        {
            var beat = new StoryBeat
            {
                ShiftId         = dto.ShiftId,
                BeatKey         = dto.BeatKey.Trim(),
                BeatType        = dto.BeatType,
                SequenceOrder   = dto.BeatType == BeatType.Narrative ? dto.SequenceOrder : null,
                App             = dto.App,
                SenderName      = dto.SenderName,
                ContentJson     = dto.ContentJson,
                DesktopEvent    = dto.DesktopEvent,
                DelaySeconds    = dto.DelaySeconds,
                HasChoices      = dto.HasChoices,
                IsAnchorBeat    = dto.IsAnchorBeat,
                PlayerId        = null,
                IsAiGenerated   = false,
                GenerationLogId = null,
                CreatedAt       = DateTime.UtcNow
            };

            await unitOfWork.GetRepository<StoryBeat>().AddAsync(beat);
            await unitOfWork.SaveAsync();

            // For consequence beats, also create the Consequence row
            if (dto.BeatType == BeatType.Consequence)
            {
                var consequence = new Consequence
                {
                    BeatId         = beat.BeatId,
                    InjectPosition = dto.InjectPosition!
                };
                await unitOfWork.GetRepository<Consequence>().AddAsync(consequence);
                await unitOfWork.SaveAsync();
            }

            await unitOfWork.CommitAsync();

            // Re-fetch with choices for a full DTO
            var saved = await unitOfWork.GetRepository<StoryBeat>()
                .FindAsync(b => b.BeatId == beat.BeatId, ["Choices"]);

            return Result.Success(saved!.Adapt<BeatDto>());
        }
        catch
        {
            await unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<Result<BeatDto>> GetStoryBeat(int beatId)
    {
        var beat = await unitOfWork.GetRepository<StoryBeat>()
            .FindAsync(b => b.BeatId == beatId, ["Choices"]);

        if (beat == null)
            return Result.Failure<BeatDto>(NarrativeErrors.BeatNotFound);

        if (beat.IsAiGenerated || beat.PlayerId != null)
            return Result.Failure<BeatDto>(NarrativeErrors.DynamicBeatForbidden);

        return Result.Success(beat.Adapt<BeatDto>());
    }

    public async Task<Result<BeatDto>> UpdateStoryBeat(int beatId, UpdateStoryBeatDto dto)
    {
        var beat = unitOfWork.GetRepository<StoryBeat>()
            .FindWithTracking(b => b.BeatId == beatId);

        if (beat == null)
            return Result.Failure<BeatDto>(NarrativeErrors.BeatNotFound);

        if (beat.IsAiGenerated || beat.PlayerId != null)
            return Result.Failure<BeatDto>(NarrativeErrors.DynamicBeatForbidden);

        // Determine effective values after applying dto
        int      targetShiftId       = dto.ShiftId       ?? beat.ShiftId;
        BeatType targetBeatType      = dto.BeatType      ?? beat.BeatType;
        int?     targetSequenceOrder = dto.SequenceOrder ?? beat.SequenceOrder;
        var effectiveAnchor = dto.IsAnchorBeat ?? beat.IsAnchorBeat;

        if (effectiveAnchor &&
            (targetBeatType != BeatType.Narrative || !(dto.HasChoices ?? beat.HasChoices)))
            return Result.Failure<BeatDto>(NarrativeErrors.InvalidAnchorDefinition);

        // Validate target shift
        if (dto.ShiftId.HasValue && dto.ShiftId.Value != beat.ShiftId)
        {
            var targetShift = await unitOfWork.GetRepository<Shift>()
                .FindAsync(s => s.ShiftId == dto.ShiftId.Value);

            if (targetShift == null)
                return Result.Failure<BeatDto>(NarrativeErrors.ShiftNotFound);

            // Guard: consequence beats with active queue entries cannot be moved
            if (beat.BeatType == BeatType.Consequence)
            {
                var activeQueues = unitOfWork.GetRepository<ConsequenceQueue>()
                    .FindAll(cq => cq.Consequence.BeatId == beatId &&
                                   cq.Status == ConsequenceStatus.pending)
                    .Any();

                if (activeQueues)
                    return Result.Failure<BeatDto>(NarrativeErrors.ConsequenceBeatCannotChangeShift);
            }
        }

        // Validate BeatType change and SequenceOrder consistency
        if (targetBeatType == BeatType.Narrative)
        {
            if (!targetSequenceOrder.HasValue)
                return Result.Failure<BeatDto>(NarrativeErrors.SequenceOrderRequiredForNarrativeBeat);

            // Check for canonical sequence conflict — exclude this beat itself
            bool orderChanging = targetBeatType != beat.BeatType ||
                                 (dto.SequenceOrder.HasValue && dto.SequenceOrder.Value != beat.SequenceOrder) ||
                                 targetShiftId != beat.ShiftId;

            if (orderChanging)
            {
                var seqConflict = await unitOfWork.GetRepository<StoryBeat>()
                    .FindAsync(b => b.ShiftId       == targetShiftId       &&
                                    b.BeatType      == BeatType.Narrative  &&
                                    b.SequenceOrder == targetSequenceOrder &&
                                    b.PlayerId      == null                &&
                                    !b.IsAiGenerated                       &&
                                    b.BeatId        != beatId);

                if (seqConflict != null)
                    return Result.Failure<BeatDto>(NarrativeErrors.SequenceOrderConflict);
            }
        }
        else // Consequence
        {
            // Explicitly passing a SequenceOrder on a Consequence beat is invalid
            if (dto.SequenceOrder.HasValue)
                return Result.Failure<BeatDto>(NarrativeErrors.SequenceOrderNotRequiredForConsequenceBeat);

            // Validate InjectPosition if being changed
            if (dto.InjectPosition != null &&
                dto.InjectPosition != "start" &&
                dto.InjectPosition != "end")
                return Result.Failure<BeatDto>(NarrativeErrors.InvalidInjectPosition);
        }

        // Validate BeatKey uniqueness if changing
        if (dto.BeatType == BeatType.Narrative || dto.BeatType == BeatType.Consequence)
        {
            // BeatKey itself is not in UpdateStoryBeatDto — beats cannot change their key
            // (it is the Ink bridge lookup identifier; treat it as immutable after creation)
        }

        await unitOfWork.BeginTransactionAsync();
        try
        {
            // Apply scalar changes
            if (dto.ShiftId.HasValue)
                beat.ShiftId = dto.ShiftId.Value;

            if (dto.BeatType.HasValue)
            {
                beat.BeatType = dto.BeatType.Value;
                // When switching to Consequence, clear sequence order
                if (dto.BeatType.Value == BeatType.Consequence)
                    beat.SequenceOrder = null;
            }

            if (dto.SequenceOrder.HasValue && beat.BeatType == BeatType.Narrative)
                beat.SequenceOrder = dto.SequenceOrder.Value;

            if (dto.App.HasValue)
                beat.App = dto.App.Value;

            if (dto.SenderName != null)
                beat.SenderName = dto.SenderName;

            if (dto.ContentJson != null)
                beat.ContentJson = dto.ContentJson;

            if (dto.DesktopEvent != null)
                beat.DesktopEvent = dto.DesktopEvent;

            if (dto.DelaySeconds.HasValue)
                beat.DelaySeconds = dto.DelaySeconds.Value;

            if (dto.HasChoices.HasValue)
                beat.HasChoices = dto.HasChoices.Value;
            if (dto.IsAnchorBeat.HasValue)
                beat.IsAnchorBeat = dto.IsAnchorBeat.Value;

            await unitOfWork.GetRepository<StoryBeat>().UpdateAsync(beat);

            // Update or create the Consequence row if applicable
            if (beat.BeatType == BeatType.Consequence)
            {
                var consequence = unitOfWork.GetRepository<Consequence>()
                    .FindWithTracking(c => c.BeatId == beatId);

                if (consequence != null && dto.InjectPosition != null)
                {
                    consequence.InjectPosition = dto.InjectPosition;
                    await unitOfWork.GetRepository<Consequence>().UpdateAsync(consequence);
                }
                else if (consequence == null)
                {
                    await unitOfWork.GetRepository<Consequence>().AddAsync(new Consequence
                    {
                        BeatId         = beatId,
                        InjectPosition = dto.InjectPosition ?? "start"
                    });
                }
            }

            await unitOfWork.SaveAsync();
            await unitOfWork.CommitAsync();

            var saved = await unitOfWork.GetRepository<StoryBeat>()
                .FindAsync(b => b.BeatId == beatId, ["Choices"]);

            return Result.Success(saved!.Adapt<BeatDto>());
        }
        catch
        {
            await unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<Result> DeleteStoryBeat(int beatId)
    {
        var beat = await unitOfWork.GetRepository<StoryBeat>()
            .FindAsync(b => b.BeatId == beatId, ["Choices", "Consequence"]);

        if (beat == null)
            return Result.Failure(NarrativeErrors.BeatNotFound);

        if (beat.IsAiGenerated || beat.PlayerId != null)
            return Result.Failure(NarrativeErrors.DynamicBeatForbidden);

        // Guard 1: beats with choices that themselves reference consequences cannot be blindly deleted.
        // Choice -> StoryBeat is Cascade (EF will cascade from Beat), but we still verify
        // those choices do not have pending ConsequenceQueue entries.
        if (beat.Choices.Count > 0)
        {
            var choiceIds = beat.Choices.Select(c => c.ChoiceId).ToList();

            // Check if any Choice from this beat has a Consequence with pending queues
            bool hasActiveQueues = unitOfWork.GetRepository<ConsequenceQueue>()
                .FindAll(cq => cq.Status == ConsequenceStatus.pending)
                .Join(
                    unitOfWork.GetRepository<Consequence>().FindAll(c => true),
                    cq => cq.ConsequenceId,
                    c  => c.ConsequenceId,
                    (cq, c) => new { cq, c })
                .Any(x => x.c.Beat != null && beat.Choices
                    .Select(ch => ch.ConsequenceId)
                    .Where(id => id.HasValue)
                    .Contains(x.c.ConsequenceId));

            if (hasActiveQueues)
                return Result.Failure(NarrativeErrors.BeatHasActiveConsequenceQueues);
        }

        // Guard 2: if this IS a consequence beat, check whether the Consequence has pending queues
        if (beat.BeatType == BeatType.Consequence && beat.Consequence != null)
        {
            var pendingQueues = unitOfWork.GetRepository<ConsequenceQueue>()
                .FindAll(cq => cq.ConsequenceId == beat.Consequence.ConsequenceId &&
                               cq.Status        == ConsequenceStatus.pending)
                .Any();

            if (pendingQueues)
                return Result.Failure(NarrativeErrors.BeatHasActiveConsequenceQueues);
        }

        // Safe to delete — Choice rows cascade (OnDelete.Cascade) and
        // Consequence rows cascade (OnDelete.Cascade) from StoryBeat
        unitOfWork.GetRepository<StoryBeat>().Delete(beat);
        await unitOfWork.SaveAsync();

        return Result.Success();
    }

    public async Task<Result<BeatDto>> AssignBeatToShift(int beatId, int shiftId)
    {
        var beat = unitOfWork.GetRepository<StoryBeat>()
            .FindWithTracking(b => b.BeatId == beatId);

        if (beat == null)
            return Result.Failure<BeatDto>(NarrativeErrors.BeatNotFound);

        if (beat.IsAiGenerated || beat.PlayerId != null)
            return Result.Failure<BeatDto>(NarrativeErrors.DynamicBeatForbidden);

        if (beat.ShiftId == shiftId)
            return Result.Failure<BeatDto>(NarrativeErrors.BeatAlreadyInShift);

        var targetShift = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ShiftId == shiftId);

        if (targetShift == null)
            return Result.Failure<BeatDto>(NarrativeErrors.ShiftNotFound);

        // Consequence beats with active queue entries cannot be re-assigned
        if (beat.BeatType == BeatType.Consequence)
        {
            var activeQueues = unitOfWork.GetRepository<ConsequenceQueue>()
                .FindAll(cq => cq.Consequence.BeatId == beatId &&
                               cq.Status == ConsequenceStatus.pending)
                .Any();

            if (activeQueues)
                return Result.Failure<BeatDto>(NarrativeErrors.ConsequenceBeatCannotChangeShift);
        }

        // For canonical narrative beats: check for sequence order conflict in the target shift
        if (beat.BeatType == BeatType.Narrative && beat.SequenceOrder.HasValue)
        {
            var seqConflict = await unitOfWork.GetRepository<StoryBeat>()
                .FindAsync(b => b.ShiftId       == shiftId          &&
                                b.BeatType      == BeatType.Narrative &&
                                b.SequenceOrder == beat.SequenceOrder &&
                                b.PlayerId      == null             &&
                                !b.IsAiGenerated                    &&
                                b.BeatId        != beatId);

            if (seqConflict != null)
                return Result.Failure<BeatDto>(NarrativeErrors.SequenceOrderConflict);
        }

        beat.ShiftId = shiftId;
        await unitOfWork.GetRepository<StoryBeat>().UpdateAsync(beat);
        await unitOfWork.SaveAsync();

        var saved = await unitOfWork.GetRepository<StoryBeat>()
            .FindAsync(b => b.BeatId == beatId, ["Choices"]);

        return Result.Success(saved!.Adapt<BeatDto>());
    }

    // ═══════════════════════════════════════════════════════════════════════
    // Private helpers — Runtime
    // ═══════════════════════════════════════════════════════════════════════

    private async Task<(Shift? shift, Error? error)> GetShiftEntityForRuntime(Player player)
    {
        if (!player.CurrentShiftId.HasValue || player.CurrentShiftId.Value <= 0)
            return (null, NarrativeErrors.ShiftNotFound);

        var shift = await unitOfWork.GetRepository<Shift>()
            .FindAsync(s => s.ShiftId == player.CurrentShiftId.Value);

        if (shift == null)
            return (null, NarrativeErrors.ShiftNotFound);

        return (shift, null);
    }

    private List<BeatDto> GetNarrativeBeats(int shiftId, int playerId)
    {
        var narrativeBeats = unitOfWork.GetRepository<StoryBeat>()
            .FindAll(
                sb => sb.ShiftId == shiftId &&
                      sb.BeatType == BeatType.Narrative &&
                      (sb.PlayerId == null || sb.PlayerId == playerId),
                ["Choices"])
            .OrderBy(sb => sb.SequenceOrder)
            .ToList();

        var dtos = narrativeBeats.Adapt<List<BeatDto>>();
        foreach (var dto in dtos)
            OrderBeatChoices(dto);

        return dtos;
    }

    private List<ConsequenceQueue> GetPendingConsequences(int playerId, int shiftId)
    {
        return unitOfWork.GetRepository<ConsequenceQueue>()
            .FindAll(
                cq => cq.PlayerId == playerId &&
                      cq.Status == ConsequenceStatus.pending &&
                      cq.Consequence.Beat.ShiftId == shiftId &&
                      (cq.Consequence.Beat.PlayerId == null || cq.Consequence.Beat.PlayerId == playerId),
                ["Consequence", "Consequence.Beat", "Consequence.Beat.Choices"])
            .OrderBy(cq => cq.QueueId)
            .ToList();
    }

    private static List<BeatDto> MergeBeats(
        List<BeatDto> start,
        List<BeatDto> narrative,
        List<BeatDto> end)
    {
        var merged = new List<BeatDto>(start.Count + narrative.Count + end.Count);
        merged.AddRange(start);
        merged.AddRange(narrative);
        merged.AddRange(end);
        return merged;
    }

    private (List<BeatDto> start, List<BeatDto> end)
        CategorizeConsequencesByInjectPosition(List<ConsequenceQueue> pendingConsequences)
    {
        var startBeats = new List<BeatDto>();
        var endBeats   = new List<BeatDto>();

        foreach (var cq in pendingConsequences)
        {
            if (cq.Consequence?.Beat != null)
            {
                var beatDto = OrderBeatChoices(cq.Consequence.Beat.Adapt<BeatDto>());

                if (string.Equals(cq.Consequence.InjectPosition, "end",
                        StringComparison.OrdinalIgnoreCase))
                    endBeats.Add(beatDto);
                else
                    startBeats.Add(beatDto);
            }

        }

        return (startBeats, endBeats);
    }

    private static List<BeatDto> BuildResumeBeats(StoryBeat savedBeat, List<BeatDto> narrativeBeats)
    {
        if (savedBeat.BeatType == BeatType.Narrative)
        {
            // A generated branch is player-owned, so it may not have been part of the
            // canonical query result (for example, an older save or a fresh request).
            // Reinsert the saved beat before calculating the resume point.
            if (narrativeBeats.All(b => b.BeatId != savedBeat.BeatId))
            {
                var savedDto = OrderBeatChoices(savedBeat.Adapt<BeatDto>());
                narrativeBeats.Add(savedDto);
            }

            narrativeBeats = narrativeBeats
                .OrderBy(b => b.SequenceOrder ?? int.MaxValue)
                .ThenBy(b => b.BeatId)
                .ToList();
            int index = narrativeBeats.FindIndex(b => b.BeatId == savedBeat.BeatId);
            return index >= 0 ? narrativeBeats.Skip(index).ToList() : narrativeBeats;
        }

        var savedBeatDto = OrderBeatChoices(savedBeat.Adapt<BeatDto>());

        if (string.Equals(savedBeat.Consequence?.InjectPosition, "end", StringComparison.OrdinalIgnoreCase))
            return [savedBeatDto];

        var resumed = new List<BeatDto>(1 + narrativeBeats.Count) { savedBeatDto };
        resumed.AddRange(narrativeBeats);
        return resumed;
    }

    private static BeatDto OrderBeatChoices(BeatDto beatDto)
    {
        if (beatDto.Choices != null)
            beatDto.Choices = beatDto.Choices.OrderBy(c => c.ChoiceIndex).ToList();

        return beatDto;
    }

    private async Task<(Player? player, Error? error)> ValidatePlayerAccess(int playerId)
    {
        if (playerId <= 0)
            return (null, ChoiceErrors.InvalidId);

        var player = await unitOfWork.GetRepository<Player>()
            .FindAsync(p => p.PlayerId == playerId);

        if (player == null)
            return (null, ChoiceErrors.PlayerNotFound);

        return (player, null);
    }

    // ═══════════════════════════════════════════════════════════════════════
    // Private helpers — Admin
    // ═══════════════════════════════════════════════════════════════════════

    private static ShiftDetailDto MapToShiftDetailDto(Shift shift)
        => shift.Adapt<ShiftDetailDto>();
}
