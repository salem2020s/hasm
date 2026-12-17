import { ApiError } from "../index";
import { buildMatchBody, defaultMatchAmount, isMatchAmountText } from "./matchBody";

/**
 * C2 WP-C2-3 (docs/evidence/design/CLEARANCE-C2-*.md sections 5, 7, 11 F1/F2c/F10, 12.5, OQ-5, OQ-13): the staging state machine of the bank reconciliation Matching tab.
 * No UI, no request of its own, no money arithmetic. Selecting rows issues nothing (the state functions are pure). The amount of a pair is TEXT: the default comes from
 * `defaultMatchAmount` (the statement magnitude string as served, or empty), a typed one is whatever the caller already normalised; every amount is re-checked by the
 * grammar guard before anything is sent. `runMatches` posts the staged pairs ONE AT A TIME through an injected sender of RAW body strings (the unquoted JSON number
 * must not pass through a float: the sender is the raw-body option of the shared client, request R-8, HELD) and STOPS at the first refusal; unposted pairs stay staged.
 * The refusal table below is section 12.5; the server stays the only authority (over-match, direction and currency refusals are never pre-judged here).
 */
export interface LineRef { readonly id: string; /** The amount text exactly as served (signed). */ readonly text: string }

export interface StagedPair {
  readonly statementLineId: string;
  readonly journalLineId: string;
  /** Server texts, kept for the read-only hints beside the field. */
  readonly statementText: string;
  readonly ledgerText: string;
  /** The magnitude text that will be sent; empty means the user must type it. */
  readonly amountText: string;
}

export interface StagingState {
  readonly statement: LineRef | null;
  readonly ledger: readonly LineRef[];
  readonly maxGroupSize: number;
  readonly pairs: readonly StagedPair[];
}

export const MAX_GROUP_SIZE_MIN = 1;
export const MAX_GROUP_SIZE_MAX = 6;
const DEFAULT_GROUP_SIZE = 2;

export function initialStaging(maxGroupSize: number = DEFAULT_GROUP_SIZE): StagingState {
  return { statement: null, ledger: [], maxGroupSize: clampGroup(maxGroupSize), pairs: [] };
}
const clampGroup = (n: number): number => (Number.isInteger(n) ? Math.min(MAX_GROUP_SIZE_MAX, Math.max(MAX_GROUP_SIZE_MIN, n)) : DEFAULT_GROUP_SIZE);

/** Single selection of the statement table: choosing the selected line again clears it. Changing the statement line drops the staged pairs (they were built from it). */
export function selectStatement(s: StagingState, line: LineRef): StagingState {
  if (s.statement?.id === line.id) return { ...s, statement: null, pairs: [] };
  return { ...s, statement: { id: line.id, text: line.text }, pairs: [] };
}

/** Multi selection of the ledger table, at most `maxGroupSize` lines; a further line is ignored (the screen shows the limit). Staged pairs are dropped when the selection changes. */
export function toggleLedger(s: StagingState, line: LineRef): StagingState {
  if (s.ledger.some((l) => l.id === line.id)) return { ...s, ledger: s.ledger.filter((l) => l.id !== line.id), pairs: [] };
  if (s.ledger.length >= s.maxGroupSize) return s;
  return { ...s, ledger: [...s.ledger, { id: line.id, text: line.text }], pairs: [] };
}

export function clearSelection(s: StagingState): StagingState {
  return { ...s, statement: null, ledger: [], pairs: [] };
}

/** Narrowing the group size below the current selection drops the selection (never silently keeps more lines than allowed). */
export function setMaxGroupSize(s: StagingState, n: number): StagingState {
  const max = clampGroup(n);
  return s.ledger.length > max ? { ...s, maxGroupSize: max, ledger: [], pairs: [] } : { ...s, maxGroupSize: max };
}

/** One pair per selected ledger line against the selected statement line, in selection order, each with the OQ-13 default amount. No requests. */
export function stagePairs(s: StagingState): StagingState {
  if (s.statement === null || s.ledger.length === 0) return { ...s, pairs: [] };
  const st = s.statement;
  return {
    ...s,
    pairs: s.ledger.map((l): StagedPair => ({
      statementLineId: st.id, journalLineId: l.id, statementText: st.text, ledgerText: l.text, amountText: defaultMatchAmount(st.text, l.text),
    })),
  };
}

/** Sets the sendable text of one staged pair (the caller passes the normalised text; an invalid one is kept so the field can show its error, and blocks `runMatches`). */
export function setPairAmount(s: StagingState, index: number, amountText: string): StagingState {
  if (!Number.isInteger(index) || index < 0 || index >= s.pairs.length) return s;
  return { ...s, pairs: s.pairs.map((p, i) => (i === index ? { ...p, amountText } : p)) };
}

export function removePair(s: StagingState, index: number): StagingState {
  if (!Number.isInteger(index) || index < 0 || index >= s.pairs.length) return s;
  return { ...s, pairs: s.pairs.filter((_, i) => i !== index) };
}

const GUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;

/** Indexes of the pairs the request builder would refuse: an amount text that does not pass the grammar guard (empty included) or a statement/journal line id that is not a GUID (review L2: `runMatches` returns `blocked`, never throws, nothing is sent). */
export function invalidPairs(pairs: readonly StagedPair[]): number[] {
  const bad: number[] = [];
  pairs.forEach((p, i) => { if (!isMatchAmountText(p.amountText) || !GUID.test(p.statementLineId) || !GUID.test(p.journalLineId)) bad.push(i); });
  return bad;
}

/** Non-blocking warning of OQ-13 (opposite directions): by the leading minus of the SERVED texts only. The Match stays sendable; the server decides. */
export function oppositeDirections(p: StagedPair): boolean {
  return p.statementText.startsWith("-") !== p.ledgerText.startsWith("-");
}

export type MatchRefusalPlacement =
  | "amount_field"        // the field keeps its text, hints stay visible
  | "staging_row"         // pair stays staged, explained on its row
  | "staging_row_reload"  // pair stays staged and the lines changed: offer Reload
  | "read_only"           // whole screen becomes read-only
  | "not_found"           // neutral not-found page
  | "disable_match"       // 403: disable the Match action after the first refusal
  | "gated"               // 501 reconciliation_not_enabled: neutral not-available panel
  | "session"             // 401: the shell's session handling
  | "other";              // anything else: pair stays staged, generic text, code kept

export interface MatchRefusal {
  readonly status: number;
  readonly code: string;
  readonly placement: MatchRefusalPlacement;
  /** The shipped catalogue key of the text (`error.<code>`; the amount-field refusals of a 400 use `error.match_invalid`). */
  readonly messageKey: string;
}

const AMOUNT_409 = new Set(["statement_line_over_matched", "ledger_line_over_matched"]);
const ROW_409 = new Set(["direction_mismatch", "currency_mismatch", "statement_currency_mismatch"]);
const RELOAD_409 = new Set([
  "statement_line_not_of_account", "ledger_line_not_found", "ledger_line_not_posted", "ledger_line_not_on_bank_account", "not_a_bank_account", "statement_line_duplicate", "statement_line_in_review",
]);
const READONLY_409 = new Set(["session_closed", "session_reviewed", "session_not_open", "session_already_reviewed"]);

/** Section 12.5 as a function of the server's status and code (and the `fields` of a 400). Unknown combinations are `other`, never guessed. */
export function mapMatchRefusal(error: ApiError): MatchRefusal {
  const { status, code } = error;
  const mk = (placement: MatchRefusalPlacement, messageKey: string = `error.${code}`): MatchRefusal => ({ status, code, placement, messageKey });
  if (status === 400 && (code === "match_invalid" || (code === "invalid_request" && (error.details.fields ?? []).some((f) => f.field === "amount")))) return mk("amount_field", "error.match_invalid");
  if (status === 409 && AMOUNT_409.has(code)) return mk("amount_field");
  if (status === 409 && ROW_409.has(code)) return mk("staging_row");
  if (status === 409 && RELOAD_409.has(code)) return mk("staging_row_reload");
  if (status === 409 && READONLY_409.has(code)) return mk("read_only");
  if (status === 404 && code === "session_not_found") return mk("not_found");
  if (status === 403) return mk("disable_match");
  if (status === 501 && code === "reconciliation_not_enabled") return mk("gated");
  if (status === 401) return mk("session");
  return mk("other");
}

/** Sends ONE raw JSON body string (R-8). Resolves on a 2xx; rejects with the server's `ApiError`. */
export type MatchSender = (rawBody: string, signal?: AbortSignal) => Promise<unknown>;

export type MatchRunOutcome =
  /** At least one staged amount fails the grammar or one id is not a GUID: NOTHING was sent, `runMatches` never throws for it. */
  | { readonly kind: "blocked"; readonly invalid: readonly number[] }
  | {
      readonly kind: "done" | "stopped";
      /** Pairs the server accepted, in order, as their indexes in the staged list. */
      readonly posted: readonly number[];
      /** Index of the refused pair (stopped only). */
      readonly failedIndex: number | null;
      readonly refusal: MatchRefusal | null;
      /** Non-ApiError failure (network, abort) of the failed pair: the request MAY have reached the server, so the caller reloads before retrying. */
      readonly transportError: boolean;
      /** The pairs still staged: the failed one and everything after it (empty when done). */
      readonly remaining: readonly StagedPair[];
    };

/** Sequential Match (OQ-5, F10). Validates every pair first (no partial send of a batch that contains an invalid amount), then posts in order and stops at the first failure. */
export async function runMatches(pairs: readonly StagedPair[], send: MatchSender, signal?: AbortSignal): Promise<MatchRunOutcome> {
  const invalid = invalidPairs(pairs);
  if (invalid.length > 0) return { kind: "blocked", invalid };
  const bodies = pairs.map((p) => buildMatchBody(p.statementLineId, p.journalLineId, p.amountText));
  const posted: number[] = [];
  for (let i = 0; i < pairs.length; i++) {
    try {
      if (signal?.aborted) throw new DOMException("aborted", "AbortError");
      await send(bodies[i]!, signal);
      posted.push(i);
    } catch (e) {
      const api = e instanceof ApiError;
      return { kind: "stopped", posted, failedIndex: i, refusal: api ? mapMatchRefusal(e) : null, transportError: !api, remaining: pairs.slice(i) };
    }
  }
  return { kind: "done", posted, failedIndex: null, refusal: null, transportError: false, remaining: [] };
}
