using Prometheus;

namespace RateLimiter.Core.Metrics;

// Note: Prometheus.Metrics is fully qualified below to avoid ambiguity with this namespace name.
public static class RateLimitMetrics
{
    public static readonly Counter TotalRequests = Prometheus.Metrics.CreateCounter(
        "rate_limit_requests_total",
        "Total rate limit checks labelled by endpoint and result (allowed/blocked)",
        new CounterConfiguration { LabelNames = ["endpoint", "result"] });

    public static readonly Gauge ActiveClients = Prometheus.Metrics.CreateGauge(
        "rate_limit_active_clients",
        "Approximate number of distinct clients seen in the current window");

    public static readonly Gauge RedisConnected = Prometheus.Metrics.CreateGauge(
        "rate_limit_redis_connected",
        "Redis connection status: 1 = connected, 0 = disconnected");
}
