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
| `company.reportdesigner.design` / `.run` / `.share` | Company | privileged resource (Q-RPT-005, D-637, PRESET-MATRIX A8) | D-642 | M25 M-B, M26 designer; run also needs the base report's permission |
| `company.commercialdocs.flow` | Branch | ordinary | D-642 | M21/M16 document flow |
| `company.cheques.register` (ordinary) / `.transition` (PRIVILEGED until Q-CASH-007 is decided, D-096; settling or returning has a money effect and no approve code exists) | Branch | see left (any grant owner AUTH, Q-CASH-007) | D-642 | M23, M27 cheque write screens (names per the D-637 answer to Q-CHQ-4) |
| `company.recurring.create` / `.update` / `.skip` | Company | privileged | D-642 | M25 M-A template admin (update = edit, pause, resume; skip = one cycle) |
| `company.allocations.view` / `.allocate` / `.unallocate.request` ordinary, `.unallocate.approve` privileged | Branch | see left | D-637/D-638 | M21 M-D, M23 |
| `company.documentreports.export`, `company.numbering.export`, `company.reconciliation.export`, `company.stocktracking.export` | see D-638 | see D-638 | D-638 | M16/M17 exports |
| `company.recurring.view`, `.retry`; `company.printtemplates.design/publish/retire/print`; `company.reconciliation.import/match/review/acknowledge` | | | existing | M12 |

## Names Local used that are not final (only those found on the Local branch; no other provisional name is invented)

| Local name found | Use instead |
|---|---|
| `company.fx.rates.enter` | `company.exchangerates.create` (existing) |
| `company.fx.rates.confirm` | `company.exchangerates.closing.approve` |
| `company.imports.approve` (M19 M-A temporary boundary) | `company.migration.analyze` |
| `company.receivables.view` as export boundary (M17) | stays; no dedicated export code decided (Q-RPT-003) |
| `company.reportdesigner.*` (file-local list) | identical strings, now in the catalogue |
| per-family print (M21): none created | Local: use the existing `company.printtemplates.print` plus the family's view code; no code needed (Q-RPT-003: not created now) |
| document flow | `company.commercialdocs.flow` |
| cheque stop payment, settle approval, cheque policy configure/approve | no code: Q-CHQ-3/4/5 are open owner questions; Local models these as gated (fail closed) and requests the code in `CLOUD-REQUESTS.md` |
| other cheque write names | Local: use `company.cheques.register` / `.transition`; no other cheque code needed |
| recurring template admin | Local: use `company.recurring.create` / `.update` (pause, resume) / `.skip` |

## Not created (blockers)

- Any Q-FX-006 code (exchangeability, several official rates): OPEN owner question; no harmless generic name exists.
- Bank reconciliation close, reject, reopen: V-36/V-37 design is OPEN (Cloud design first); `company.reconciliation` is already a privileged resource, so a later code is classified on creation.
- Cheque policy approval and cheque management wrapper names: Q-CHQ-4/Q-CHQ-5 OPEN.
- `company.reservations.override`: never (Q-R7).
- Per-family print codes (Q-RPT-003) and cheque stop, settle-approve, create, cancel and policy codes (Q-CHQ-3/4/5): not created, see above.
- A dedicated receivables or payables open-items export code: not decided (see table).

## Rules for Local

Use the final code strings only; never add a code to the catalogue; a new need goes to `CLOUD-REQUESTS.md`. Test-only grants use the catalogue's `Member(...)` helpers once the code exists in the base (merge of `claude/perm-prereqs` and this branch is the lead's act).
