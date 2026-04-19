import { Component, inject, OnDestroy, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule }  from '@angular/forms';
import { catchError, EMPTY, interval, startWith, Subject, switchMap, takeUntil } from 'rxjs';

import { ApiService }                         from './services/api.service';
import { Endpoint, LogEntry, RateLimitStats } from './models/rate-limit.models';

@Component({
  selector:    'app-root',
  standalone:  true,
  imports:     [CommonModule, FormsModule],
  templateUrl: './app.component.html',
  styleUrl:    './app.component.css',
})
export class AppComponent implements OnInit, OnDestroy {
  private api      = inject(ApiService);
  private destroy$ = new Subject<void>();

  // ── State ─────────────────────────────────────────────────────────────

  userId    = 'user-' + Math.random().toString(36).slice(2, 8);
  log:      LogEntry[]    = [];
  stats:    RateLimitStats | null = null;
  apiOnline: boolean | null = null;
  loading:  Record<string, boolean>                         = {};
  rateLimits: Record<string, { limit: number; remaining: number }> = {};

  copied = false;

  readonly endpoints: Endpoint[] = [
    { path: '/api/general',    method: 'GET',  label: 'General',   desc: 'Global limit applies',      limit: '10 / min', color: '#6366f1' },
    { path: '/api/auth/login', method: 'POST', label: 'Login',     desc: 'Strict per-endpoint rule',  limit: '3 / min',  color: '#ef4444' },
    { path: '/api/search',     method: 'GET',  label: 'Search',    desc: 'Relaxed per-endpoint rule', limit: '30 / min', color: '#10b981' },
    { path: '/api/unlimited',  method: 'GET',  label: 'Unlimited', desc: 'ExcludedPaths — no limit',  limit: '∞',        color: '#8b5cf6' },
  ];

  readonly howItWorks = [
    { icon: '🪟', title: 'Sliding Window', body: 'Every request is stored in a Redis sorted set with its millisecond timestamp as the score. On each new request, entries older than the window are pruned atomically, and the remaining count determines allow or block.' },
    { icon: '⚛️', title: 'Atomic Lua Script', body: 'The four Redis ops — prune, add, count, expire — execute as a single Lua script. Without atomicity, two concurrent requests both reading count=9 at a limit of 10 could both pass. Lua prevents this race condition.' },
    { icon: '🔓', title: 'Fail-Open', body: 'If Redis becomes unavailable, the middleware fails open — all requests pass through. Availability is prioritised over rate limiting during outages. Connectivity is restored automatically.' },
    { icon: '🎯', title: 'Per-Endpoint Rules', body: 'Configure different limits per path: strict 3/min for login, relaxed 30/min for search, exclude internal endpoints entirely. All resolved at request time from RateLimitOptions.' },
    { icon: '📊', title: 'Optional Metrics', body: 'Set EnableMetrics = true to expose /metrics for Prometheus. Works without any monitoring infrastructure — just leave it false. Docker Compose stack with Grafana is included but entirely optional.' },
    { icon: '📦', title: '3-Line Setup', body: 'AddRedisRateLimiter() wires the Redis connection, service, and middleware in one call. UseRedisRateLimiter() adds it to the pipeline. No other changes required in your application.' },
  ];

  readonly installCmd = 'dotnet add package RedisRateLimiter';

  readonly codeSnippet = `// 1. Install
dotnet add package RedisRateLimiter

// 2. Register in Program.cs
builder.Services.AddRedisRateLimiter(options => {
    options.MaxRequests     = 100;
    options.WindowSeconds   = 60;
    options.RedisConnection = "localhost:6379";

    options.Rules = new List<RateLimitRule> {
        new() { Endpoint = "/api/login",  MaxRequests = 3,   WindowSeconds = 60 },
        new() { Endpoint = "/api/search", MaxRequests = 100, WindowSeconds = 60 },
    };
    options.EnableMetrics = true;   // optional: exposes /metrics
});

// 3. Add middleware
app.UseRedisRateLimiter();`;

  // ── Lifecycle ──────────────────────────────────────────────────────────

  ngOnInit(): void {
    interval(3000).pipe(
      startWith(0),
      switchMap(() =>
        this.api.getStats().pipe(
          catchError(() => { this.apiOnline = false; return EMPTY; }),
        )
      ),
      takeUntil(this.destroy$),
    ).subscribe(s => { this.stats = s; this.apiOnline = true; });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  // ── Actions ────────────────────────────────────────────────────────────

  fire(ep: Endpoint): void {
    if (this.loading[ep.path]) return;
    this.loading[ep.path] = true;

    this.api.fireRequest(ep.path, ep.method, this.userId)
      .pipe(takeUntil(this.destroy$))
      .subscribe({
        next: result => {
          const entry: LogEntry = {
            id:         Date.now(),
            epLabel:    ep.label,
            path:       ep.path,
            status:     result.status,
            ok:         result.ok,
            offline:    result.status === 0,
            limit:      result.limit,
            remaining:  result.remaining,
            retryAfter: result.retryAfter,
            ms:         result.ms,
            time:       new Date().toLocaleTimeString(),
          };
          this.log = [entry, ...this.log].slice(0, 30);

          if (result.limit != null && result.remaining != null)
            this.rateLimits[ep.path] = { limit: result.limit, remaining: result.remaining };

          this.loading[ep.path] = false;
        },
        error: () => { this.loading[ep.path] = false; },
      });
  }

  clearLog(): void {
    this.log = [];
    this.rateLimits = {};
  }

  randomizeId(): void {
    this.userId = 'user-' + Math.random().toString(36).slice(2, 8);
  }

  copyInstall(): void {
    navigator.clipboard?.writeText(this.installCmd).then(() => {
      this.copied = true;
      setTimeout(() => (this.copied = false), 2000);
    });
  }

  // ── Helpers ────────────────────────────────────────────────────────────

  meterPct(path: string): number {
    const rl = this.rateLimits[path];
    return rl ? Math.max(0, (rl.remaining / rl.limit) * 100) : 100;
  }

  meterColor(path: string, epColor: string): string {
    const pct = this.meterPct(path);
    if (pct === 100)   return epColor;
    if (pct <= 0)      return '#ef4444';
    if (pct < 40)      return '#f59e0b';
    return epColor;
  }

  topClients(stats: RateLimitStats): [string, number][] {
    return Object.entries(stats.topBlockedClients ?? {});
  }

  allowedCount(stats: RateLimitStats): number {
    return stats.totalRequests - stats.blockedRequests;
  }
}
