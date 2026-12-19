import { ApiError } from "../index";
import { isSafePathShape } from "../lw/ops/clientTransport";

/**
 * C9a WP-C9a-1 (docs/evidence/design/CLEARANCE-C9a-*.md section 7): the injected transport of the access administration adapters. Like `lw/ops/transport.ts` the adapters send
 * nothing themselves; they hand a request DESCRIPTION to an `AccessTransport`, which in production is a small source on the authenticated shared client (HELD: `index.ts`, so
 * `X-Hasm-Request`, bearer, credentials, step-up retry and `ApiError` mapping stay in ONE place). No `fetch`, no header construction here.
 */
export type AccessQuery = Record<string, string | number | undefined>;

export interface AccessRequest {
  method: "GET" | "POST" | "PUT" | "DELETE";
  /** Absolute path under `/api/v1/access/`, NO query string (the query travels in `query`). */
  path: string;
  query?: AccessQuery;
  /** JSON body; never present for GET and DELETE. */
  body?: unknown;
  signal?: AbortSignal;
}

export interface AccessTransport {
  /** Resolves with the parsed JSON body; rejects with `ApiError` (server status and code unchanged) or the abort reason. */
  request<T>(req: AccessRequest): Promise<T>;
}

export const ACCESS_PATH_PREFIX = "/api/v1/access/";

/** The request the transport may receive: right prefix, shape rules shared with the ops transport, and no query or fragment smuggled into the path (`?` is refused here, `#` and the rest by the shared rule). */
export function isAllowedAccessPath(path: string): boolean {
  if (typeof path !== "string" || !path.startsWith(ACCESS_PATH_PREFIX) || path.length === ACCESS_PATH_PREFIX.length) return false;
  if (path.includes("?")) return false;
  return isSafePathShape(path);
}

/** Builds `?a=1&b=2` with `encodeURIComponent` for the production transport; undefined values are omitted; keys are sorted for a stable URL. Empty query gives "". */
export function encodeAccessQuery(query: AccessQuery | undefined): string {
  if (!query) return "";
  const parts = Object.keys(query).sort().filter((k) => query[k] !== undefined).map((k) => `${encodeURIComponent(k)}=${encodeURIComponent(String(query[k]))}`);
  return parts.length === 0 ? "" : `?${parts.join("&")}`;
}

/** The guarded entry used by the adapters: an aborted signal sends nothing; a path or method outside the contract is `ApiError 400 path_not_allowed` before the transport is called. */
export function sendAccess<T>(transport: AccessTransport, req: AccessRequest): Promise<T> {
  if (req.signal?.aborted) return Promise.reject(req.signal.reason ?? new DOMException("Aborted", "AbortError"));
  if (!isAllowedAccessPath(req.path) || !["GET", "POST", "PUT", "DELETE"].includes(req.method)) return Promise.reject(new ApiError(400, "path_not_allowed"));
  if ((req.method === "GET" || req.method === "DELETE") && req.body !== undefined) return Promise.reject(new ApiError(400, "path_not_allowed"));
  return transport.request<T>(req);
}
