using Microsoft.AspNetCore.Mvc;
using RateLimiter.Core.Services;

namespace RateLimiter.API.Controllers;

[ApiController]
public class StatsController : ControllerBase
{
    private readonly IRateLimitService _rateLimitService;

    public StatsController(IRateLimitService rateLimitService)
    {
        _rateLimitService = rateLimitService;
    }

    [HttpGet("/stats")]
    public async Task<IActionResult> GetStats()
    {
        var stats = await _rateLimitService.GetStatsAsync();
        return Ok(stats);
    }
}
