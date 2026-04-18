using RateLimiter.Core.Models;

namespace RateLimiter.Core.Services;

public interface IRateLimitService
{
    Task<RateLimitResult> IsAllowedAsync(string clientId, string endpoint);
    Task<RateLimitStats> GetStatsAsync();
    bool IsRedisConnected { get; }
}
