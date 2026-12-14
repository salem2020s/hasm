# DS-07 Allocation (read) and inter-branch clearing screens

Label: CONTRACT-DERIVED (`allocation-read.md`, `inter-branch-clearing-balance.md`, `credit-limit-and-notes-read.md`), derived, needs fidelity review. Nearest approved analogue: shell/table baseline and the DS-01 report pattern (G1 OPEN). Route status: `allocation-read.md` NOT WIRED (routes remain functions only), `inter-branch-clearing-balance.md` NOT WIRED (until Cloud calls `AddHasmInterBranch()`/`MapInterBranchEndpoints()`), credit-limit routes PROPOSED; each NOT WIRED route renders the DS-00 gated state and its slice depends on the wiring task. Tasks: T-UI-004 (allocation 1 unit), T-UI-006 (inter-branch). READ ONLY: no request/approve/un-allocate routes exist (permission reserve R-1); inter-branch clearing accounts mapping is OPEN owner item P11 (AR-35): the report must render a "mapping not configured" state until answered. Allocation write UI is specified only as the settlement surface in DS-04 section 3.

## 1. Allocation view (inside a receivable/payable document and in the receivables screen)
Document-level panel "Allocations" (`GET /receivables/documents/{documentId}/allocations`): table: allocation id, counterpart document, date, allocated amount (document currency), status; link opens `GET /receivables/allocations/{id}` detail (header + lines, exact decimals, approver). Suggestion panel (`allocation-suggestion`): shows the server's proposed pairing as a read-only list labelled "Suggestion only: nothing is allocated"; no Apply button until a write route exists.

## 2. Credit-limit warnings and credit/debit notes (read; PROPOSED contract)
A warning strip in the customer document editor header when the server returns warnings; list screen only after `GET /receivables/credit-limit-warnings` exists. No screen specified now beyond the strip text pattern (code + translated message); marked MISSING-CONTRACT.

## 3. Inter-branch clearing balance report
Parameters: from `S`, to `S`, accounts multi-select (1..20 distinct accounts; NEW SHARED COMPONENT REQUEST (Cloud-owned, packages/ui): MultiSelectPicker; fallback = `SearchPicker` L adding to a removable `DataTable` list). Result: per account and currency a card or row: total (4 decimals), `netsToZero` badge (text + icon: "Nets to zero" / "Does not net to zero"), expandable per-branch net rows; `noActivityAccounts` listed collapsed; `partialScope` banner "not a company total". Report-only banner "No posting, no mapping stored". DS-01 pattern applies; width `operational`.

## 4. Acceptance
No allocation can be created from this UI; amounts exact strings; row order is the contract order (no client re-sorting; `netsToZero:false` is a text-and-icon badge only); permission-denied hides existence of branches the caller lacks; both locales and three sizes.
