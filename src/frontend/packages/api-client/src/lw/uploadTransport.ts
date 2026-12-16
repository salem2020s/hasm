import { ApiError, type ClientKind } from "../index";
import { errorFromResponse } from "./errors";

/**
 * LW-V4 (P-M4-1) upload transport for the bank statement import (`POST /api/v1/company/bank-reconciliation/accounts/{id}/statements`, docs/api-contracts/bank-reconciliation.md).
 * The body is the RAW canonical CSV bytes with `Content-Type: text/csv` (never multipart, never re-encoded). The 10 MiB limit is checked BEFORE anything is sent
 * (the server still enforces it with 413). The answer keeps the HTTP status, because 201 (lines created) and 200 (all duplicates) mean different things.
 * Authentication follows the shared client rules: "web" sends the HttpOnly cookie (credentials include), "desktop" sends the in-memory bearer token from `bearer()`.
 * The anti-CSRF header `X-Hasm-Request: 1` is always sent. No authorization decision is taken here: the server decides and its refusal is surfaced as `ApiError`.
 */
export const STATEMENT_MAX_BYTES = 10 * 1024 * 1024;

export interface UploadResult<T> { status: number; body: T }

/** What the statement import screen needs (structurally identical to the screen's own interface). Rejects with `ApiError` (server status and code preserved). */
export interface UploadTransport { postCsv<T>(path: string, file: Blob): Promise<UploadResult<T>> }

export interface UploadTransportOptions {
  baseUrl: string;
  fetchImpl?: typeof fetch;
  client?: ClientKind;
  /** Desktop only: the current in-memory bearer token (null when signed out). Never persisted here. */
  bearer?: () => string | null;
  /** Called when the server answers 401 (the session ended), like the shared client. */
  onUnauthenticated?: () => void;
}

/** Only the statement-import route is accepted; any other path is refused before a request (ApiError 400 path_not_allowed). */
const STATEMENT_PATH = /^\/api\/v1\/company\/bank-reconciliation\/accounts\/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\/statements$/;

export function createUploadTransport(options: UploadTransportOptions): UploadTransport {
  const root = options.baseUrl.replace(/\/+$/, "");
  const kind: ClientKind = options.client ?? "web";
  const fetchImpl = options.fetchImpl ?? ((...args: Parameters<typeof fetch>) => fetch(...args));
  return {
    async postCsv<T>(path: string, file: Blob): Promise<UploadResult<T>> {
      if (!STATEMENT_PATH.test(path)) throw new ApiError(400, "path_not_allowed");
      if (file.size > STATEMENT_MAX_BYTES) throw new ApiError(413, "payload_too_large");
      const headers: Record<string, string> = { Accept: "application/json", "Content-Type": "text/csv", "X-Hasm-Request": "1" };
      const token = kind === "desktop" ? options.bearer?.() ?? null : null;
      if (token) headers["Authorization"] = `Bearer ${token}`;
      const response = await fetchImpl(`${root}${path}`, { method: "POST", headers, credentials: kind === "web" ? "include" : "omit", cache: "no-store", body: file });
      if (!response.ok) {
        const error = await errorFromResponse(response);
        if (response.status === 401 && error.code !== "mfa_step_up_required") options.onUnauthenticated?.();
        throw error;
      }
      return { status: response.status, body: (await response.json()) as T };
    },
  };
}
