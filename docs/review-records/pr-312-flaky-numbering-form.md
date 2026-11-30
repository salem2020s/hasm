# Independent review record

* **Pull request:** #312 (fix/flaky-ledger-numbering-test -> main)
* **Head SHA reviewed (full 40 characters):** 3223dab6cb7b759c495f46752b33a9dd0caafc14 (origin/main at review: e23a986e0c4bda5b96a39c80f48e5adc8045d767)
* **Reviewer context:** separate agent (independent adversarial reviewer subagent, not the author's context). Model family: Claude Opus. Prompt summary: "Independent adversarial review of PR 312; review the FULL diff origin/main...origin/fix/flaky-ledger-numbering-test; judge whether the diagnosis (RuleForm mount effect `setF(initial)` on `[rule.revision]` overwriting early edits) and the ref-guard fix are correct, including save -> new revision -> refresh, switching rules, optimistic concurrency/stale data, React StrictMode double effects; check for test weakening and regressions; do not edit the branch."
* **Scope read:** full diff `git diff origin/main...origin/fix/flaky-ledger-numbering-test` (1 file: src/frontend/apps/web/src/pages/Numbering.tsx, +7/-1); full Numbering.tsx at head (RuleForm, NumberingPage keying); ledger.test.tsx numbering block (lines 22-70); useRunner in ledgerCommon (conflict -> caller reload); main.tsx (StrictMode in use).
* **Checks run (commands and results):** in a disposable detached worktree at the head SHA (removed afterwards; branch untouched), `npm ci`:
  - `npx vitest run src/ledger.test.tsx -t "document numbering"` x12 at head: 12/12 pass.
  - `npx vitest run src/ledger.test.tsx` at head: 50/50 pass.
  - Same file with main's Numbering.tsx swapped in, x16: 15 pass / 1 fail (flake reproduced); head version x16: 16/16 pass.
  - `npx tsc -p .` (apps/web): exit 0.
* **Findings:**
  - Diagnosis: correct. The rules load via an async `setData` outside a discrete event, so RuleForm's mount passive effect can still be pending when userEvent fires; React flushes pending passive effects before processing the next update, so the queued `setF(initial)` (initial captured at mount) lands after the user's `setF` and discards it. Reproduced on main (1/16), absent at head (28/28 across runs).
  - Fix correctness: mount effect is now a no-op (ref initialised to the mounted revision; `useState(initial)` already holds the same values). Save -> onSaved reload -> new revision -> effect re-syncs form (unchanged behaviour). 412 conflict -> useRunner caller reload -> new server revision -> form re-syncs to server values (unchanged). Rule switching: forms are keyed by `docType`, so each rule has its own mounted instance and ref; no cross-rule leakage. StrictMode: the useRef object persists across the simulated unmount/remount, guard returns early both times; no double reset. Reload with an unchanged revision keeps local edits (same as before). Submitted expected revision still comes from `rule.revision` (props), so optimistic concurrency is unaffected.
  - Tests: no test file changed; nothing weakened, no counts reduced.
  - Low: no automated test asserts the revision-change re-sync path (e.g. save -> reload with revision+1 -> fields show server values / dirty cleared). Pre-existing gap, not introduced here; suggested follow-up.
  - Low (pre-existing, not a regression): if the revision changes and the user types in the same tick before that effect flushes, the same overwrite can occur; equivalent to prior behaviour and intended (server state wins on a new revision).
* **Blocker or High findings open:** none (no Critical, High or Medium findings).
* **NOT VERIFIED:** hosted GitHub Actions status on the head SHA; Tauri build check (frontend-only change, not run locally); behaviour in a real browser (only jsdom tests run).
* **Verdict:** approve
