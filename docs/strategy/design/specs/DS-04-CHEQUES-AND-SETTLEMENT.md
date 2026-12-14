# DS-04 Cheques (write/settlement) and receivable settlement, cheque alerts

Label: CONTRACT-DERIVED partial, derived, needs fidelity review. Nearest approved analogue: the built read views `pages/chequesReceivables/*` and the Revision 4 list/table pattern; the write surfaces have none (G1 OPEN). Task: T-UI-005/006. IMPORTANT: only READ routes exist (`cheques-receivables-read.md`); cheque state-change, write and allocation routes do not exist and their permission codes are not in the catalog (reserve R-1); the cheque policy is disabled (D-214, R-01). Built: `pages/chequesReceivables/{Cheques,Receivables,readViews}.tsx`. This spec FIXES the layout of the write surfaces so they can be built against mocks once the contract is agreed; it invents no accounting.

## 1. Existing read screens (keep, extend only as stated)
Cheque register list columns (contract): direction, state, branch, bank, number, party, currency, amount, issue, due; filters state/direction/branch/party/due range/openOnly; due-soon view (`daysToDue`, overdue badge); detail with transitions timeline (from-state, to-state, actor, time, note, oldest first). Receivables: open items (document, party, due, amount, allocated, open) and ageing. Add: `Tabs` in cheque detail (Details, Transitions, Linked documents) only when the linked-documents contract exists.

## 2. Cheque transition dialog (PROPOSED surface; routes and codes OPEN)
Opens from the detail action menu (deposit, send to collection, collect, return, cancel, endorse: the state set is the contract's `state` enum; the allowed transitions come FROM THE SERVER per cheque, the client never infers them). Fields: note `L` (required text length per server), date `S`, bank account `Combobox` L (when a deposit needs one). Shows the server dry-run journal preview if the contract provides one; no preview = no preview region (never invented). Needs `If-Match` revision.

## 3. Receivable settlement (allocation request) (PROPOSED surface; layout only, workflow OPEN)
Two-pane: left open invoices `DataTable` (checkbox, open amount), right payments/credits; footer shows server-returned allocated and remaining per currency. Foreign-currency cross-rate settlement refused as "not supported" until 3.18 (D-472 P10): the refusal code `fx_difference_not_supported` is shown as a translated explanation. The approval step and any approver rule are NOT specified: no source defines them (`allocation-read.md` states the workflow is not built; `cheques-receivables-read.md` has none); they come from the SRS or the decision register when the write contract is agreed (CLAUDE.md: no invented business workflow). Layout 960x600: panes stack, summary footer sticky.

## 4. Cheque alerts
Already served by the Notification Center (`cheque_due` source, deep link `/cheques`); no new screen. Settings for alert horizon (`days`) = existing preferences pattern, `S` field, 0..366.

## 5. Acceptance
Allowed actions list comes from the server and an action absent from it is not rendered; foreign branch cheque = `cheque_not_found` page, no existence leak; due-soon `overdue` is conveyed by text plus icon; amounts never summed across currencies; all states per DS-00 incl. gated (policy disabled).
Traceability: SRS 10.x cash and cheques, ROADMAP 3.19; slice 3.19 g; requirement of D-214 gate; T-CASH-004/005.
