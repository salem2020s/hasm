# Permission codes for Local's LW-M21..LW-M27 (decisions D-639 and D-642)

Source of truth is `PermissionCatalog.cs`. All codes below are CATALOGUE ONLY: in no preset role, Company Administrator not widened, NOT enforced by any route or service yet. Local uses them for in-memory models, tests (test-only grants), screens' capability gating and contract text; a grant to a real role needs the owner's exact-hash authorization (D-254). Privileged means MFA-privileged per `PrivilegedAccess` (D-096).

## Final codes by milestone

| Final code | Scope | Class | Decision | Milestone / use |
|---|---|---|---|---|
| `company.migration.analyze` | Company | privileged | D-639 | M19 M-A analysis route |
| `company.migration.prepare` / `.approve` / `.apply` / `.accept` | Company | privileged | D-642 | M24 duties (D-578 matrix) |
| `company.migration.profile.request` / `.approve` | Company | privileged | D-642 | M24 duty-profile change (requester differs from approver) |
| `company.reservations.view` / `.create` / `.release` | Warehouse | ordinary | D-639 | M19 M-C; no override code exists (Q-R7) |
| `company.exchangerates.closing.approve` | Company | privileged (Approve) | D-639 | M19 M-B closing-rate confirmation |
| `company.fxrevaluation.request` | Company | ordinary | D-642 | M19/M23/M27 FX run maker |
| `company.fxrevaluation.approve` | Company | privileged (Approve) | D-642 | FX run checker |
| `company.fxclassification.configure` | Company | privileged | D-642 | FX account classification (F7) |
| `company.backdatedposting.override` | Company | privileged | D-639 | back-date override (Q-ACC-008); never bypasses a closed period |
| `company.reportdesigner.design` / `.run` / `.share` | Company | ordinary | D-642 | M25 M-B, M26 designer; run also needs the base report's permission |
| `company.stockdocs.print` / `company.stocktake.print` | Warehouse | ordinary | D-642 | M21 per-family print |
| `company.cashtransfers.print` | Branch | ordinary | D-642 | M21 per-family print |
| `company.commercialdocs.flow` | Branch | ordinary | D-642 | M21/M16 document flow |
| `company.cheques.create` / `.cancel` / `.settle` | Branch | ordinary | D-642 | M23 M-B/M-C, M27 cheque screens |
| `company.cheques.stop` | Branch | privileged | D-642 | outgoing stop payment (Q-CHQ-3/Q-CASH-006 OPEN) |
| `company.recurring.create` / `.update` / `.skip` | Company | privileged | D-642 | M25 M-A template admin (update = edit, pause, resume; skip = one cycle) |
| `company.allocations.view` / `.allocate` / `.unallocate.request` ordinary, `.unallocate.approve` privileged | Branch | see left | D-637/D-638 | M21 M-D, M23 |
| `company.documentreports.export`, `company.numbering.export`, `company.reconciliation.export`, `company.stocktracking.export` | see D-638 | see D-638 | D-638 | M16/M17 exports |
| `company.recurring.view`, `.retry`; `company.printtemplates.design/publish/retire/print`; `company.reconciliation.import/match/review/acknowledge` | | | existing | M12 |

## Old or provisional Local names to final codes

| Local name (old / provisional) | Final code |
|---|---|
| `company.fx.rates.enter` | `company.exchangerates.create` (existing; the maker) |
| `company.fx.rates.confirm`, `company.exchangerates.confirm` | `company.exchangerates.closing.approve` |
| `company.fx.revaluation.request` / `.approve` | `company.fxrevaluation.request` / `.approve` |
| `company.fx.classification.*` | `company.fxclassification.configure` |
| `company.imports.approve` (M19 M-A temporary boundary) | `company.migration.analyze` |
| `migration-analyst` preset | not a code; system 0049 draft, unauthorized (D-640) |
| per-family print: `company.printtemplates.print` as temporary | `company.stockdocs.print`, `company.stocktake.print`, `company.cashtransfers.print` (the template-level `company.printtemplates.print` stays) |
| document flow: commercial view plus per-type view (temporary) | `company.commercialdocs.flow` once wired |
| `company.receivables.view` as temporary export boundary (M17) | stays final for open-items/ageing export: no dedicated receivables export code created (Q-RPT-003 unresolved; a record of "final" is Cloud's) |
| cheque write: `company.cheques.write`, `.register`, `.deposit`, `.collect`, `.return` | `company.cheques.create`, `.cancel`, `.settle` (deposit, collect, return are settlement transitions) |
| cheque stop payment | `company.cheques.stop` |
| recurring template admin: `company.recurring.manage`, `.pause`, `.resume` | `company.recurring.create` / `.update` (pause and resume are updates) / `.skip` |
| `company.reportdesigner.*` (file-local `ReportDesignerPermissions`) | identical strings, now in the catalogue |
| `company.migration.profile.*` | identical |

## Not created (blockers)

- Any Q-FX-006 code (exchangeability, several official rates): OPEN owner question; no harmless generic name exists.
- Bank reconciliation close, reject, reopen: V-36/V-37 design is OPEN (Cloud design first); `company.reconciliation` is already a privileged resource, so a later code is classified on creation.
- Cheque policy approval and cheque management wrapper names: Q-CHQ-4/Q-CHQ-5 OPEN.
- `company.reservations.override`: never (Q-R7).
- A dedicated receivables or payables open-items export code: not decided (see table).

## Rules for Local

Use the final code strings only; never add a code to the catalogue; a new need goes to `CLOUD-REQUESTS.md`. Test-only grants use the catalogue's `Member(...)` helpers once the code exists in the base (merge of `claude/perm-prereqs` and this branch is the lead's act).
