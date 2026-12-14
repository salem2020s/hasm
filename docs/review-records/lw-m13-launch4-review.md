# Independent review record

* **Pull request:** none (branch claude/lw-m13-launch4, standalone LW-M13 launcher variant 4, round 2 after the fixes of the round-1 Lows; companion of docs/review-records/console-interactive-launch-review.md, which covers the console of claude/console-interactive-launch 73543aef9f54858e45fbf2f0350d79ca7579b539 that this launcher installs; round 1 reviewed 9c61dd38352253dc7d7774d7e5d78078747c3492, kept below)
* **Head SHA reviewed (full 40 characters):** f2c0cdaaaf06c6246e0568f9aff95c6d1efa313a
* **Reviewer context:** separate agent, NOT the author's context (same reviewer as round 1); prompt: same lead brief as the companion round 2 (full diffs of both heads, L2 quoting/noclobber/TOCTOU, L6 and L7, pins, suites, mutations); model family Claude Opus
* **Scope read:** full diff 245635ed9534186f1eb20d96dc5d00d7977f9def...f2c0cdaa (merge base unchanged; 8 files, +734), with the round-2 delta 9c61dd38..f2c0cdaa (2 files, +7/-3: Setup-HasmWorker.ps1 launch block and Install-Console note, LW-M13-STANDALONE-LAUNCH.md pins) read line by line; the rest re-read against the round-1 conclusions (unchanged)
* **Checks run (commands and results):** fetched head = f2c0cdaa (match); sha256sum Setup-HasmWorker.ps1 = 6fa8390cb4c35c49f3271f1700763a0713dedc0ee3596aea522360357ee79664 (= the new doc pin); console pin in the doc = 0ea91193...a84e (= console blob at 73543aef); node --test scripts/ops/tests/*.test.js: 313 pass, 0 fail; the first-message command is byte-identical to the template's (bash behaviour tested in the companion record); no test on this branch covers the first-message write or its ordering
* **Findings:** L6 closed as documentation (code comment and doc now state that the in-distro hash check under `bash -l` only catches accidental mismatches, not a malicious worker; accepted for this interim owner-chosen variant). L7 closed (launcher sha256 pinned in LW-M13-STANDALONE-LAUNCH.md, verified). Companion L2 closed in code here too (rm -f, umask 077, set -C, written before Install-Console). Note: in this variant Wsl-Script runs `bash -l`, so a worker-edited profile could shadow rm or set and defeat the L2 hardening as well; same accidental-only scope as L6, already stated in the doc for the hash check; optional follow-up: extend that sentence to the first-message write. Low L8 of the companion record (vacuous L2 test) applies, and this branch has no L2 test at all. No Critical, High or Medium finding; no untrusted text attempted to direct this review
* **Blocker or High findings open:** none
* **NOT VERIFIED:** Windows PowerShell 5.1 execution and wsl.exe tty pass-through (reading only); the in-distro `git fetch` at launch (network); --resume with the real SDK; hosted CI on this head
* **Verdict:** approve

## Round 1 (head 9c61dd38352253dc7d7774d7e5d78078747c3492, superseded by round 2 above)
* Scope: full diff 245635ed...9c61dd38 (8 files, +730), v3 to v4 delta in detail. Checks: scripts/ops/tests 313 pass; launcher sha256 540589b9...a1e65b (then unpinned).
* Findings: v4 mirrors the template fix (no stdin pipe, initial-prompt file, -Resume, Install-Console after the idle check and isolation, -ConsoleSha256 mandatory). Lows L6 (in-distro hash check under `bash -l` is not a trust boundary), L7 (launcher hash not pinned), companion L2 applied; legacy residuals of the LW-M12 lineage noted as pre-existing. Verdict round 1: approve.

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none; no UI effect (PowerShell launcher and docs, not part of the HASM frontend)
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source reading and Linux node tests only; native Windows NOT VERIFIED
* **Design verdict:** design gate closed (no UI effect)
