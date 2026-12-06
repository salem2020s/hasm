# HASM Claude and Codex coordination register

Status: PERMANENT shared register (owner directive 2026-12-06, D-461). The binding rules are the CLAUDE.md section "Permanent Claude and Codex development collaboration" and its mirror in `docs/CLAUDE-OPERATIONS-REFERENCE.md` section 5; this file does not restate them differently, it holds the procedure and the live state. Facts below were read from `origin/main` (0d6c20f3) and GitHub REST on 2026-12-06; anything marked NOT VERIFIED was not checked. Rows are updated by the agent that owns them.

## (a) Roles and authority (summary; the CLAUDE.md section governs)
| Track | Agent | Owns | Never |
|---|---|---|---|
| `track:claude` | Claude (Technical Lead, integration and merge authority) | architecture, roadmap, backend, APIs, accounting, inventory, schema and migrations, security, installation and deployment, CI, independent review of every Codex PR, merging | waits for Codex on unrelated work |
| `track:codex` | Codex (UI/UX Design and Implementation Engineer) | production UI/UX implementation of assigned tasks, design fidelity, shell and workspace, calculator presentation, field sizing, tables and navigation, report presentation, localization/accessibility, visual and geometry tests | merges its own PR; edits protected files without the owner label process; touches files reserved by Claude |

Neither track needs routine owner approval for its own work; Claude's independent review of every Codex PR is mandatory and is not an approval Codex or the owner must give. Protected files and the never-self-merged list are unchanged (CLAUDE.md, Autonomous merge policy).

## (b) How each agent discovers work (a GitHub comment does not start a session)
Session-start checklist, both agents, before any task:
1. `git fetch origin`; identify `origin/main` HEAD; read THIS file from `origin/main` (`git show origin/main:docs/COORDINATION.md`), never from a stale branch.
2. Own assignments: `gh api --paginate 'repos/salem2020s/hasm/issues?state=open&labels=track:codex&per_page=100'` (or `track:claude`).
3. Open PRs and discussion: `gh api 'repos/salem2020s/hasm/pulls?state=open&per_page=100'`; for each own PR: `gh api --paginate 'repos/salem2020s/hasm/pulls/<n>/reviews?per_page=100'`, `.../pulls/<n>/comments?per_page=100` (inline), `.../issues/<n>/comments?per_page=100`; check runs on the exact head: `gh api --paginate 'repos/salem2020s/hasm/commits/<sha>/check-runs?per_page=100'`. Use `--paginate` and `per_page=100` on every list query.
3a. Main's own CI: before any handover or a new base, verify the post-merge (push) runs on the head SHA of `main`: `gh api 'repos/salem2020s/hasm/actions/runs?head_sha=<main-sha>&event=push&per_page=100'`; a failed or unfinished run is reported and recorded, and Claude suspends merges on a failure (CLAUDE.md, Main CI failure).
4. Branches: `git ls-remote --heads origin`; verify the registered branch still exists and is based on the registered commit (`git merge-base`).
5. Update your own row in section (c) (status, head, review status) in the task's own PR, or in a small docs PR when no PR is open. Rows record state; chat memory is never a source.
6. Resolve any answer owed on a review comment (fix, or reply with the reason) before starting new work.

Assignment: the lead opens an issue labelled with the track (`track:codex` / `track:claude`) stating scope, acceptance criteria, reserved files and the registered base commit, and adds the row to section (c) with status ASSIGNED. The agent starts only on the registered base commit.

Handback: the PR is opened (Draft until complete), the register row is set to `IN REVIEW` with the PR number and head SHA, and a comment on the issue links the PR. A PR carries the evidence required by `docs/DESIGN-FIDELITY-DOD.md` for UI work.

GitHub may refuse approve/request-changes when Codex PRs are opened under the same account as the reviewer; the review is then recorded as PR review comments plus a file `docs/review-records/PR-<n>-review.md` (template), and the register row states the verdict. Review comments: the reviewer posts a PR review (request changes or approve) plus inline comments and sets the row's review status. The author finds them at step 3 of the checklist, answers each in the thread (fixed in `<sha>` or reasoned refusal), pushes, and the reviewer re-reviews the new head. A review of a Codex PR is always Claude's, on the full diff against `origin/main`.

API-contract first: when a Claude backend change needs UI work, Claude opens an issue labelled `track:codex` with the API contract (endpoints, DTOs, error codes, permissions) and adds a row (status CONTRACT) BEFORE implementing; frontend ownership is agreed there. Backend merge never waits for the UI unless the row says so.

Blocker: set the row's "blocking condition" and status BLOCKED with the owner of the unblock (issue link or owner decision id); continue with the next independent task; do not re-ask a question already recorded.

## (c) Active task table
Columns: ID | title | track/agent | approved base commit | branch | PR | reserved files/components | depends on | blocking condition | review status | outstanding requirements | status.

| ID | Title | Track | Base | Branch | PR | Reserved | Depends | Blocking | Review | Outstanding | Status |
|---|---|---|---|---|---|---|---|---|---|---|---|
| COORD-1 | This register, handoff, AGENTS.md, D-461 | claude | 0d6c20f3 | docs/claude-codex-collaboration | 550 (open) | docs governance files named in this PR | none | owner access question open (INTEGRATION-STATUS) | independent review pending | owner confirms Codex repository access | IN PROGRESS |
| UI-REC-1 (issue #554) | Comprehensive reconciliation of the production frontend against every approved design revision and owner decision (first Codex assignment) | codex | c8e98dc413fd6433d1d359cf5d3fcd91105b588e | codex/ui-reconciliation | none | `docs/QA/design-fidelity-audit/**` (new document), read-only on code | none | none | not started | findings document and prioritised task list entered below | ASSIGNED (not started) |
| UI-SCROLL-551 (issue #551) | Owner requirement (GitHub issue 551, label track:codex, opened 2026-12-06 under the owner account): desktop resizing and accessible bidirectional scrolling as a permanent requirement across shell, workspaces, forms, tables and reports; evidence folds into UI-REC-1; a shared scroll primitive must be registered here before `app.css`, `WorkspaceFrame.tsx` or `DataTable.tsx` are edited; keep RM-6a, RM-5, RM-6b in dependency order; governance edits (UI spec, DoD, checklists) are coordinated with the Technical Lead; protected tests/pins/workflows stay under the existing approval process | codex | c8e98dc413fd6433d1d359cf5d3fcd91105b588e (same as UI-REC-1) | codex/ui-scroll (to be created) | none | `apps/web/src/app.css`, `WorkspaceFrame.tsx`, `DataTable.tsx` (registered on start) | UI-REC-1 | none | not started (registered by the lead from issue 551) | owner requirement text is in the issue; browser-mock baselines measured at main `0d6c20f3` are in the issue comment | OPEN |
| RM-6a (issue #555) | Journal editor lines reflow and header compaction | codex | to be registered at start | codex/rm-6a-journal-reflow | none | `apps/web/src/pages/Journal.tsx`, journal block of `app.css`, journal tests and specs of the roadmap | UI-REC-1 | none | not started | roadmap RM-6a acceptance | TRANSFERRED (nothing to preserve: the earlier Claude author was stopped before pushing) |
| RM-5 (issue #556) | Compact calculator placement | codex | to be registered at start | codex/rm-5-calculator-placement | none | `BottomPanels.tsx`, calculator host, `calcWindow.tsx`, `app.css` calculator and bay blocks, `qa/calculator.spec.ts` | RM-6a | RM-6a merged | not started | roadmap RM-5 acceptance | TRANSFERRED (blocked by RM-6a) |
| RM-6b (issue #557) | Journal editor in combined tool states | codex | to be registered at start | codex/rm-6b-journal-combined | none | journal files; `e2e-geometry` DF-04 pin (protected, label) | RM-5, RM-6a | RM-5 merged | not started | roadmap RM-6b acceptance | TRANSFERRED |
| RM-7a/b/c | Semantic field sizing batches | codex | to be registered at start | codex/rm-7a-... | none | page files per roadmap section 5 (disjoint per batch) | RM-3 (merged) | one batch per PR | not started | roadmap RM-7 acceptance | TRANSFERRED |
| RM-8a..f | Remaining R3/R4/R5 discrepancies (applicable ones) | codex | to be registered at start | codex/rm-8x-... | none | per roadmap table | per sub-slice (RM-8f BLOCKED) | RM-8a needs RM-5; RM-8c needs RM-8a | not started | per roadmap | TRANSFERRED |
| PR-549 | PKG-FIN-02 carry-forward on base residual (F-332, D-459) | claude | main | feature/pkg-fin-02 | 549 | backend | none | review fix in progress | open, request changes (fix in progress; NOT VERIFIED here) | n/a | OPEN (head 0ce3d73c3) |
| PR-540 | PKG-WIN-02 setup preflight (D-451) | claude | main | feature/pkg-win-02-preflight | 540 | `scripts/windows-preview/**` | none | review/CI | open | n/a | OPEN (head df831a24f) |
| PR-548 | Review records batch 1 (incl. PR-546-review.md with N1..N10) | claude | main | docs/review-records-batch-1 | 548 | `docs/review-records/**` | none | none | open, docs | n/a | OPEN (head 2a23d6d75) |
| PR-529 / PR-528 | Handover 2026-12-05 (draft) / Windows preview run 16 docs | claude | main | docs/handover-2026-12-05, docs/windows-preview-16 | 529, 528 | docs | none | none | open | n/a | OPEN (NOT re-verified 2026-12-06 later read) |
| MERGED | PKG-SEC-02 #532, PKG-SEC-05 #538, PKG-UX-01 #530, PKG-WIN-09 #542, PKG-DOC-01 #541, PKG-WIN-01 #531, PKG-FIN-01 #547 (2f784654; decision D-455), PKG-FIN-05a #544, PKG-FIN-08a #545, RM-2 #536/#539, RM-3 #537, RM-4 #546 (0d6c20f3) | claude | n/a | n/a | see ids | n/a | n/a | n/a | reviewed | n/a | MERGED (verified via GitHub REST pulls/<n>, merged=true) |
| AUDIT-PKGS | Remaining audit remediation packages (see section g) | claude | per package | per package | none | backend/docs per package | NEXT-SESSION-EXECUTION-PLAN waves | owner decisions for wave 3 | per package | see (g) | NOT STARTED (per package NOT VERIFIED) |

Open PRs read on 2026-12-06 via REST: 550, 549, 548, 540, 529, 528 (the 2026-12-06 read of the merged PRs above: `gh api repos/salem2020s/hasm/pulls/<n>`). Re-read before relying on it.

## (d) File and component reservations
Codex (when it has an active row): `src/frontend/**` UI code (`apps/web/src/**`, `apps/desktop` UI, `packages/ui/**`) EXCEPT where a Claude row is active on the same file; `docs/QA/design-fidelity-audit/evidence/**`; `src/frontend/e2e-qa/**`; `src/frontend/e2e-geometry/**` (the geometry harness and `known-gaps.json` are protected pins: any pin update needs the owner's `ci-change-approved` label process, and a baseline is never updated to make a failing test pass).

Claude: `src/backend/**`, database schema and migrations, `tools/**`, `.github/**`, `scripts/**`, `docs/**` governance (CLAUDE.md, DECISIONS, INTEGRATION-STATUS, ROADMAP, review records, CI docs), `src/frontend/**/errorCodes*` entries and API client types that mirror a backend change (small, listed in the Claude row), Tauri host code.

Shared documents (`docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md`, `docs/COORDINATION.md`, trackers): both tracks edit only the rows they own (Codex decision ids D-470..D-499, reserved by the lead; Claude uses the other ids); on a merge conflict keep ALL rows of both sides, never drop or rewrite the other track's row, and `grep -n '^<<<<<<<\|^=======\|^>>>>>>>'` before committing.

Shared hot files `app.css`, `WorkspaceFrame.tsx`, `adaptiveLayout.ts`, `BottomPanels.tsx`, `calcWindow.tsx`, `App.tsx` (route table): only the track holding an active row naming the file may edit it; the row names the block or function. New CSS goes before the "Mobile web slice 3" marker of `app.css` (otherwise later rules override it). Claude touches them only for a backend-driven change listed in a Claude row, announced in the register first.

## (e) Conflict-prevention rules
1. Each task works in its own branch and its own git worktree; never reuse another worktree or branch.
2. Two tracks never edit the same file or component at the same time; check section (c) before starting and register reserved files first.
3. A task starts only on its registered base commit; merge `origin/main` into the branch before opening or updating the PR (never rebase published work, never force-push); a new SHA repeats the gates.
4. One active PR per file group at a time; a successor waits for the merge of the predecessor (RM-5 after RM-6a).
5. Unaffected work is never interrupted; a conflict is resolved by the lead, recorded in the row.

## (f) Review protocol
Codex PR, reviewed by an independent Claude agent on the full diff against `origin/main`, checking: (1) the DoD of `docs/DESIGN-FIDELITY-DOD.md` and the applicable references opened personally (the reviewer inspects reference and production screenshots, a documented deviation is not an accepted deviation); (2) evidence layout (reference, production, side-by-side, measurements) in both locales at 1920x1080, 1366x768, 960x600 and the tool states; (3) geometry spec rerun and the numbers of the roadmap acceptance; (4) architecture, shared components, no per-screen colours, sizes or one-off CSS; accounting, security and authorization untouched; (5) accessibility, AR RTL and EN LTR, tests; (6) exact-head CI via `node tools/verify/verify-head.js --pr <n> --expect-sha <sha>` from main's copy; (7) protected files: a change to a protected file or a `known-gaps.json` pin needs the owner's recorded instruction; the label is applied by the owner under it, never by an agent; (8) conflict markers, secrets, no weakened tests or counts. Claude merges under the Autonomous merge policy only when every gate holds. Review record per `docs/review-records/TEMPLATE.md`.

Claude UI PR: the independent review stays a separate Claude agent (CLAUDE.md); the same DoD applies. Codex may comment on Claude's PRs but is never a review or approval authority for Claude work.

Pins that close a gap (RM-5, RM-6b and similar): such a slice must also edit `src/frontend/e2e-geometry/**` (Codex-reserved) and `tools/verify/tests/known-gaps.test.js` (protected: SHA-256 pins). The Codex PR may include these pin edits as a SEPARATE final commit, flagged in the PR body; the owner applies the `ci-change-approved` label under an explicit recorded instruction (GitHub lets any triage/write identity add it, see `docs/EXTERNAL-AUDIT-AGENTS.md`, so the rule is instruction-based). Agents NEVER apply that label. Codex otherwise does not touch `tools/**`. The wording "the owner's label" elsewhere means exactly this.

## (g) Next available tasks
Codex, in order: (1) UI-REC-1 reconciliation (also the source of the prioritised list); (2) RM-6a; (3) RM-5 (needs RM-6a); (4) RM-6b (needs RM-5, RM-6a); (5) RM-7a/b/c (RM-3 is merged; disjoint batches); (6) applicable RM-8a..e in dependency order (RM-8a after RM-5, RM-8c after RM-8a, RM-8b/d after RM-3, RM-8e independent features); RM-8f is BLOCKED/DEFERRED. Source: `docs/QA/design-fidelity-audit/REMEDIATION-ROADMAP.md`.

Claude (in flight or queued; PR state read 2026-12-06): PR 549 PKG-FIN-02 (review fix); PR 540 PKG-WIN-02 preflight; PR 548 review records batch 1; PRs 529 and 528 (handover, Windows preview docs); remaining packages of `docs/QA/findings/2026-12-05/remediation/NEXT-SESSION-EXECUTION-PLAN.md` on branch `origin/audit/weekly-budget-2026-12-05` (read with `git show`), excluding the merged ones listed in section (c): PKG-FIN-03, FIN-07, WIN-03..05, PERF-00 and the packages that wait for owner answers (wave 3); S4D3 and S1b accounting/inventory slices per `docs/INTEGRATION-STATUS.md` (branches `feature/phase-3-13-s4d3-5h-effect`, `feature/phase-3-8c-s1b`; S1b v2 merged as #543, rest NOT VERIFIED); Windows internal preview packages.

## (h) Change log
| Date | Change |
|---|---|
| 2026-12-06 | Register created (D-461). Rows reflect main 0d6c20f3 and the open PRs read via REST. |
| 2026-12-06 | PR 550 review fixes: reviewer rule, audit trigger, merged rows refreshed, main CI step, pin-closing procedure, pagination. |
