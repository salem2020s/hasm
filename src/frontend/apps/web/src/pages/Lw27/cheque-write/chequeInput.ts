import { toLatinDigits } from "../../../ledgerCommon";

/**
 * C5 WP-C5-2 (docs/evidence/design/CLEARANCE-C5-*.md sections 1 rows 6 and 8, 4.2 and 4.3): client PRE-checks and payload builders of the cheque register and status-change panels. The server is the
 * authority; these checks only avoid a guaranteed refusal and give exact field messages. No money arithmetic: the amount is TEXT, validated by shape and digit inspection and sent
 * unchanged (never rounded, re-formatted or passed through `Number`). No state table. No `maxlength`-style truncation: an over-length value is a field error, never cut.
 */
export type FieldCode = "required" | "invalid" | "too_long" | "out_of_range" | "before_issue_date";
export type FieldErrors<K extends string> = Partial<Record<K, FieldCode>>;

const GUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;
/** Any control character (`char.IsControl`: C0, DEL and C1), which includes line breaks and tabs. */
const CONTROL = /[\u0000-\u001f\u007f-\u009f]/;
const DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

export const BANK_MAX = 200;
export const NUMBER_MAX = 64;
export const NOTE_MAX = 500;
export const AMOUNT_MAX_CHARS = 40;

export interface RegisterRaw {
  direction: string; branchId: string; bankName: string; chequeNumber: string; partyId?: string; currencyCode: string; amount: string; issueDate: string; dueDate: string;
}
export type RegisterField = "direction" | "branchId" | "bankName" | "chequeNumber" | "partyId" | "currencyCode" | "amount" | "issueDate" | "dueDate";
export interface RegisterValues {
  readonly direction: "incoming" | "outgoing"; readonly branchId: string; readonly bankName: string; readonly chequeNumber: string; readonly partyId?: string;
  readonly currencyCode: string; readonly amount: string; readonly issueDate: string; readonly dueDate: string;
}

/** A real calendar date `yyyy-MM-dd`. */
export function isIsoDate(s: string): boolean {
  const m = DATE.exec(s);
  if (m === null) return false;
  const [y, mo, d] = [Number(m[1]), Number(m[2]), Number(m[3])];
  const dt = new Date(Date.UTC(y, mo - 1, d));
  return dt.getUTCFullYear() === y && dt.getUTCMonth() === mo - 1 && dt.getUTCDate() === d;
}

/** Trimmed text rule shared by bank, number and note: control characters are invalid, over-length is `too_long` (never truncated). */
function textCode(trimmed: string, max: number): FieldCode | null {
  if (CONTROL.test(trimmed)) return "invalid";
  if (trimmed.length > max) return "too_long";
  return null;
}

/** The amount text exactly as it will be sent (Latin digits, one decimal point) or the code of the first failure. Shape only plus a non-zero digit check; no arithmetic. */
export function checkAmount(raw: string): { ok: true; text: string } | { ok: false; code: FieldCode } {
  const text = toLatinDigits(typeof raw === "string" ? raw : "").trim();
  if (text === "") return { ok: false, code: "required" };
  if (!/^\d+(\.\d+)?$/.test(text)) return { ok: false, code: "invalid" };
  const [int, frac = ""] = text.split(".");
  if (text.length > AMOUNT_MAX_CHARS || int!.length > 18 || frac.length > 6 || !/[1-9]/.test(text)) return { ok: false, code: "out_of_range" };
  return { ok: true, text };
}

export function validateRegister(raw: RegisterRaw): { ok: true; values: RegisterValues } | { ok: false; errors: FieldErrors<RegisterField> } {
  const errors: FieldErrors<RegisterField> = {};
  const direction = raw.direction === "incoming" || raw.direction === "outgoing" ? raw.direction : null;
  if (direction === null) errors.direction = "required";
  const branchId = (raw.branchId ?? "").trim();
  if (!GUID.test(branchId)) errors.branchId = "required";
  const bank = (raw.bankName ?? "").trim();
  if (bank === "") errors.bankName = "required"; else { const c = textCode(bank, BANK_MAX); if (c) errors.bankName = c; }
  const num = (raw.chequeNumber ?? "").trim();
  if (num === "") errors.chequeNumber = "required"; else { const c = textCode(num, NUMBER_MAX); if (c) errors.chequeNumber = c; }
  const partyRaw = (raw.partyId ?? "").trim();
  if (partyRaw !== "" && !GUID.test(partyRaw)) errors.partyId = "invalid";
  const cur = (raw.currencyCode ?? "").trim();
  if (cur === "") errors.currencyCode = "required"; else if (!/^[A-Za-z]{3}$/.test(cur)) errors.currencyCode = "invalid";
  const amt = checkAmount(raw.amount);
  if (!amt.ok) errors.amount = amt.code;
  const issue = (raw.issueDate ?? "").trim(), due = (raw.dueDate ?? "").trim();
  if (issue === "") errors.issueDate = "required"; else if (!isIsoDate(issue)) errors.issueDate = "invalid";
  if (due === "") errors.dueDate = "required"; else if (!isIsoDate(due)) errors.dueDate = "invalid";
  if (errors.issueDate === undefined && errors.dueDate === undefined && due < issue) errors.dueDate = "before_issue_date";
  if (Object.keys(errors).length > 0 || direction === null || !amt.ok) return { ok: false, errors };
  return {
    ok: true,
    values: { direction, branchId, bankName: bank, chequeNumber: num, ...(partyRaw !== "" ? { partyId: partyRaw } : {}), currencyCode: cur.toUpperCase(), amount: amt.text, issueDate: issue, dueDate: due },
  };
}

/** The register body: the validated values plus the key; `partyId` is omitted when none (never a typed GUID). Key order as the contract lists the fields. */
export function buildRegisterPayload(v: RegisterValues, idempotencyKey: string): Record<string, string> {
  return {
    direction: v.direction, branchId: v.branchId, bankName: v.bankName, chequeNumber: v.chequeNumber, ...(v.partyId !== undefined ? { partyId: v.partyId } : {}),
    currencyCode: v.currencyCode, amount: v.amount, issueDate: v.issueDate, dueDate: v.dueDate, idempotencyKey,
  };
}

export type TransitionField = "toState" | "note";
export interface TransitionRaw { toState: string; note?: string; allowedTargets: readonly string[] }
export interface TransitionValues { readonly toState: string; readonly note?: string }

/** `toState` must be one of the SERVER-allowed targets (the caller passes `availableTargets(...)`); the note is optional, single line (no control character), at most 500 characters. */
export function validateTransition(raw: TransitionRaw): { ok: true; values: TransitionValues } | { ok: false; errors: FieldErrors<TransitionField> } {
  const errors: FieldErrors<TransitionField> = {};
  if (typeof raw.toState !== "string" || raw.toState === "" || !raw.allowedTargets.includes(raw.toState)) errors.toState = "required";
  const note = (raw.note ?? "").trim();
  if (note !== "") { const c = textCode(note, NOTE_MAX); if (c) errors.note = c; }
  if (Object.keys(errors).length > 0) return { ok: false, errors };
  return { ok: true, values: { toState: raw.toState, ...(note !== "" ? { note } : {}) } };
}
export function buildTransitionPayload(v: TransitionValues, idempotencyKey: string): Record<string, string> {
  return { toState: v.toState, ...(v.note !== undefined ? { note: v.note } : {}), idempotencyKey };
}
