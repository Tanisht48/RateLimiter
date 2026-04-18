using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RateLimiter.Core.Models;
using RateLimiter.Core.Services;
using StackExchange.Redis;

namespace RateLimiter.Core.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRedisRateLimiter(
        this IServiceCollection services,
        Action<RateLimitOptions> configure)
    {
        var options = new RateLimitOptions();
        configure(options);
        services.AddSingleton(options);

        services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var config = ConfigurationOptions.Parse(options.RedisConnection);
            // Don't throw on startup if Redis is temporarily unavailable — fail-open strategy.
            config.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(config);
        });

        services.AddSingleton<IRateLimitService, RedisRateLimitService>();

        return services;
    }
}
