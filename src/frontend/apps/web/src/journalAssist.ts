import { ApiError } from "@hasm/api-client";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { compareDecimal } from "./ledgerCommon";
import { assistantBus, assistantDocuments, type AssistantEvent } from "./learning/assistant/events";

/**
 * The journal form's side of the interactive assistant (UI slice 7b, D-371). It PUBLISHES typed facts about the open entry and registers the document; it never reads guidance state, never changes
 * a value, a request payload, a validation, a timer or the focus. Everything is lazy: `emit` takes a factory that runs only while somebody subscribes to THIS document (assistance off = nothing is
 * built), and an event carries identity, a stable target id and a code, never a typed amount, a description text, an account or any personal data.
 * Facts are published only AFTER the screen's own validation or the API's confirmed answer; a click on Save, a focus change or the absence of an error is never an event.
 */
export const JOURNAL_ASSIST_PAGE = "accounting.journal";

let instanceSeed = 0;
let requestSeed = 0;
export const nextJournalRequestId = (): string => `jrn-save-${++requestSeed}`;

/** Event body: the identity (company, document, status, revision) is added by `emit`. */
export type JournalEventBody = Omit<AssistantEvent, "companyId" | "documentId" | "status" | "revision"> & { readonly status?: string; readonly revision?: number };

/** Display-fact code of the totals (single base-currency case only, as the difference chip): the server alone decides balance. */
export type BalanceCode = "none" | "balanced" | "unbalanced";
export function balanceCode(sums: ReadonlyMap<string, { debit: string; credit: string }>, base: string | null): BalanceCode {
  if (sums.size !== 1) return "none";
  const [cur, s] = [...sums.entries()][0] as [string, { debit: string; credit: string }];
  if (cur !== base || !(/[1-9]/.test(s.debit) || /[1-9]/.test(s.credit))) return "none";
  return compareDecimal(s.debit, s.credit) === 0 ? "balanced" : "unbalanced";
}

/** Stable client codes of the form's own pre-save checks (the keys of `lineProblem`). */
export function problemCode(messageKey: string): string {
  switch (messageKey) {
    case "jrn.problem_account": return "line_account_missing";
    case "jrn.problem_side": return "line_side_invalid";
    case "jrn.problem_amount": return "amount_not_positive";
    case "amt.err.negative": return "amount_negative";
    case "amt.err.grouping": return "amount_grouping";
    case "amt.err.precision": return "amount_too_precise";
    case "amt.err.too_large": return "amount_too_large";
    default: return "amount_invalid";
  }
}

const SAFE_CODE = /^[a-z0-9][a-z0-9_.-]{0,63}$/;

/** Field codes whose meaning depends on the field ("required" of the date, of the branch, of a line's account): the event code is then `<field>.<code>` with the line index removed (`lines.accountId.required`). */
const FIELD_DEPENDENT = new Set(["required", "out_of_range", "too_many", "too_many_decimals"]);
const SAFE_FIELD = /^[A-Za-z][A-Za-z0-9.]{0,63}$/;
export function fieldFailureCode(field: string, code: string): string | null {
  if (!SAFE_CODE.test(code)) return null;
  if (!FIELD_DEPENDENT.has(code)) return code;
  const f = field.replace(/\[\d+\]/g, "");
  return SAFE_FIELD.test(f) ? `${f}.${code}` : null;
}

/**
 * The assistant event a failed save answers with. The real API answers a refused draft save as HTTP 400 `validation_failed` and puts the specific problem in `fields[]` (`{field, code}`): the FIRST
 * field code is the event code (a stable code, never the value). Other 4xx keep the top-level code (403 `rate_override_forbidden`, 409 `entry_not_draft`); a 412 is a revision conflict; a 401, a 5xx
 * or a network error is no validation fact. The codes the status-transition triggers raise (`entry_needs_two_lines`, `base_currency_mismatch`, `cost_center_required`, ...) arrive only on submit,
 * approve or post, which this procedure does not cover.
 */
export function failureBody(e: unknown): JournalEventBody | null {
  if (!(e instanceof ApiError) || e.status === 401) return null;
  const top = SAFE_CODE.test(e.code) ? e.code : "unknown";
  if (e.status === 412) return { type: "revisionConflict", code: top };
  if (e.status < 400 || e.status >= 500) return null;
  let code = top;
  if (top === "validation_failed") for (const f of e.details.fields ?? []) { const c = fieldFailureCode(f.field, f.code); if (c) { code = c; break; } }
  return { type: "validationRejected", target: "journal.save-draft", code };
}

export interface JournalAssistInput {
  companyId: string | null;
  /** The opened entry's id, or null for a new (unsaved) entry. */
  id: string | null;
  status: string;
  revision: number | undefined;
  editable: boolean;
  dirty: boolean;
  balance: BalanceCode;
}

export function useJournalAssist(o: JournalAssistInput) {
  const [instance] = useState(() => `draft-${++instanceSeed}`);
  const doc = useMemo(() => (o.companyId ? { companyId: o.companyId, documentId: o.id ?? instance } : null), [o.companyId, o.id, instance]);
  const live = useRef(o);
  live.current = o;

  // The open document, as a READ-ONLY projection the lazy host can find. One closure per open entry; nothing else happens until a procedure is started.
  useEffect(() => {
    if (!doc) return undefined;
    return assistantDocuments.register({ doc, pageId: JOURNAL_ASSIST_PAGE, projection: () => ({ status: live.current.status, revision: live.current.revision, editable: live.current.editable }) });
  }, [doc, o.status, o.editable]);   // a change of status or of the right to edit re-registers, so a watching host reads the fresh projection

  const emit = useCallback((build: () => JournalEventBody) => {
    if (!doc) return;
    assistantBus.publish(() => ({ ...doc, status: live.current.status, revision: live.current.revision, ...build() }), doc);
  }, [doc]);

  // A change of status or revision (a reload, a submit) is context; the engine ends a step that no longer applies.
  const first = useRef(true);
  useEffect(() => { if (first.current) { first.current = false; return; } emit(() => ({ type: "contextChanged" })); }, [o.status, o.revision, emit]);

  // The difference of the totals as a display fact, only for changes the user made (the baseline follows loads and saves).
  const prev = useRef<BalanceCode>(o.balance);
  useEffect(() => {
    if (!o.dirty) { prev.current = o.balance; return; }
    if (o.balance === "none" || o.balance === prev.current) return;   // a half-typed amount ("18.") is not a change of the verdict
    prev.current = o.balance;
    emit(() => ({ type: "fieldCommitted", target: "journal.difference", code: o.balance }));
  }, [o.balance, o.dirty, emit]);

  return { emit };
}
