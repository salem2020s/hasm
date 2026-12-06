# Independent review record

* **Pull request:** #578
* **Head SHA reviewed (full 40 characters):** db5fd22fe4c6a80506d23dd61480094a16b4aa50
* **Reviewer context:** separate Claude agent (Sonnet 5.5, claude-sonnet-5-5) launched by the lead session; not the author's context; prompt summary: full-diff review of PR 578 against origin/main, check protected files, check each newly MERGED phase against GitHub and ROADMAP.md, check generator consistency, assess ready/blocked output.
* **Scope read:** full diff origin/main...db5fd22 (docs/ROADMAP.md, tools/roadmap/generate.js, tools/roadmap/phases.js); scripts/ops/hasm-query.js (ready/blocked logic, lines 176-312, unchanged by the PR); docs/ROADMAP.md Delivered table and phase sections.
* **Checks run (commands and results):** git diff --stat (3 files, none protected: no tools/verify, workflows, required-checks, CODEOWNERS, CLAUDE.md; scripts/ops untouched, so the completeness check is not loosened). `node tools/roadmap/generate.js --check` rc=0 (CHECK OK total 127, phases 42, same counts basis). `node --test scripts/ops/tests/*.test.js` 37 pass 0 fail. `gh api repos/salem2020s/hasm/pulls/<n>` for #16 #17 #24 #25 #27 #31 #33 #35 #37 #40 #42 #43 #45 #46 #53 #54 #56 #58 #63 #64 #65 #68 #69 #75: all merged=true into main, merge commit prefixes equal the ones cited. `node scripts/ops/hasm-query.js ready` returned 3.8C, 3.8D, 3.12, 3.13, 4.0, 4.1; `blocked` returned 25 phases. tools/roadmap has no test files (none exist to run).
* **Findings:** Medium x1 open, Low x3 (the Medium must be fixed per the Per-task rule; data changes themselves verified correct); details:
  * Medium, scripts/ops/hasm-query.js readyBlocked (line 197-202) with phases.js: "ready" is every non-MERGED phase whose prerequisites are MERGED, so five of six ready items (3.8D, 3.12, 3.13, 4.0, 4.1) are In progress with large open remainders (and 3.8D/3.13/4.1 carry open owner items), and only 3.8C is Not started. A caller choosing the next task from `ready` is misled. Recommended minimal fix (not weakening any check): keep the refusal/completeness logic, add a state classification in the output (for example `ready` items carry `started: true|false` or a separate `in_progress` list/`--status in-progress`) derived from the state text, and fix the warning wording. Not fixed in this head.
  * Low, tools/roadmap/phases.js: 3.8A lists prerequisite 4.0 while 4.0 is In progress and 3.8A is MERGED; harmless for the tool but an inconsistency in the data (pre-existing).
  * Low, scripts/ops/hasm-query.js STATE_WARNING still says completion of others is "UNKNOWN" and refers to PR 478; the text is stale now that all 46 phases have state (pre-existing, tool untouched).
  * Low, tools/roadmap/phases.js: the four delivered phases are synthetic entries (empty srs/deliver, risk "L") filtered out in generate.js; 3.2A risk "L" and 3.4 title merging 3.4B are not the roadmap values. Not shown in any generated output, so no effect today; a later consumer of phases.js other than generate.js would see them.
  * Verified, no finding: every newly MERGED phase (3.7A-D, 3.8A, 3.8B, 3.9A-C, 3.10, 3.11) and 3.2A, 3.2B, 3.4/3.4B, 3.6 cites merged PRs; the phases listed in the Delivered table of ROADMAP.md (3.2A, 3.4, 3.6) match; scope remainders cited in the state text are explicitly moved to named later slices (3.10 document tax wiring to 3.13 S4d-7; 3.11 margin control to 3.13 S5b, D-207), none gated on an open owner decision. ROADMAP.md diff changes only the state strings (22 lines), and the generate.js filter keeps generated tables/counts unchanged (--check OK).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the phase-scope completeness of 3.8B, 3.9A, 3.10, 3.11 beyond the cited PR list and the ROADMAP/reconciliation text (no code-level audit of every deliverable); that 3.2B (general ledger) has no unmerged remainder beyond the cited PR; GitHub Actions status of the head (GraphQL unavailable from this session; verify-head.js not run); mergeability.
* **Verdict:** request changes

## Design fidelity
* **References inspected (path or image name; the reviewer opened each personally):** no UI effect: documentation and roadmap data only; none
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** no UI effect
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** no UI effect
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source only; nothing else applies
* **Design verdict:** design gate closed (no UI effect)
