# Local lead: consolidated owner questions (2026-12-17)

Each question is recorded once. The affected item stays fail-closed or parked, and independent work continues. Answers can be given in one line per question.

| # | Item | Question | Local recommendation | Until answered |
|---|---|---|---|---|
| OQ-L1 | RP-06 (`feature/pg-template-db` @ af5826bbf) | Revive the PostgreSQL template-database provisioner seams? They touch the protected `backend.yml` registry and test infrastructure. | Archive only, unless PostgreSQL test time becomes a blocker. Reviving needs a protected CI change. | branch retained, nothing recovered |
| OQ-L2 | RP-15 (`scripts/ops/merge-only-check.js` and about 35 Local SDK/launcher branches) | Keep the merge-only check, or reject it together with the Local SDK/launcher chain? | Reject. The owner directive forbids new launchers, bridges and orchestration, and nothing current depends on the script. | branches retained |
| OQ-L3 | HYG6 / revised register (Q-H2) | Authorize deletion per approval group, in the exact rows and hashes of the revised register once Cloud has reviewed it. | Authorize group by group. The backup bundle is verified (HYG8-BUNDLE-VERIFICATION). | nothing deleted |
| OQ-L4 | Q-C6 / R3-R4 (transition section 7, items 3-4) | Harness allowlist or preset decision so that `company.sales.view` / `company.purchasing.view` / `company.printtemplates.design` can be exercised end to end. | Owner decision. PermissionCatalog and presets are owner-reserved. | the affected E2E paths stay NOT RUN |
| OQ-L5 | Recurring tick driver activation (Q-L17) | Activate the Q-L2 tick driver in production? It is wired disabled by default; the retry route stays 501 (D-663). | Activate only after Cloud's PostgreSQL validation and review. | registered, disabled |

Items that need owner-side execution, already recorded by Cloud and not repeated here: the Q-C4 protected package, the vite lockfile PR to `main`, and the N-2/N-3 design decisions.
