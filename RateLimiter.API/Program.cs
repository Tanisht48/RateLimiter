using RateLimiter.Core.Extensions;
using RateLimiter.Core.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// CORS — allow the demo frontend (Cloudflare Pages URL set via env var in production)
builder.Services.AddCors(o => o.AddPolicy("Demo", policy =>
{
    var exposed = new[] { "X-RateLimit-Limit", "X-RateLimit-Remaining", "X-RateLimit-Reset", "Retry-After" };

    if (builder.Environment.IsDevelopment())
    {
        // Dev: allow any local origin — no config needed
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod().WithExposedHeaders(exposed);
    }
    else
    {
        // Prod: set ALLOWED_ORIGINS env var to your Cloudflare Pages URL
        // e.g. ALLOWED_ORIGINS=https://your-demo.pages.dev
        var origins = (Environment.GetEnvironmentVariable("ALLOWED_ORIGINS") ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders(exposed);
    }
}));

builder.Services.AddRedisRateLimiter(options =>
{
    options.MaxRequests     = builder.Configuration.GetValue("RateLimiter:MaxRequests", 10);
    options.WindowSeconds   = builder.Configuration.GetValue("RateLimiter:WindowSeconds", 60);
    options.RedisConnection = builder.Configuration["RateLimiter:RedisConnection"] ?? "localhost:6379";
    options.EnableMetrics   = builder.Configuration.GetValue("RateLimiter:EnableMetrics", true);

    options.ExcludedPaths = new List<string> { "/api/unlimited" };

    options.Rules = new List<RateLimitRule>
    {
        new() { Endpoint = "/api/auth/login", MaxRequests = 3,  WindowSeconds = 60 },
        new() { Endpoint = "/api/search",     MaxRequests = 30, WindowSeconds = 60 },
    };
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// CORS must come before rate limiting middleware
app.UseCors("Demo");

app.UseRedisRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.Run();
