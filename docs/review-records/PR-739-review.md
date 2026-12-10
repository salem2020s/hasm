# Independent review record

* **Pull request:** #739
* **Head SHA reviewed (full 40 characters):** 7d67487c02cfea9b4f8f200e1e100890e47d2b67
* **Reviewer context:** separate Claude agent (Sonnet 5.5), fresh worktree, not the author's context; prompt summary: full-diff adversarial review of the Local-First workflow addition (CLAUDE.md, SESSION-ROTATION s18, BATCH-PLAN, LOCAL-CI-PARITY, WORKFLOW-METRICS, local-ci.sh) for gate weakening, script correctness/fail-closed/5432, parity honesty
* **Scope read:** full diff origin/main...7d67487 (6 files, 211 insertions); .github/required-checks.json; verification.yml, frontend.yml, ui-geometry.yml, desktop.yml, error-code-parity.yml, backend.yml command lines
* **Checks run (commands and results):** `local-ci.sh --list` ok; `--only docs-traceability,secret-scan,e2e-fullstack,bogus` gave PASS, PASS, SKIPPED, FAIL (exit 1, unknown check fails); default auto mode selected the 5 always-on checks, docs-traceability/ci-guard/secret-scan/dependency-scan PASS; guard-selftest started and not awaited; grep of the script for 5432 finds only the comment (no port use)
* **Findings:** (1) Medium, CLAUDE.md new section vs "Per task" rule: that rule requires per-task independent review and hosted CI on the exact commit; the new section moves to batch PRs without stating it supersedes/amends that bullet and the merge gate "(d)" (internal review per batch); say explicitly that per-task hosted CI is replaced by per-batch and that every phase of the batch is reviewed in the full-diff review. (2) Medium, local-ci.sh backend-build-test: schema `--check` steps come from a grep of backend.yml; if the format changes zero steps run and the check still PASSes (fail-open); require at least one match. (3) Medium, CLAUDE.md: PR modifies CLAUDE.md, so it is on the never-self-merged list and needs the recorded explicit owner instruction (owner authorized the section; the lead must record it); content beyond the Local-First section: none found. (4) Low, a real command exiting 99 is reported SKIPPED (exit-code collision with "cannot reproduce"); use a distinct sentinel and treat SKIPPED as non-zero exit or print a prominent "NOT PASSED" count. (5) Low, parity text inconsistent with behaviour: picomatch-artifact-inspection listed "partial" and e2e-fullstack "same script" in `--list` but both always SKIPPED. (6) Low, an empty selection (no check matched) exits 0 with nothing run; only the 5 always-on checks make this unreachable today. (7) Low, exit 0 with SKIPPED checks gives no distinct status; callers might treat rc 0 as parity. (8) Low, desktop-build/ui-geometry and dependency-scan parity partial (documented honestly in LOCAL-CI-PARITY).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** backend, frontend, postgres, playwright and tauri local runs (toolchains not exercised); guard-selftest result; equivalence of Node 22 local vs 24 hosted; BATCH-PLAN content against ROADMAP (not audited)
* **Verdict:** request changes

## Design fidelity
* **References inspected:** none; no UI effect (documentation and shell script only)
* **Requirement checklist:** n/a, no UI effect
* **Side-by-side image paths:** n/a
* **Measured values:** n/a
* **Evidence layers:** n/a, no UI effect
* **Design verdict:** no UI effect
