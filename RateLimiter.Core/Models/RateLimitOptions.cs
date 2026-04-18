namespace RateLimiter.Core.Models;

public enum IdentifierType { UserId, IpAddress, Both }

public class RateLimitOptions
{
    public int MaxRequests { get; set; } = 100;
    public int WindowSeconds { get; set; } = 60;
    public string RedisConnection { get; set; } = "localhost:6379";
    public List<RateLimitRule> Rules { get; set; } = new();
    public IdentifierType IdentifierType { get; set; } = IdentifierType.Both;
    public string BlockedResponse { get; set; } = "Too many requests. Please slow down.";
    public bool EnableMetrics { get; set; } = true;
    public List<string> ExcludedPaths { get; set; } = new();
}
