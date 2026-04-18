namespace RateLimiter.Core.Models;

public class RateLimitRule
{
    public string Endpoint { get; set; } = string.Empty;
    public int MaxRequests { get; set; }
    public int WindowSeconds { get; set; }
}
