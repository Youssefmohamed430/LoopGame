using System.Security.Claims;
using LoopGame.Application.IServices.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LoopGame.Controllers;

[ApiController]
[Authorize]
[Route("api/sessions")]
public sealed class SessionController(ISessionService sessions) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Start([FromBody] StartSessionRequest request)
    {
        if (!TryGetPlayerId(out var playerId)) return Unauthorized();
        var result = await sessions.StartSessionAsync(playerId, request.ShiftId);
        return result.IsSuccess ? Ok(new { sessionId = result.Value }) : BadRequest(new { error = result.Error.Description });
    }

    [HttpPost("{sessionId:guid}/heartbeat")]
    public async Task<IActionResult> Heartbeat(Guid sessionId)
    {
        if (!TryGetPlayerId(out var playerId)) return Unauthorized();
        try
        {
            await sessions.HeartbeatAsync(playerId, sessionId);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return NotFound();
        }
    }

    [HttpPost("{sessionId:guid}/pause")]
    public Task<IActionResult> Pause(Guid sessionId) => Mutate(sessionId, sessions.PauseSessionAsync);

    [HttpPost("{sessionId:guid}/resume")]
    public Task<IActionResult> Resume(Guid sessionId) => Mutate(sessionId, sessions.ResumeSessionAsync);

    [HttpPost("{sessionId:guid}/end")]
    public async Task<IActionResult> End(Guid sessionId)
    {
        if (!TryGetPlayerId(out var playerId)) return Unauthorized();
        var result = await sessions.EndSessionAsync(playerId, sessionId);
        return result.IsSuccess ? NoContent() : NotFound(new { error = result.Error.Description });
    }

    [HttpGet("{sessionId:guid}/active-time")]
    public async Task<IActionResult> ActiveTime(Guid sessionId)
    {
        if (!TryGetPlayerId(out var playerId)) return Unauthorized();
        var result = await sessions.CalculateActiveTimeAsync(playerId, sessionId);
        return result.IsSuccess
            ? Ok(new { activeSeconds = (long)result.Value.TotalSeconds })
            : NotFound(new { error = result.Error.Description });
    }

    private async Task<IActionResult> Mutate(Guid sessionId,
        Func<int, Guid, Task<Result<Guid>>> operation)
    {
        if (!TryGetPlayerId(out var playerId)) return Unauthorized();
        var result = await operation(playerId, sessionId);
        return result.IsSuccess ? NoContent() : BadRequest(new { error = result.Error.Description });
    }

    private bool TryGetPlayerId(out int playerId) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out playerId);
}

public sealed record StartSessionRequest(int? ShiftId);
