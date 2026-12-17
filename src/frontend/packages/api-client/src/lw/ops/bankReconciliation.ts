import { OpsBuildError, guid, revision, send, type CallOptions, type OpsTransport } from "./transport";

/**
 * Q-L11 bank reconciliation operate adapter (docs/api-contracts/bank-reconciliation.md; Hasm.Api/Company/BankReconciliationEndpoints.cs).
 * The statement import is NOT re-implemented: it already exists as `createApiClient(...).bankStatementImport`-style upload in index.ts (line ~1155) and `../uploadTransport.ts`.
 * The read routes (session, unmatched lines, suggestions, difference, flags) are in `../routes.ts` (R16) and are not repeated. Gates: 501 `reconciliation_not_enabled` on every route
 * (ReconGate.Begin, BankReconciliationApiSetup.cs:77); permission refusals are 403 `forbidden` (ReconGate.Require).
 */
const BASE = "/api/v1/company/bank-reconciliation";

export type ReconciliationSessionState = "open" | "reviewed" | "closed";
/** ReconciliationApiBodies.Session (ReconciliationApiModel.cs:36-40). */
export interface ReconciliationSession {
  id: string; bankAccountId: string; state: ReconciliationSessionState; isOpen: boolean;
  openedBy: string; openedAtUtc: string; reviewedBy: string | null; closedBy: string | null; closedAtUtc: string | null; revision: number;
}
/** ReconciliationApiBodies.Match (ReconciliationApiModel.cs:42-46). */
export interface BankMatch {
  id: string; sessionId: string; statementLineId: string; journalLineId: string; matchedAmount: number;
  matchedBy: string; matchedAtUtc: string; voidedBy: string | null; voidedAtUtc: string | null; isVoided: boolean;
}
/** ReconciliationApiBodies.Flag (ReconciliationApiModel.cs:48-52). */
export interface ReconciliationFlag {
  id: string; matchId: string; sessionId: string; journalLineId: string; isOpen: boolean; recordedBy: string; recordedAtUtc: string;
  reviewedBy: string | null; reviewedAtUtc: string | null; reviewNote: string | null;
}
/** ReconciliationApiBodies.Review (ReconciliationApiModel.cs:73): `newFlags` and `openFlags` are counts or lists as the engine returns them; kept opaque. */
export interface ReconciliationReviewResult { session: ReconciliationSession; newFlags: unknown; openFlags: unknown }

export interface MatchInput { statementLineId: string; journalLineId: string; amount: number }

/** Manager and state-machine refusals named in source (ReconciliationSessionManager.cs, ReconciliationSessionRules.cs:36-38, BankReconciliationService.cs:73). Others pass through as `ApiError.code`. */
export const RECONCILIATION_REFUSAL_CODES = [
  "session_not_found", "match_not_found", "session_reviewed", "session_closed", "reviewer_not_independent", "match_invalid", "session_invalid", "session_already_open", "session_not_open",
  "revision_conflict", "precondition_required", "forbidden",
] as const;

export interface BankReconciliationAdapter {
  /** POST /accounts/{id}/sessions (no body) -> 201 session; Match permission. */
  openSession(bankAccountId: string, options?: CallOptions): Promise<ReconciliationSession>;
  /** POST /sessions/{id}/matches -> 201 match; Match permission. Amount: > 0, at most 4 decimals, below 1e16 (ReconciliationSessionManager.cs:153). */
  match(sessionId: string, input: MatchInput, options?: CallOptions): Promise<BankMatch>;
  /** POST /matches/{id}/void (no body) -> 200 match; Match permission. */
  voidMatch(matchId: string, options?: CallOptions): Promise<BankMatch>;
  /** POST /sessions/{id}/review with `If-Match` = session revision (428 when absent, 412 `revision_conflict` when stale); Review permission; reviewer must differ from opener (409). */
  review(sessionId: string, sessionRevision: number, options?: CallOptions): Promise<ReconciliationReviewResult>;
  /** POST /flags/{id}/acknowledge `{note}` (trimmed length 1..500) -> 200 flag; AcknowledgeFlag permission. */
  acknowledgeFlag(flagId: string, note: string, options?: CallOptions): Promise<ReconciliationFlag>;
}

/** Decimal places of a JS number as the JSON text would carry them (exponent forms are refused: they cannot be a 4-decimal amount below 1e16). */
function decimals(n: number): number | null {
  const s = String(n);
  if (/e/i.test(s)) return null;
  const i = s.indexOf(".");
  return i === -1 ? 0 : s.length - i - 1;
}

export function createBankReconciliationAdapter(transport: OpsTransport): BankReconciliationAdapter {
  return {
    openSession: async (bankAccountId, o) => send(transport, { method: "POST", path: `${BASE}/accounts/${guid(bankAccountId, "bankAccountId")}/sessions`, signal: o?.signal }),
    async match(sessionId, input, o) {
      const path = `${BASE}/sessions/${guid(sessionId, "sessionId")}/matches`;
      const body = { statementLineId: guid(input.statementLineId, "statementLineId"), journalLineId: guid(input.journalLineId, "journalLineId"), amount: input.amount };
      const d = decimals(input.amount);
      if (typeof input.amount !== "number" || !Number.isFinite(input.amount) || input.amount <= 0 || input.amount >= 1e16 || d === null || d > 4) throw new OpsBuildError("invalid_field", "amount");
      return send(transport, { method: "POST", path, body, signal: o?.signal });
    },
    voidMatch: async (matchId, o) => send(transport, { method: "POST", path: `${BASE}/matches/${guid(matchId, "matchId")}/void`, signal: o?.signal }),
    review: async (sessionId, rev, o) => send(transport, { method: "POST", path: `${BASE}/sessions/${guid(sessionId, "sessionId")}/review`, ifMatch: revision(rev), signal: o?.signal }),
    async acknowledgeFlag(flagId, note, o) {
      const path = `${BASE}/flags/${guid(flagId, "flagId")}/acknowledge`;
      const trimmed = typeof note === "string" ? note.trim() : "";
      if (trimmed.length < 1 || trimmed.length > 500) throw new OpsBuildError("invalid_field", "note");
      return send(transport, { method: "POST", path, body: { note: trimmed }, signal: o?.signal });
    },
  };
}
