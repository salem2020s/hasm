# LW-M14 FINAL

**PUSH-PENDING** — validated HEAD `419c6d73c510dd659599d1a684b3bae0a4375e97`. The owner delivers with `git push origin HEAD:refs/heads/local/LW-M14`. Date 2026-12-14. Base `5cfffc8e9b26583a62456dde45eb87a9ff1ce502`.

## Milestones
IMPLEMENTED = code and tests exist (real counts). WIRED = not wired (Cloud-owned; see WIRING-REQUEST.md). OPERATIONAL = no (not claimed by Local) for every milestone.

| Milestone | Commits | IMPLEMENTED (unit / PG, executed = passed) | WIRED | OPERATIONAL |
|---|---|---|---|---|
| M-A document movement report | 034c6973b, ff1b29381 | yes (8 / 7 + 2) | not wired | no (not claimed by Local) |
| M-B daily transaction report | f95a94f05 | yes (4 / 6 + 2) | not wired | no (not claimed by Local) |
| M-C print sources I | 873dae820 | yes (6 / 6) | not wired | no (not claimed by Local) |
| M-D print sources II + standard templates | e39b23f22 | yes (40 / 5 + 2) | not wired | no (not claimed by Local) |
| M-E bank reconciliation report | df0612082 | yes (3 / 3 + 1) | not wired | no (not claimed by Local) |
| M-F allocation read surface | f2018ed64 | yes (3 / 5 + 1) | not wired | no (not claimed by Local) |
| M-G tracking reports and expiry register | fd9cd628d | yes (2 / 5 + 1) | not wired | no (not claimed by Local) |
| M-H numbering register | 188da3f68 | yes (3 / 2 + 1) | not wired | no (not claimed by Local) |
| M-I document flow | 674aaf537 | yes (4 / 2 + 1) | not wired | no (not claimed by Local) |
| M-J consolidation | 419c6d73c + evidence commit | yes (hardening 1 PG) | n/a | no (not claimed by Local) |

Totals seen: unit project 5492 passed; Hasm.Api.Tests 444 passed; Database project non-PG 100 passed, 3268 skipped (PG-gated); all 18 PG classes 53/53. Details in VALIDATION.md.

## NOT VERIFIED
- Overlap with `origin/main` and `origin/local/LW-M13` since the branch start (git fetch denied, NEEDS N-0): Cloud must merge-check.
- Visual quality of the standard-template PDFs (human review).
- Per-file compiler-warning count of this package's files in the full Release build.
- Collision of report ids with `ReportDefinitions.All` (REPORT-DEFINITIONS-NOTE.md).
- The standalone per-milestone full regression sequence: only the final full run was executed (all classes together), which covers the same ground.
- Reserve items R-1..R-10: NOT started (see below).

## Reserve list
R-1, R-2: blocked on permission codes not in the catalog (not checked afresh after a fetch). R-3, R-4, R-5, R-8: unblocked in principle but NOT started in this session; recorded here as remaining work, not as done. R-6, R-7, R-9, R-10: blocked per the brief.

## Owner / Cloud items
`CLOUD-REQUESTS.md` (one section per milestone with ACTIVATION BOUNDARY and proposed codes), `NEEDS.md` (N-0 fetch denied; N-E-1 no list-matches read in the reconciliation engine; N-E-2 one currency per bank account), WIRING-REQUEST, ENDPOINT-MATRIX-REQUEST, PG-REGISTRY-REQUEST, ERRORCODES-REQUEST, PERMISSION-NOTES, REPORT-DEFINITIONS-NOTE.

## How to integrate
Merge `local/LW-M14` milestone by milestone (each milestone is its own commit range, all files new), call the functions from WIRING-REQUEST.md after deciding the permission codes, add the matrix rows and registry counts.
