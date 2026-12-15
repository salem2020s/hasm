# Independent review record: company 0086 rename delta and system 0049/0052/0053 review fixes

* **Pull request:** none (review of integration branch artifacts; no PR)
* **Head SHA reviewed (full 40 characters):** 8afb5bd35832b1f8f2ec5ae7bf2cb9d068aa5a2a
* **Reviewer context:** separate Claude Sonnet 5.5 subagent session (prompt: independent delta review of (A) company 0086 renumbering from 0087 and (B) system fixes at 7833d1b8e against Opus findings M-1, L-1, L-2, L-3, L-6, L-7); NOT the author's context; no PostgreSQL run
* **Scope read:** (A) `git diff` 74923174a..8afb5bd35 for `docs/strategy/mig/final/company/` (6d11c8f9c), the 0086 candidate, generator, dictionary, patch, INDEX.md; (B) 6bc34ef9f..7833d1b8e (5 files under `docs/strategy/mig/`), Opus record `mig-system-final-review.md` (branch origin/claude/mig-system-review)
* **Checks run (commands and results):** all executed, listed below:
  * A1: `git show 74923174a:.../0087_...candidate` (sha ab3a80d248a865e47a962dc274bc284f93d70edbee80e530654073ec64ad0b4e) vs `0086_...candidate` (40951257a9ef56e4fda3ac5f48550558310eaa5532d889adfbc03722542bc4a6): `diff` shows ONLY line 1 (header comment) changed; line 5 `CREATE INDEX k_46a146f7 ON t_2db8cf1f (c_629e971c) WHERE c_4c6c6496 = 1600;` is byte-identical, lines 2-4 identical. The generator diff 0087 -> 0086 is only the number, D-659 -> D-660 text and the defaultNumber; the dictionary differs only in the generator file name comment.
  * A2: in a throwaway worktree of the head, `git apply --check` plus apply of patches 0078, 0079, 0080, 0081, 0082, then 0086 in order: all applied; each of the six `tools/schema/company-00NN-*.cjs --check` printed "schema files match the generator"; the written `Migrations/0086_company_audit_upload_evidence.sql` has sha256 40951257... (equals candidate).
  * A3: recomputed sha256 and byte size of every `.candidate`, `.draft` and patch file in `final/company/`: all 6 SQL, 6 dictionaries, 6 generators and 6 patches equal the INDEX.md values (0086: SQL 40951257... 1270 bytes, generator b369fa83..., dictionary e08d21f0..., patch c047601e...).
  * B1: `git diff 6bc34ef9f 7833d1b8e`: 5 documentation files; no SQL candidate changed. `sha256sum` 0049 SQL = 0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43 and 0052 SQL = f838a00d51d99c3b8a82db281ddb89423ab96e6e67bcb0a279098c4c21122659 (unchanged); generator `--print` of 0049 and 0052 (copied into a throwaway tools/schema) reproduces exactly these two hashes.
  * B2: patch hashes in system INDEX.md recomputed: 0049 patch d9b89247..., 0052 generator 49e2f403..., 0053 spec 7e20d313... all match.
  * B3: `git apply --check` + apply of `0049-protected-changes.patch.draft` then `0052-protected-changes.patch.draft` on a clean checkout of the head: both applied (modifies backend.yml, ApprovedTriggerSwitches.cs, MigrationTriggerSwitchAllowlistTests.cs). The test patch adds the 0049 entry to the Pinned list and changes the pinned count 29 -> 30.
  * No PostgreSQL, no dotnet build or test was run; SQL syntax NOT VERIFIED.
* **Findings:** no Critical, High or Medium; Lows listed below (severity, location, resolution):
  * Closed A: 0086 is a header-only change versus the Opus-approved 0087 bytes; CREATE INDEX byte-identical.
  * Closed M-1: no API runtime grants on the four DR tables stated in INDEX (0052 row), the 0052 generator comment and `0055-DESIGN-RESOLUTION.md` line "NO SystemRuntimePrivileges grants". Low (documentation) residual: the 0052 SQL header text still says "runtime grants are code: SystemRuntimePrivileges, a companion change"; it is explicitly disclosed in INDEX "Decisions" (kept to preserve the hash). Accepted.
  * Closed L-1: INDEX now says "apart from the header line and line 6 (generator file name)".
  * Closed L-2: 0049 patch updates the allowlist test (Pinned list, count 30) and the frozen-count comment; applies. Low observation: the comment appended to the frozen-count line in `ApprovedTriggerSwitches.cs` is awkwardly placed ("they (the 30th is M2b ...)" mid-sentence, and still says "first 26 entries ... 27th and 28th") and does not mention the 29th; cosmetic, fix before the owner is asked for the patch hash (the hash changes).
  * Closed L-3: 0053 spec adds the regex refusal of IF EXISTS/CASCADE/RESTRICT/combined actions, the same-migration ADD CONSTRAINT pairing, and writes up the additive option B.
  * Closed L-6: INDEX 0052 row now lists the code requirements (0-row consume UPDATE is failure; admin command bounds the high-water seed to the database clock).
  * L-7 (file-name `system_` infix): not renamed; recorded as an open lead decision before authorization in INDEX. This is a documented decision, not a fix; Low, open by design (a later rename voids all hashes).
  * Severity summary: no Critical, High or Medium. Lows: the 0052 header sentence, the comment placement above, L-7 open decision.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** any PostgreSQL behaviour or SQL syntax of 0078-0082, 0086, 0049, 0052; MigrationGuard acceptance; dotnet build and unit test run of the patched test files; lock/duration of the 0086 index build. No independent Opus review of the final 0086 bytes beyond showing byte equality with the Opus-approved 0087 index statement.
* **Verdict:** approve

## Design fidelity
no UI effect: documentation and migration candidate files only.
