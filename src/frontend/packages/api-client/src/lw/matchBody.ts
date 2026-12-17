/**
 * LW-V4 C2 (WP-C2-1, docs/evidence/design/CLEARANCE-C2-*.md section 12) request builder of the bank reconciliation Match.
 *
 * The server accepts `amount` ONLY as an unquoted JSON number and refuses a JSON string (`400 invalid_request`). A JS number would round (0.1 + 0.2 style
 * artefacts, 16+ digit loss), so the body is built as a RAW STRING from the already validated exact decimal TEXT: the amount is interpolated unquoted after the
 * grammar test and nothing here parses it to a floating point value or serialises it through the JSON stringifier. The matched amount is the UNSIGNED
 * MAGNITUDE of the matched part (the engine refuses amount <= 0; direction lives in the two lines), so a signed line text is never copied: see `defaultMatchAmount`.
 *
 * Pure string handling. No money arithmetic, no comparison of magnitudes as values, no balance check: the engine stays the only authority (over-match and direction
 * refusals are the server's 409 codes). The caller supplies the text after the shared normaliser `apps/web/src/amountInput.ts` `parseAmount` (Latin and Arabic-Indic digits,
 * separators), whose canonical output this guard re-checks; sending the body (raw-body option of the shared client, request R-8) is HELD and not part of this file.
 */
const GUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;
/** Positive, at most 15 integer digits (the shared policy, stricter than the server bound of 16), at most 4 decimals, no sign, exponent, grouping or leading zeros. */
const AMOUNT_GRAMMAR = /^(0|[1-9][0-9]{0,14})(\.[0-9]{1,4})?$/;
const ALL_ZERO = /^0+(\.0+)?$/;

export type MatchBodyErrorReason = "statement_line_id" | "journal_line_id" | "amount";

/** A body the contract would refuse, caught before anything is sent. Programming signal: the screen shows its own field error (`lwb1.recon.staging.amountInvalid`). */
export class MatchBodyError extends Error {
  readonly reason: MatchBodyErrorReason;
  constructor(reason: MatchBodyErrorReason) {
    super(reason);
    this.name = "MatchBodyError";
    this.reason = reason;
  }
}

/** True when the text may be sent as the Match amount (grammar and not all zeros). */
export function isMatchAmountText(text: string): boolean {
  return typeof text === "string" && AMOUNT_GRAMMAR.test(text) && !ALL_ZERO.test(text);
}

/**
 * CLEARANCE-C2 section 12 (lead decision 2026-12-17, binding): a typed Match amount that has no digit before the decimal mark (".5", "-.5", ",5", Arabic "٫5") is REFUSED,
 * although the shared normaliser would read it as the exact 0.5. This is the Match field's OWN validation of the TYPED text (the shared parser is unchanged); it ignores
 * leading blanks, bidi marks and an optional sign. Returns true when the typed text may go on to the shared normaliser.
 */
export function hasLeadingDigit(typed: string): boolean {
  if (typeof typed !== "string") return false;
  const t = typed.replace(/^[\s\u00a0\u202f\u2009\u200e\u200f\u202a-\u202e\u2066-\u2069]+/, "").replace(/^[-+\u2212\u2012-\u2015]/, "");
  return /^[0-9\u0660-\u0669\u06f0-\u06f9]/.test(t);
}

/** Typed text -> sendable canonical text or null: the leading-digit rule first, then the injected shared normaliser, then the grammar guard. */
export function matchAmountFromTyped(typed: string, normalise: (typed: string) => string | null): string | null {
  if (!hasLeadingDigit(typed)) return null;
  const value = normalise(typed);
  return value !== null && isMatchAmountText(value) ? value : null;
}

/** The raw JSON request body. Throws `MatchBodyError` for a malformed id or amount text; never rounds, never quotes the amount. */
export function buildMatchBody(statementLineId: string, journalLineId: string, amountText: string): string {
  if (typeof statementLineId !== "string" || !GUID.test(statementLineId)) throw new MatchBodyError("statement_line_id");
  if (typeof journalLineId !== "string" || !GUID.test(journalLineId)) throw new MatchBodyError("journal_line_id");
  if (!isMatchAmountText(amountText)) throw new MatchBodyError("amount");
  return `{"statementLineId":"${statementLineId}","journalLineId":"${journalLineId}","amount":${amountText}}`;
}

const isNegative = (text: string): boolean => text.startsWith("-");

/** Comparison key of a served amount text: one leading `-` removed; with a decimal mark, trailing zeros and then a dangling mark removed (`250.0`, `250.` and `250` agree). */
function magnitudeKey(text: string): string {
  let t = isNegative(text) ? text.slice(1) : text;
  if (t.includes(".")) t = t.replace(/0+$/, "").replace(/\.$/, "");
  return t;
}

/**
 * The default amount of a staged pair (OQ-13). Both served texts must have the SAME sign and equal magnitude by the key above; then the default is the STATEMENT
 * line's own magnitude text (its leading `-` removed, its scale kept) when that text passes the grammar. Otherwise (different magnitudes, opposite signs, an odd text) the
 * default is EMPTY and the user types the amount. The client never picks the smaller amount, never subtracts and never checks a balance.
 */
export function defaultMatchAmount(statementText: string, ledgerText: string): string {
  if (typeof statementText !== "string" || typeof ledgerText !== "string") return "";
  if (isNegative(statementText) !== isNegative(ledgerText)) return "";
  if (magnitudeKey(statementText) !== magnitudeKey(ledgerText)) return "";
  const magnitude = isNegative(statementText) ? statementText.slice(1) : statementText;
  return isMatchAmountText(magnitude) ? magnitude : "";
}
