# Independent review record

* **Pull request:** #681
* **Head SHA reviewed (full 40 characters):** c4e4ad4f6186fb577414c0e087ffd1c377376d3a
* **Reviewer context:** separate Claude agent (Sonnet 5.5 family), fresh worktree, not the author's context; prompt: full-diff review of PR 681 (tests and docs only: specs E2E-010 and E2E-011, E2E-FULLSTACK.md rows), check non-vacuous assertions, doc accuracy, isolation, no secrets, rerun both specs.
* **Scope read:** full diff origin/main...head (merge base 233904f4): docs/E2E-FULLSTACK.md, e2e-010-stock-posting.spec.ts, e2e-011-backup-surface.spec.ts; backend route registrations (grep for backup/restore/retention) and the insufficient_stock source in InventoryCostingService.cs.
* **Checks run (commands and results):** git diff --name-only (3 files, only docs and two new specs; no production, workflow, config or protected file); grep of MapGroup/Map* for backup|restore|retention in src (only /api/v1/company/attachment-retention, which is attachment retention, no backup or restore route); grep for insufficient_stock (enforced in InventoryCostingService.cs lines 261 and 378); E2E_CHANNEL=chrome bash scripts/e2e-fullstack/run.sh --grep 'E2E-010|E2E-011' (isolated disposable cluster in a private namespace, not 5432): 2 passed (7.4s and 27.1s, whole run 1m30s including builds).
* **Findings:** (Low) docs/E2E-FULLSTACK.md E2E-011 row says the API exposes no "retention route"; an attachment-retention route exists (it is not a backup retention route); wording should say backup retention. (Low) e2e-010 spec line "expect(status).toBeTruthy()" after approval is weak for an enum that could be 0, though the later comparison against the approved status and the 409 refusal give the real coverage. (Low) E2E-011 is a negative-surface probe: a 404 would also come from a mistyped guessed path, so it proves only absence of those twelve guessed paths, which the doc states honestly; backup absence itself was confirmed by my grep. Mutation reasoning: without the insufficient_stock enforcement the posting would return 200 and the 409 assertion fails; a second reversal that succeeded fails the already_reversed 409 assertion; balance, ledger total of 1 and not_posted checks catch a partial write. Data isolation: fiscal year 2032, codes E2E10*, logins e2e.stock* are unique among specs (grep) and the cluster is disposable per run. No secrets (test-only passwords for disposable users, same pattern as earlier specs). None fixed or required.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** CI on the exact head (not checked by me); mutation runs against modified production code were reasoned, not executed; the full e2e suite runtime against its cap (only the two specs were run, adding about 35s).
* **Verdict:** approve

## Design fidelity
* **References inspected:** no UI effect: tests and documentation only, no visible screen, component, token or UI string changes; design gate not applicable.
* **Requirement checklist:** not applicable
* **Side-by-side image paths:** not applicable
* **Measured values:** not applicable
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** real backend (disposable PostgreSQL, real API) for the two specs, executed by me; native Windows/Tauri NOT VERIFIED and not claimed.
* **Design verdict:** design gate closed (no UI effect)
