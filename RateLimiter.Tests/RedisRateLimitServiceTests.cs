using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RateLimiter.Core.Models;
using RateLimiter.Core.Services;
using StackExchange.Redis;
using Xunit;

namespace RateLimiter.Tests;

public class RedisRateLimitServiceTests
{
    // ── Helpers ────────────────────────────────────────────────────────────

    private static (RedisRateLimitService service, Mock<IDatabase> mockDb) Build(
        RateLimitOptions? opts = null)
    {
        opts ??= new RateLimitOptions { MaxRequests = 5, WindowSeconds = 60 };

        var mockDb = new Mock<IDatabase>();
        var mockMux = new Mock<IConnectionMultiplexer>();
        mockMux.Setup(m => m.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(mockDb.Object);
        mockMux.Setup(m => m.IsConnected).Returns(true);

        var svc = new RedisRateLimitService(
            mockMux.Object, opts, NullLogger<RedisRateLimitService>.Instance);

        return (svc, mockDb);
    }

    private static void ReturnCount(Mock<IDatabase> db, long count) =>
        db.Setup(d => d.ScriptEvaluateAsync(
                It.IsAny<string>(),
                It.IsAny<RedisKey[]>(),
                It.IsAny<RedisValue[]>(),
                It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisResult.Create(count));

    // ── Tests ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task UnderLimit_ReturnsAllowed()
    {
        var (svc, db) = Build(new RateLimitOptions { MaxRequests = 5, WindowSeconds = 60 });
        ReturnCount(db, 3);

        var result = await svc.IsAllowedAsync("user-1", "/api/test");

        Assert.True(result.IsAllowed);
        Assert.Equal(2, result.RequestsRemaining);
        Assert.Equal(5, result.Limit);
    }

    [Fact]
    public async Task OverLimit_ReturnsBlocked()
    {
        var (svc, db) = Build(new RateLimitOptions { MaxRequests = 5, WindowSeconds = 60 });
        ReturnCount(db, 6);

        var result = await svc.IsAllowedAsync("user-1", "/api/test");

        Assert.False(result.IsAllowed);
        Assert.Equal(0, result.RequestsRemaining);
        Assert.Equal(60, result.RetryAfterSeconds);
    }

    [Fact]
    public async Task AtExactLimit_ReturnsAllowed()
    {
        var (svc, db) = Build(new RateLimitOptions { MaxRequests = 5, WindowSeconds = 60 });
        ReturnCount(db, 5); // exactly at limit → still allowed

        var result = await svc.IsAllowedAsync("user-1", "/api/test");

        Assert.True(result.IsAllowed);
        Assert.Equal(0, result.RequestsRemaining);
    }

    [Fact]
    public async Task EndpointRule_OverridesGlobalLimit()
    {
        var opts = new RateLimitOptions
        {
            MaxRequests = 100,
            WindowSeconds = 60,
            Rules = new List<RateLimitRule>
            {
                new() { Endpoint = "/api/auth/login", MaxRequests = 3, WindowSeconds = 60 }
            }
        };
        var (svc, db) = Build(opts);
        ReturnCount(db, 4); // over the endpoint rule of 3, under global 100

        var result = await svc.IsAllowedAsync("user-1", "/api/auth/login");

        Assert.False(result.IsAllowed);
        Assert.Equal(3, result.Limit);   // endpoint limit, not global
    }

    [Fact]
    public async Task RedisUnavailable_FailsOpen()
    {
        var (svc, db) = Build();
        db.Setup(d => d.ScriptEvaluateAsync(
                It.IsAny<string>(),
                It.IsAny<RedisKey[]>(),
                It.IsAny<RedisValue[]>(),
                It.IsAny<CommandFlags>()))
            .ThrowsAsync(new RedisConnectionException(
                ConnectionFailureType.UnableToConnect, "Redis down"));

        var result = await svc.IsAllowedAsync("user-1", "/api/test");

        Assert.True(result.IsAllowed);           // fail-open
        Assert.False(svc.IsRedisConnected);
    }

    [Fact]
    public async Task ConcurrentRequests_ExactlyLimitAllowed()
    {
        var opts = new RateLimitOptions { MaxRequests = 5, WindowSeconds = 60 };
        var (svc, db) = Build(opts);

        var counter = 0;
        db.Setup(d => d.ScriptEvaluateAsync(
                It.IsAny<string>(),
                It.IsAny<RedisKey[]>(),
                It.IsAny<RedisValue[]>(),
                It.IsAny<CommandFlags>()))
            .ReturnsAsync(() => RedisResult.Create((long)Interlocked.Increment(ref counter)));

        var results = await Task.WhenAll(
            Enumerable.Range(0, 10).Select(_ => svc.IsAllowedAsync("user-1", "/api/test")));

        Assert.Equal(5, results.Count(r => r.IsAllowed));
        Assert.Equal(5, results.Count(r => !r.IsAllowed));
    }

    [Fact]
    public async Task GetStatsAsync_TracksBlockedRequests()
    {
        var opts = new RateLimitOptions { MaxRequests = 5, WindowSeconds = 60 };
        var (svc, db) = Build(opts);

        var n = 0;
        db.Setup(d => d.ScriptEvaluateAsync(
                It.IsAny<string>(),
                It.IsAny<RedisKey[]>(),
                It.IsAny<RedisValue[]>(),
                It.IsAny<CommandFlags>()))
            .ReturnsAsync(() => RedisResult.Create((long)++n));

        for (var i = 0; i < 7; i++)
            await svc.IsAllowedAsync("user-1", "/api/test");

        var stats = await svc.GetStatsAsync();

        Assert.Equal(7, stats.TotalRequests);
        Assert.Equal(2, stats.BlockedRequests); // calls 6 and 7 exceeded the limit of 5
        Assert.Single(stats.TopBlockedClients);
        Assert.Equal(2, stats.TopBlockedClients["user-1"]);
    }
}
