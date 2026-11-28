using LoopGame.Application.Services.Events;
using LoopGame.Domain.Entities.Assessment;

namespace LoopGame.Tests.Services;

public class SessionServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly SessionService _service;

    public SessionServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _db = new AppDbContext(options);
        _uow.Setup(u => u.GetRepository<Player>()).Returns(new BaseRepository<Player>(_db));
        _uow.Setup(u => u.GetRepository<PlayerSession>()).Returns(new BaseRepository<PlayerSession>(_db));
        _uow.Setup(u => u.SaveAsync(It.IsAny<CancellationToken>())).Returns((CancellationToken ct) => _db.SaveChangesAsync(ct));
        _service = new SessionService(_uow.Object);
    }

    [Fact]
    public async Task StartPauseResumeEnd_CalculatesPersistedActiveTime()
    {
        _db.Players.Add(new Player { PlayerId = 11, PlayerName = "p11", CurrentShiftId = 7 });
        await _db.SaveChangesAsync();

        var started = await _service.StartSessionAsync(11, 7);
        Assert.True(started.IsSuccess);
        Assert.NotEqual(Guid.Empty, started.Value);

        Assert.True((await _service.PauseSessionAsync(11, started.Value)).IsSuccess);
        var paused = await _service.CalculateActiveTimeAsync(11, started.Value);
        Assert.True(paused.IsSuccess);
        Assert.True(paused.Value >= TimeSpan.Zero);
        Assert.True((await _service.ResumeSessionAsync(11, started.Value)).IsSuccess);
        Assert.True((await _service.EndSessionAsync(11, started.Value)).IsSuccess);

        var session = await _db.PlayerSessions.SingleAsync();
        Assert.Equal("Ended", session.Status);
        Assert.NotNull(session.EndedAt);
        Assert.False(session.IsPaused);
    }

    [Fact]
    public async Task PlayerCannotControlOrReadAnotherPlayersSession()
    {
        _db.Players.AddRange(
            new Player { PlayerId = 11, PlayerName = "p11", CurrentShiftId = 7 },
            new Player { PlayerId = 12, PlayerName = "p12", CurrentShiftId = 7 });
        await _db.SaveChangesAsync();
        var session = new PlayerSession { Id = Guid.NewGuid(), PlayerId = 11, ShiftId = 7, StartedAt = DateTime.UtcNow, LastActivityAt = DateTime.UtcNow };
        _db.PlayerSessions.Add(session);
        await _db.SaveChangesAsync();

        Assert.True((await _service.CalculateActiveTimeAsync(12, session.Id)).IsFailure);
        Assert.True((await _service.PauseSessionAsync(12, session.Id)).IsFailure);
        Assert.False((await _db.PlayerSessions.SingleAsync()).IsPaused);
    }

    [Fact]
    public async Task StartRejectsShiftThatIsNotThePlayersCurrentShift()
    {
        _db.Players.Add(new Player { PlayerId = 11, PlayerName = "p11", CurrentShiftId = 7 });
        await _db.SaveChangesAsync();

        var result = await _service.StartSessionAsync(11, 8);

        Assert.True(result.IsFailure);
        Assert.Empty(await _db.PlayerSessions.ToListAsync());
    }

    public void Dispose() => _db.Dispose();
}
