# Independent review record

* **Pull request:** #357 (feature/g7-flow-mode-screen, Draft)
* **Head SHA reviewed (full 40 characters):** f1de3a8a8d9e6b4dbbbc2729e59b69da04bd9258
* **Reviewer context:** separate agent (Claude, Anthropic model family, Opus), read-only detached worktree, not the author's context. Prompt: independent adversarial review (frontend security/isolation, accounting-policy UI correctness) of the FULL diff `git diff origin/main...origin/feature/g7-flow-mode-screen` (merge base bc6c359e).
* **Scope read:** the full diff (10 files: FlowModePolicy.tsx, messages.flowmode.ts, messages.ts, App.tsx, api-client index.ts and test, flowMode.test.tsx, e2e/flow-mode.spec.ts, e2e/mockApi.ts, docs/DECISIONS.md) against the backend contract in src/backend/Hasm.Api/Company/FlowModePolicyEndpoints.cs, Hasm.Infrastructure/FlowMode/FlowModePolicyService.cs, FlowModeModel.cs, FlowAnchorLock.cs; components.tsx errorText/fieldErrors, messages.errors.ts, errorCodes.test.ts; docs/PHASE-UI-1.md permanent UI standard; Notes.tsx conflict pattern; AttachmentRetention.tsx tab precedent.
* **Checks run (commands and results):**
  - `npm ci`; `npm run typecheck` (all workspaces + e2e): pass.
  - `npm test` (src/frontend): 81 files / 1661 tests, 3 / 107, 12 / 219: all pass.
  - Mock Playwright `flow-mode.spec.ts` with a temporary untracked config (executablePath /opt/pw-browsers/chromium, deleted afterwards): 8/8 pass (web+desktop, ar+en). Port 4173 comes from the shared playwright.config.ts (same as every other mock spec; single webServer, one worker): no collision.
  - Mutations (reverted, tree clean): (a) page key dropped: 5 tests fail (killed); (b) epoch check after the action in `run` removed: 1 fails (killed); (c) epoch check in the `run` catch removed: 1 fails (killed); (d) epoch check in `loadAll` removed: survives (equivalent under the per-company key, setState on an unmounted instance is a no-op); (e) epoch check in `reloadSelected` removed: survives (same reason); (f) key reduced to company only (user id dropped): survives, no user-switch test.
  - `git ls-files | tr A-Z a-z | sort | uniq -d`: none. `node tools/roadmap/generate.js`: no drift. `node tools/verify/check-docs.js`: pass.
  - main's ci-guard.js (copied from origin/main, CI_CHANGE_APPROVED unset): `--base bc6c359e` pass; `--base origin/main` reports removed test classes/counts only because the branch lacks main's newer tests (stale branch, resolved by merging main).
  - `git merge-tree HEAD origin/main`: CONFLICT in docs/DECISIONS.md (main appended D-318 at the same place as D-321).
  - Hosted: check-runs on the head: total_count 0; Actions runs for the head: 0; PR 357 mergeable=false, mergeable_state=dirty. `node <main's verify-head.js> --pr 357 --expect-sha f1de3a8...`: FAILED (every required check: 0 runs).
* **Findings:** 1 Medium (open), 6 Low, plus a process gate; details below.
  - **Medium** src/frontend/apps/web/src/messages.flowmode.ts:26 and :65 (`fm.conflict`), with FlowModePolicy.tsx:96 and :210: on 412 the text says "The latest version was reloaded; review it and try again" (AR: "أُعيد تحميل آخر نسخة"), but nothing is reloaded: the stale draft (status, revision, decision data) stays on screen until the user presses Reload. The user is told that a stale status is current (e.g. a draft already approved, rejected or cancelled elsewhere still shows Submit/Approve). Fix: word it like notes.conflict ("changed elsewhere; reload it, your unsaved changes will be lost") or actually reload. Resolution: open.
  - **Low** FlowModePolicy.tsx:210: the Reload button calls `load()` directly and discards unsaved input without the unsaved guard (acceptable once the text warns, as in Notes).
  - **Low** FlowModePolicy.tsx:142/97: a server field refusal of the rejection reason (`reason`/`reason_required`) is shown on the draft's read-only Reason field, not on the closed reject dialog (reachable only with control characters).
  - **Low** FlowModePolicy.tsx:157: `modesText` shows "Direct" for an impossible none-mode row instead of a neutral text.
  - **Low** flowMode.test.tsx: no user-switch (same company, different user) isolation test (mutation f survives); the D-236 shell unmount covers it today.
  - **Low** e2e/mockApi.ts: the mock applies the independence rule to reject (the server does not), allows cancel from any status, and returns the stale ETag on PUT; does not affect the asserted flows.
  - **Low** Save/Cancel sit inside the "Policies and drafts" panel, not outside the tab panels (PHASE-UI-1 line 43); the History tab is a read-only list and the same layout is precedent in AttachmentRetention; dirty/invalid tab indicators are present.
  - **Process (gate, not a code defect)**: PR not mergeable (DECISIONS.md conflict D-318 vs D-321; keep both, D-318 before D-321); no CI has run on the head; verify-head fails.
  - Verified correct: endpoint paths, `{policies}`/`{drafts}` unwrapping, field names, If-Match on PUT/submit/approve/reject/cancel (not on create), status names, button visibility matches server transitions (edit/submit: draft + configure; cancel: draft or submitted + configure; approve/reject: submitted + approve), "both" never selectable (disabled radio, offered only for an existing both draft, ack sent only for both), inert banner and approval texts say nothing is activated, server refusals shown verbatim by code (approver_not_independent, both_modes_requires_reconciliation_evidence etc. all have AR+EN via fm.error.* or shared messages.errors.ts; errorCodes.test.ts scans the service literals), permission checks only gate visibility.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted CI (no runs exist on the head because the PR is in conflict); Tauri compilation; manual visual review.
* **Verdict:** request changes

## Resolution (author, validated against head f1de3a8a8d9e6b4dbbbc2729e59b69da04bd9258; fixes in the following commit)

* **Medium (fm.conflict wording / stale screen): fixed.** After a 412 the screen is marked stale: Save, Discard, Submit, Approve, Reject and Cancel are disabled until the user reloads, and the text now says the view is out of date, that no action can be taken and that reloading discards unsaved text. Test: the 412 edit test asserts the disabled buttons.
* **Low Reload without guard: fixed.** Reload goes through the unsaved-changes confirmation (test confirms the dialog).
* **Low rejection-reason refusal: fixed.** The reject dialog stays open until the server accepts; the refusal is shown inside it, and the read-only Reason field no longer shows field errors. Test added.
* **Low "Direct" for a no-mode row: fixed.** Shows a dash. Test added.
* **Low user-switch test: fixed.** `flowModeUserKey.test.tsx` changes only the user id (same company) and fails when the user id is dropped from the page key (mutation run: killed).
* **Low e2e mock alignment: fixed.** Independence rule at approval only, cancel only from draft/submitted, fresh ETag on PUT, reject requires a reason.
* **Low Save/Cancel inside the tab panel: accepted deviation, recorded in D-321** (read-only second tab, precedent in the retention screen).
* **Process:** main merged (DECISIONS.md conflict resolved, D-317, D-318, D-321 in order); hosted CI to be verified on the new head.
