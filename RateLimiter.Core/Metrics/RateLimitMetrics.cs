using Prometheus;

namespace RateLimiter.Core.Metrics;

public static class RateLimitMetrics
{
    public static readonly Counter TotalRequests = Metrics.CreateCounter(
        "rate_limit_requests_total",
        "Total rate limit checks labelled by endpoint and result (allowed/blocked)",
        new CounterConfiguration { LabelNames = ["endpoint", "result"] });

    public static readonly Gauge ActiveClients = Metrics.CreateGauge(
        "rate_limit_active_clients",
        "Approximate number of distinct clients seen in the current window");

    public static readonly Gauge RedisConnected = Metrics.CreateGauge(
        "rate_limit_redis_connected",
        "Redis connection status: 1 = connected, 0 = disconnected");
}
