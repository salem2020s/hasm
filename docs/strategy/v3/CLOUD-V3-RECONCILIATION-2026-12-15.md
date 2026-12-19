# Cloud reconciliation of the V3 Cloud requirements and dependency matrix (2026-12-15)

Status: Cloud-owned delivery record. Source: `docs/local-worker/v3/V3-CLOUD-REQUIREMENTS.md` and `V3-DEPENDENCY-MATRIX.md` on `docs/local-v3-final-preparation` @ b2ee09492a73. The planning branch is not merged and no V3 assignment is designed here. Evidence: integration branch `feature/batch-1-2-cloud` (non-PR). "LOCAL EVIDENCE" = trusted `cloud-validate.sh` run, no hosted CI. Nothing here authorizes SQL, activation or a protected-file change.

| Req | Cloud state (evidence) | Open / blocker |
|---|---|---|
| P0 Local V2 intake | NOT STARTED by design: owner has not confirmed the refresh complete; Local commits are not integrated, refresh branches untouched. | Owner confirmation. |
| P0 S6 0076 | Candidate sha 8effeff3 unchanged; delta-4 static review APPROVE; validation branch `validation/s6-0076-delta4` @ a145808b (owner-authorized, validation only). PG shard 1: 529 pass, 9 FAIL (authored case tests); fixes in progress; mutants/count reconciliation (registry 3747) NOT DONE. | Fix, new patch hash, re-review, FULL SUITE PASS. 0077/0083 cheque are design stubs (no accounting input). |
| P0 0078-0082, 0086 | Candidates reviewed (Opus delta-3). 0079 reworked for D3-M1 (sql 3abab5b8, patch 4db90ee9): NEW Opus delta review running; prior "READY" void. 0078/0080 rest on unanswered defaults (DP-03, Q-RPT-003/4/5, N-321-1/2, AR-34). Authorization package r2 to be refreshed. | Owner exact-hash authorization; runtime grants (C# `CompanyRuntimePrivileges`) not drafted; no candidate unlocks anything. |
| P0 system 0049/0052/0053 | Candidates approved (Opus + delta). 0050/0051/0054 stubs. 0053 needs protected MigrationGuard DROP CONSTRAINT path (D-661). | Owner. |
| P0 0084/0085 | Design stubs only; not to be invented. | Design input. |
| P0 UI/API contracts SP-1..8 | NOT DONE by Cloud in this pass; Local must verify registrations before building. | Cloud follow-up lane (CU-9 wiring). |
| P0 Console RCA | Reliability fix merged (0ed35a524: system-prompt file for large assignments, strict completion marker, owner-first queue, caps; Opus approve ca4b998e). Cause of Results 9-17 "IDLE despite remaining work" UNVERIFIED: Cloud has not seen the exact v07 bytes or transcripts. | Owner to supply deployed bytes/transcripts; owner installs. |
| P1 Q-R7 | Posting guard (claude/qr7-guard, merged to integration 61449c99b): H-1/M-1/M-2 fixed; single design D-662; Opus delta confirmation running. 0079 grant row pinned. `.resolve` permission code needs owner catalogue authorization. | Owner (code); guard PG facts are stubs. |
| P1 Q-ACC-010/011, T-TAX-001, D-646, FX | D-646/FX (0082 FxRateKind) delivered; FXQ-6 code choice open. Others per Batch 0 answers, not re-opened. | FXQ-6 owner. |
| P1 N-27 / DF-04 | N-27 fix 57e33504a is an ancestor of integration (verified). DF-04: not reproducible on Cloud (24/24, frontend byte-identical to V2 base); no change, no test weakened. | Local measurements requested (output, fc-match, Chromium version, bounding rects). |
| P1 Linux/update/QA, six scope IDs | Not started by Cloud. | Needs precise subtask list. |
| P1 Final base build | Not started: needs P0 closure and intake. | After S6/0079 gates. |

Delivered Cloud prerequisites so far: numbering D-659..D-662; PG FULL SUITE PASS on 1b90973990fe (3692/3692, LOCAL EVIDENCE; excludes later changes); MigrationRunner timeout; follow-ups IDN-004/CU-10; startup consolidation applied under owner approval.

Order of work: (1) S6 test fixes + FULL SUITE PASS; (2) 0079 review + guard merge; (3) refresh owner package r2; (4) SP-1..8 registration audit; (5) intake after owner confirms the refresh.
