# CI gate and ruleset validation record (owner-authorized disposable validation PRs 490 and 491, 2026-12-04)

Status: evidence record. Nothing here claims complete deliberate-bypass protection (V-10 and V-11 stay HASM 1.0 release acceptance blockers).

## 1. Configuration verified through the GitHub API after the owner applied the ruleset
Ruleset `ProtectMain` (27403223): enforcement `active`; target `~DEFAULT_BRANCH`; `bypass_actors: []`; rules `deletion`, `non_fast_forward`, `pull_request` (approvals 0, no code-owner review), `required_status_checks` with `strict_required_status_checks_policy: true` and the six contexts `ci-guard`, `secret-scan`, `dependency-scan`, `docs-traceability`, `guard-selftest`, `merge-gate`, each with `integration_id: 15368` (GitHub Actions). Last updated 2026-12-04T15:04:38Z.

## 2. Validations
| # | Validation | Evidence | Result |
|---|---|---|---|
| 1 | Positive case: a clean PR is eligible | PR 490 (harmless docs file, head `56592af4`, contains `main` `849adde1`), NON-draft: all six required checks success, `merge-gate` log "All required checks are green on 56592af (2 evaluations)", `mergeable_state: clean` | PASS (not merged) |
| 2 | Negative case: a failing PR is blocked by the ruleset independently of draft status | PR 491 (deliberately broken link, head `60b234be`): `docs-traceability`, `guard-selftest`, `merge-gate` failed; `mergeable_state: blocked` while DRAFT and again after it was marked ready for review (non-draft) | PASS (not merged) |
| 3 | Strict up-to-date enforcement | After the first ordinary merge (PR 481, merge commit `1303bb70`) moved `main`, PR 490 (head `56592af4`, ALL six required checks green, non-draft) reported `mergeable_state: behind` (`behind_by 8`): it was `clean` before the merge and is no longer mergeable although every check is green | PASS |
| 4 | Rejection of forged checks from an untrusted integration | The Claude App identity has Checks write at GitHub level, but a `POST /check-runs` attempt from the session was refused by the Cloud proxy: HTTP 403 "Write access to this GitHub API path is not permitted through this proxy" (three attempts, names `docs-traceability`, `guard-selftest`, `merge-gate` on the head of PR 491). No forged check could be created, so the ruleset's rejection of a check from another integration could NOT be demonstrated from this session | NOT DEMONSTRATED. Verified: the proxy blocks check-run writes (second layer) and every required context is pinned to integration 15368 (first layer, API-verified). UNVERIFIED: GitHub's actual rejection of a non-Actions check run (needs a second integration the owner does not have and has not authorized). Recorded as a residual item under V-11 |
| 5 | Post-merge `main` CI on `849adde1` (merge of PR 493) | `verify-head.js --main-push 849adde1e287e759b9ad793ba255e5bd29887793`: "All 11 push workflow run(s) of 849adde completed successfully". The earlier merge `ba512f89` (PR 480): 11 of 11 successful | PASS |
| 6 | First ordinary merge under the new ruleset | PR 481 (CLAUDE.md restructure, owner-authorized): independent review recorded and bound to the reviewed code head, exact head `94ffdf90` with all six required checks green (`verify-head.js`: "All required checks are green on 94ffdf9"), `mergeable_state: clean`, merged with the head SHA pinned: merge commit `1303bb70` | PASS |

## 3. Defects found during the validation
`ci-guard` crashed on every PR after PR 480 (MODULE_NOT_FOUND: the base guard was copied alone). Found by PR 490, fixed by PR 493 (D-414), reviewed independently. The validation PRs therefore also demonstrated that `merge-gate` fails closed on a real failure.

## 4. Disposable PRs
PRs 490 and 491 were closed without merging (state `closed`, `merged: false`); their branches are disposable and left in place. They contain only documentation files that must never reach `main`.
