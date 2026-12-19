# Independent review record: Q-I1 desktop gate e2e fake (`local/q-i1-desktop-gate-e2e`)

* **Pull request:** none (integration-branch candidate `local/q-i1-desktop-gate-e2e`; no PR)
* **Head SHA reviewed (full 40 characters):** a4cbd0f337b758b71f5816b345df4656bead2b7d
* **Reviewer context:** separate Local agent, Claude Sonnet, not the author (author: agent C). Prompt summary: full diff against integration head 00329f83 (the merge base equals it); verify the diagnosis (the fake Tauri invoke returned undefined for get_backend_origin), that the gate and product logic are unchanged, that the fake models a configured installation, that no spec loses first-run coverage, that nothing is skipped or relaxed and no protected file is touched; rerun the full Playwright smoke suite, typecheck and check-qa.
* **Scope read:** `git diff origin/feature/batch-1-2-cloud...a4cbd0f337b758b71f5816b345df4656bead2b7d`: 2 files, src/frontend/e2e/mockApi.ts (one install line) and docs/evidence/queue/Q-I1-STATUS.md; BackendAddressGate.tsx, desktopBackend.ts, backendAddressGate.test.tsx, src/desktop/src-tauri/src/lib.rs (get_backend_origin, line 30) read for the contract.
* **Checks run (commands and results):**
  1. Diagnosis: BackendAddressGate (desktop only) calls readStoredBackendOrigin, which does `(await invoke("get_backend_origin")) ?? null`; a null answer sets state "ask" (first-run address dialog), a string calls configureApiBaseUrl and renders the app. The Rust command returns Option of String. The old fake `invoke: async () => undefined` therefore always produced the first-run dialog. Diagnosis is correct and the gate is unchanged (the diff touches no product file).
  2. Baseline reproduced: I restored the integration copy of e2e/mockApi.ts and ran e2e/parity.spec.ts alone: 15 failed, 14 passed (the author's parity count of 15 of the 31); then restored the candidate (worktree clean).
  3. Candidate: own `npm ci --offline` (node_modules/@hasm/ui resolves inside my worktree); `npm run typecheck` (all workspaces incl. e2e): 0 errors; `node tools/verify/check-qa.js`: check-qa OK; full `npx playwright test` (smoke suite): 344 passed, 0 failed, 0 skipped (4.1 minutes).
  4. Fidelity of the fake: it answers only get_backend_origin, with the mock API origin (http://127.0.0.1:9, the origin the page routes already intercept), and returns undefined for every other command exactly as before. That matches a configured installation as seen by the gate. The real native layer validates origins (HTTPS rules, validateBackendAddress, build.rs allow-list), so a plain-http loopback origin is a test-only stand-in; the gate does not re-validate a stored origin on read, so the fake exercises the same code path.
  5. Weakening check: no spec file, no expected count, no skip, no config and no protected file (tools, workflows, CODEOWNERS, policy JSON) is in the diff; no test.skip or test.fixme was added.
  6. First-run coverage: no e2e spec asserts the first-run dialog (a search of e2e, e2e-qa, e2e-geometry and e2e-fullstack for backend-address, get_backend_origin and set_backend_origin finds only the fake itself). The first run is covered by backendAddressGate.test.tsx (unit: null answer shows the dialog, stored origin passes, change-server flow). Before this change the desktop e2e flows ran only incidentally behind the dialog, so no e2e coverage is lost, but none existed.
  7. Privacy: no account name or home path in the diff.
* **Findings:** 0 Critical, 0 High, 0 Medium, 2 Low.
  * **Low L1:** no Playwright test for the desktop first run (dialog shown when the native layer returns null; app shown when it returns an origin). The fake now has a hook point (a mode with a null answer) that would make it a cheap e2e; the unit tests cover the logic, so this is a gap in layered evidence, not in logic.
  * **Low L2:** the fake origin is plain http while the real native layer accepts only validated HTTPS origins (loopback aside); the fake is not a model of the origin validation, which stays covered by backendAddress unit tests. Worth a one-line comment in mockApi.ts.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted CI; the native Windows/Tauri build and a real desktop first run (no native evidence); real-backend smoke; geometry and e2e-qa suites (not in the touched path, not rerun).
* **Verdict:** approve

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none required: no UI effect (a test fixture and a status document only)
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable, no UI effect
* **Measured values (gates G1 to G8 of docs/DESIGN-FIDELITY-DOD.md, rechecked by the reviewer):** not applicable, no UI effect
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** browser (mock) e2e only; no native or real-backend evidence is claimed
* **Design verdict:** design gate closed (no UI effect)
