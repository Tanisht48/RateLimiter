using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Prometheus;
using RateLimiter.Core.Middleware;
using RateLimiter.Core.Models;

namespace RateLimiter.Core.Extensions;

public static class ApplicationBuilderExtensions
{
    public static IApplicationBuilder UseRedisRateLimiter(this IApplicationBuilder app)
    {
        var options = app.ApplicationServices.GetRequiredService<RateLimitOptions>();

        if (options.EnableMetrics)
            app.UseMetricServer(); // exposes /metrics for Prometheus scraping

        app.UseMiddleware<RateLimitMiddleware>();
        return app;
    }
}
