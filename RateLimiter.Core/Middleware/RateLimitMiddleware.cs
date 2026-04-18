using Microsoft.AspNetCore.Http;
using RateLimiter.Core.Metrics;
using RateLimiter.Core.Models;
using RateLimiter.Core.Services;

namespace RateLimiter.Core.Middleware;

public class RateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IRateLimitService _rateLimitService;
    private readonly RateLimitOptions _options;
    private readonly HashSet<string> _excludedPaths;

    private static readonly HashSet<string> SystemPaths =
        new(StringComparer.OrdinalIgnoreCase) { "/metrics", "/health" };

    public RateLimitMiddleware(
        RequestDelegate next,
        IRateLimitService rateLimitService,
        RateLimitOptions options)
    {
        _next = next;
        _rateLimitService = rateLimitService;
        _options = options;
        _excludedPaths = new HashSet<string>(options.ExcludedPaths, StringComparer.OrdinalIgnoreCase);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "/";

        if (SystemPaths.Contains(path) || _excludedPaths.Contains(path))
        {
            await _next(context);
            return;
        }

        var clientId = _options.IdentifierType switch
        {
            IdentifierType.UserId =>
                context.Request.Headers["X-User-Id"].FirstOrDefault() ?? "anonymous",
            IdentifierType.IpAddress =>
                context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ =>
                context.Request.Headers["X-User-Id"].FirstOrDefault()
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "anonymous"
        };

        var result = await _rateLimitService.IsAllowedAsync(clientId, path);

        context.Response.Headers["X-RateLimit-Limit"] = result.Limit.ToString();

        if (!result.IsAllowed)
        {
            if (_options.EnableMetrics)
                RateLimitMetrics.TotalRequests.WithLabels(path, "blocked").Inc();

            context.Response.Headers["Retry-After"] = result.RetryAfterSeconds.ToString();
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            await context.Response.WriteAsync(_options.BlockedResponse);
            return;
        }

        if (_options.EnableMetrics)
        {
            RateLimitMetrics.TotalRequests.WithLabels(path, "allowed").Inc();
            RateLimitMetrics.RedisConnected.Set(_rateLimitService.IsRedisConnected ? 1 : 0);
        }

        context.Response.Headers["X-RateLimit-Remaining"] = result.RequestsRemaining.ToString();
        context.Response.Headers["X-RateLimit-Reset"] =
            DateTimeOffset.UtcNow.AddSeconds(_options.WindowSeconds).ToUnixTimeSeconds().ToString();

        await _next(context);
    }
}
