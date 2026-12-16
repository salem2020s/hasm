# Independent review record: LB-MASTER-03-FULL runtime compatibility (existing LB-NEXT console and bridge)

* **Pull request:** none (no PR, no hosted CI, by brief); candidate branch `chatgpt/console-v08`, diff against 219d8a6f23b7c492b1183dcd74840cfa1e31d36e
* **Head SHA reviewed (full 40 characters):** 23ab0bd9fedae193f511b7370cdd28c0be3879da
* **Reviewer context:** separate Claude subagent (model family Claude Opus 5.5) launched by the Cloud lead. I am not the author (the candidate was written by ChatGPT). Brief summary: adversarial review of the exact candidate; run py_compile, the 31-method module, the historical console suites and the node suites; review the PowerShell bridge read-only if no pwsh is available; check old-task preservation, exact five-phase/17-path scope, content tripwires, per-commit history audit, direct-child pin, duplicate-key loader, effective push URL, delivery kit scope recheck, PG wrapper argv, manual Publish for M3; run mutation probes; re-dispose prior findings M-1..M-3, L-1..L-5; no PostgreSQL, no installation, no edits to the code under review. A coordinator update during the review asked me to split the findings into STARTUP-CRITICAL and DELIVERY-ONLY and to give a startup-critical verdict first. Both are below.
* **Scope read:** the full diff 219d8a6f..23ab0bd9 (3 files changed, 552 insertions, 40 deletions, 4 commits; no added file): `scripts/ops/local-sdk/console/hasm_console_lb_next.py`, `Invoke-HasmLBNextOwnerBridge.ps1` and `test_has_m_console_lb_next.py`. I read the surrounding unchanged code the diff depends on: `allowed_write`, `kit_scope`, `supervised_setup`, `run_argv`, `git_argv`, `supervised_commit`, `_git_rule`, `_cmd_rule` (rm/cp/mv), `pg_wrapper_args_error`, `_dotnet_rule`, session lock, and bridge Invoke-Checked/Stage/Publish/Wake. Context docs on `claude/lb-master-03-full-prep` @ f11a9f856cfd: OWNER-LAUNCH-LB-MASTER-03-FULL.md, RUNTIME-VALIDATION.md (latest section), REVIEW-REQUEST.md (latest section), PREP-STATUS.md (latest sections), LB-MASTER-03-FULL-ASSIGNMENT.md (sha256 d5ef9c36...0932 reproduced), BACKEND-PACKAGE-ADMISSION-TEMPLATE.json. Prior review `docs/review-records/lb-master-03-full-runtime-review.md` on `claude/lbm-03-runtime-review`. Namespace conventions of the approved source base b83fc1f6c8d7.
* **Checks run (commands and results):** (1) `git rev-parse HEAD` = 23ab0bd9fedae193f511b7370cdd28c0be3879da. `git diff --stat 219d8a6f..HEAD` gives 3 files, +552/-40. 219d8a6f is an ancestor. Blob and SHA-256 of the three files match RUNTIME-VALIDATION.md (9d653b85/3732e61c..., 78ce8227/78fc7ac3..., 7d52e3bc/f2cd556d...). (2) setup.sh 6b877f21, finish.sh 8f3166fd, submit.sh ff592ad1, `scripts/test-pg/local-pg-test.sh` f0c7c492 and hasm_console_v07.py d7f427f7 match the documented blobs. `git diff b83fc1f6..HEAD` on setup/finish/PG wrapper is empty, and no SDK, launcher or new tool appears in the diff. (3) `python3 -m py_compile *.py` in console: OK (Python 3.13.18). (4) `python3 -m unittest -v test_has_m_console_lb_next`: Ran 31 tests, OK (20 historical: Admission 14 + Ledger 6; 11 new: Master03Admission 8 + Master03RealGit 3). (5) Historical suites, run unchanged: `test_hasm_console_v08` 16 OK and `test_hasm_console_v09` 25 OK (console dir). In `tests/console`: `test_console_v07` 90 OK, `test_console_terminal_flood` 24 OK, `test_console_reliability` 23 OK. (6) `node --test tests/*.test.js` in `scripts/ops/local-sdk`: 299 tests, 293 pass, 0 fail, 6 skipped (all six are pwsh/PowerShell checks, NOT VERIFIED: no pwsh here). (7) Old-task parity probe, loading the 219d8a6f module next to the candidate: lb-next `supervised_prompt_text` is byte-identical, `RECOVER_PROMPT` is identical, the `manifest_error` source is identical, `allowed_write` gives the same result on a 25-path battery, and `_cmd_rule` behaves the same for npm and the PG wrapper. (8) Template probe: `m3_manifest_error(template)` = "not admitted for launch" (PREPARED_NOT_ADMITTED). With status APPROVED_FOR_LAUNCH and a reservation record it returns None: 18 entries, five phases, hash d5ef9c36. (9) Real-git probes on the test fixture. A non-direct-child pin is refused. In delivery history the following are each refused: an exec-mode change, a foreign author, a changed effective push URL, the wrong branch, a symlink, a deletion, a case collision (PLAN.md/Plan.md) and a merge commit. A valid delivery returns None. Write-guard battery: `.cs` under evidence, a hidden file, nul.md, aux.json, trailing dot, trailing space, `lb-master-03-fullX/`, wrong-case `reporting/`, a colon and fullwidth `ｃon` are all refused. A nested evidence `.md` is allowed. (10) Content tripwire probes: see DM-1 and DL-1. (11) 35 mutations of a scratch copy of the console (the code under review was not modified), each run against the 31-test module. 21 were caught and 14 survived (DL-2). (12) `node tools/verify/check-review-record.js` on this record (result in the commit). No PowerShell, Windows, WSL, SDK, dotnet or PostgreSQL was run.
* **Findings:** 0 Critical, 0 High, 1 Medium, 4 Low, 2 Info; detailed in the sections below.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** PowerShell bridge parse and execution (no pwsh or Windows PowerShell on this VM; reviewed read-only only; the owner's target parse and the disposable Stage check with `-Task lb-master-03-full` at an empty clone, which must report NO_LOCAL_COMMITS, remain mandatory before relying on delivery). Windows PowerShell 5.1 ConvertFrom-Json behaviour on duplicate keys (the Python loader refuses them first at setup). The installed WSL kit, the real Claude Agent SDK and honouring of hooks. setup.sh run with `--task lb-master-03-full` on the target. Real PostgreSQL (`local-pg-test.sh` not run, by brief). Actual final pin and ADMISSION.json (not yet created; the template was checked only with synthetic status and reservation values).
* **Verdict:** request changes

## STARTUP-CRITICAL VERDICT: APPROVE for 23ab0bd9fedae193f511b7370cdd28c0be3879da

This verdict covers setup, phase-check and readiness, scope enforcement during execution, test execution including the PG wrapper argv, continuous operation and recovery, old-task preservation, and every path by which out-of-scope or protected content could be written. I found no startup-critical defect.
- **Setup:** `supervised_setup` derives the task from `local/<task>` in `.git/HEAD`. For M3 it requires:
  - the pin to be a direct single-parent child of b83fc1f6, adding exactly the two 100644 metadata files;
  - a duplicate-key-refusing loader (mutation caught);
  - an exact manifest with 17 paths plus `docs/evidence/lb-master-03-full/**`, five phases, exact per-phase paths, empty capabilities and edit_existing;
  - the assignment hash and brief to match;
  - the kit and workdir scope copies to be identical;
  - a case-insensitive refusal of base path, ancestor-as-file, subtree and evidence-root collisions (mutations caught);
  - the effective push URL from `git remote get-url --push origin` (mutation caught).
- **Writes:** `allowed_write` for M3 accepts only the 17 exact names plus `.md/.json/.txt` under the evidence root. It refuses protected names, device names (including COM0/LPT0), dot components and case aliases of base files. Symlinks are resolved by the existing realpath check.
- **Command rules:** npm/npx are refused for M3. `dotnet test` is limited to the unit and API projects, so the PostgreSQL project is refused. PostgreSQL runs only through `bash scripts/test-pg/local-pg-test.sh` with the argument whitelist. There is no port or connection argument, so 5432 is unreachable through the console. The relevant mutations are caught.
- **Recovery:** recovery uses `M3_RECOVER_PROMPT` with the M3 evidence path.
- **Old-task preservation:** the lb-next profile is byte-identical in prompt, recovery, manifest validation, write guard and command rules.

## Findings (B) DELIVERY-ONLY (history audit, completion/finish acceptance, bridge)

- **DM-1 Medium**, `hasm_console_lb_next.py` `m3_content_error` (regex `\b(?:partial|ModuleInitializer(?:Attribute)?)\b|\[\s*(?:assembly|module)\s*:|\\[uU][0-9a-fA-F]`), mirrored in bridge `Assert-M3Source`. The tripwire is lexical over the whole file. It therefore refuses legitimate C# that the brief requires to be allowed:
  - Probes that return "forbidden C# declaration or escape":
    - a comment `// a partial-scope company ...`;
    - a string `"... shown with a partial scope"`;
    - a parameter `bool partial`;
    - test strings `"‮"` and `"ا"`.
  - These are realistic triggers. On the approved base, `Reporting/AggregationReport*.cs` and `ReportCatalogAndAggregationTests.cs` use "partial" in comments, strings and a parameter, and P-B-1 adds `ChequeAndAggregationReportDefinitions.cs`. `PrintHostileInputTests.cs`, `PrintTemplateRenderingTests.cs` and `PdfReportRenderer.cs` use `\u` escapes, and P-B-3 adds `PrintPreviewServiceTests.cs`.
  - The check runs only at completion, finish and bridge audit. It does not run at commit time: neither `/commit` nor the model's allowed `git commit` checks content.
  - It audits every historical commit, and the worker cannot rewrite history. A single such commit therefore makes `completion_state` INVALID and `/finish` and Stage refuse until the console is changed.
  - The assignment says only "no partial declarations ... or obfuscated declarations". It does not warn about the word in comments or strings, or about `\u` escapes.
  - The defect is fail-closed: nothing out of scope can be written. It is not startup-critical, because a corrected console re-evaluates the unchanged history.
  - Correction:
    - Strip comments and string literals before matching.
    - Match `partial` only as a type or member modifier (for example `\bpartial\s+(?:class|struct|interface|record|void|[A-Za-z_])` on the stripped text).
    - Allow `\u` escapes inside string and char literals, or drop that rule in favour of the existing identifier/namespace checks plus semantic review.
    - Add positive tests for the cases above.
    - Optionally run the same check in `supervised_commit` and in the `git commit` rule, so that a violation is refused before it enters history.
  - Interim: the lead may add one sentence to the assignment before the pin: "in C# files do not use the word partial, even in comments or strings, and do not use \u escapes". This changes the assignment hash, which is still unpinned. Equally, the lead may accept the risk and fix DM-1 while Local works.
- **DL-1 Low**, the same tripwire can be bypassed by a comment between `namespace` and the name. The probe `namespace /*x*/ Hasm.Infrastructure.Access { public class Y{} }` returns None, because the namespace regex requires `namespace\s+Name`. A non-partial type in another namespace cannot extend existing types: a duplicate type is a compile error, and `partial` is refused. Static constructors and `IHostedService` implementations also pass. All of this is consistent with the documented "tripwire, not a parser", and Cloud semantic review remains mandatory. Correction: strip comments before the namespace match (it shares the DM-1 fix).
- **DL-2 Low**, test gaps: 14 of 35 mutations survive the 31-test module.
  - Survivors:
    - the delivery-time push-URL recheck (the setup-time check is caught);
    - the delivery manifest recheck;
    - the delivery branch check;
    - the generic merge-base ancestor check;
    - the pin direct-parent check;
    - the raw-mode regex widened to 100755;
    - the history identity check;
    - the history merge-commit check;
    - the history case-collision check;
    - the manifest phase-count check (a four-phase manifest with the full 18-entry scope would be admitted by Python; the bridge refuses it by count);
    - use of `M3_RECOVER_PROMPT` in `pilot`;
    - the M3 checks in `completion_state` and `supervised_finish`, plus the lock symlink check.
  - Caught: the duplicate-key hook, both setup push-URL mutations, the delivery kit-scope recheck, the base ancestor-as-file, subtree, casefold and evidence-root checks, the pin extra-file check, the history allowed_write and content checks, the partial, `\u` and namespace rules, both PG argv relaxations, the dotnet project gate, the npm block, device names, the base collision in the write guard, and capabilities.
  - The behaviour behind the most important survivors was verified correct by my real-git probes in check (9), so this is a test-coverage gap, not a code defect. Correction: add a negative test per survivor (pin as grandchild, exec mode, foreign identity, merge, case collision, four-phase manifest, branch and push-URL change after setup).
- **DL-3 Low**, a deletion or rename is a permanent history refusal. `rm <allowed file>` plus `git add <path>` stages a deletion. The model's allowed `mv` does the same for a rename, and `git commit` does not refuse it, because the M3 content and history checks are not applied at commit time. A deletion record makes `m3_raw_changes` raise. This is fail-closed. Correction: refuse staged deletions for M3 in the `git commit` rule (the `/commit` helper already refuses deletions), or tell the worker in the assignment.
- **DL-4 Low**, the bridge has no automated secret scan before Publish. For M3, `-AutoPublishIntake` is refused, so Publish requires an explicit exact-head owner command after content and secret review (OWNER-LAUNCH). This satisfies old L-5 for M3. The secret check remains a manual owner obligation.
- **Info DI-1**: the session lock `kit/tasks/lb-next.session.lock` is shared by both tasks, so an lb-next and an M3 session cannot run at the same time ("LB-NEXT session already running"). The owner should not expect parallel runs. The symlink-then-open pattern is a minor TOCTOU. The bridge mutex `Local\HASM-lb-next-OwnerBridge` is also shared. It is held only per iteration, so two Watch loops may log a warning.
- **Info DI-2**: `run_argv` merges stderr into stdout, so a git warning makes the M3 parsers fail closed (no bypass). The PowerShell bridge decodes git output with the console code page, so the FFFD check is weaker there than in Python. Python is the first gate.

## Disposition of the prior review's findings (superseded alternate console, re-evaluated on the new code)

| Old finding | New implementation | Status |
|---|---|---|
| M-1 envelope allowed semantic C# changes (partial PermissionCatalog, ModuleInitializer, assembly attributes, DI/Module names) | The scope is now 17 exact file names: no DependencyInjection, *Module, AssemblyInfo or PermissionCatalog file is grantable (test_no_scope_expansion). The content tripwire refuses partial, ModuleInitializer, `[assembly:`/`[module:`, `\u` escapes and namespaces outside the module, in Python and the bridge, per commit. | Closed for the security intent. It over-refuses (DM-1) and has a comment bypass (DL-1). Semantic review remains mandatory. |
| M-2 reserved runbook and Inbox paths | Removed. No docs/runbooks or Inbox path; only Reporting, PrintTemplates, Alerts and the two test projects. | Closed (path level; the lead's final reservation recheck still applies) |
| M-3 five surviving mutations | Duplicate-key loader, setup push URL, delivery kit scope, base subtree/ancestor and PG argv mutations are now all caught. Other survivors are listed in DL-2. | Closed for the five named; new gaps in DL-2 (Low) |
| L-1 cumulative-diff-only audit | `m3_history_error` audits every commit (identity, raw mode, path, case collision, content). A reverted intermediate forbidden change is refused (test plus my probe). | Closed |
| L-2 `$` vs `\z` in bridge regexes | All changed and pre-existing anchors in the bridge use `\z`. | Closed (by reading; pwsh NOT VERIFIED) |
| L-3 COM0/LPT0 | `COM[0-9]`/`LPT[0-9]` in Python and the bridge; the test covers COM0 and LPT0. | Closed |
| L-4 bundle fsck | M3 fetch uses `-c fetch.fsckObjects=true -c transfer.fsckObjects=true`. lb-next is unchanged. | Closed for M3 |
| L-5 auto-publish without secret scan | AutoPublishIntake throws for M3; manual exact-head Publish only. | Closed for M3 (DL-4 notes the manual obligation) |

## Bridge review (read-only; DELIVERY-ONLY)
- **Default `-Task lb-next`:** worker, backup, branch, intake ref, export regex, fetch and mutex are identical to the old values. Changes are limited to `$`→`\z`, which is stricter.
- **M3 inputs:** the pin is a direct child, `--name-status` shows exactly two A rows, and both files are 100644. Scope, phase paths, assignment hash and reservation are required.
- **M3 per-commit audit:** identity, protected regex, mode, A/M consistency, case collisions, file/ancestor and subtree collisions, path components and content are checked.
- **Native calls:** all use argument arrays; there is no Invoke-Expression.
- **Push:** a non-force exact-head push to `refs/heads/local/<Task>`.
- **Wake:** writes `<Task>.resume.json`, which matches the Python `resume_signal_path`.

## Design fidelity
no UI effect: the change touches only the Local console, its Windows owner bridge and their tests; no screen, component, token or UI string.
