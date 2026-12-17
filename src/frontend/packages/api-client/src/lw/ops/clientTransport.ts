import { ApiError } from "../../index";
import type { OpsRequest, OpsTransport } from "./transport";

/**
 * Q-L11 production `OpsTransport` (Q-L14 wiring): every call goes through the AUTHENTICATED shared client (`createApiClient(...).ops`), which adds the cookie or
 * bearer, the 401/step-up/enrolment handling, the `If-Match` header and the `ApiError` mapping (that source, `createApiClient(...).ops`, is HELD on branch
 * local/q-l14-held-ui-mod: api-client index.ts is reserved by UI-MOD-BATCH-1). There is no second fetch path and no way to pass headers.
 * In addition the path must start with one of the three operate route families the adapters build (bank reconciliation, print templates, recurring); anything
 * else is refused with `ApiError 400 path_not_allowed` (the code the shared client uses) BEFORE the client is called. Nothing here decides a permission: a 403,
 * 409 or 501 from the server reaches the caller unchanged.
 */
export interface OpsSource {
  ops<T>(req: OpsRequest): Promise<T>;
}

export const OPS_ROUTE_PREFIXES = [
  "/api/v1/company/bank-reconciliation",
  "/api/v1/company/print/templates",
  "/api/v1/company/recurring",
] as const;

/**
 * The shape rules every guarded transport applies to the PATH part (no query): no whitespace, backslash or `#`; no encoded separator; no dot-segment in any case or mix of
 * "." and "%2e". Shared (Q-L36) so the access transport reuses ONE implementation instead of a copy. A query string must be removed by the caller first.
 */
export const isSafePathShape = (bare: string): boolean => {
  if (/[\s\\#]/.test(bare)) return false;
  // Encoded separators are never legitimate in these routes; a segment that DECODES to "." or ".." (any mix of "." and "%2e", e.g. ".%2e" or "%2e.")
  // is a dot-segment for the URL parser, so it is refused as well (Q-L14 review Medium).
  if (/%2f|%5c/i.test(bare)) return false;
  return !bare.split("/").some((seg) => { const dec = seg.replace(/%2e/gi, "."); return dec === "." || dec === ".."; });
};

const allowed = (path: string): boolean => {
  if (/[\s\\#]/.test(path)) return false;
  const bare = path.split("?")[0]!;
  if (!isSafePathShape(bare)) return false;
  return OPS_ROUTE_PREFIXES.some((p) => bare === p || bare.startsWith(`${p}/`));
};

export function createOpsTransport(source: OpsSource): OpsTransport {
  return {
    request<T>(req: OpsRequest): Promise<T> {
      if (!allowed(req.path) || !["GET", "POST", "PUT"].includes(req.method)) return Promise.reject(new ApiError(400, "path_not_allowed"));
      return source.ops<T>(req);
    },
  };
}
