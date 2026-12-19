# MASTER-05 Part B: rejected or held items and the exact blocker

Status words: REJECTED (not Local work), HELD (needs a recorded Cloud/owner act), COVERED (already delivered or in MASTER-04). Evidence paths in `SOURCE-CHECKS.md`.

| Item | Verdict | Exact blocker |
|---|---|---|
| Remaining READY report screens (aggregation, Screen A) | COVERED | MASTER-04 P-M4-1/2; other Lw16/Lw26/Lw27 pages already exist on the integration head |
| Reports registration, routes, menu, launcher entries | REJECTED | `screenRegistry.tsx` `REGISTERED_SCREENS` and `App.tsx` are Cloud/Codex (SP-3); Local hands over entry values only |
| Bank workbench Screen B visual | HELD | PP-12 G1 OPEN, DS-16 review pending; Close blocked 0074 |
| Allocation panel host | HELD | DS-17 review pending; host editor is a Cloud/Codex file; write route D-214 |
| Recurring template CRUD, schedule UI | REJECTED | no template store route (`RecurringEndpoints.cs`), retry is 501, excluded by LW-V4-P2 |
| Report designer (DS-09), print template designer and preview (DS-10) | HELD | derived G1 OPEN; report designer routes not mapped (501, 0078, DP-03/DP-17); SP-5/SP-6 absent |
| Purchasing and sales screens (DS-02, DS-03) | HELD | document types unregistered (`CommercialEndpoints` registers only `purchase_order`), D-214, DS-03 needs T-SAL-004 (owner R-1) |
| FX screens, cheque write/settle, inter-branch beyond gated panel | HELD | FX endpoints/codes absent, Q-FX-008; cheque write 501 under D-214; P11 owner-blocked |
| Notification Center settings, security-notice inbox (NC-S1..S3, S8) | REJECTED | `Inbox/` reserved; S8 needs SQL; Cloud security-adjacent |
| Data migration wizard (DS-14, File > Migrate) | HELD | pilot P1 not approved (default: not built, R5-OD3 open), analysis endpoint unmapped and gate OFF, SP-2 extraction (Cloud), SQL 0083/0084 unauthorized |
| Licensing, update, offline queue UI, role/access admin page (T-UI-007/008), backup UI, tax screens | REJECTED | Cloud-owned; D-569 licensing blocker; Sitting A presets; no HTTP contract (backup, update); Q-TAX open |
| Shared components SP-1..SP-8, tokens, Tabs, `packages/ui`, `app.css`, `components.tsx`, `commands/` | REJECTED | Cloud/Codex; Local never creates shared components |
| First-run language dialog, install wizard UI (DS-15, T-WIN-002/004) | HELD | DS-15 derived, Revision 6 "not approved scope", installer language needs owner approval, SP-2, reference conflict on deployment values (reported once, not decided) |
| Tauri offline-draft UI (indicator, conflict view, banner) | HELD | no design (gap row 18 "MISSING, not specifiable"); only non-visual B2-2 accepted |
| T-DSK-001 migration | REJECTED | any migration is a Cloud request; offline-drafts contract is DRAFT |
| WIN-007 F1 (machine-wide installer-time address) | HELD | needs installer E6 (T-WIN-002), per-user vs machine-wide design |
| T-WIN-001 E5 key and credential generation | REJECTED | custody sits on the 4.1 key ring (D-240..D-247); security-owned; Windows ACL real-VM verification |
| T-WIN-002/003/004/005/011 installer wizard, PostgreSQL install, licensing step, signed packages, deployment models | HELD | E6 depends on E5, 4.1, DS-15; E7 PG redistribution review; E8 licensing (D-569); E9 certificate/signing owner-reserved; 11 needs real Windows Server |
| Code signing, update signing key ceremony | REJECTED | owner-reserved (Q-UPD-001/002, DP-21) |
| T-WIN-008 merge of installer executors | REJECTED (Cloud) | protected exemption patch applies only in the installer PR with owner label; Cloud merges; B3-2 follows |
| T-WIN-009 / V-1 / V-2 / V-4 acceptance on clean Windows 11 VM | NOT VERIFIED (owner) | owner VM; Local produces LOCAL EVIDENCE (B2-3) only and never claims acceptance |
| T-QA-011 human sign-offs, native acceptance (D-626), screen reader V-3 | REJECTED | humans/owner |
| Geometry, visual regression, qa:screens, design-fidelity gate and baselines | REJECTED | protected pins and Cloud fidelity authority; no baseline update to pass a test |
| T-QA-005 V-7 and T-QA-006 cascading menus | COVERED | MASTER-04 P-M4-3; restore/physical-name drills of 21.8-21.10 blocked by BKP-001 (inert backup, owner activation) |
| T-QA-001 specs for routes not yet wired (cheque/receivable exports, aggregation exports, designers) | HELD | routes unmapped or 501 or no preset; covered only as gated-state assertions in B1-1 |
| T-QA-007 user/admin documentation, T-QA-008 traceability refresh | REJECTED | documentation filler per MASTER-04 analysis; depends on final behaviour (WIN-005, LIC-003) |
| T-LNX-003 health/readiness endpoints | REJECTED | route and `Program.cs`: Cloud |
| T-LNX-005 upgrade/rollback runbook | HELD | waits UPD-002 (apply ports from 4.5) |
| T-LNX-006 acceptance on a real Linux server | NOT VERIFIED (owner/Cloud) | environment; B3-1 gives LOCAL EVIDENCE only |
| Offline drafts server wiring, any `Program.cs` mapping | REJECTED | Cloud |
