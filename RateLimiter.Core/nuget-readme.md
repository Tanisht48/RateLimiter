# RedisRateLimiter

Production-grade **Redis sliding window** rate limiter middleware for ASP.NET Core 8.

🔗 **[Live Demo](https://ratelimiter-demo.pages.dev)** — try the rate limiter in your browser  
📦 **[GitHub](https://github.com/Tanisht48/RateLimiter)** — full source, tests, Docker Compose stack

---

## Quick Start

```bash
dotnet add package RedisRateLimiter
```

```csharp
// Program.cs — 3 lines to get rate limiting
builder.Services.AddRedisRateLimiter(options => {
    options.MaxRequests     = 100;
    options.WindowSeconds   = 60;
    options.RedisConnection = "localhost:6379";
});

app.UseRedisRateLimiter();
```

---

## Features

- **Sliding window** via Redis sorted sets — accurate, no fixed-window edge spikes
- **Atomic Lua script** — race-condition-proof under concurrent load
- **Per-endpoint rules** — different limits for login, search, upload etc.
- **Fail-open** — allows all requests if Redis is unavailable
- **Optional Prometheus metrics** at `/metrics` (set `EnableMetrics = true`)
- **Client identity** via `X-User-Id` header, IP address, or both

## Options

| Option | Default | Description |
|---|---|---|
| `MaxRequests` | `100` | Global request limit per window |
| `WindowSeconds` | `60` | Sliding window size |
| `RedisConnection` | `"localhost:6379"` | Redis connection string |
| `Rules` | `[]` | Per-endpoint overrides |
| `IdentifierType` | `Both` | `UserId` / `IpAddress` / `Both` |
| `EnableMetrics` | `true` | Expose `/metrics` for Prometheus |
| `ExcludedPaths` | `[]` | Paths that bypass rate limiting |

## Per-Endpoint Rules

```csharp
options.Rules = new List<RateLimitRule> {
    new() { Endpoint = "/api/auth/login", MaxRequests = 3,   WindowSeconds = 60 },
    new() { Endpoint = "/api/search",     MaxRequests = 100, WindowSeconds = 60 },
};
options.ExcludedPaths = new List<string> { "/api/internal" };
```

## Response Headers

| Header | When |
|---|---|
| `X-RateLimit-Limit` | Always |
| `X-RateLimit-Remaining` | When allowed |
| `X-RateLimit-Reset` | When allowed |
| `Retry-After` | When blocked (429) |

See the **[full documentation on GitHub](https://github.com/Tanisht48/RateLimiter)**.
