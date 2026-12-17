# Independent review record: Q-L4 Windows/Tauri validation evidence

* **Pull request:** none (Local-led integration branch review; candidate branch `local/q-l4-windows-tauri`, owner directive: review by a Local agent other than the author)
* **Head SHA reviewed (full 40 characters):** f8f89990788cbae9486cb0320b1dcd9dcc6de591
* **Reviewer context:** separate Local agent, Claude Sonnet, NOT the author (author: the Local lead). Full diff read against `origin/feature/batch-1-2-cloud` @ e356b8e3c6d5 (`git diff origin/feature/batch-1-2-cloud...<head>`), merge check by `git merge-tree --write-tree` (clean, no conflict markers; the expected CLOUD-REQUESTS.md add/add is not a finding). Prompt: coordinator message "independent review of three candidates" (correctness, glossary, UI-MOD-BATCH-1 hot files, public-repo privacy, tests that assert the claims, own mutation probes).
* **Scope read:** the whole diff (27 files, docs and evidence only (docs/evidence/queue/**), no code, no Rust, no workflow)
* **Checks run (commands and results):**
* Privacy: added lines of the diff scanned for the local account name, home and Windows profile paths, e-mail, tokens: none (only placeholders `<home>`, `%USERPROFILE%`, `<user>`; the one WebView2 path is the system `Program Files` folder). The embedded screenshot `launch-smoke-first-run-ar.png` was opened: title bar and first-run dialog only, no personal data.
* Hot files: none touched (no src change at all).
* Claims against the files: Q-L4-STATUS result table (cargo test 9 passed, debug build exit 0, launch smoke PASS, Q-L5 head 17 passed) matches the raw transcripts q-l4/*.txt; every NOT RUN item (address submission, pwsh 7, clean-VM acceptance) is stated as NOT RUN; the later correction that APPDATA redirection did not isolate the owner profile is recorded honestly.
* Not re-executed (Windows host steps are not reproducible in this Linux session).
* **Findings:**
* Low L1 (q-l4/launch-smoke.txt): the first sentences still say isolation 'kept the owner profile untouched'; the correction is only in Q-L4-STATUS.md. Add a one-line pointer to the correction in launch-smoke.txt. No code effect.
* Low L2: the 18 placeholder-rewritten evidence files (q-l3/build-package.txt, csharp-pins.txt, ...) churn about 400 lines; verified that the rewrite is placeholder-only by sampling, a full semantic diff was not done.
* Critical 0, High 0, Medium 0, Low 2.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** Windows 11 execution results (cargo test, tauri build, launch smoke) were NOT re-run by the reviewer: LOCAL EVIDENCE of the author on the owner host, not V-1/V-2/V-4 acceptance. Runtime address submission is NOT RUN by the author as well.
* **Verdict:** approve

## Design fidelity
Q-L40
