import type { ProcedureDef } from "./procedure";

/**
 * The journal pilot procedure (UI slice 7b, D-371): "a draft journal entry", adapted from the Codex Revision 3 "Journal entry workspace" flow. DATA for the 7a-1 engine: every step names a registered
 * highlight target and the ONE typed event that verifies it. The journal form publishes those events after its own validation (see `journalAssist.ts`); labels, text and row position are never evidence.
 *
 * Event targets: `journal.date`, `journal.description` (code `filled`|`empty`: the optional field was left), `journal.line-account`, `journal.line-amount` (code `debit`|`credit`: a readable positive
 * amount on one side of a line), `journal.difference` (code `balanced`|`unbalanced`: a display fact of the totals; the server alone decides balance), and `draftSaveSucceeded` (API-confirmed, with request
 * identity and the new revision). The procedure applies to a DRAFT only: any other status ends it.
 */
export const JOURNAL_PROCEDURE_ID = "journal.entry-draft";

export const journalProcedure: ProcedureDef = {
  id: JOURNAL_PROCEDURE_ID,
  pageId: "accounting.journal",
  steps: [
    { id: "date", target: "journal.date", accepts: { type: "fieldCommitted", target: "journal.date" }, statuses: ["draft"] },
    // Optional field: leaving it (filled or empty) verifies the step, so a deliberate blank is not a "skip".
    { id: "description", target: "journal.description", accepts: { type: "fieldCommitted", target: "journal.description" }, statuses: ["draft"] },
    { id: "account", target: "journal.line-account", accepts: { type: "fieldCommitted", target: "journal.line-account" }, statuses: ["draft"] },
    { id: "amount", target: "journal.line-debit", accepts: { type: "fieldCommitted", target: "journal.line-amount" }, statuses: ["draft"], verify: (e) => e.code === "debit" || e.code === "credit" },
    { id: "balance", target: "journal.difference", accepts: { type: "fieldCommitted", target: "journal.difference" }, statuses: ["draft"], verify: (e) => e.code === "balanced" },
    { id: "save", target: "journal.save-draft", accepts: { type: "draftSaveSucceeded" }, statuses: ["draft"], requiresRequestId: true },
  ],
};
