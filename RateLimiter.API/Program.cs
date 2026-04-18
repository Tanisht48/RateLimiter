using RateLimiter.Core.Extensions;
using RateLimiter.Core.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddRedisRateLimiter(options =>
{
    options.MaxRequests     = builder.Configuration.GetValue("RateLimiter:MaxRequests", 10);
    options.WindowSeconds   = builder.Configuration.GetValue("RateLimiter:WindowSeconds", 60);
    options.RedisConnection = builder.Configuration["RateLimiter:RedisConnection"] ?? "localhost:6379";
    options.EnableMetrics   = builder.Configuration.GetValue("RateLimiter:EnableMetrics", true);

    // Endpoints that bypass rate limiting entirely
    options.ExcludedPaths = new List<string> { "/api/unlimited" };

    // Per-endpoint overrides — take priority over the global MaxRequests above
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

app.UseHttpsRedirection();

// Registers the RateLimitMiddleware and (when EnableMetrics=true) the /metrics endpoint
app.UseRedisRateLimiter();

app.UseAuthorization();
app.MapControllers();
app.Run();
