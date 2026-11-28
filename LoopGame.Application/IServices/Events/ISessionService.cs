namespace LoopGame.Application.IServices.Events;

public interface ISessionService
{
    Task<Result<Guid>> StartSessionAsyncGuid(int playerId,int? shiftId);
    Task HeartbeatAsync(int playerId, Guid sessionId);

    Task<Result<Guid>> PauseSessionAsync(
        int playerId,
        Guid sessionId);

    Task<Result<Guid>> ResumeSessionAsync(
        int playerId,
        Guid sessionId);

    Task<Result> EndSessionAsync(
        int playerId,
        Guid sessionId);

    Task<Result<TimeSpan>> CalculateActiveTimeAsync(
        Guid sessionId);
}
