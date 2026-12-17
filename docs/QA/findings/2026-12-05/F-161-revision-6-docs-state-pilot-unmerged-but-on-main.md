# F-161: Revision 6 tracker and bundling plan still say the German pilot slices are unmerged; they are on main (PR 522), and the handoff docs do not record the merge

- Finding ID: F-161
- Severity: Low
- Classification: Confirmed defect (documentation drift; no code defect)
- Area: Revision 6 documentation vs code (area 3)
- Source commit: 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `docs/QA/design-enhancement/revision-6/IMPLEMENTATION-TRACKER.md:11-17` (rows L6-2 to L6-6: branch `feature/r6-l10n-german-pilot`, "no PR", Merged = "no", Activated = "no"), `:19`, `:23` ("the pilot branch has no PR yet and must first merge `origin/main`"), `:42` ("D-424 and D-426 are on the pilot branch only (pending, not on main)")
- `docs/QA/design-enhancement/revision-6/BUNDLING-SLICE-PLAN.md:4,6,8,9` ("unmerged pilot work", "NOT yet on main", "(D-424, pending)", "(D-426, pending)")
- `docs/INTEGRATION-STATUS.md`, `docs/AUTONOMOUS-PROGRESS.md`, `docs/RESTART-HANDOFF.md`: no mention of PR 522 (grep "522" finds nothing) although the merge-after-merge rule requires recording merges there
- Code (the facts): `git log` shows `cd67840a Merge pull request #522 from salem2020s/feature/r6-l10n-german-pilot`; `git merge-base --is-ancestor 0e655155 HEAD` succeeds; `src/frontend/apps/web/src/messages.de.pilot.ts`, `languageQa.test.ts`, `contentLanguageGuard.test.ts` and `packages/ui/src/languageRegistry.ts` (`contentLanguageOf`, `formatLocaleOf`) are present at this commit; `docs/review-records/PR-522-review.md:11` records verdict `approve`.

## Evidence
Tracker line 42: "D-424 and D-426 are on the pilot branch only (pending, not on main) and reach main with it." Bundling plan line 4: "on the pilot branch and pending (NOT yet on main)". Both contradict the tree: the pilot catalog, `contentLanguageOf`, `formatLocaleOf` and the registry-driven QA test are all in `src/frontend` on this commit. The tracker also says L6-2..L6-6 have "none" as independent review although `PR-522-review.md` exists with an approve verdict. The same pattern exists, hedged, in `revision-4-tracker/IMPLEMENTATION-TRACKER.md:31` ("`Field` moved into `packages/ui` (D-435, branch `feature/r4-field-to-ui`; NOT merged...)"), while `packages/ui/src/Field.tsx` exists and `components.tsx:102-103` re-exports it (PR 523 merged as `feb1a152`); PR 523 is also absent from INTEGRATION-STATUS.md and AUTONOMOUS-PROGRESS.md.

## Impact
A future session that follows the Revision 6 tracker would try to "open the stacked PRs" and re-merge existing work, or conclude that no German test gate exists on main. The risk statements about German (not bundled, not activated, not accepted) remain true and are correct in code; only the merge state is wrong. The mandatory handoff rule (record each merge in INTEGRATION-STATUS.md / AUTONOMOUS-PROGRESS.md) was not followed for 522 and 523 at this commit.

## Recommended action
Refresh the Revision 6 tracker section 1 table (merged yes via PR 522 `cd67840a`, review `PR-522-review.md`, still not activated or accepted), section 2 item 1, section 4, and the BUNDLING-SLICE-PLAN Gate 0 wording; mark D-424/D-426 as merged; record PRs 522 and 523 in INTEGRATION-STATUS.md and AUTONOMOUS-PROGRESS.md; update the Revision 4 tracker item 4. Keep every NOT ACCEPTED / not bundled statement.

## Owner approval required
No for the tracker, plan and progress docs (routine documentation). Note `docs/RESTART-HANDOFF.md` and `docs/INTEGRATION-STATUS.md` edits follow the normal handoff process; none of them is a protected file listed in CLAUDE.md.

## Confidence
High (git history and file presence verified; text quoted from the docs).

## Proposed verification tests
`node tools/verify/check-docs.js` style check (or a small script) that a PR number marked "no PR / not merged" in a tracker is not an ancestor merge in `git log --merges`; manual: compare tracker table to `gh pr view 522 523 --json state,mergeCommit`.

## Duplicate check
Searched INTEGRATION-STATUS.md, DECISIONS.md, RESTART-HANDOFF.md, OWNER-DECISION-PACKAGE-2026-12-05.md for "522"/"523"/"pilot branch": no entry recording the merge or this drift. No overlapping file in docs/QA/findings/2026-12-05/.
