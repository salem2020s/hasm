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

/** C2 R-4: the ORIGINAL import named by `409 statement_file_already_imported` (both null when the server named none or the values are malformed: fail-closed, never guessed). */
export interface ImportConflictRef { readonly kind: "statement_file_already_imported"; readonly importId: string | null; readonly importedAtUtc: string | null }
/** C2 R-1: the open session named by `409 session_already_open` (null when absent or malformed). */
export interface SessionConflictRef { readonly kind: "session_already_open"; readonly existingSessionId: string | null }
export type ConflictRef = ImportConflictRef | SessionConflictRef;

const GUID_RE = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;
const ISO_UTC_RE = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})$/;

/** Pure: extracts the conflict reference from a 409 body; null for any other status or code. Never throws, never converts the time (the screen formats it). */
export function parseConflictRef(status: number, body: unknown): ConflictRef | null {
  if (status !== 409 || typeof body !== "object" || body === null || Array.isArray(body)) return null;
  const b = body as Record<string, unknown>;
  if (b.error === "statement_file_already_imported") {
    const ok = typeof b.importId === "string" && GUID_RE.test(b.importId) && typeof b.importedAtUtc === "string" && ISO_UTC_RE.test(b.importedAtUtc) && !Number.isNaN(Date.parse(b.importedAtUtc));
    return ok ? { kind: "statement_file_already_imported", importId: b.importId as string, importedAtUtc: b.importedAtUtc as string } : { kind: "statement_file_already_imported", importId: null, importedAtUtc: null };
  }
  if (b.error === "session_already_open") {
    return { kind: "session_already_open", existingSessionId: typeof b.existingSessionId === "string" && GUID_RE.test(b.existingSessionId) ? b.existingSessionId : null };
  }
  return null;
}

/** The body of the response was already consumed (for example by `errorFromResponse`), so the conflict reference can no longer be read. A programming-order error, never a silent null. */
export class ConflictBodyConsumedError extends Error {
  constructor() {
    super("conflict_body_consumed");
    this.name = "ConflictBodyConsumedError";
  }
}

/**
 * Reads the conflict reference from a failed `Response` WITHOUT consuming it (works on a clone); null if it is not one of the two conflicts or the body is not JSON.
 * ORDER: call it BEFORE `errorFromResponse` (which consumes the body). When the body was already consumed it THROWS `ConflictBodyConsumedError` (it never returns a null
 * that could be mistaken for "no reference"), so a caller in the wrong order is detected at once.
 */
export async function conflictRefFromResponse(response: Response): Promise<ConflictRef | null> {
  if (response.bodyUsed) throw new ConflictBodyConsumedError();
  try { return parseConflictRef(response.status, await response.clone().json()); } catch { return null; }
}
