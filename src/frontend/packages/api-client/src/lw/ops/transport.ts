import { ApiError } from "../../index";
import { isGated } from "../errors";

/**
 * Q-L11 typed operate adapters: the shared transport contract and the client-side request guards.
 *
 * The adapters never send anything themselves. They build a request description (method, path, body, optional `If-Match` revision, optional abort signal) and hand it to an
 * injected `OpsTransport`, which in production is the AUTHENTICATED shared client (cookie or bearer, 401/step-up handling, `ApiError` mapping; Cloud wires it, see
 * docs/evidence/queue/CLOUD-REQUESTS.md). A refusal from the server is an `ApiError` with the server's own status and code, passed through unchanged (see `../errors.ts`).
 * Nothing here decides authorization or computes a business value. A client-side guard (`OpsBuildError`) only repeats a refusal that the backend source states, so a request the
 * server would answer 400 for a plain shape reason never leaves the browser; it is a programming signal, not a server answer.
 */
export interface OpsRequest {
  method: "GET" | "POST" | "PUT";
  /** Absolute API path, never a full URL. */
  path: string;
  /** JSON body (serialised by the transport); omitted for body-less routes (the server refuses a body there). */
  body?: unknown;
  /** `If-Match: "<n>"` revision (a non-negative integer). */
  ifMatch?: number;
  signal?: AbortSignal;
}

export interface OpsTransport {
  /** Resolves with the parsed JSON body; rejects with `ApiError` (server status and code preserved) or with the abort reason. */
  request<T>(req: OpsRequest): Promise<T>;
}

export interface CallOptions { signal?: AbortSignal }

export type OpsBuildReason = "invalid_guid" | "invalid_revision" | "invalid_field";

/** A request the backend source would refuse by shape; thrown BEFORE the transport is called. */
export class OpsBuildError extends Error {
  readonly reason: OpsBuildReason;
  readonly field: string;
  constructor(reason: OpsBuildReason, field: string) {
    super(`${reason}: ${field}`);
    this.name = "OpsBuildError";
    this.reason = reason;
    this.field = field;
  }
}

/** Canonical 36-character `D` format guid (what the server's `{id:guid}` routes accept and the strict bodies require). */
const GUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;
export function guid(value: string, field: string): string {
  if (typeof value !== "string" || !GUID.test(value) || /^0{8}-0{4}-0{4}-0{4}-0{12}$/.test(value)) throw new OpsBuildError("invalid_guid", field);
  return value;
}

export function revision(value: number, field = "If-Match"): number {
  if (!Number.isSafeInteger(value) || value < 0) throw new OpsBuildError("invalid_revision", field);
  return value;
}

/** An already aborted signal never reaches the transport (nothing is sent); the abort reason is thrown as the platform defines it. */
export function send<T>(transport: OpsTransport, req: OpsRequest): Promise<T> {
  if (req.signal?.aborted) return Promise.reject(req.signal.reason ?? new DOMException("Aborted", "AbortError"));
  return transport.request<T>(req);
}

export const isAbort = (e: unknown): boolean => typeof e === "object" && e !== null && (e as { name?: unknown }).name === "AbortError";

/**
 * The gate code of a 501 answer when it is one of the codes the backend source names for the Q-L11 families, else null for a 501 with an unknown code
 * (still `isGated` from `../errors`). A gated answer is an expected state, never success.
 */
export const OPS_GATE_CODES = [
  "reconciliation_not_enabled",
  "statement_source_store_not_configured",
  "print_not_enabled",
  "recurring_not_enabled",
  "recurring_retry_not_available",
] as const;
export type OpsGateCode = (typeof OPS_GATE_CODES)[number];

export function opsGate(e: unknown): OpsGateCode | null {
  if (!isGated(e)) return null;
  return (OPS_GATE_CODES as readonly string[]).includes((e as ApiError).code) ? ((e as ApiError).code as OpsGateCode) : null;
}
