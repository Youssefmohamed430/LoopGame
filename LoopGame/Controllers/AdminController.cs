using Amazon.Runtime.Internal;
using LoopGame.Application.Dtos;
using LoopGame.Application.IServices.SystemAndUtilityServices;
using LoopGame.Extensions;
using LoopGame.Application.Services.LearningAndContentServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Threading;

namespace LoopGame.Controllers;


[ApiController]
[Authorize(Roles = "admin")]
[Route("api/admin")]
public class AdminController(
    IAdminService _adminService,
    IUnitOfWork unitOfWork,
    NarrativeGenerationMetrics narrativeMetrics) : ControllerBase
{

    [HttpGet("narrative-generation/metrics")]
    public IActionResult GetNarrativeGenerationMetrics()
    {
        var (p50, p95) = narrativeMetrics.GetLatencyPercentiles();
        return Ok(new
        {
            counts = narrativeMetrics.GetCounts(),
            latencyMilliseconds = new { p50, p95 }
        });
    }

    [HttpGet("narrative-generation/logs")]
    public IActionResult GetNarrativeGenerationLogs([FromQuery] int limit = 50)
    {
        limit = Math.Clamp(limit, 1, 200);
        var logs = unitOfWork.GetRepository<NarrativeGenerationLog>()
            .FindAll(_ => true)
            .OrderByDescending(log => log.CreatedAt)
            .Take(limit)
            .Select(log => new
            {
                log.Id,
                log.ShiftId,
                log.OperationType,
                log.ModelName,
                log.ResponseTimeMs,
                log.ValidationPassed,
                log.RepairAttempted,
                log.RepairSucceeded,
                log.UsedFallback,
                log.FailureReason,
                log.CreatedAt
            })
            .ToList();
        return Ok(logs);
    }


    [HttpPost("sheets/upload")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult> UploadSheet([FromForm] IFormFile  file,[FromForm] string concept)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new {message = "File is required."});

        var allowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase){".docx", ".pdf" };
        var extension = Path.GetExtension(file.FileName);
        if (!allowedExtensions.Contains(extension))
            return BadRequest(new{message = "Only Word and PDF files are allowed."});

        var adminId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);


        var result = await _adminService.UploadAsync(concept, adminId, file);

        if (result.IsFailure)
            return result.Error.ToActionResult();

        return Accepted(new
        {
            message = "File uploaded successfully.",
        });
    }

    [HttpGet("sheets/list/{concept}")]
    public async Task<ActionResult> ListUploadedFiles(string concept)
    {
        var result = await _adminService.ListUploadedFilesAsync(concept);

        if (result.IsFailure)
            return result.Error.ToActionResult();

        return Ok(result.Value);
    }
    [HttpDelete("sheets/delete/{fileId}")]
    public async Task<ActionResult> DeleteUploadedFile(int fileId)
    {
        var result = await _adminService.DeleteUploadedFileAsync(fileId);
        if (result.IsFailure)
            return result.Error.ToActionResult();
        return Ok(new { message = "File deleted successfully." });
    }
    [HttpGet("shifts/{shiftId}/students")]
    public async Task<IActionResult> GetShiftStudentsProgress(int shiftId)
    {
        var result = await _adminService.GetShiftStudentsProgressAsync(shiftId);

        if (result.IsFailure)
            return BadRequest(result);

        return Ok(result.Value);
    }

    [HttpGet("students/{playerId}")]
    public async Task<IActionResult> GetStudentOverallProgress(int playerId)
    {
        var result = await _adminService.GetStudentOverallProgressAsync(playerId);

        if (result.IsFailure)
            return BadRequest(result);

        return Ok(result.Value);
    }


}
