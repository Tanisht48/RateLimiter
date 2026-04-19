# RedisRateLimiter

Production-grade **Redis sliding window** rate limiter middleware for ASP.NET Core 8.  
Drop it in with 3 lines of code; monitor it with the included Prometheus + Grafana stack.

---

## Quick Start

**1. Install the package**
```bash
dotnet add package RedisRateLimiter
```

**2. Register services**
```csharp
builder.Services.AddRedisRateLimiter(options =>
{
    options.MaxRequests     = 100;
    options.WindowSeconds   = 60;
    options.RedisConnection = "localhost:6379";
    options.EnableMetrics   = true;
});
```

**3. Add the middleware**
```csharp
app.UseRedisRateLimiter(); // also registers /metrics if EnableMetrics = true
```

Done. Every request is now rate-limited via a Redis sliding window.

---

## Configuration Options

| Option | Type | Default | Description |
|---|---|---|---|
| `MaxRequests` | `int` | `100` | Global request limit per window |
| `WindowSeconds` | `int` | `60` | Sliding window size in seconds |
| `RedisConnection` | `string` | `"localhost:6379"` | Redis connection string |
| `Rules` | `List<RateLimitRule>` | `[]` | Per-endpoint overrides |
| `IdentifierType` | `enum` | `Both` | `UserId` / `IpAddress` / `Both` |
| `BlockedResponse` | `string` | `"Too many requests…"` | Body returned on 429 |
| `EnableMetrics` | `bool` | `true` | Expose Prometheus `/metrics` endpoint |
| `ExcludedPaths` | `List<string>` | `[]` | Paths that bypass rate limiting |

**`IdentifierType` behaviour:**
- `UserId` — reads `X-User-Id` header only
- `IpAddress` — uses `RemoteIpAddress` only
- `Both` *(default)* — prefers `X-User-Id`, falls back to IP

---

## Per-Endpoint Rules

Rules override the global limit for a specific path:

```csharp
options.Rules = new List<RateLimitRule>
{
    // Strict: login endpoint
    new() { Endpoint = "/api/auth/login", MaxRequests = 3,  WindowSeconds = 60 },
    // Relaxed: read-heavy search
    new() { Endpoint = "/api/search",     MaxRequests = 30, WindowSeconds = 60 },
};

// Exclude an endpoint entirely
options.ExcludedPaths = new List<string> { "/api/internal/webhook" };
```

---

## Response Headers

| Header | Description |
|---|---|
| `X-RateLimit-Limit` | Effective limit for this client/endpoint |
| `X-RateLimit-Remaining` | Requests remaining in the current window |
| `X-RateLimit-Reset` | Unix timestamp when the window expires |
| `Retry-After` | Seconds to wait before retrying (only on 429) |

---

## Run the Demo with Docker Compose

```bash
git clone https://github.com/Tanisht48/RateLimiter
cd RateLimiter
docker-compose up --build
```

| Service | URL |
|---|---|
| Demo API | http://localhost:5000 |
| Swagger UI | http://localhost:5000/swagger |
| Prometheus | http://localhost:9090 |
| Grafana | http://localhost:3000 (admin / admin) |

### Test with curl

```bash
# Allowed — note rate limit headers in response
curl -i -H "X-User-Id: user-1" http://localhost:5000/api/general

# Strict endpoint — blocked after 3 requests/min
for i in $(seq 1 5); do
  curl -i -X POST http://localhost:5000/api/auth/login -H "Content-Type: application/json" -d '{}'
done

# Excluded path — never limited
curl http://localhost:5000/api/unlimited

# Stats (total/blocked counts, top blocked clients, uptime)
curl http://localhost:5000/stats

# Health check
curl http://localhost:5000/health
```

**Expected 429 response:**
```
HTTP/1.1 429 Too Many Requests
Retry-After: 60
X-RateLimit-Limit: 3

Too many requests. Please slow down.
```

---

## Grafana Dashboard

After `docker-compose up`, open Grafana at **http://localhost:3000**.  
The *Redis Rate Limiter* dashboard is pre-provisioned and shows:

- Requests per second (allowed vs blocked, by endpoint)
- Blocked requests per second
- Top 10 blocked endpoints (last 5 min)
- Redis connection status (green/red)
- Request success rate %

---

## Architecture

```
                    ┌─────────────────────────────────────────┐
                    │          ASP.NET Core Pipeline           │
                    │                                          │
HTTP Request ──────►│  RateLimitMiddleware                     │
                    │    │                                     │
                    │    │  1. Identify client                 │
                    │    │     X-User-Id header │ IP address   │
                    │    │                                     │
                    │    │  2. Resolve rule                    │
                    │    │     endpoint rule │ global default  │
                    │    │                                     │
                    │    │  3. Lua script (atomic)             │
                    │    │     ─────────────────               │
                    │    │     │  Redis ZSET     │             │
                    │    │     │  sliding window │             │
                    │    │     └─────────────────┘             │
                    │    │                                     │
                    │    ├── Allowed ──► next middleware        │
                    │    └── Blocked ──► 429 Too Many Requests │
                    │                                          │
                    │  Prometheus /metrics                     │
                    └─────────────────────────────────────────┘
                                       │
                          ┌────────────┼────────────┐
                          ▼            ▼             ▼
                      Prometheus    Grafana        Redis
                      (scrape)     (dashboard)   (storage)
```

---

## Why a Lua Script? (Atomic Sliding Window)

The core check-and-count runs as a single Lua script on Redis:

```lua
-- Remove requests outside the current window
redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', ARGV[1])
-- Record this request with its timestamp as score
redis.call('ZADD', KEYS[1], ARGV[2], ARGV[3])
-- Count all requests in the window
local count = redis.call('ZCARD', KEYS[1])
-- Keep the key alive for the window duration
redis.call('EXPIRE', KEYS[1], ARGV[4])
return count
```

**Why this matters under concurrent load:**

Without atomicity, two requests arriving at the same millisecond could both read `count = 9` (at a limit of 10), both conclude "there's room", and both proceed — resulting in 11 requests being allowed instead of 10.

Redis executes Lua scripts atomically: no other command runs between `ZREMRANGEBYSCORE` and `ZCARD`. This guarantees the count is always accurate, even under thousands of concurrent requests hitting the same key.

---

## Publishing to NuGet.org

```bash
# Pack (already happens on build due to GeneratePackageOnBuild=true)
dotnet pack RateLimiter.Core -c Release

# Push (replace YOUR_API_KEY with your NuGet.org API key)
dotnet nuget push RateLimiter.Core/bin/Release/RedisRateLimiter.1.0.0.nupkg \
  --api-key YOUR_API_KEY \
  --source https://api.nuget.org/v3/index.json
```

---

## What to Build Next

| Feature | Description |
|---|---|
| **Multi-tenant support** | Namespace rate-limit keys by tenant ID — one Redis instance, isolated limits per customer |
| **Distributed cluster sync** | When running multiple API nodes behind a load balancer, Redis is already shared — add a node-count config to scale limits proportionally |
| **API key rate limiting** | Add `IdentifierType.ApiKey` that reads an `X-Api-Key` header, enabling per-key billing tiers |
| **Dynamic rule reload** | Hot-reload rules from a database or config service without restarting the process |
| **Circuit breaker** | Detect sustained Redis failures and switch to an in-memory fallback with automatic recovery |

---

## Contributing

1. Fork the repo
2. Create a feature branch: `git checkout -b feat/my-feature`
3. Run tests: `dotnet test`
4. Open a pull request

All PRs must include tests and pass `dotnet build` with zero warnings.

---

## License

MIT © Tanisht Gupta
