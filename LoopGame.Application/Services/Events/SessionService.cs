
namespace LoopGame.Application.Services.Events;

public class SessionService(IUnitOfWork unitOfWork) : ISessionService
{
    private static readonly TimeSpan InactivityThreshold =
       TimeSpan.FromMinutes(3);
    public async Task<Result<Guid>> StartSessionAsync(int playerId, int? shiftId)
    {
        var player = await unitOfWork.GetRepository<Player>().FindAsync(p => p.PlayerId == playerId);
        if (player is null || (shiftId.HasValue && player.CurrentShiftId != shiftId))
            return Result.Failure<Guid>(new Error("Session.InvalidContext", "Player or active shift was not found."));
        shiftId ??= player.CurrentShiftId;
        var now = DateTime.UtcNow;

        var session = new PlayerSession
        {
            Id = Guid.NewGuid(),
            PlayerId = playerId,
            ShiftId = shiftId,
            StartedAt = now,
            LastActivityAt = now,
        };

        await unitOfWork.GetRepository<PlayerSession>().AddAsync(session);

        await unitOfWork.SaveAsync();

        return Result.Success(session.Id);
    }

    public async Task<Result<Guid>> PauseSessionAsync(int playerId, Guid sessionId)
    {
         var session = unitOfWork.GetRepository<PlayerSession>()
            .FindWithTracking(x =>
                x.Id == sessionId &&
                x.PlayerId == playerId);

        if (session == null)
            return Result.Failure<Guid>(new Error("Session.NotFound", "Session not found."));

        if (session.Status != "Active" || session.IsPaused)
            return Result.Failure<Guid>(new Error("Session.InvalidState", "Only an active session can be paused."));

        var now = DateTime.UtcNow;
        session.AccumulatedActiveSeconds += ActiveSecondsSince(session.LastActivityAt, now);
        session.PausedAt = now;
        session.IsPaused = true;

        await unitOfWork.GetRepository<PlayerSession>().UpdateAsync(session);
        await unitOfWork.SaveAsync();

        return Result.Success(session.Id);
    }

    public async Task<Result<Guid>> ResumeSessionAsync(int playerId, Guid sessionId)
    {
        var session = await unitOfWork.GetRepository<PlayerSession>()
            .FindAsync(x =>
                x.Id == sessionId &&
                x.PlayerId == playerId);

        if (session == null)
        {
            return Result.Failure<Guid>(new Error("Session.NotFound", "Session not found."));
        }

        if (session.Status != "Active" || !session.IsPaused)
            return Result.Failure<Guid>(new Error("Session.InvalidState", "Only a paused active session can be resumed."));

        session.PausedAt = null;
        session.LastActivityAt = DateTime.UtcNow;
        session.IsPaused = false;

        await unitOfWork.GetRepository<PlayerSession>().UpdateAsync(session);

        await unitOfWork.SaveAsync();

        return Result.Success(session.Id);
    }
    public async Task HeartbeatAsync(int playerId, Guid sessionId)
    {

        var session = await unitOfWork.GetRepository<PlayerSession>()
            .FindAsync(x =>
                x.Id == sessionId &&
                x.PlayerId == playerId);

        if (session == null || session.Status != "Active" || session.IsPaused)
        {
            throw new InvalidOperationException(
                "Session not found or inactive.");
        }

        var now = DateTime.UtcNow;
        if (session.LastActivityAt is { } last && now - last > InactivityThreshold)
        {
            session.AccumulatedActiveSeconds += (long)InactivityThreshold.TotalSeconds;
            session.EndedAt = last.Add(InactivityThreshold);
            session.Status = "Inactive";
            await unitOfWork.SaveAsync();
            throw new InvalidOperationException("Session expired after inactivity.");
        }

        session.AccumulatedActiveSeconds += ActiveSecondsSince(session.LastActivityAt, now);
        session.LastActivityAt = now;

        await unitOfWork.SaveAsync();
    }

    public async Task<Result<TimeSpan>> CalculateActiveTimeAsync(int playerId, Guid sessionId)
    {
        var session = await unitOfWork.GetRepository<PlayerSession>()
            .FindAsync(x => x.Id == sessionId && x.PlayerId == playerId);

        if (session == null)
        {
            return Result.Failure<TimeSpan>(new Error("Session.NotFound", "Session not found."));
        }

        var activeSeconds = session.AccumulatedActiveSeconds;
        if (session.Status == "Active" && !session.IsPaused)
            activeSeconds += ActiveSecondsSince(session.LastActivityAt, DateTime.UtcNow);
        var activeTime = TimeSpan.FromSeconds(activeSeconds);

        if (activeTime < TimeSpan.Zero)
        {
            return Result.Failure<TimeSpan>(new Error("Session.InvalidTime", "Calculated active time is invalid."));
        }

        return Result.Success(activeTime);
    }
    public async Task<Result> EndSessionAsync(int playerId, Guid sessionId)
    {
        var session = unitOfWork.GetRepository<PlayerSession>()
            .FindWithTracking(x =>
                x.Id == sessionId &&
                x.PlayerId == playerId);

        if (session == null)
        {
            return Result.Failure<Guid>(new Error("Session.NotFound", "Session not found."));
        }

        if (session.Status != "Active")
            return Result.Failure(new Error("Session.InvalidState", "Only an active session can be ended."));

        var now = DateTime.UtcNow;
        if (!session.IsPaused)
            session.AccumulatedActiveSeconds += ActiveSecondsSince(session.LastActivityAt, now);
        session.EndedAt = now;

        session.Status = "Ended";

        await unitOfWork.GetRepository<PlayerSession>().UpdateAsync(session);
        await unitOfWork.SaveAsync();

        return Result.Success();
    }

    private static long ActiveSecondsSince(DateTime? lastActivityAt, DateTime now)
    {
        if (!lastActivityAt.HasValue || now <= lastActivityAt.Value) return 0;
        return (long)Math.Min((now - lastActivityAt.Value).TotalSeconds, InactivityThreshold.TotalSeconds);
    }
}
