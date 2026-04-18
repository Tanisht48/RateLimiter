namespace RateLimiter.Core.Models;

public class RateLimitStats
{
    public long TotalRequests { get; set; }
    public long BlockedRequests { get; set; }
    public Dictionary<string, long> TopBlockedClients { get; set; } = new();
    public bool RedisConnected { get; set; }
    public TimeSpan Uptime { get; set; }
}
