using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using RateLimiter.Core.Models;
using StackExchange.Redis;

namespace RateLimiter.Core.Services;

public sealed class RedisRateLimitService : IRateLimitService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly IDatabase _db;
    private readonly RateLimitOptions _options;
    private readonly ILogger<RedisRateLimitService> _logger;
    private readonly DateTime _startTime = DateTime.UtcNow;

    private long _totalRequests;
    private long _blockedRequests;
    private readonly ConcurrentDictionary<string, long> _blockedClients = new();
    private volatile bool _redisConnected = true;

    // Atomic sliding-window via Lua: all four operations run as a single Redis transaction.
    // KEYS[1] = sorted-set key
    // ARGV[1] = window cutoff (entries older than this are pruned)
    // ARGV[2] = current timestamp score (ms)
    // ARGV[3] = unique member to insert
    // ARGV[4] = key TTL in seconds
    private const string SlidingWindowLua = @"
        redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', ARGV[1])
        redis.call('ZADD', KEYS[1], ARGV[2], ARGV[3])
        local count = redis.call('ZCARD', KEYS[1])
        redis.call('EXPIRE', KEYS[1], ARGV[4])
        return count
    ";

    public bool IsRedisConnected => _redisConnected;

    public RedisRateLimitService(
        IConnectionMultiplexer redis,
        RateLimitOptions options,
        ILogger<RedisRateLimitService> logger)
    {
        _redis = redis;
        _db = redis.GetDatabase();
        _options = options;
        _logger = logger;
    }

    public async Task<RateLimitResult> IsAllowedAsync(string clientId, string endpoint)
    {
        Interlocked.Increment(ref _totalRequests);

        var (maxRequests, windowSeconds) = ResolveRule(endpoint);
        var key = $"rl:{clientId}:{endpoint}";
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var windowCutoff = now - (windowSeconds * 1000L) - 1; // exclusive lower bound
        var member = $"{now}:{Guid.NewGuid():N}";

        try
        {
            var count = (long)await _db.ScriptEvaluateAsync(
                SlidingWindowLua,
                new RedisKey[] { key },
                new RedisValue[] { windowCutoff, now, member, windowSeconds * 2 });

            _redisConnected = true;
            var isAllowed = count <= maxRequests;

            if (!isAllowed)
            {
                Interlocked.Increment(ref _blockedRequests);
                _blockedClients.AddOrUpdate(clientId, 1, (_, v) => v + 1);
            }

            return new RateLimitResult
            {
                IsAllowed = isAllowed,
                Limit = maxRequests,
                RequestsRemaining = isAllowed ? (int)(maxRequests - count) : 0,
                RetryAfterSeconds = isAllowed ? 0 : windowSeconds,
                ClientId = clientId,
                Endpoint = endpoint,
                Timestamp = DateTime.UtcNow
            };
        }
        catch (RedisException ex)
        {
            _redisConnected = false;
            _logger.LogWarning(ex,
                "Redis unavailable — failing open for client {ClientId} on {Endpoint}",
                clientId, endpoint);

            return new RateLimitResult
            {
                IsAllowed = true,
                Limit = maxRequests,
                RequestsRemaining = maxRequests,
                RetryAfterSeconds = 0,
                ClientId = clientId,
                Endpoint = endpoint,
                Timestamp = DateTime.UtcNow
            };
        }
    }

    public Task<RateLimitStats> GetStatsAsync()
    {
        var top10 = _blockedClients
            .OrderByDescending(kv => kv.Value)
            .Take(10)
            .ToDictionary(kv => kv.Key, kv => kv.Value);

        return Task.FromResult(new RateLimitStats
        {
            TotalRequests = Interlocked.Read(ref _totalRequests),
            BlockedRequests = Interlocked.Read(ref _blockedRequests),
            TopBlockedClients = top10,
            RedisConnected = _redis.IsConnected,
            Uptime = DateTime.UtcNow - _startTime
        });
    }

    private (int maxRequests, int windowSeconds) ResolveRule(string endpoint)
    {
        var rule = _options.Rules.FirstOrDefault(r =>
            string.Equals(r.Endpoint, endpoint, StringComparison.OrdinalIgnoreCase));

        return rule is not null
            ? (rule.MaxRequests, rule.WindowSeconds)
            : (_options.MaxRequests, _options.WindowSeconds);
    }
}
