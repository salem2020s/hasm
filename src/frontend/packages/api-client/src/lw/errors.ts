import { ApiError, type ApiErrorDetails } from "../index";

/**
 * LW-V4 (P-M4-1) error mapping. Turns a failed HTTP answer into an `ApiError` that keeps the server's own short code and the HTTP status unchanged.
 * Nothing is translated, guessed or upgraded here: a 501 stays a 501 with its code, a 403 stays a 403. A body that is not JSON or carries no `error`
 * becomes `request_failed` (the same fallback as the shared client). Only the documented error fields are kept (`fields`, `currentRevision`, `Retry-After`).
 */
export interface ServerErrorBody { error?: unknown; fields?: unknown; currentRevision?: unknown }

const isField = (f: unknown): f is { field: string; code: string } =>
  typeof f === "object" && f !== null && typeof (f as { field?: unknown }).field === "string" && typeof (f as { code?: unknown }).code === "string";

/** Maps a parsed error body (or undefined when the body was not JSON) and the status to an `ApiError`. */
export function toApiError(status: number, body: unknown, retryAfter?: string | null): ApiError {
  const b: ServerErrorBody = typeof body === "object" && body !== null ? (body as ServerErrorBody) : {};
  const code = typeof b.error === "string" && b.error !== "" ? b.error : "request_failed";
  const details: ApiErrorDetails = {};
  if (Array.isArray(b.fields)) { const fields = b.fields.filter(isField).map((f) => ({ field: f.field, code: f.code })); if (fields.length > 0) details.fields = fields; }
  if (typeof b.currentRevision === "number") details.currentRevision = b.currentRevision;
  const retry = Number(retryAfter);
  if (retryAfter !== undefined && retryAfter !== null && retryAfter !== "" && Number.isFinite(retry) && retry > 0) details.retryAfterSeconds = retry;
  return new ApiError(status, code, details);
}

/** Reads the body of a failed `Response` (JSON if possible) and maps it. Never throws anything else than the returned error's construction. */
export async function errorFromResponse(response: Response): Promise<ApiError> {
  let body: unknown;
  try { body = await response.json(); } catch { body = undefined; }
  return toApiError(response.status, body, response.headers?.get?.("Retry-After") ?? null);
}

/** True for an error the screens show as a gated (not yet available) state: HTTP 501 with any server code. */
export const isGated = (e: unknown): e is ApiError => e instanceof ApiError && e.status === 501;
/** True for a refusal by permission (HTTP 403, including the default administrator on a no-preset route: an expected answer, never success). */
export const isForbidden = (e: unknown): e is ApiError => e instanceof ApiError && e.status === 403;
