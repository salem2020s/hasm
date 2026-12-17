# Local lead: consolidated owner questions (2026-12-17)

Each question is recorded once. The affected item stays fail-closed or parked, and independent work continues. Answers can be given in one line per question.

| # | Item | Question | Local recommendation | Until answered |
|---|---|---|---|---|
| OQ-L1 | RP-06 (`feature/pg-template-db` @ af5826bbf) | Revive the PostgreSQL template-database provisioner seams? They touch the protected `backend.yml` registry and test infrastructure. | Archive only, unless PostgreSQL test time becomes a blocker. Reviving needs a protected CI change. | branch retained, nothing recovered |
| OQ-L2 | RP-15 (`scripts/ops/merge-only-check.js` and about 35 Local SDK/launcher branches) | Keep the merge-only check, or reject it together with the Local SDK/launcher chain? | Reject. The owner directive forbids new launchers, bridges and orchestration, and nothing current depends on the script. | branches retained |
| OQ-L3 | HYG6 / revised register (Q-H2) | Authorize deletion per approval group, in the exact rows and hashes of the revised register once Cloud has reviewed it. | Authorize group by group. The backup bundle is verified (HYG8-BUNDLE-VERIFICATION). | nothing deleted |
| OQ-L4 | Q-C6 / R3-R4 (transition section 7, items 3-4) | Harness allowlist or preset decision so that `company.sales.view` / `company.purchasing.view` / `company.printtemplates.design` can be exercised end to end. | Owner decision. PermissionCatalog and presets are owner-reserved. | the affected E2E paths stay NOT RUN |
| OQ-L5 | Recurring tick activation (Q-L17 `78a02162cd04`) | Activate the tick? It is wired OFF by default (`Recurring:Scheduler:Enabled`); activation also needs a system actor user id and a production document factory, neither of which exists. The retry route stays 501 (D-663). | Activate only after Cloud review, PostgreSQL validation and a document-factory decision. | registered, OFF; creates nothing even if enabled |

| OQ-L6 | UI-MOD-BATCH-1 reservation (Codex, `messages*.ts`, `src/frontend/**` hot files, api-client `index.ts`) | Release the hot files to Local (Codex is unavailable) so the held work can land: the lwb1 registration and `ops()` (`local/q-l14-held-ui-mod`), the D-310 error texts (Q-L18), and the C1/C2 registry rows. | Release `messages*.ts`, `screenRegistry.tsx` and api-client `index.ts` to Local for the cleared items only; Codex keeps `packages/ui/**`, `app.css` and `WorkspaceFrame`. Cloud is preparing the same question; one answer covers both. | held parts parked; failing `messages.test`/`errorCodes` tests stay as on the integration head |
| OQ-L7 | WebView2 cache from native test runs in the real `%LOCALAPPDATA%\com.hasm.desktop\EBWebView` (finding on Q-L16) | Remove it? It is the app's own cache from the Q-L4/Q-L16 smoke runs; no server address or draft was written. | Remove it; future runs get real isolation (request Q-L16-5). | left in place |

Items that need owner-side execution, already recorded by Cloud and not repeated here: the Q-C4 protected package, the vite lockfile PR to `main`, and the N-2/N-3 design decisions.
