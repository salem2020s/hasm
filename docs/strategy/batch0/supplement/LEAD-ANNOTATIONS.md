# Batch 0 Supplement: lead annotations (Cloud, 2026-12-15)

Status: the five supplement files (authored by technical management, commit 17d65f0989e8) are incorporated UNCHANGED as data. Independent reconciliation: `docs/review-records/batch0-supplement-reconciliation-2026-12-15.md` (request changes for unannotated use). This file is the annotation layer; where it differs from a supplement file, THIS file and the recorded decisions prevail. Documentation only; nothing here authorizes SQL, protected changes or activation.

| Supplement location | Correction / caveat |
|---|---|
| OWNER-AUTHORIZATION-QUEUE.md "System 0055" (revised high-water/nonce design) | DR persistent stores are system **0052** under D-659. System 0055 is the D-569-gated licence state, last. |
| OWNER-AUTHORIZATION-QUEUE.md "Company 0089" | Indexed audit evidence (V-58) is company **0087** under D-659 (gap rule). |
| EXECUTION-ANSWER-REGISTER.md Q-ADM-010 | The DP section 5 allocation is SUPERSEDED by D-659 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). |
| Register Q-MIG-001/002, Q-INV-005/006, Q-FX-* | Answered by recorded decisions D-640, D-641, D-646 (and D-649 FX). Do not re-ask; the register text predates them. |
| Q-MIG-003 "0049 permission seed" | System 0049 is the Migration Analyst preset; the permission seed is system 0051 (D-659). |
| DEPENDENCY-UNLOCK-MATRIX.md state labels | Baseline only, not unblock evidence. "Startable" rows still need exact-hash or preset authorization; company 0078-0082 cannot merge before 0076/0077 exist (gap rule). |
| Matrix Local-blocker table (transcript 53594e6b7) | Not repository evidence; do not route work from it. |
| EXTERNAL-RESEARCH-EVIDENCE.md | Citations not independently verified; no legal or professional opinion is claimed. |

Merge-as-is items (question-resolution policy, the 38 and 78 row tables, the entry format) are consistent with `RESIDUAL-QUESTIONS-RESOLUTION.md` tables D and E.
