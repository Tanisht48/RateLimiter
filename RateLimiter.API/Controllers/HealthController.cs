using Microsoft.AspNetCore.Mvc;
using RateLimiter.Core.Services;

namespace RateLimiter.API.Controllers;

[ApiController]
public class HealthController : ControllerBase
{
    private readonly IRateLimitService _rateLimitService;

    public HealthController(IRateLimitService rateLimitService)
    {
        _rateLimitService = rateLimitService;
    }

    [HttpGet("/health")]
    public async Task<IActionResult> Health()
    {
        var stats = await _rateLimitService.GetStatsAsync();
        var healthy = stats.RedisConnected;

        var response = new
        {
            status = healthy ? "healthy" : "degraded",
            redis = healthy ? "connected" : "disconnected",
            uptime = stats.Uptime.ToString(@"d\.hh\:mm\:ss")
        };

        return healthy ? Ok(response) : StatusCode(503, response);
    }
}
