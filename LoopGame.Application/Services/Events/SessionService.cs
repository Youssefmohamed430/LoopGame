
namespace LoopGame.Application.Services.Events;

public class SessionService(IUnitOfWork unitOfWork) : ISessionService
{
    private static readonly TimeSpan InactivityThreshold =
       TimeSpan.FromMinutes(3);
    public async Task<Result<Guid>> StartSessionAsyncGuid(int playerId, int? shiftId)
    {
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
            .Find(x =>
                x.Id == sessionId &&
                x.PlayerId == playerId);

        if (session == null)
        {
            return Result.Failure<Guid>(new Error("Session.NotFound", "Session not found."));
        }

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

        if (session == null || session.Status != "Active")
        {
            throw new InvalidOperationException(
                "Session not found or inactive.");
        }

        session.LastActivityAt = DateTime.UtcNow;

        await unitOfWork.SaveAsync();
    }

    public async Task<Result<TimeSpan>> CalculateActiveTimeAsync(Guid sessionId)
    {
        var session = await unitOfWork.GetRepository<PlayerSession>()
            .FindAsync(x => x.Id == sessionId);

        if (session == null)
        {
            return Result.Failure<TimeSpan>(new Error("Session.NotFound", "Session not found."));
        }

        if (session.IsPaused || session.Status != "Active")
        {
            return Result.Failure<TimeSpan>(new Error("Session.Inactive", "Session is paused or inactive."));
        }

        var now = DateTime.UtcNow;

        var activeTime = now - session.StartedAt;

        if (activeTime < TimeSpan.Zero)
        {
            return Result.Failure<TimeSpan>(new Error("Session.InvalidTime", "Calculated active time is invalid."));
        }

        return Result.Success(activeTime);
    }
    public async Task<Result> EndSessionAsync(int playerId, Guid sessionId)
    {
        var session = unitOfWork.GetRepository<PlayerSession>()
            .Find(x =>
                x.Id == sessionId &&
                x.PlayerId == playerId);

        if (session == null)
        {
            return Result.Failure<Guid>(new Error("Session.NotFound", "Session not found."));
        }

        session.EndedAt = DateTime.UtcNow;

        session.Status = "Ended";

        await unitOfWork.GetRepository<PlayerSession>().UpdateAsync(session);
        await unitOfWork.SaveAsync();

        return Result.Success(session);
    }
}
