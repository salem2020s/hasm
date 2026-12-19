# LW-V4 / MASTER-04 evidence (observed only)

Machine: owner's WSL HASM-Worker (Linux 6.18 WSL2), user <user> (not root). Branch local/cli-master-04. Base dc476ca7553e110cb2f62d70f3d88d440832bc98. Validation head: the commit that adds this file's final version (code unchanged since 1210cb3de7ed3d4f160ae896c7229b4592c6fde8; the final validation below ran on 1210cb3).
Dependencies: `npm ci` in src/frontend (exit 0, locked versions).

## Executed (final run on 1210cb3)
| Command | Result |
|---|---|
| `npm --prefix src/frontend run typecheck` (all workspaces + e2e) | exit 0, no errors |
| `npm --prefix src/frontend test` | web: 194 files, 3071 passed, 7 FAILED; api-client: 7 files, 151 passed; ui: 26 files, 454 passed. Exit 1 because of the 7 failures below |
| `npm --prefix src/frontend run build` | exit 0 (built in 0.65 s; chunk-size warning only) |
| `node tools/verify/check-qa.js` | "check-qa OK", exit 0 |
| `playwright test -c playwright.fullstack.config.ts --list --grep E2E-LWV3-` with a DUMMY state file (discovery only, no backend, no request) | "Total: 42 tests in 7 files": assistance-learning 5, cascading-menu 6, operations 5, reports-denials 7, reports-documents 5, reports-operational 6, reports-stock-receivables 8 |
| Targeted: `npm --prefix src/frontend/packages/api-client run test -- src/lw` | 3 files, 29 passed |
| Targeted: `npm --prefix src/frontend/apps/web run test -- src/pages/Lw16/aggregation` | 1 file, 46 passed (includes 28 cases proving the LW route table accepts every screen and export path the existing kit specs build) |
| Targeted: `npm --prefix src/frontend/apps/web run test -- src/pages/Lw26/bank-workbench/statementImport.test.tsx` | 1 file, 17 passed |
| Allowlist check of `git diff --name-only dc476ca75..HEAD` against LW-V4-ALLOWLIST.txt | 24 paths at 1210cb3 (28 with the final evidence files), all inside; 0 modified existing files (all new) |

## The 7 failing web tests are PRE-EXISTING
Same 7 tests fail on an exported copy of the base commit dc476ca75 (`git archive`, same node_modules; `vitest run src/messages.test.ts src/errorCodes.test.ts src/mobileFormsCss.test.ts`: 7 failed, 30 passed): errorCodes.test.ts x5 (backend service codes without translations), mobileFormsCss.test.ts x1 (stylesheet contract; this branch changes no CSS), messages.test.ts x1 ("defines every literal translation key used by the screens").
messages.test.ts difference, stated exactly: at base it lists 30 missing keys (existing Lw16 catalog keys not merged into messages.ts); at head 49. The 19 extra keys are the literal keys of the two new catalogs (lwb1.agg.scope.full/partial, 17 lwb1.bankimport.*), each defined in AR and EN in messages.lwb1.aggregation.ts / messages.lwb1.bankimport.ts. They disappear with the catalog merge (CLOUD-REQUESTS row 5), like the 30 existing ones.

## Reviews (independent agents, read-only, full diff dc476ca75..HEAD)
* Review 1 (Sonnet, hasm-reviewer): 0 Critical, 2 High (H1 stale preference store in learning spec, H2 lost route after openEnglish), 3 Medium (M1 second "?" bypass in matchLwPath, M2 aggregation export could not reach the server's 501, M3 rejected file left in the chooser), 3 Low. All High and Medium FIXED (commit 49c5564); L2 (GUID regex) fixed; L1 (display-only can() replaces the form, same as the kit's ReportScreen) kept; L3 was a scope note.
* Review 2 (Sonnet, hasm-reviewer): 0 Critical, 0 High, 1 Medium (specs depended on a base currency set by e2e-010/013) FIXED with an idempotent ensureBaseCurrency (same route and guard as e2e-010); Low: MFA step-up text added + test, exact 429 test; 403 mfa_enrolment_required needs a kit change (CLOUD-REQUESTS row 9); always-501 export buttons kept deliberately (show the real gated answer). Commit 1210cb3.
No review record file is written by Local (Cloud owns the independent review and its record).

## NOT RUN (with reason)
* Real-backend E2E of all 42 E2E-LWV3- scenarios (and `smoke`, `all`): N-1. Every listed scenario is NOT RUN; nothing about real-backend behaviour is claimed.
* Statement import 200/201/409/413/415/501 against a backend: not reachable with seedable codes (`company.reconciliation.import` is not allowlisted); covered only by fake-transport component tests.
* Screenshots, three-size browser evidence, design-fidelity evidence, qa:screens, test:geometry: the screens are not registered (Cloud wiring); not claimed.
* Tauri compilation/build check: not run; no desktop code changed and nothing is wired; Cloud runs it after integration.
* PostgreSQL: not used.
