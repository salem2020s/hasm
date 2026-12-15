# FXQ-6 resolution: reuse the existing catalogue codes (D-663; supersedes the FXQ-6 row of `0082-FX-RESOLUTIONS.md` where it names `company.fx.rates.enter/.confirm`)

The row named four invented codes. The catalogue (D-639, D-642, `PermissionCatalog.cs`) already holds the matching codes; no duplicate alias is created.

| Duty in 0082 | Existing code (class) | Note |
|---|---|---|
| enter a sourced rate | `company.exchangerates.create` (ordinary, Company) | the maker |
| confirm a CLOSING rate (independent) | `company.exchangerates.closing.approve` (privileged by action) | the checker; DB enforces decider differs from enterer |
| request / approve a revaluation run | `company.fxrevaluation.request` (ordinary) / `.approve` (privileged) | slices (d)/(e), not 0082 |
| propose a monetary classification | `company.fxclassification.configure` (privileged resource) | the maker of `fx_account_classification` |
| approve a classification | NONE exists | maker-checker in 0082 (approver differs from proposer) needs a distinct approval code: PROPOSED separately below |
| confirm a SPOT or ESTIMATED rate | NONE exists (`closing.approve` names closing) | see proposal; until decided the application refuses spot/estimated confirmation (fail closed) |

## Separate proposal (own review; NOT applied; protected file `PermissionCatalog.cs` untouched)
- `company.fxclassification.approve`: Company scope, privileged by action (Approve), in NO preset, Company Administrator not widened, catalogue-only; needs a new test pin next to `company.fxclassification.configure` (the existing pin `Of("company.fxclassification.")` equals one code and the `company.fx*` allow-list test would change).
- `company.exchangerates.spot.approve` (alternative: widen the meaning of `.closing.approve`, not proposed): same class, only if the owner wants independent confirmation of spot/estimated rates by a separate duty.
- The owner decides whether these are wanted at all (D-096: when in doubt privileged, fail closed). Until then the 0082 application slice must refuse classification approval and spot/estimated confirmation. No SQL depends on these codes (the database only checks decider differs from enterer/proposer), so 0082 bytes are unchanged.

## Resolve code
`company.reservations.resolve` (owner-authorized catalogue-only addition, subject to independent security review): draft patch `RESERVATIONS-RESOLVE-CODE.patch.draft` (sha256 882fd9e93936d4006e8d3e86b390438e9b93c78ade9852240f9da5770dd1c8e6, 13148 bytes). It adds the `Resolve` action (appended to the enum, no renumbering), the code on the existing Warehouse-scope `company.reservations` resource, privileged through `PrivilegedPermissions`, excluded from the Company Administrator via `PermPrereqCodes`, and updates the pinned tests (`AccessModelTests` no-preset list; `PrivilegedAccessTests` privileged table, exact reservations code set (3 -> 4 codes), no-preset list). The catalogue grows by one code; the Company Administrator seed pin (148) is unaffected because the code is excluded. The patch was produced from a scratch edit that was reverted; the targeted unit tests were attempted but produced no output, so they are NOT VERIFIED. Not applied; needs the independent security review and the lead's protected-file handling.
