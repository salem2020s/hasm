# Independent review record: CONS-3 (recovery of 61 historical evidence files; reclassification of the 93 docs-only branches)

* **Pull request:** none (Local consolidation branch `local/consolidation`, one commit on integration edd55afe909da460b1b14f9daca5b4c5906a5cce; target `feature/batch-1-2-cloud`)
* **Head SHA reviewed (full 40 characters):** 72346b2f1664b368cbbc6f9e7bdbca6019372b16 (full review at b73a049d2864c20ddfa3e60bfeb5a3fe0cc2e257 above, plus the delta confirmation below)
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under D-679. The author is the lead (Agent 1); there is no self-review. The recovered documents were read as data, not instructions.

  Prompt summary, two parts:
  * (A) the 61 recovered files: byte copies of the branch heads, no existing file changed, privacy, and no false claim of current status in the QA findings, with any still-open Critical or High listed (F-100, F-120 and F-121 named), report only;
  * (B) the lead's reclassification of the 93 docs-only branches against edd55afe (15 all content in integration, 69 superseded revisions only, 9 unique): spot-check at least 10 of the 69, and judge whether "2 superseded" (owner approval to retire) is correct.
* **Scope read:**
  * The full diff `edd55afe...b73a049d`: 62 added files, one commit.
  * `RECOVERED-EVIDENCE-2026-12-17.md`, including its 61-row table.
  * The three source branch heads.
  * The archive copies under `docs/evidence/archive/`.
  * The audit summary, CONSOLIDATION and V-F validations of `docs/QA/findings/2026-12-05/`.
  * The register and decision rows for F-100, F-120, F-121, F-330 and F-410.
  * The 93 category 4 rows of `RESIDUAL-CLASSIFICATION.tsv` (at 3c88fa9f) and their branch heads.
* **Checks run (commands and results):** branches were fetched read-only into private scratch refs, which have been deleted. Nothing was run against the real origin except `fetch`.
  * **(A) Copies.**
    * `git diff --name-status edd55afe b73a049d` gives 62 `A`: the 61 table rows plus the provenance file. No `M`, `D` or `R`.
    * Every table head equals the live source head: `audit/weekly-budget-2026-12-05` b4016abb, `docs/review-protected-diffs` and `feature/local-v3-launch-candidate`.
    * All 61 files are byte-identical to the source head, and none existed at edd55afe.
    * After the import, the three source branches have no file left without a copy in integration: 0 for the audit branch, and 4 and 17 respectively that are byte-identical under `docs/evidence/archive/<branch>/`.
  * **(A) Privacy scan of the 62 files.**
    * `docs/local-worker/v3/V3-OWNER-LAUNCH.md` and `V3-CONSOLE-RELEASE-GATE.md` contain the owner's local account name (`wsl.exe ... -u <account>`) and absolute home paths (`/home/<account>/hasm-local/...`): 4 path hits and 8 name hits. Integration at edd55afe has 0 such hits.
    * Both files already exist in integration as archive copies (`docs/evidence/archive/feature/local-v3-launch-candidate/...` and `.../docs/local-v3-final-preparation/...`), placed there by commit 39e3209f8 ("public-repo screened; local account names replaced"). A `diff` shows they differ from the imported originals ONLY in those placeholders (`<user>`, `<home>`): 3 and 2 changed lines.
    * The GitHub repository owner slug in F-161 and `NEXT-SESSION-STARTUP.md` is the public repository identifier, already present in committed scripts; it is acceptable.
    * No tokens, keys or e-mail addresses were found.
  * **(A) QA status, report only, source-level reading at edd55afe.** The 2026-12-05 audit files are dated, say "DOCUMENTATION ONLY ... unvalidated", and the provenance file asserts no current status. Their own corrected totals are 2 High, 28 Medium and 15 Low. Status of the findings asked about:
    * F-330 (High; year-end closing reversal date): remediated by D-455 and D-476. Company migrations `0055_company_reversal_date_guard.sql` and `0058_company_reversal_before_original_guard.sql` and the `ReversalDateGuard` and `ReversalBeforeOriginalGuard` schema parts are present.
    * F-410 (High; Windows ExecutionPolicy and Mark-of-the-Web): documented by D-443, and `docs/WINDOWS-PREVIEW-2026-12-05.md` names `Unblock-File` 3 times. Native Windows behaviour is NOT VERIFIED.
    * F-121 (Medium): D-464 refusals are present in `CompanyInventoryService.cs` (PKG-FIN-04 comments at lines 41, 164, 440 and 725).
    * F-100 (Low): D-444 single-answer paths are present in `StockDocumentManagementService.cs:78` and `StocktakeService.cs:762`.
    * F-120 (Medium; automatic stock journals editable through the generic journal update): STILL OPEN. `JournalService.UpdateDraftAsync` has no source or automatic guard. V-F-120 records the editability as deliberately retained (S4D3-5 plan), and there is no D-row remediating it. This is a reconciliation item, not a new defect.
    * Not checked: the other 40 findings.
  * **(B) Recomputation.** I fetched all 93 category 4 heads; all are equal to the TSV, none moved or gone. Against b73a049d (= edd55afe plus this import), a changed file counts as preserved if it is equal at its path, appears in the path's integration history, equals the archive copy, or equals a blob elsewhere in the tree. Results:
    * 18 rows have all content in integration: the lead's 15 plus the 3 just recovered.
    * 73 have only files whose path exists in integration with another blob: the lead's 69, plus `claude/mig-tail1`, `docs/batch-naming`, `docs/handover-2026-12-05` and `chatgpt/local-backend-next`, which the lead retains or keeps unrecovered with a reason.
    * 2 have files absent from integration: `claude/repo-hygiene-01` and `-archive`, PR #826, RETAIN.

    These counts match the lead's 15/69/9 split once the recovery is counted.
  * **(B) The 69: all of them, not only a sample.**
    * 211 non-identical files. 174 are clearances or the backlog whose `REVISION n` is lower than the integration copy. 34 are publication-index copies with no line absent from the integration version (a subset).
    * The remaining exceptions were checked by hand:
      * `claude/c34-delta-review` carries C3 rev 2 and backlog rev 5 at e4c699fd (11:04Z). Integration's C3/C4 equal the approved `design-clearance-4b` 813992b0, a later rev 2 with text corrections. Earlier, so superseded.
      * `claude/c7-review` and `claude/design-clearance-c7` carry C7 rev 1 (status PROPOSAL, no revision marker) against integration rev 3. Superseded.
      * `claude/purchasing-s2-lows`: see M2.
    * A 12-row sample (a7m1, c11, c16-delta, c24, c27-delta, c31, c35-confirm, c5, c7-delta, c8-delta, c9a, purchasing-s2-lows) was also compared for revision, date and branch-only lines. Every clearance was an earlier revision dated before the integration copy.
* **Findings:** 2 Medium (M1, M2), 2 Low (L1, L2); no Critical or High.
  * **M1 Medium, privacy: the two V3 launch docs reintroduce the local account name and home paths.**
    * Location: `docs/local-worker/v3/V3-OWNER-LAUNCH.md` lines 8, 12 and 17, and `V3-CONSOLE-RELEASE-GATE.md` lines 8 and 9.
    * The public integration tree has no occurrence today, and the evidence rule forbids local account names and home paths in committed files.
    * The content is not unique: the screened archive copies already in integration differ only in the placeholders. The "2 unique docs" of `feature/local-v3-launch-candidate` were an artefact of the redaction.
    * Fix: drop the two files from this import, since the archive copies preserve them. Alternatively, import the screened text, though that is no longer a byte copy. Then record `feature/local-v3-launch-candidate` as all content in integration.
  * **M2 Medium, classification: `claude/purchasing-s2-lows` is not "superseded revisions only".**
    * Its head commit 233f3e6d (2026-12-13) updates the `PURCHASING-S2-FOLLOWUPS` row of `docs/INTEGRATION-STATUS.md` to record L2 (C-4, commit 37b06e81) and L5 as RESOLVED, with L4 still open for S11.
    * Integration still shows L2 as open, although 37b06e81, the `FOR SHARE` lock in `PurchaseSealedPrices.cs:29-30` and its test in `PurchaseOrderActivationTests.cs` are in integration.
    * The updated row is the only accurate record of that resolution. It appears nowhere in integration history, while the other 13 branch-only lines of the file are older states of rows that integration has, with the same keys.
    * Retiring the branch as "superseded" would drop a correct status fact, kept only in the bundle.
    * Fix: carry the L2/L5 resolution into the integration register (a docs reconciliation; under the freeze it is a register correction, not development), or reclassify the row as category 4 with that reason until it is done.
  * **L1 Low, possible misreading of the QA files as current instructions.** `NEXT-SESSION-STARTUP.md` and `remediation/NEXT-SESSION-EXECUTION-PLAN.md` are written as instructions for a "next session" (of 2026-12-05). The provenance file disclaims current status, but an agent reading the folder directly may not see it. Consider a short README in that folder that points to the provenance file; the byte copies stay unchanged.
  * **L2 Low, ID collision.** The audit ids F-120 and F-121 of 2026-12-05 collide with AUDIT-001's F-120 (Home emphasis) and F-121 (sign-in copy) in `docs/QA/AUDIT-001-RECONCILIATION.md` and `AUTONOMOUS-STATE.json`. Name the audit (for example "QA-2026-12-05 F-120") in the reconciliation items.
  * **Answer on (B).** Category "2 superseded" (non-ancestor, so retirement needs owner approval) is correct for 68 of the 69. It is not correct for `claude/purchasing-s2-lows` until M2 is resolved.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** The status of the other 40 QA findings. Native Windows behaviour for F-410. Whether the 4 retained branches (`claude/mig-tail1`, `docs/batch-naming`, `docs/handover-2026-12-05`, `chatgpt/local-backend-next`) have reasons beyond the lead's. Hosted CI: not applicable, no PR.
* **Verdict:** approve

## Required to approve (first round; all met, see the delta confirmation)
M1: remove the two unscreened V3 files from the import (or import the screened text). M2: carry the PURCHASING-S2-FOLLOWUPS L2/L5 resolution into integration, or keep `claude/purchasing-s2-lows` out of the superseded list. The 59 other recovered files (58 QA plus the protected-diffs batch 3 review) are approved as byte copies.

## Delta confirmation: b73a049d..72346b2f (one commit, 72346b2f; author: the lead; confirmed independently by this reviewer)
* **Scope.** One commit, parent b73a049d, five paths: `docs/INTEGRATION-STATUS.md` M (1 line), `docs/QA/findings/2026-12-05/README.md` A, `RECOVERED-EVIDENCE-2026-12-17.md` M, and the two V3 launch docs D. Against edd55afe the net change is 61 A and 1 M, with no product code. At the head, `check-docs.js` passes and `scan-secrets.js` passes (8248 tracked files, 2 documented allowances).
* **M1: CLOSED.**
  * Both V3 files are gone from their paths. Their 3 screened archive copies stay in integration.
  * A scan of every added or modified file against edd55afe finds no local account name, no home or WSL mount path, and no token or key.
  * `feature/local-v3-launch-candidate` keeps no unique content: 17 files are byte-identical in the archive, and 2 are in the archive with only the privacy placeholders.
  * Further mitigation within the rules (no force-push, no history rewrite):
    * (a) bring this work into integration as ONE new squash commit of the net tree on the integration head, not as a merge of `local/consolidation`. Integration history then never carries the unscreened blobs of b73a049d. This is a normal new commit, not a rewrite.
    * (b) list `feature/local-v3-launch-candidate` and, once consolidation is done, `local/consolidation` for retirement under the normal safeguards. The commits stay in the owner bundles; the public refs disappear.

    Objects already fetched by others, or cached by GitHub, cannot be withdrawn within the rules. This is acceptable, since the name was already public on the source branch.
* **M2: CLOSED.**
  * The `PURCHASING-S2-FOLLOWUPS` row at 72346b2f equals the row at `claude/purchasing-s2-lows` 233f3e6d byte for byte. The replaced integration row equals the row at 233f3e6d's parent, so the edit carries exactly the branch's own change, and it is the only line changed in the file.
  * `claude/purchasing-s2-lows` (head 233f3e6d) is now superseded-only. Its single branch-only commit changes only `docs/INTEGRATION-STATUS.md`, and its diff against the merge base 0077a055 (an integration ancestor) is exactly that row, which integration now holds. Every other line comes from the merge base.
  * So the branch has no unique content, and "2 superseded" (owner approval to retire, since it is a non-ancestor) is now correct for all 69.
* **L1: CLOSED.** `docs/QA/findings/2026-12-05/README.md` marks the folder as historical, points to the provenance file, says `NEXT-SESSION-STARTUP.md` describes 2026-12-05 only, and gives the `QA-2026-12-05/F-nnn` citation rule.
* **L2: CLOSED.** The note in RECOVERED-EVIDENCE gives the citation rule and records QA-2026-12-05/F-120 as the open reconciliation item.
* Delta verdict: approve at 72346b2f1664b368cbbc6f9e7bdbca6019372b16. Nothing was run against the real origin except `fetch`.

## Design fidelity
Documentation recovery only; no UI effect.
