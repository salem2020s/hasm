# MASTER-03 candidate inventory (not admitted)

19 candidates: 8 READY-CONDITIONAL (including 2 E2E capability-dependent), 6 ALTERNATE, 5 BLOCKED. None is admitted or proven executable on the installed console. No fixed count target; drop duplicate or unsupported tasks at pin.

| ID | Phase | Roadmap | Status | Title | Dependencies |
|---|---|---|---|---|---|
| B-1 | P-RPT | T-RPT-002 | READY-CONDITIONAL | Report metadata | final-base/admission gate |
| B-2 | P-RPT | T-RPT-002 | READY-CONDITIONAL | Authorized report discovery | B-1 |
| B-3 | P-PRT | T-PRT-003 | READY-CONDITIONAL | Synthetic non-sealing print preview | final-base/admission gate |
| B-4 | P-PRT | T-PRT-001 | READY-CONDITIONAL | Cheque print source | final-base/admission gate |
| B-5 | P-NC | T-CDF-004 | BLOCKED | Recurring failure projection | M2-REVIEW-INTEGRATION, NC-CONTRACT |
| B-6 | P-OPS | T-ADM-005 | READY-CONDITIONAL | Advisory operational alert evaluation | final-base/admission gate |
| B-7 | P-DOC | T-ADM-004 | ALTERNATE | API reference drift audit (new report only) | ACTUAL-COVERAGE |
| M3-QA-01 | P-E2E | T-QA-005 | READY-CONDITIONAL | Assistance/learning scenario | E2E-CAPABILITY |
| M3-QA-02 | P-E2E | T-QA-006 | READY-CONDITIONAL | Cascading menu scenario | E2E-CAPABILITY |
| M3-QA-03 | P-QA | T-QA-006 | READY-CONDITIONAL | Restore physical-name gap | final-base/admission gate |
| M3-DOC-01 | P-DOC | T-QA-007 | ALTERNATE | Bilingual user guide gaps | final-base/admission gate |
| M3-DOC-02 | P-DOC | T-QA-007 | ALTERNATE | Bilingual admin guide gaps | final-base/admission gate |
| M3-LNX-01 | P-LNX | T-LNX-005 | ALTERNATE | Upgrade/rollback staging draft | final-base/admission gate |
| M3-LNX-02 | P-LNX | T-LNX-001/002/004 | ALTERNATE | Uncovered static Linux invariant | final-base/admission gate |
| M3-LNX-03 | P-LNX | T-LNX-003 | ALTERNATE | Health acceptance draft | final-base/admission gate |
| M3-UI-01 | P-UIC | T-UI-005 | BLOCKED | Purchasing | DESIGN-1, FRONTEND-ADMISSION |
| M3-UI-02 | P-UIC | T-UI-005 | BLOCKED | Sales | DESIGN-2, FRONTEND-ADMISSION |
| M3-UI-03 | P-UID | T-UI-003 | BLOCKED | ReportDesignerEditor | DESIGN-3, FRONTEND-ADMISSION |
| M3-UI-04 | P-UID | T-UI-003 | BLOCKED | PrintTemplateEditor | DESIGN-4, FRONTEND-ADMISSION |

The B-3 narrowed synthetic-only path deliberately excludes unapproved endpoint and real-document preview; B-5 waits for the actual source and approved Inbox key; no inferred cheque finality. See ASSIGNMENT and reconciliation. All alternates must prove a real gap.