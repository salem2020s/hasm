import { ApiError } from "../index";

/**
 * C4 WP-C4-1 (docs/evidence/design/CLEARANCE-C4-*.md sections 6 and 7; docs/api-contracts/allocation-read.md): typed READ adapters for the document allocations list and one allocation detail.
 * GET only, no write method exists in this file and the `allocation-suggestion` route is deliberately NOT wrapped (unverified caller input, DS-17 OQ-3). Amounts and `remaining` stay exact
 * decimal STRINGS (never parsed). The adapter decides no permission and hides no refusal: a server answer is mapped to a panel state, an unexpected body is a `shape` error (never
 * an empty list). The transport is injected (`get`): its production source on the shared client is a separate held request, and consumers import this file by path (the export line in
 * `lw/index.ts` is held too).
 */
export type AllocationKind = "request" | "approval" | "unallocation_request" | "unallocation_approval";
export type AllocationState = "requested" | "active" | "partially_unallocated" | "unallocated";

export interface AllocationRecord {
  readonly id: string;
  readonly kind: string;
  readonly direction: string;
  readonly sourceKind: string;
  readonly voucherId: string | null;
  readonly sourceDocumentId: string | null;
  readonly targetDocumentId: string;
  readonly partyId: string;
  readonly currency: string;
  readonly amount: string;
  readonly refId: string | null;
  readonly allocationId: string | null;
  readonly reason: string | null;
  readonly actorId: string | null;
  readonly createdAtUtc: string;
  readonly remaining: string | null;
}
export interface DocumentAllocations { readonly documentId: string; readonly partialScope: boolean; readonly allocations: readonly AllocationRecord[] }
export interface AllocationDetail { readonly record: AllocationRecord; /** Null for un-allocation rows (contract). */ readonly state: string | null }

/** `GET` of a path (already built, no query) returning the parsed JSON body, or rejecting with an `ApiError` carrying the server's status and code unchanged. */
export type AllocationGet = (path: string, signal?: AbortSignal) => Promise<unknown>;

export const ALLOCATION_ROUTE_BASE = "/api/v1/company/receivables";
const GUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;

/** Panel states a failed read maps to (DS-17 section 4). Success states (loading, empty, rows) are the caller's. */
export type AllocationReadState =
  | { readonly kind: "session" }
  | { readonly kind: "denied" }
  | { readonly kind: "not_available" }
  | { readonly kind: "voucher_party_missing" }
  | { readonly kind: "validation"; readonly fields: readonly { field: string; code: string }[] }
  | { readonly kind: "gated"; readonly code: string }
  | { readonly kind: "error"; readonly code: string; readonly status: number };

/** The body was not the documented shape: shown as an error, never as an empty list. */
export class AllocationShapeError extends Error {
  constructor(what: string) { super(`allocation_response_shape: ${what}`); this.name = "AllocationShapeError"; }
}
/** A caller bug (not a GUID): refused before any request. */
export class AllocationBuildError extends Error {
  constructor(what: string) { super(`allocation_request_invalid: ${what}`); this.name = "AllocationBuildError"; }
}

const isObj = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);
const strOrNull = (v: unknown, what: string): string | null => { if (v === null || v === undefined) return null; if (typeof v === "string") return v; throw new AllocationShapeError(what); };
const str = (v: unknown, what: string): string => { if (typeof v === "string") return v; throw new AllocationShapeError(what); };

/** One record. Amount fields must be STRINGS: a JSON number would already have lost its digits, so it is refused, not converted. */
export function parseAllocationRecord(v: unknown): AllocationRecord {
  if (!isObj(v)) throw new AllocationShapeError("record");
  return {
    id: str(v.id, "id"), kind: str(v.kind, "kind"), direction: str(v.direction, "direction"), sourceKind: str(v.sourceKind, "sourceKind"),
    voucherId: strOrNull(v.voucherId, "voucherId"), sourceDocumentId: strOrNull(v.sourceDocumentId, "sourceDocumentId"), targetDocumentId: str(v.targetDocumentId, "targetDocumentId"),
    partyId: str(v.partyId, "partyId"), currency: str(v.currency, "currency"), amount: str(v.amount, "amount"), refId: strOrNull(v.refId, "refId"), allocationId: strOrNull(v.allocationId, "allocationId"),
    reason: strOrNull(v.reason, "reason"), actorId: strOrNull(v.actorId, "actorId"), createdAtUtc: str(v.createdAtUtc, "createdAtUtc"), remaining: strOrNull(v.remaining, "remaining"),
  };
}

export interface AllocationReadAdapter {
  /** The active allocations of one document as source or target, in SERVER order (no client sort, no total). */
  documentAllocations(documentId: string, signal?: AbortSignal): Promise<DocumentAllocations>;
  /** One record with its state (null for un-allocation rows). Issued once per opened row. */
  allocationDetail(id: string, signal?: AbortSignal): Promise<AllocationDetail>;
}

export function createAllocationReadAdapter(get: AllocationGet): AllocationReadAdapter {
  return {
    async documentAllocations(documentId, signal) {
      if (!GUID.test(documentId)) throw new AllocationBuildError("documentId");
      const body = await get(`${ALLOCATION_ROUTE_BASE}/documents/${documentId}/allocations`, signal);
      if (!isObj(body) || typeof body.partialScope !== "boolean" || !Array.isArray(body.allocations)) throw new AllocationShapeError("document allocations");
      return { documentId: str(body.documentId, "documentId"), partialScope: body.partialScope, allocations: body.allocations.map(parseAllocationRecord) };
    },
    async allocationDetail(id, signal) {
      if (!GUID.test(id)) throw new AllocationBuildError("id");
      const body = await get(`${ALLOCATION_ROUTE_BASE}/allocations/${id}`, signal);
      if (!isObj(body)) throw new AllocationShapeError("detail");
      return { record: parseAllocationRecord(body.record), state: strOrNull(body.state, "state") };
    },
  };
}

/** Maps a failed read to the panel state. Anything not listed is `error` with the server's own code (`request_failed` when none), never a success. A non-ApiError (shape, network) is `error` with status 0. */
export function mapAllocationReadError(e: unknown): AllocationReadState {
  if (e instanceof ApiError) {
    if (e.status === 401) return { kind: "session" };
    if (e.status === 403) return { kind: "denied" };
    if (e.status === 404) return { kind: "not_available" };
    if (e.status === 409 && e.code === "allocation_voucher_party_missing") return { kind: "voucher_party_missing" };
    if (e.status === 400 && e.code === "validation_failed") return { kind: "validation", fields: e.details?.fields ?? [] };
    if (e.status === 501) return { kind: "gated", code: e.code };
    return { kind: "error", code: e.code, status: e.status };
  }
  return { kind: "error", code: e instanceof AllocationShapeError ? "response_shape" : "request_failed", status: 0 };
}
