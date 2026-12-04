# Independent review record

* **Pull request:** #481 (CLAUDE.md token-efficiency restructuring, Draft, `feature/claude-md-token-optimization`)
* **Head SHA reviewed (full 40 characters):** 3e3d78c63495d3ec402aadc74afca7d28feb6052
* **Earlier heads reviewed:** 057bea43834b26edc3a01f92ef40788d9c88a6ec (original review), 932b419dc0a5d04dc2fa7fca4a6bde3247170b8e (delta confirmation); the final delta at the end covers 3e3d78c6
* **Reviewer context:** separate subagent (Claude Opus family, model `claude-opus-5-5`), not the author's context. Prompt from the lead, in short: review the FULL diff against `origin/main`; confirm no existing safeguard or mandatory instruction is lost or weakened, or ends up only where it would not be loaded when needed; run the coverage script and re-check verbatim coverage sentence by sentence; list every obligation of the three condensed core texts as kept, kept by pointer or dropped, and grade the risk; check the reference header's "stricter reading" clause, repository references to the moved text, other CLAUDE.md hunks, protected-file handling and the byte-count claim; run check-docs, check-qa, scan-secrets and ci-guard; do not merge.
* **Scope read:** `git diff origin/main...057bea43` in full: `CLAUDE.md` (2 hunks), `docs/CLAUDE-OPERATIONS-REFERENCE.md` (new), `scripts/ops/claude-md-coverage.py` (new). Also read `.github/CODEOWNERS`, `tools/verify/ci-guard.js` (protected list), `tools/verify/check-docs.js`, the PR body, and grepped the repository for references to the moved sections.
* **Checks run (commands and results):**
  * `python3 scripts/ops/claude-md-coverage.py <origin/main:CLAUDE.md> CLAUDE.md docs/CLAUDE-OPERATIONS-REFERENCE.md`: 82 lines, 1 changed (the UI/UX heading), exit 1 as expected.
  * Own sentence-level check (old file split on sentence punctuation and newlines, whitespace-normalised, searched in new CLAUDE.md and the reference separately): 293 fragments, 1 not found, which is the tail of the UI/UX heading (`... it removes no other CLAUDE.md protection)`). The new heading keeps that text and only adds `; full verbatim text in ... section 3, binding for every UI change` before the closing parenthesis, so it is a pure addition. All 5 removed bullets are present verbatim in the reference (checked one by one).
  * `git diff` hunks: only the two bullets in "Mandatory GitHub Persistence ..." and the UI/UX section changed; nothing else in CLAUDE.md.
  * `wc -c`: CLAUDE.md 27,149 (origin/main) -> 25,256 (head). Claim verified.
  * `node tools/verify/check-docs.js`: passed. `node tools/verify/check-qa.js`: OK. `node tools/verify/scan-secrets.js`: passed (2569 files). `node tools/verify/ci-guard.js --base origin/main`: "no weakening of verification found" (CLAUDE.md is not in ci-guard's PROTECTED list, so no owner label is needed for ci-guard; CLAUDE.md is owner-protected through CODEOWNERS and the never-self-merged list. The PR body states the 2026-12-04 owner authorization and that the PR is not merged.)

## Obligation inventory

**Pull Requests bullet**

| Original obligation | Core |
|---|---|
| `gh` installed (winget) and authenticated once by the owner through browser login | pointer only (informational, Low) |
| Tokens never requested, printed, logged or committed | kept |
| Feature branch from approved `main` | kept |
| First buildable checkpoint, relevant tests, commit and push | kept |
| Open ONE Draft PR to `main` "automatically" with `gh pr create --draft ...`, explicit title and description | kept, but the command and "automatically" are pointer only (Low: "no routine permission needed for creating PRs" stays) |
| Check for an existing open PR first (`gh pr list --head <branch> --state open`), no duplicates, update description | kept (command by pointer) |
| Continue through slices, commit and push after every verified milestone | kept |
| "Let GitHub Actions run on each update" | pointer only (Low: "never bypass Actions" and the CI bullet keep the effect) |
| Fix CI failures without weakening security or tests | kept |
| After the phase: full regression, push, mark ready, report URL, commit, results, Actions status | kept |
| No routine permission needed for commits, pushes, PRs, tests, CI fixes | kept |
| If `gh` auth or permissions block PR creation: keep pushing checkpoints, report the one-time setup need | pointer only (Low: the pointer says "read it before opening or updating a PR", which is exactly when this happens, and the core still says "preserve safe work remotely before reporting a blocker") |
| No auto-merge, never bypass Actions or required reviews, merge per the Autonomous merge policy | kept |

**Autonomous CI monitoring and repair bullet**

| Original obligation | Core |
|---|---|
| After each push, create or update the Draft PR and monitor Actions | kept; the `gh pr checks` / `gh run view --log-failed` / `gh pr view` commands are pointer only (Low) |
| On failure: logs, root cause, fix, affected tests, commit, push, repeat until green | kept |
| Do not stop merely because a check failed | kept |
| Keep developing remaining slices without waiting for the owner to inspect CI | dropped from the bullet; covered elsewhere in the core ("No idle waiting", standing authorization). Low |
| Never weaken tests, disable checks, reduce counts, bypass security | kept |
| Unresolvable failure: report blocker, preserve work | kept |
| Phase complete and green: `gh pr ready`, report | kept ("mark the PR ready") |
| Merge only under the Autonomous merge policy | kept |
| "The owner no longer has to approve routine merges" | dropped from the bullet; stated in full in the Autonomous merge policy and the 2026-11-20 principles. Low |
| Mandatory for every PR including docs-only; say when no checks were triggered | kept |
| Never report finished while checks are pending or unverified; report Actions blocker | kept |

**UI/UX Design Specification section**

| Original obligation | Core |
|---|---|
| Spec is canonical for all agents, existing screens (incremental) and future features | kept ("per UI-DESIGN-IMPLEMENTATION-ROADMAP.md" pointer only, Low) |
| Codex Revision 3 Final package is the design reference (visual and interaction baseline), not production source | pointer only (M1) |
| Production source and owner decisions authoritative for business rules, accounting, permissions, security | kept |
| Material deviations documented and justified in the PR | kept |
| Never substitute personal design preferences | pointer only (M1) |
| Compact, appropriate field sizing (no oversized fields, width matches content) | kept as "compact sizing"; detail by pointer (Low) |
| Efficient use of screen space; consistent layouts and spacing from shared tokens | partly kept ("shared tokens and components only"); rest by pointer (Low) |
| Tabs: single shared `Tabs`, accessible active-tab styling, tab-level error/unsaved indicators, identity and Save/Cancel always visible | kept: `Tabs` here; indicators and Save/Cancel remain in the unchanged "UI standard" bullet of the Shared Frontend section; active-tab styling by pointer (Low) |
| One visual identity (`packages/ui` tokens, no per-screen colours, sizes, one-off CSS) | kept |
| AR RTL / EN LTR identical; logical properties, mirrored arrows, locale numerals, currency and dates per user preference | kept in principle; specifics by pointer (Low) |
| WCAG 2.2 AA with 3:1 boundaries, keyboard, visible focus, focus never obscured by sticky bars or docked tools, screen-reader names, no information by colour alone | "WCAG 2.2 AA" kept; the specifics are pointer only. They are AA success criteria of WCAG 2.2 (1.4.11, 2.1.1, 2.4.7, 2.4.11, 4.1.2, 1.4.1), and "keyboard accessible" also stays in the UI standard bullet. Low |
| Shared components named: `DataTable`, `Pagination`, `Tabs`, calculator insertion contract, assistance engine | "reusable shared components" kept; the list, including the calculator insertion contract, is pointer only (Low) |
| Adaptive workspace: navigation, Learning Mode, Calculator, Information Panel and assistant usable together at the three sizes; unsaved input, selection, filters and focus preserved | sizes kept; what must work together and the preservation of unsaved input, selection, filters and focus are pointer only (M2) |
| UI PR gates: Web and Tauri, AR/EN tests, screenshots at three sizes inspected, typecheck, build, check-qa, full Playwright smoke, independent review that reruns them, no gate weakened | kept ("against the package" is pointer only, Low) |
| Educational and assistance content: bilingual, offline, no AI, no external services; independent accounting and editorial review required; no human sign-off claimed unless it exists (`VERIFICATION-BACKLOG.md`) | dropped from the core, pointer only (H1) |
| Excluded scope (Academy, courses, quizzes, certification, sandbox, AI, external educational APIs) | kept |

* **Findings:** two High, two Medium and five Low findings, plus two informational notes, listed below (severity, location, problem, resolution).

* **H1 (High), CLAUDE.md UI/UX section:** the whole educational and assistance content rule is no longer in the loaded core. It contains an independent accounting and editorial review requirement and a rule against claiming a human sign-off that does not exist. Independent reviews are on the owner's list of instructions that must stay loaded. The pointer only says "binding for every UI change", and a change to assistance or glossary content alone may not be read as a UI change, so the pointer may not make the rule binding when it matters. The "Excluded from scope" line keeps only part of the no-AI point. **Fix:** restore the sentence verbatim in the core (about 260 bytes). Status: open.
* **H2 (High), placement and protection of the moved text:** the obligations that now exist only in `docs/CLAUDE-OPERATIONS-REFERENCE.md` (H1, M1, M2 and the Low items above) used to sit in an owner-protected file: CLAUDE.md is in CODEOWNERS and on the never-self-merged list. The new file is in neither. A later routine PR could therefore edit or delete those obligations and be self-merged without an owner instruction. The "stricter reading applies" clause protects against contradictions but not against deletions. That weakens the owner-authorization boundary. **Fix:** add `docs/CLAUDE-OPERATIONS-REFERENCE.md` to the never-self-merged list in CLAUDE.md, which fits within this PR's owner authorization because it adds protection, and have the owner add it to `.github/CODEOWNERS` (a protected file; owner action). Status: open.
* **M1 (Medium), UI/UX core:** the design-baseline identification (Codex Revision 3 Final package as the visual and interaction reference, not production source) and "never substitute personal design preferences" are pointer only. They define what every UI change is measured against. **Fix:** restore one short clause in the core. Status: open.
* **M2 (Medium), UI/UX core, adaptive workspace:** the core keeps the three sizes but drops the functional requirement that unsaved input, selection, filters and focus are preserved, and which tools must be usable together. That requirement prevents data loss. **Fix:** restore it in a few words. Status: open.
* **L1 (Low), CI bullet pointer wording:** the PR bullet says "read it before opening or updating a PR" and the UI heading says "binding". The CI bullet only says "full procedure verbatim in ...". The reference header makes it binding, and the items dropped from this bullet are covered elsewhere in the core, but the core should say "binding" too, for consistency.
* **L2 (Low), PR and CI items that are pointer only:** the `gh` auth fallback, the exact `gh` commands, "automatically" and "let Actions run on each update". Each one is covered by the binding pointer or by other core text, as listed in the tables.
* **L3 (Low), WCAG, i18n and shared-component specifics are pointer only:** they are implied by WCAG 2.2 AA and by the spec, and the core names the standard. They are acceptable while H2 is fixed, because the reference must stay protected.
* **L4 (Low), reference file:** the verbatim text keeps "merging follows the Autonomous merge policy below", which has no such section below it in the reference file. The header explains where the text came from. A short note would remove the ambiguity.
* **L5 (Low), coverage script:** it checks lines, not sentences, against one combined new+reference text, so in theory a line could match across the join. The reference header says "every sentence". My independent sentence-level check found no gap. Suggested change: check against each file separately and say "line" in the header, or split by sentence.
* **Info, "stricter reading applies":** this agrees with the CLAUDE.md Precedence clause ("the stricter applies") and creates no conflict: the reference holds the fuller text, so the stricter reading is always the complete obligation.
* **Info, repository references:** no tool parses the moved CLAUDE.md text. check-docs only requires that CLAUDE.md exists and that its links resolve. ci-guard does not list CLAUDE.md. The mentions of "CLAUDE.md UI/UX" in docs (RESTART-HANDOFF, PR-432 and PR-455 review records, INTEGRATION-STATUS) are historical and remain correct, because the section heading is still in CLAUDE.md.

* **Blocker or High findings open:** none (H1, H2, M1 and M2 were open at 057bea43 and are fixed in 932b419d, see the delta confirmations)
* **NOT VERIFIED:** hosted CI on this head was not inspected by this reviewer. The CODEOWNERS change for H2 needs the owner.
* **Original verdict at 057bea43:** request changes.
* **Verdict:** approve

## Delta confirmation (head 932b419dc0a5d04dc2fa7fca4a6bde3247170b8e)

* **Reviewer context:** the same independent subagent (Claude Opus family, `claude-opus-5-5`), not the author's context. Lead prompt: delta-confirm the fixes for H1, H2, M1, M2, L1 and L4; rerun the coverage script and the sentence-level check; confirm the size and that nothing else in CLAUDE.md changed; rerun the verification tools.
* **Scope read:** `git diff 057bea43..932b419d` for `CLAUDE.md` and `docs/CLAUDE-OPERATIONS-REFERENCE.md`. Commit 932b419d touches only these two files.
* **Checks run:**
  * Coverage script: 82 lines, 4 changed.
  * `difflib` opcodes for each of the 4 changed lines, old against new: insertions only, no deletion or replacement. The inserted text is:
    * never-self-merged list: ` or docs/CLAUDE-OPERATIONS-REFERENCE.md (text moved out of CLAUDE.md that stays binding)`
    * "Only these need the owner" list: ` and docs/CLAUDE-OPERATIONS-REFERENCE.md`
    * CI-changes protected list: ` and docs/CLAUDE-OPERATIONS-REFERENCE.md`
    * UI/UX heading: the pointer, now ending "binding for every UI or assistance-content change"
  * Sentence-level check: 293 fragments, 4 not found verbatim. These are exactly the 4 lines above, which only gained text. No sentence was lost.
  * `wc -c CLAUDE.md`: 26,080 bytes, as claimed.
  * The other hunks are the CI-bullet pointer (", binding for every PR and CI repair") and two restored UI bullets. The educational and assistance content sentence is restored verbatim. The Codex baseline, "never substitute personal design preferences" and the adaptive-workspace sentence with "preserves unsaved input, selection, filters and focus" are restored with the original meaning; their verbatim originals stay in the reference.
  * The reference header now explains that "below"/"above" refer to CLAUDE.md sections, and declares the file protected.
  * Results: `check-docs` passed; `check-qa` OK; `scan-secrets` passed (2570 files); `ci-guard --base origin/main` found no weakening.
* **Findings resolution:**
  * H1 fixed in 932b419d.
  * H2 fixed in 932b419d for the agent-side rules: the reference file is now on the never-self-merged list, the "Only these need the owner" list and the CI-changes protected list. The CODEOWNERS entry remains an owner action and is recorded as a follow-up.
  * M1, M2, L1 and L4 fixed in 932b419d.
  * L2 and L3 are accepted: those items are pointer only, the pointer is binding, and the reference is now protected.
  * L5 (coverage script checks lines, not sentences) is accepted. This review's sentence-level check covered the gap.
  * **New L6 (Low):** the reference header says the file is "protected exactly like CLAUDE.md", which is not yet true. CLAUDE.md has a CODEOWNERS entry and the reference does not. This should be corrected when the owner adds the CODEOWNERS line, or reworded now.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted CI on 932b419d. The CODEOWNERS change (owner action).
* **Delta verdict at 932b419d:** approve. This approves the content only. Merging still needs the owner's explicit instruction, because the PR changes CLAUDE.md, plus the exact-head CI gates.

## Final delta confirmation (head 3e3d78c63495d3ec402aadc74afca7d28feb6052)

* **Reviewer context:** the same independent subagent (Claude Opus family), not the author's context. Lead prompt: final delta at 3e3d78c6 = the approved code head 932b419d + the lead's reference-header wording commit ebe59b58 (L6) + a GitHub update-branch merge of `main` 849adde1; verify the diff against `origin/main` is still only the PR's files, rerun the coverage script, confirm that `main`'s own CLAUDE.md changes since the branch point were not lost and that nothing else in CLAUDE.md differs from the approved version, rerun the verification tools; re-bind the record; push exactly once. The owner has explicitly authorized merging PR 481 after review and exact-head checks (relayed by the lead; this review does not merge).
* **Checks run:**
  * `git diff --stat origin/main 3e3d78c6` (and `origin/main...3e3d78c6`): exactly `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, `scripts/ops/claude-md-coverage.py`, `docs/review-records/PR-481-review.md`; no other path, `docs/DECISIONS.md` untouched.
  * `git diff 932b419d 3e3d78c6 -- CLAUDE.md scripts/ops/claude-md-coverage.py`: empty, so CLAUDE.md and the script are byte-identical to the approved version (CLAUDE.md 26,080 bytes). `git log 631ddc60..origin/main -- CLAUDE.md`: no commit, so `main` changed nothing in CLAUDE.md since the branch point and nothing can have been lost by the merge.
  * `git diff ebe59b58 3e3d78c6` on the PR files: empty (the update-branch merge brought only `main`'s other files). The only change since 932b419d in the PR files is ebe59b58: the reference header now says agents treat the file exactly like `CLAUDE.md` (never self-merged without the owner's recorded instruction) and that a `.github/CODEOWNERS` entry is an owner follow-up, which resolves L6 (the claim is now accurate).
  * `python3 scripts/ops/claude-md-coverage.py <origin/main CLAUDE.md> CLAUDE.md docs/CLAUDE-OPERATIONS-REFERENCE.md`: 82 lines, 4 changed; `difflib` opcodes of each changed line against its new form are insertions only (the reference-file name added to the never-self-merged list, the "Only these need the owner" list and the CI-changes protected list, and the binding pointer in the UI/UX heading). No text lost or altered.
  * `check-docs` passed; `check-qa` OK; `scan-secrets` passed (2582 files).
* **Findings:** none new. L6 resolved by wording (CODEOWNERS entry stays an owner follow-up); L2, L3 and L5 remain accepted as recorded.
* **NOT VERIFIED:** the exact-head hosted checks; at review time the checks on 3e3d78c6 were partly in progress, and this record push creates a new head on which the strict ruleset re-runs every check, so the merge gate must be verified on the head after this push.
* **Final verdict:** approve at 3e3d78c6 (content); merge only on the owner's recorded instruction, which the lead reports, and green exact-head checks.
