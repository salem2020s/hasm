# Independent review record: local/q-l25-drafts-engine (offline-drafts engine pin tests; delta beyond Q-L16)

* **Pull request:** none (integration candidate `local/q-l25-drafts-engine`, reviewed against `origin/feature/batch-1-2-cloud` @ ad2ff361a0abdec232961a50cbc90883f6c3e3cb; it merges `local/q-l16-desktop-drafts` @ 6acf48d7e, which is reviewed separately in `q-l16-desktop-drafts-local-review-2026-12-17.md`)
* **Head SHA reviewed (full 40 characters):** 99b450de9b4f4b3e8aee01c54dcf31c7819f32f9
* **Reviewer context:** separate Local agent, Claude Opus 5.5, not the author (Local independent review, owner directive 2026-12-17).
* **Scope read:** the delta `local/q-l16-desktop-drafts (6acf48d7e)..99b450de9`: two test files `src/frontend/apps/web/src/desktop/drafts/draftTransport.test.ts` and `syncEngine.test.ts`, `docs/evidence/queue/Q-L25-STATUS.md`, row Q-L25-1 in `CLOUD-REQUESTS.md`; the other delta files are integration-branch documents brought in by the merge (identical to the integration head). For the pins: `syncEngine.ts` line 126 (`delayFor`), `OfflineDraftModel.cs` and `CommercialDocumentService.cs` code constants. `git merge-tree --write-tree` of the head with the integration head: clean, 0 deletions; no production source, no protected path, no Codex-owned file in the delta.
* **Checks run (commands and results):** (1) explicit-refspec fetch; head as briefed; `git merge-base --is-ancestor` confirms Q-L16 head 6acf48d7e is contained. (2) Scratch worktree at the head (node_modules from the offline install of an identical package-lock): `npx vitest run src/desktop/drafts` in `apps/web`: 5 files, 117/117 passed (author: 117). (3) Mutation: `delayFor` cap widened (`Math.min(maxMs * 100, ...)`): exactly 1 test fails ("the backoff cap binds ..."), restored afterwards. (4) `npx tsc -p apps/web/tsconfig.json --noEmit`: no output, exit 0.
* **Findings:** Low L1, `draftTransport.test.ts` "Q-L25 server-code pins": the pin greps backend source text for the code strings; it proves existence, not that the server emits them on the mapped path. Follow-up: acceptable as a drift alarm; the real-backend E2E is the proof. Low L2: the "dry run network failure keeps maybeDelivered=true" behaviour is pinned as a conservative decision; it freezes a draft that was never sent (only fork continues). Follow-up: confirm the UX decision when the engine is wired (Q-L16-2). Low L3: `CLOUD-REQUESTS.md` row append is the expected docs conflict. No Critical, High or Medium finding.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** full web vitest and production build (not run by me; the author reports 7 pre-existing failures identical to the integration head); Playwright, Tauri build and the real backend; the engine stays unwired in the shell.
* **Verdict:** approve

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** not applicable: no UI effect (test files only).
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable (no UI effect).
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable (no UI effect).
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable (no UI effect).
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source unit tests only.
* **Design verdict:** no UI effect: test-only.
