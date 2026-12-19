# Batch 0 Supplement — Owner authorization queue

Snapshot: 2026-12-15, Cloud integration commit c4b3ac94b99bc8a87a6807b0433eef14dd2e7aed. Prepared by ChatGPT for owner review. Documentation only; no authorization, production activation, protected change, new migration, professional opinion or test result is asserted. The canonical register, recorded owner decisions and stricter binding conditions prevail. Never treat this supplement as a new authority or override. Later exact-head records supersede this snapshot.

The 38 canonical exact-artifact rows are reproduced below. They overlap with release/evidence gates. No row is marked ready merely because a draft hash exists.

## D. Exact-artifact authorizations remaining (38)

| Id | Title | Authorization outstanding |
|---|---|---|
| Q-ACC-001 | Order and form of the instruction that opens the D-214 posting gates | Per-gate review record bound to exact head + owner instruction |
| Q-ACC-018 | Guard gap in migrations 0055/0058 for reversal rows inserted in status | Owner exact-hash instruction + review record |
| Q-CDF-006 | Slice 5k guard replacement: exact body authorization | exact-hash authorization |
| Q-CDF-007 | Production registration of sales and purchase document types | instruction + exact-head evidence |
| Q-CDF-014 | Recurring template persistence migration | exact-hash authorization |
| Q-PUR-007 | S6 revision 6 design and register SQL authorization | exact-hash authorization |
| Q-INV-004 | Third parent for tracking entries of a stock adjustment (OQ-8) | exact-hash authorization, PG run |
| Q-INV-007 | Valuation method conversion and its guard modification (3.8D Q4) | exact-hash authorization or recorded deferral |
| Q-AR-002 | Allocation permission codes and presets | Exact-hash preset/migration authorization for the preset grants (D-254, Sitting-A-equivalent) |
| Q-CASH-002 | Exact SQL of the PA-3 reversal-dimension guard and the PA-4 rejection  | exact-hash authorization |
| Q-CASH-007 | Cheque permission codes and policy maker-checker (Q-CHQ-4, Q-CHQ-5) | catalog PR, authorization |
| Q-CASH-014 | Reconciliation activation (0074) and LW-M12 reconciliation permissions | V-57 fix, activation instruction |
| Q-FX-011 | Replacement of the year-end foreign-balance guard (3.18 f) | Owner exact-hash instruction |
| Q-TAX-005 | Explicit tax categories and the CHECK replacement of company 0022 | Owner exact-hash instruction |
| Q-TAX-006 | Separate tax migration and second guard replacement for S4d-7 | Owner exact-hash instruction |
| Q-RPT-003 | LW-M14 export and view permission codes | Owner exact-hash authorization of the preset placement only |
| Q-RPT-004 | LW-M12 presets (print templates, reconciliation, recurring) | Owner exact-hash instruction |
| Q-RPT-005 | Report designer permission codes | Owner exact-hash authorization of the preset placement only |
| Q-RPT-006 | Report designer persistence migration | Classification record |
| Q-MIG-002 | Preset of `company.migration.analyze` (M2b OQ-2) | Owner authorization |
| Q-MIG-003 | System migration 0049 (M2b permission seed) exact hash | Owner exact-hash instruction |
| Q-MIG-009 | Exact SQL for financial-writing migration slices M4b to M11 | Owner exact-hash per slice |
| Q-IDN-001 | Session-revoke reason for MFA recovery (4.1 S5) | Recorded decision/answer + tests |
| Q-IDN-002 | Least-privilege mechanism for security-notice mark-read (D-597) | Exact protected/SQL artifact hash if required |
| Q-SEC-001 | Independent approver identity and workflow-file protection (V-10, V-11 | Owner instruction for any protected-file change |
| Q-SEC-002 | Consolidated protected diffs (C-1, C-3 SA-04/SA-05, C-5, C-6, stage-3  | Recorded decision/answer + tests |
| Q-SEC-009 | Activation of attachment quotas and scanning (0072) | Closed V-items + exact-head review + authorization |
| Q-LIC-003 | Licensing migrations (L4a status token, Trial counter, L4b selection t | Recorded decision/answer + tests |
| Q-LIC-004 | Licensing service tests in hosted CI | Recorded decision/answer + tests |
| Q-BKP-001 | Restore cutover persistence migration (R1) | Recorded decision/answer + tests |
| Q-BKP-002 | Approval operations for destination retirement and attestation (R2) | Recorded decision/answer + tests |
| Q-BKP-004 | Activation instructions 4.3-ACT, CUTOVER-ACT and REL-ACC | Activation instruction with exact-head evidence |
| Q-UPD-001 | Update-signing key generation ceremony and custodian | Owner key ceremony (owner act) |
| Q-UPD-002 | Code-signing certificate for installers and the desktop app | Owner procurement (owner act) |
| Q-WIN-001 | Installer exemption patch exact hash | Recorded decision/answer + tests |
| Q-WIN-002 | Installer layout questions Q1-Q12: acceptance of the concrete S1b solu | Recorded decision/answer + tests |
| Q-QA-001 | Reference environment and data for performance validation (5.1) | Executed run report |
| Q-QA-003 | Milestone definitions and the acceptance signatory | Recorded decision/answer + tests |


## Current priority artifacts
- DP-15: verify recorded design-only instruction; final numbered SQL is a separate approval.
- System 0049: generator output, trigger-switch exact bound entry, CI check, preset parity/no grant/MFA evidence.
- Company clearing register: final generator, independent review and real-schema tests.
- Company 0078–0082 candidates: report designer, reservations, recurring, reversal guard, FX; follow latest D-659 final allocation and actual migration directory, not old placeholder numbers. Each generated file needs exact SHA-256 and reviewed commit.
- System 0055: revised monotonic high-water and nonce/restore design, no superseded hash.
- Company 0089: measured lock/duration, index evidence, generator and review.
- Other system/ company gaps, cheque forward fixes, stage persistence, preset matrix, installer exemption and protected CI: enumerate exact artifacts from D-659 and current source. No blanket approval.

## Required entry format
Artifact ID; exact path; SHA-256 of actual final bytes; reviewed commit; independent verdict and open findings; actual test evidence; lock/rollback/runtime privileges; companion protected diff; prerequisites; affected tasks; owner action. If any missing, status PREPARATION, not READY. Separate owner explicit authorization per item. Never treat hash of a logical template as final SQL. No protected files changed here.
