# LW-47 metrics (consolidated)

Branch `local/LW-47`, base `origin/main` at setup (`17ce6244`). Wall-clock times come from commit timestamps (the `date` command is not allowed in this sandbox); start of work is before the first commit and is not otherwise recorded.

## Time, cost, turns
| Item | Value |
|---|---|
| First work commit (task 1) | 2026-12-13T16:15:48+01:00 (previous parent commit 14:55:15+01:00 is the base) |
| Task 2 commit | 16:18:30 |
| Task 3 commit | 16:25:13 |
| Tasks 4 and 5 commit (resume session) | 17:00:28 |
| Task 6 and metrics (resume session) | after 17:00, uncommitted at the time of writing, committed in the final commit |
| Cost as printed by the console | first session (tasks 1 to 3, stopped by `error_max_turns` while starting task 4): **$2.0885683** as reported by the SDK. The resume session's cost and token counts are not visible to the agent: NOT RECORDED here; the owner's console shows them. Token counts of the first session: NOT RECORDED (not reported to the agent) |
| Turns | first session: reached the SDK turn limit (exact number not reported to the agent). Resume session: about 70 tool calls |

## Per task
| Task | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 S6 alerts + SMTP sender + S1 redactor revision | `Alerts/*`, `Diagnostics/*`, tests, `docs/PHASE-4.6.md` "S6 and S1-revision implementation notes" | complete (commit `b59b5b16`) | unit tests in `tests/unit/Hasm.Infrastructure.Tests` |
| 2 Support bundle health and schema sections (component) | `Diagnostics/SupportBundleSections.cs`, optional extension of the bundle writer, tests, phase notes "TR-4.6-BUNDLE-CONTENTS component notes" | complete, not wired (commit `342ae93b`) | unit tests incl. byte-identical old path for ordinary input (split-key lines are merged; corrected after review L-1) |
| 3 S8 evidence suite | `Diagnostics/OperationsEvidenceTests.cs`, `docs/evidence/lw-47/S8-EVIDENCE.md`; also fixed two redactor defects found by the suite (bundle split-key, PostgreSQL key-detail) | complete (commit `f1df3100`) | |
| 4 Bilingual runbook | `docs/RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md` | complete (commit `63b625bc`); Arabic text has NOT had an independent editorial review, stated in the file | reviewed against the code and phase notes by reading; no automated test |
| 5 Phase 5.1 load harness stage 2 | `tools/loadtest/soak.js`, `lib/soak.js`, `lib/soakstats.js`, `lib/soakreport.js`, five scenarios added to `lib/perf.js` and `lib/endpoints.js`, `tests/soak.test.js`, `docs/PERF-LOAD-STAGE2.md` | complete offline part (commit `63b625bc`); 60-minute run and any verdict NOT VERIFIED / not done by design | below |
| 6 S2 audit report | `docs/evidence/lw-47/S2-AUDIT.md` | complete, analysis only, no production file changed | greps and reading; nothing executed |

## Commands and results (all executed in this working tree)
| Command | Result |
|---|---|
| `node --test tools/loadtest/tests/soak.test.js` | exit 0: 16 tests, 16 passed, 0 failed (about 6.7 s) |
| `node --test tools/loadtest/tests/smoke.test.js` (stage 1, includes perf tests, unchanged) | exit 0: 18 tests, 18 passed, 0 failed |
| `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore` (build with 0 errors; many pre-existing warnings) then `--no-build -v q` | exit 1: **Failed 1, Passed 4694, Skipped 0, Total 4695** (1 m 7 s) |

The single failure is `Hasm.Infrastructure.Tests.LogRedactorTests.Only_the_adopting_sinks_use_the_redactor_S2_S5`, caused by THIS branch (new legitimate users of `LogRedactor`; recorded as N-1 in `NEEDS.md`, existing test left unchanged by rule; Cloud must update its expected list at integration). The two failures the assignment says are known on `main` did NOT fail in this run: I cannot name them (they were not observed here); they may be environment dependent. No other test failed.

## Defects found and fixed in own code
* Task 3 (first session): split-key redaction in the support bundle writer and PostgreSQL `Key (column)=(value)` detail were found by the evidence suite and fixed (commit `f1df3100`).
* Task 5 (this session): (1) `corrected` latency could be a millisecond below `service` when a timer woke early; now `corrected = max(done - intended, done - sent)`; (2) the soak CLI did not refuse an API URL on port 5432 by itself (the stage 1 guard checks only the declared database port); refusal added and tested. Both found by the new tests.
* A first attempt to commit failed silently in the sandbox (hook); the runbook commit was redone together with task 5 (no content lost).

## Blockers (NEEDS.md)
N-1 only: the existing pin test above. No owner decision or missing dependency was needed.

## Owner interventions
None requested. The session was interrupted once by the SDK turn limit and resumed with the same assignment.

## Known gaps and what Cloud must do at integration
* Update `LogRedactorTests.Only_the_adopting_sinks_use_the_redactor_S2_S5` to expect `AlertChannel.cs, SmtpAlertSender.cs, SupportBundle.cs, SupportBundleSections.cs, WindowsServiceHost.cs` (alphabetical, ordinal) after reviewing those users (NEEDS N-1). Further P1/P3 changes proposed in `S2-AUDIT.md` add users too.
* Apply the prioritised changes of `S2-AUDIT.md` (P1: redaction in non-service mode is the main one); all are outside this package's allowed paths.
* Wire alerts, SMTP and bundle sections with the 4.5 work (see phase notes); the real SMTP transport and Windows ACL behaviour are NOT VERIFIED.
* The new node test file `tools/loadtest/tests/soak.test.js` is not loaded by `smoke.test.js` (unchanged by rule): Cloud decides whether to add it to the existing CI step (`.github` is outside this package). `tools/loadtest` changes alone do not trigger that job (see `tools/loadtest/README.md`).
* The 60-minute soak, a reference-environment run and any pass/fail threshold (OD-PERF) are not done and not claimed. Audit export/verification evidence belongs to LW-46.
* No PostgreSQL tests were written, so the protected PostgreSQL registry needs no entry.
