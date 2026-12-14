# DS-02 Purchasing: supplier-invoice matching, GRNI report, returns, landed cost

Label: CONTRACT-DERIVED from `docs/PHASE-3.15-UI-CONTRACTS-FOR-CODEX.md` (sections 1-6 are its normative content; this spec adds layout), derived, needs fidelity review. Nearest approved analogue: Revision 4 commercial pages (`current/commercial.html`, `evidence/current-*-commercial-after.png`) for the editor; the Matching tab and GRNI report have none (G1 OPEN there). Route status (`purchase-documents.md`, `purchase-accounting.md`): NOT WIRED in `Program.cs` until Cloud wires them; the screen slice depends on that wiring task. Task: T-UI-005. Gates: purchase types unregistered in production, D-214 closed (DS-00 "gated" state applies); no client arithmetic; refusal codes verbatim from the contract.

## 1. Screens
(a) Purchase document editor (reuse `CommercialDocuments.tsx` editor: tabs Document, Lines, History; adds Tab "Purchase" with supplier reference and header route `purchase-documents.md`; add tab "Matching" ONLY in separate invoice mode and only when several groups exist, as the contract says). (b) GRNI open-items report (DS-01 pattern). (c) Return entry dialog/screen. (d) Landed-cost allocation preview (at receipt only).

## 2. Matching tab layout (inside supplier invoice)
Header summary (supplier, clearing date, period state, currency) above a `DataTable`: receipt document (link), line no, quantity, server-expected value (read-only), entered net, difference (server; must be 0, no tolerance, shown with success/error text + icon), tax, final-residual flag. Actions (sticky bar): Check (dry run; opens a read-only journal preview panel Dr GRNI / Cr supplier control and input tax), Approve (server decides: enabled or disabled per the server state only; the last Check result is shown as information, the client adds no gate of its own). 1920: table + preview side by side; 960: preview becomes a second section below, Check/Approve stay in the sticky bar.

## 3. GRNI report columns
receipt document (link), line no, supplier, open quantity, open value; footer total; per-supplier subtotal view toggle; consistency banner when `Consistent=false` listing codes; reconciliation block (ledger balance vs register).

## 4. Return entry (S8)
Fields: original receipt/direct-invoice line `Combobox` (L, returnable lines only), quantity `S`, pool radio "Uninvoiced goods"/"Invoiced goods" (when invoiced: supplier invoice line `Combobox` L, ALWAYS asked, and credit-note amount incl. tax `M`, must equal cost plus tax; shown as server-validated). Statutory policy confirmation = read-only company-setting state, not a checkbox. On `return_lineage_ambiguous`: form keeps all input and highlights the pool choice. Landed cost preview: charge amount `M`, base radio (value, quantity, explicit), per-line shares read-only except explicit shares (`S`; NO sum is computed in the browser: when the shares do not add up the server's `explicit_shares_do_not_sum_to_charge` refusal is shown); late charges show the refusal, not a form.

## 5. States
All DS-00 states plus: refusal list rendering = translated message headline + code in a details line, grouped by Matching / Clearing / Returns / Landed cost / Direct invoice (code groups listed in the contract section 3; a test enumerates every code against AR and EN catalogs); `clearing_register_changed_concurrently` offers "Reload and retry" which re-fetches without discarding input.

## 6. Keyboard, RTL, accessibility
Matching table row focus shows the difference status as text; Check = `Alt+C`-free (no new global shortcuts; buttons only); RTL: link and amount columns mirror per DS-00.

## 7. Acceptance
Matching difference column never editable; Approve availability follows the server state only (the client never disables it from its own Check bookkeeping); a refused Check or a changed revision is shown as information; focus moves to the first failing field on refusal; input preserved after "reload and retry"; the 960x600 editor keeps the sticky action bar and one matching row visible; all contract refusal codes present in both catalogs.
Traceability: SRS 9/10 purchasing and inventory valuation via `docs/PHASE-3.15*.md`; T-UI-005; contract acceptance section 6.
