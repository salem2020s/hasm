/**
 * C5 WP-C5-2 (docs/evidence/design/CLEARANCE-C5-*.md section 4.5): the complete rendering map of the answers of the two cheque write routes. (status, code, fields) to a state, the message
 * key, whether the raw code goes into a details line, and what happens to the idempotency key. Exhaustive over the listed codes; ANYTHING ELSE is the `fallback` (neutral error text, the raw
 * code in the details line, input kept, retry offered): an unknown code is never mapped to a success or to a guessed meaning. Pure; the codes are the server's, none is invented.
 */
export type ChequeRefusalKind = "gated" | "denied" | "field_errors" | "stale" | "conflict" | "not_found" | "transient" | "key_reused" | "session" | "fallback";

export interface FieldRefusal { readonly field: string; readonly code: string; readonly messageKey: string }
export interface ChequeRefusal {
  readonly kind: ChequeRefusalKind;
  /** Catalogue key of the text; null only for `session` (the shell handles it) and `field_errors` (per-field keys). */
  readonly messageKey: string | null;
  readonly fieldErrors: readonly FieldRefusal[];
  /** The raw server code goes into the details line (translated text first, code kept). */
  readonly showCode: boolean;
  /** A NEW idempotency key is required before the action is offered again. */
  readonly renewKey: boolean;
  /** Retry is offered with the SAME key and payload (outcome possibly unknown). */
  readonly retry: boolean;
}

export const GENERIC_KEY = "error.generic";
const CHQW = (code: string): string => `lwb1.chqw.error.${code}`;

/** Register refusals after the guard plus transition refusals (section 4.5 "Codes to cover"). */
export const CHEQUE_WRITE_CODES = [
  "forbidden", "branch_not_found", "cheque_writes_not_enabled", "validation_failed", "idempotency_key_reused", "branch_inactive", "party_not_found", "currency_not_enabled", "duplicate_cheque",
  "reference_not_found", "invariant_violation", "cheque_not_found", "invalid_if_match", "precondition_required", "revision_conflict", "endorsement_not_supported", "illegal_transition", "concurrent_change",
] as const;

const FIELD_KEYS: Record<string, string> = {
  required: "lwb1.field.required", invalid: "lwb1.field.invalid", too_long: "field.too_long", out_of_range: "lwb1.chqw.field.out_of_range", before_issue_date: "lwb1.chqw.field.before_issue_date",
};
const CONFLICT_409 = new Set(["branch_inactive", "currency_not_enabled", "duplicate_cheque", "reference_not_found", "invariant_violation", "endorsement_not_supported", "illegal_transition"]);

const base = (kind: ChequeRefusalKind, messageKey: string | null, o: Partial<ChequeRefusal> = {}): ChequeRefusal => ({ kind, messageKey, fieldErrors: [], showCode: false, renewKey: false, retry: false, ...o });

/**
 * `status` 0 stands for a failure with no HTTP answer (network, abort): transient. `fields` is the `fields[]` of an `ApiError` (may be absent).
 */
export function mapChequeRefusal(status: number, code: string, fields?: readonly { field: string; code: string }[]): ChequeRefusal {
  if (status === 501) return code === "cheque_writes_not_enabled" ? base("gated", CHQW(code)) : base("fallback", GENERIC_KEY, { showCode: true, retry: true });
  if (status === 0 || status >= 500) return base("transient", GENERIC_KEY, { showCode: status !== 0, retry: true });
  if (status === 401 || (status === 409 && code === "company_not_selected")) return base("session", null);
  if (status === 403) return base("denied", "error.forbidden");
  if (status === 400 && code === "validation_failed" && fields !== undefined && fields.length > 0 && fields.every((f) => f.code !== "idempotency_key_invalid")) {
    return base("field_errors", null, { fieldErrors: fields.map((f) => ({ field: f.field, code: f.code, messageKey: FIELD_KEYS[f.code] ?? "lwb1.field.invalid" })) });
  }
  if (status === 412 && code === "revision_conflict") return base("stale", CHQW(code), { renewKey: true });
  if (status === 409 && code === "idempotency_key_reused") return base("key_reused", CHQW(code), { renewKey: true });
  if (status === 409 && code === "concurrent_change") return base("transient", CHQW(code), { showCode: true, retry: true });
  if (status === 409 && CONFLICT_409.has(code)) return base("conflict", CHQW(code), { showCode: true });
  if (status === 404 && (code === "branch_not_found" || code === "party_not_found")) return base("not_found", CHQW(code), { showCode: true });
  if (status === 404 && code === "cheque_not_found") return base("not_found", "cr.error.cheque_not_found", { showCode: true });
  // guards the UI never triggers (it always sends a valid revision): still worded, with a reload hint
  if ((status === 428 && code === "precondition_required") || (status === 400 && code === "invalid_if_match")) return base("conflict", CHQW(code), { showCode: true });
  return base("fallback", GENERIC_KEY, { showCode: true, retry: true });
}
