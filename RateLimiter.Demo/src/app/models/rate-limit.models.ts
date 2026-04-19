export interface Endpoint {
  path:   string;
  method: string;
  label:  string;
  desc:   string;
  limit:  string;
  color:  string;
}

export interface RateLimitResponse {
  status:     number;
  ok:         boolean;
  limit:      number | null;
  remaining:  number | null;
  retryAfter: string | null;
  ms:         number;
}

export interface LogEntry {
  id:          number;
  epLabel:     string;
  path:        string;
  status?:     number;
  ok?:         boolean;
  offline?:    boolean;
  limit?:      number | null;
  remaining?:  number | null;
  retryAfter?: string | null;
  ms?:         number;
  time:        string;
}

export interface RateLimitStats {
  totalRequests:     number;
  blockedRequests:   number;
  redisConnected:    boolean;
  topBlockedClients: Record<string, number>;
  uptime:            string;
}
