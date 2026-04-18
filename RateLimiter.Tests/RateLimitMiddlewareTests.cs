using System.Net;
using Microsoft.AspNetCore.Http;
using Moq;
using RateLimiter.Core.Middleware;
using RateLimiter.Core.Models;
using RateLimiter.Core.Services;
using Xunit;

namespace RateLimiter.Tests;

public class RateLimitMiddlewareTests
{
    // ── Helpers ────────────────────────────────────────────────────────────

    private static RateLimitMiddleware Build(
        Mock<IRateLimitService> svc,
        RateLimitOptions? opts = null,
        RequestDelegate? next = null)
    {
        opts ??= new RateLimitOptions { MaxRequests = 10, WindowSeconds = 60, EnableMetrics = false };
        next ??= _ => Task.CompletedTask;
        return new RateLimitMiddleware(next, svc.Object, opts);
    }

    private static Mock<IRateLimitService> AllowedSvc(int remaining = 5)
    {
        var mock = new Mock<IRateLimitService>();
        mock.Setup(s => s.IsAllowedAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new RateLimitResult
                { IsAllowed = true, Limit = 10, RequestsRemaining = remaining });
        mock.Setup(s => s.IsRedisConnected).Returns(true);
        return mock;
    }

    private static Mock<IRateLimitService> BlockedSvc()
    {
        var mock = new Mock<IRateLimitService>();
        mock.Setup(s => s.IsAllowedAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new RateLimitResult
                { IsAllowed = false, Limit = 10, RequestsRemaining = 0, RetryAfterSeconds = 60 });
        mock.Setup(s => s.IsRedisConnected).Returns(true);
        return mock;
    }

    private static DefaultHttpContext MakeContext(string path)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = path;
        ctx.Response.Body = new MemoryStream(); // writable body for WriteAsync
        return ctx;
    }

    // ── Tests ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task AllowedRequest_CallsNextAndReturns200()
    {
        var nextCalled = false;
        var mw = Build(AllowedSvc(), next: _ => { nextCalled = true; return Task.CompletedTask; });

        await mw.InvokeAsync(MakeContext("/api/test"));

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task BlockedRequest_Returns429()
    {
        var mw = Build(BlockedSvc());
        var ctx = MakeContext("/api/test");

        await mw.InvokeAsync(ctx);

        Assert.Equal(429, ctx.Response.StatusCode);
    }

    [Fact]
    public async Task BlockedRequest_SetsRetryAfterHeader()
    {
        var mw = Build(BlockedSvc());
        var ctx = MakeContext("/api/test");

        await mw.InvokeAsync(ctx);

        Assert.Equal("60", ctx.Response.Headers["Retry-After"].ToString());
    }

    [Fact]
    public async Task AllowedRequest_SetsRateLimitHeaders()
    {
        var mw = Build(AllowedSvc(remaining: 7));
        var ctx = MakeContext("/api/test");

        await mw.InvokeAsync(ctx);

        Assert.Equal("10", ctx.Response.Headers["X-RateLimit-Limit"].ToString());
        Assert.Equal("7",  ctx.Response.Headers["X-RateLimit-Remaining"].ToString());
        Assert.NotEmpty(ctx.Response.Headers["X-RateLimit-Reset"].ToString());
    }

    [Fact]
    public async Task MetricsPath_SkipsRateLimiting()
    {
        var svc = new Mock<IRateLimitService>();
        var mw = Build(svc);

        await mw.InvokeAsync(MakeContext("/metrics"));

        svc.Verify(s => s.IsAllowedAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task HealthPath_SkipsRateLimiting()
    {
        var svc = new Mock<IRateLimitService>();
        var mw = Build(svc);

        await mw.InvokeAsync(MakeContext("/health"));

        svc.Verify(s => s.IsAllowedAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task WithXUserIdHeader_UsesUserIdAsClientId()
    {
        var svc = AllowedSvc();
        var opts = new RateLimitOptions { IdentifierType = IdentifierType.Both, EnableMetrics = false };
        var mw = Build(svc, opts);
        var ctx = MakeContext("/api/test");
        ctx.Request.Headers["X-User-Id"] = "user-42";

        await mw.InvokeAsync(ctx);

        svc.Verify(s => s.IsAllowedAsync("user-42", "/api/test"), Times.Once);
    }

    [Fact]
    public async Task WithoutXUserIdHeader_FallsBackToIp()
    {
        var svc = AllowedSvc();
        var opts = new RateLimitOptions { IdentifierType = IdentifierType.Both, EnableMetrics = false };
        var mw = Build(svc, opts);
        var ctx = MakeContext("/api/test");
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");

        await mw.InvokeAsync(ctx);

        svc.Verify(s => s.IsAllowedAsync("10.0.0.1", "/api/test"), Times.Once);
    }

    [Fact]
    public async Task ExcludedPath_SkipsRateLimiting()
    {
        var svc = new Mock<IRateLimitService>();
        var opts = new RateLimitOptions
        {
            EnableMetrics = false,
            ExcludedPaths = new List<string> { "/api/unlimited" }
        };
        var mw = Build(svc, opts);

        await mw.InvokeAsync(MakeContext("/api/unlimited"));

        svc.Verify(s => s.IsAllowedAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}
