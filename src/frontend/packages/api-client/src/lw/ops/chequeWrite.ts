import type { ChequeDetail, ChequeDirection, ChequeRecord, ChequeTransition } from "../../chequesReceivables";
import { ApiError } from "../../index";
import { OpsBuildError, guid, revision, send, type CallOptions, type OpsTransport } from "./transport";

/**
 * C5 WP-C5-1 (docs/evidence/design/CLEARANCE-C5-*.md section 1 rows 6-9 and section 6; delta review L-11): typed adapter of the two cheque write routes, registered as C5-W1.
 * `POST /api/v1/company/cheques` (register) and `POST /api/v1/company/cheques/{id}/transitions` (If-Match = the cheque revision as displayed). UNWIRED: the route prefix is not in the
 * ops allow-list and no `ops` source exists (held request R-C5-3). The route is gated by the backend (`501 cheque_writes_not_enabled`): the answer reaches the caller as the `ApiError`.
 * Guards repeat ONLY the backend shape rules and throw `OpsBuildError` BEFORE the transport is called (never a server answer): canonical GUIDs, direction names, the amount shape
 * (digits and one point, at most 18 integer and 6 fraction digits (so at most 25 characters, inside the server limit of 40), non-zero), `yyyy-MM-dd`, the key pattern, a note without ANY control character (so no line
 * break, C5-G6) of at most 500 characters, `If-Match` a non-negative integer, `toState` one of the six reachable names (never `endorsed`). Money is a STRING and is sent unchanged;
 * there is no arithmetic and no transition table here (the allowed targets come from the server). Success bodies are returned as served.
 */
export const CHEQUE_BASE = "/api/v1/company/cheques";

export interface RegisterChequeInput {
  direction: ChequeDirection;
  branchId: string;
  bankName: string;
  chequeNumber: string;
  /** Optional party; omitted from the body when absent. */
  partyId?: string;
  currencyCode: string;
  /** Exact decimal string, sent unchanged. */
  amount: string;
  issueDate: string;
  dueDate: string;
  idempotencyKey: string;
}
/** The six state names a transition may name (`endorsed` is refused by the server from every state and never offered). */
export const TRANSITION_TARGETS = ["portfolio", "deposited", "under_collection", "collected", "returned", "cancelled"] as const;
export type TransitionTarget = (typeof TRANSITION_TARGETS)[number];
export interface TransitionChequeInput { toState: TransitionTarget; note?: string; idempotencyKey: string }
export interface TransitionAnswer { cheque: ChequeRecord; transition: ChequeTransition; replayed: boolean }

/** The server's own gate code (`ChequeWriteEndpoints.cs`); the generic `isGated` classifies the 501 by status. */
export const CHEQUE_GATE_CODES = ["cheque_writes_not_enabled"] as const;
export const isChequeGated = (e: unknown): boolean => e instanceof ApiError && e.status === 501 && (CHEQUE_GATE_CODES as readonly string[]).includes(e.code);

/** Refusal codes named by the backend source (clearance section 4.5), for documentation and exhaustive tests; unknown codes are the caller's fallback. */
export const CHEQUE_WRITE_REFUSAL_CODES = [
  "forbidden", "branch_not_found", "cheque_writes_not_enabled", "validation_failed", "idempotency_key_reused", "branch_inactive", "party_not_found", "currency_not_enabled", "duplicate_cheque",
  "reference_not_found", "invariant_violation", "cheque_not_found", "invalid_if_match", "precondition_required", "revision_conflict", "endorsement_not_supported", "illegal_transition", "concurrent_change",
] as const;

export const REGISTER_BODY_MAX_BYTES = 16384;
const KEY = /^[A-Za-z0-9._:-]{8,64}$/;
const CONTROL = /[\u0000-\u001f\u007f-\u009f]/;
const AMOUNT = /^\d{1,18}(\.\d{1,6})?$/;
const bad = (field: string): never => { throw new OpsBuildError("invalid_field", field); };

function isoDate(v: string, field: string): string {
  if (typeof v !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(v)) return bad(field);
  // A real calendar date: the parser must give the same text back (no numeric conversion of the parts).
  const d = new Date(`${v}T00:00:00Z`);
  return Number.isNaN(d.getTime()) || d.toISOString().slice(0, 10) !== v ? bad(field) : v;
}
function text(v: string, field: string, max: number): string {
  if (typeof v !== "string") return bad(field);
  const t = v.trim();
  if (t === "" || t.length > max || CONTROL.test(t)) return bad(field);
  return t;
}
function amount(v: string): string {
  if (typeof v !== "string" || !AMOUNT.test(v) || !/[1-9]/.test(v)) return bad("amount");
  return v;
}
function key(v: string): string { return typeof v === "string" && KEY.test(v) ? v : bad("idempotencyKey"); }
function size(body: unknown): void { if (new TextEncoder().encode(JSON.stringify(body)).length > REGISTER_BODY_MAX_BYTES) bad("body"); }

export interface ChequeWriteAdapter {
  /** `201` (new) or `200` (idempotent replay): the flat cheque record, not wrapped; the two cannot be told apart through this transport. */
  register(input: RegisterChequeInput, o?: CallOptions): Promise<ChequeRecord>;
  /** `If-Match` = `expectedRevision` (the `cheque.revision` of the detail the user saw). */
  transition(chequeId: string, expectedRevision: number, input: TransitionChequeInput, o?: CallOptions): Promise<TransitionAnswer>;
}
export type { ChequeDetail };

export function createChequeWriteAdapter(transport: OpsTransport): ChequeWriteAdapter {
  return {
    register: async (i, o) => {
      if (i.direction !== "incoming" && i.direction !== "outgoing") bad("direction");
      const body: Record<string, string> = {
        direction: i.direction, branchId: guid(i.branchId, "branchId"), bankName: text(i.bankName, "bankName", 200), chequeNumber: text(i.chequeNumber, "chequeNumber", 64),
        ...(i.partyId !== undefined ? { partyId: guid(i.partyId, "partyId") } : {}),
        currencyCode: /^[A-Za-z]{3}$/.test(i.currencyCode ?? "") ? i.currencyCode : bad("currencyCode"), amount: amount(i.amount),
        issueDate: isoDate(i.issueDate, "issueDate"), dueDate: isoDate(i.dueDate, "dueDate"), idempotencyKey: key(i.idempotencyKey),
      };
      if (body.dueDate! < body.issueDate!) bad("dueDate");
      size(body);
      return send<ChequeRecord>(transport, { method: "POST", path: CHEQUE_BASE, body, signal: o?.signal });
    },
    transition: async (id, rev, i, o) => {
      const path = `${CHEQUE_BASE}/${guid(id, "id")}/transitions`;
      const ifMatch = revision(rev);
      if (!(TRANSITION_TARGETS as readonly string[]).includes(i.toState)) bad("toState");
      const note = i.note === undefined ? undefined : typeof i.note === "string" ? i.note.trim() : bad("note");
      if (note !== undefined && (note.length > 500 || CONTROL.test(note))) bad("note");
      const body: Record<string, string> = { toState: i.toState, ...(note !== undefined && note !== "" ? { note } : {}), idempotencyKey: key(i.idempotencyKey) };
      size(body);
      return send<TransitionAnswer>(transport, { method: "POST", path, body, ifMatch, signal: o?.signal });
    },
  };
}
