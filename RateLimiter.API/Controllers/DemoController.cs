using Microsoft.AspNetCore.Mvc;

namespace RateLimiter.API.Controllers;

[ApiController]
public class DemoController : ControllerBase
{
    /// <summary>Global limit applies (10 req/min by default).</summary>
    [HttpGet("/api/general")]
    public IActionResult General() =>
        Ok(new { message = "General endpoint — global limit applies", timestamp = DateTime.UtcNow });

    /// <summary>Strict per-endpoint limit: 3 req/min.</summary>
    [HttpPost("/api/auth/login")]
    public IActionResult Login([FromBody] object? credentials) =>
        Ok(new { message = "Login endpoint — limit: 3 req/min", timestamp = DateTime.UtcNow });

    /// <summary>Relaxed per-endpoint limit: 30 req/min.</summary>
    [HttpGet("/api/search")]
    public IActionResult Search([FromQuery] string? q) =>
        Ok(new { message = "Search endpoint — limit: 30 req/min", query = q, timestamp = DateTime.UtcNow });

    /// <summary>Excluded from rate limiting via ExcludedPaths option.</summary>
    [HttpGet("/api/unlimited")]
    public IActionResult Unlimited() =>
        Ok(new { message = "No rate limiting — path is in ExcludedPaths", timestamp = DateTime.UtcNow });
}
