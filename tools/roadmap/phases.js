// Remaining Release 1 phases. risk: C critical, H high, M medium, L low (accounting/security risk)
// mig: company = company migration, system = system migration, none
const P = (id, title, srs, pre, deliver, accept, tests, mig, risk, notes) => ({ id, title, srs, pre, deliver, accept, tests, mig, risk, notes: notes || "" });
const PH = [
P("3.7A","Inventory accounting configuration (first slice of 3.7)","SRS 7.5, 9.3, 17.4; ARCHITECTURE 7",["3.6"],
 "Versioned immutable mapping of inventory accounts per item group and receipt/issue counter accounts; permissions; API; shared UI. Posts nothing.",
 "Accounts validated against the chart (active, postable, asset, no foreign-currency-only); history immutable; unconfigured company cannot post later; unchanged save creates no version.",
 "PostgreSQL (7), web (6), unit fixtures; CI expected count updated.","company 0015, system 0017","H","BUILT; in review as PR #31 on branch feature/phase-3-7a-inventory-accounting. Evidence: CI on head 1df50aa passed (Backend 868 PostgreSQL tests all passed, Frontend, Desktop); two local full runs on the disposable cluster: the first had 2 failures (a test-order flaw in the new concurrent-save test, fixed, and one failure of JournalAccessTests.Every_journal_operation_is_a_separate_permission_and_posting_and_approval_are_never_implied that was NOT reproduced in 12 isolated runs, nor in the second full run (912 of 912 passed), nor in CI; cause still unknown and the test stays under observation, not declared fixed). Local total 912 = 868 counted by CI + 44 SafetyGateTests excluded by the registry. Independent review (separate agent) found no Blocker/High; Medium/Low findings fixed (group error row index, note-only change recorded, configure implies view); CI count now 869."),
P("3.7B","Atomic inventory posting (core)","SRS 4.4, 7.4, 9.3, 9.6, 9.7, 17.4, 19.2, 19.5; ARCHITECTURE 5, 7, 8",["3.7A"],
 "Posted state and link tables (posting record, cost operation, journal, explicit accounting state); authorized warehouse-scoped post permission and action; revalidation (items, units, active warehouses, open fiscal period, configured accounts); authorized per-line receipt cost input; costing through the costing service with key stock_document:<id>; balanced draft journal through the automatic journal path; one company transaction; idempotency; audit; API.",
 "Quantity, cost and accounting state commit together or not at all; a document posts at most once under concurrent attempts; no quantity-only posting; no posting into Final Closed periods; journal total equals the cost operation total; nothing is hard-coded.",
 "PostgreSQL: atomicity with fault injection, concurrent double post, receipt/issue/transfer, FIFO and average, period gate, unconfigured accounts, permission and warehouse scope, audit, transaction vs recording date, fresh and upgrade migration; unit: allocation arithmetic.","company (posting links, state, receipt cost input), system (post permission)","C","Terminology: the stock event may be 'posted' while the journal is still a pending draft; the document state names must not claim an accounting posting that has not happened (ARCHITECTURE 7)."),
P("3.7C","Reversal, cancellation and period-close protection","SRS 5.5, 9.6, 19.3; Scenario 21.4",["3.7B"],
 "Reversal/cancellation of posted stock documents through reversal cost operations and reversing journals with reference chains; resolution of the accounting-pending state when the journal is approved, posted or rejected; real replacement of the inventory_valuation_differences close probe; period close refuses while pending states exist.",
 "Posted documents are never edited; a reversal posts once; a period with pending inventory accounting cannot close; closing probe is real, not 'not applicable'.",
 "PostgreSQL: reversal idempotency and concurrency, pending-state transitions, close refusal, reversal in closed period refused, audit; scenario 21.4.","company (if state transitions need columns)","C",""),
P("3.7D","Posting UI and capabilities","SRS 13.5; UI standard",["3.7C"],
 "Shared Web/Tauri screens: post action, receipt cost input, accounting-state display, reversal, links to journal; tabs standard; Arabic/English.",
 "Same behaviour on Web and Tauri; permission-driven controls; errors mapped to messages; keyboard accessible.",
 "Shared component tests, typecheck, production build, Tauri build check, backend integration regression.","none","M",""),
P("3.8A","Stock balances and item ledger","SRS 9.1, 9.3, 13.1",["3.7D","4.0"],
 "Quantity and value on hand per item x warehouse, item ledger (movement history), authorization applied before pagination and totals, reconciliation to costing positions and to the inventory ledger accounts, screens.",
 "Opening + incoming - outgoing = closing; balances reconcile to the General Ledger inventory accounts; unauthorized warehouses contribute nothing.",
 "PostgreSQL reconciliation and authorization tests; web tests.","none or read models only","H",""),
P("3.8B","Stocktaking, adjustments and the negative-stock exception","SRS 9.1, 9.4",["3.8A"],
 "Stocktake documents, variance, adjustment documents posted through the 3.7 machinery; limited authorized negative-stock exception for moving-average items with provisional cost and later settlement; never for FIFO, lot or serial items.",
 "Adjustments post once with accounting state; exception refused for ineligible items and without permission; settlement restores exact cost.",
 "PostgreSQL: variance posting, exception eligibility, provisional cost settlement, concurrency.","company, system","C",""),
P("3.8C","Lots, serial numbers, expiry and reservations","SRS 9.1, 9.4",["3.8A"],
 "Tracking by lot, serial and expiry through documents, costing and balances; reservations.",
 "Quantities per lot/serial reconcile to item x warehouse positions; expired stock identifiable; reservations never exceed available stock.",
 "PostgreSQL consistency and concurrency tests; web tests.","company","H","Needs a design proposal first: the approved costing scope is item x warehouse (D-018); lot/serial dimensions must not break it (OD-11: costing rule already approved). Owner decision 2026-11-22 (D-256, D-257): the CQ-1 to CQ-17 conservative defaults are approved with the owner's interpretations (no expired-stock sale or delivery override; lots and serials stay tracking dimensions under the two approved costing methods; no specific-identification costing; no invented cost entries for relabeling; a dedicated expiry-disposal mapping is preferred and posting is refused until it and its tests exist); no tracked-item posting is activated before the applicable migration, reconciliation and tests pass. Reservations remain in Release 1 scope as a later, independently designed stock-allocation contract (RESERVATIONS-SCOPE); they are not part of the lot/serial implementation and do not block it."),
P("3.8D","Back-dated movements, impact preview, recalculation, method change and revaluation","SRS 9.2, 9.5, 9.7; Scenario 21.5",["3.7C","3.8A"],
 "Impact analysis and cost preview for back-dated documents, recalculation of affected FIFO layers/averages across chained warehouses, separate adjustment documents, controls for changing the valuation method with revaluation, closed-period barriers.",
 "Original entries untouched; adjustments are separate documents approved before posting; Final Closed periods refused.",
 "PostgreSQL: scenario 21.5, chained transfers, FIFO and average, closed-period refusal, reproducibility.","company","C","Owner decisions 2026-11-22: the revaluation contract directions RQ-1 to RQ-16 are approved (D-255): write-down only in the first implementation, per item/warehouse position, the lineage-preserving approach RQ-9 only after the outstanding independent database-safety review and reader-regression evidence; revaluation execution stays DISABLED until its accounting contract, database representation, tests and independent review are accepted. The replay authorization (threat T2) is decided as D1 to D6 (D-248 to D-253): the offline signer model; replay activation stays CLOSED until the authorization design, cryptographic checks, independent security review, full replay/ledger test matrix, production caller and all required permissions are verified. The preset roles of X4-PRESET-ROLE (Inventory Cost Approver, short-close) are approved as Option A (D-254), after the migration guard is merged and the implementation is independently verified."),
P("3.8E","Inventory reports and cost-of-sales statement","RR-1, RR-2, RR-10, SRS 13.1",["3.8A","3.8D"],
 "Inventory movement report; stocktaking and valuation as of a date (official value separate from informational prices); inventory and cost reports of SRS 13.1; cost-of-sales statement activated; Excel/PDF through the shared export engine.",
 "Acceptance criteria 1 and 2 of docs/REPORTING-REQUIREMENTS.md; a report run changes no stored cost.",
 "PostgreSQL correctness and authorization; export content equals screen; web tests in both languages.","none","M","Price definitions: default in OD-4."),
P("3.9A","Party registry (shared identity and company-local record)","SRS 3.3, 3.4, 17.4, 19.4; Scenario 21.3",["3.7D"],
 "GlobalPartyId in the system database, LocalPartyId in the company database, central proposal and approval of shared master data, reliable request log (outbox) and reconciliation for cross-database operations.",
 "No cross-company visibility; shared identity never exposes balances; retry after a failure creates no duplicate.",
 "PostgreSQL: isolation, outbox retry and reconciliation, approval workflow, audit.","system, company","C",""),
P("3.9B","Customers and suppliers (company-local accounts)","SRS 7.1, 10.1",["3.9A"],
 "Customer and supplier roles, terms, credit-limit data, control-account mapping, sales-representative model, screens.",
 "Control accounts validated against the chart; permissions; audit.",
 "PostgreSQL and web tests.","company, system","M","Representative model: default in OD-3."),
P("3.9C","Party import adapter and reusable mapping templates","SRS 14.1; RR-11",["3.9B"],
 "Parties adapter on the 3.2D framework; reusable mapping templates saved per company and adapter, versioned, never bypassing validation, dry run or approval.",
 "Acceptance criterion 11 of docs/REPORTING-REQUIREMENTS.md (import part).",
 "PostgreSQL import tests; web tests.","company","M","Template scope: approved in OD-9."),
P("3.10","Tax engine","SRS 6.1-6.4, 19.8",["3.2B"],
 "Dated rates, classifications of operations/items/parties, several taxes, exemption and zero rate, inclusive/exclusive, base, rounding and priority rules, immutable snapshot model, extension point for national localization.",
 "Deterministic exact decimal results; snapshot never changes when rules change; no country-specific compliance.",
 "Unit (arithmetic matrix) and PostgreSQL tests.","company, system","C",""),
P("3.11","Pricing and discount engine","SRS 8.1-8.4, 4.2",["3.4","3.9B"],
 "Price lists, deterministic priority by customer, group, quantity, unit, currency, date; rule trace; authorized overrides with reason; margin policy; snapshot contract.",
 "Same inputs always give the same price and a recorded rule; override permissions enforced.",
 "Unit (priority matrix) and PostgreSQL tests; web tests.","company, system","H",""),
P("3.12","Attachments and key management","SRS 14.3, 14.4, 17.1, 17.2",["3.2A"],
 "Server-side file storage (disk/SMB/NFS), metadata in the company database, hash integrity, backend-only access with authorization, application-level encryption for sensitive files; production key provisioning, rotation and recovery for attachments and import-file encryption (open item of Phase 3.2D).",
 "No path traversal; company isolation; encrypted files unreadable without keys; key rotation and recovery proven.",
 "Security tests (traversal, isolation, tampering), PostgreSQL metadata tests, key rotation drill.","company","H",""),
P("3.13","Commercial document framework","SRS 4.3, 4.4, 4.6, 7.2, 7.3, 7.6, 19.2, 19.3, 19.7, 21.1",["3.7C","3.9B","3.10","3.11"],
 "Shared life cycle with three independent tracks (commercial status, physical delivery/receipt, accounting posting), links between documents, partial fulfilment, numbering per type/branch/year, approval and re-approval, snapshot storage, idempotency keys, reuse of the 3.7 accounting-pending mechanism; a shared posted-business-transaction counting hook (a no-op until Phase 4.2 gives it the Trial definition of OD-12) that every later posting phase calls; document-level foreign-currency rule: documents may be created and posted at their dated document rate, while settling or allocating them across currencies or rates is refused (fail closed) until Phase 3.18.",
 "A business event creates exactly one stock and one ledger effect; separate and direct modes both supported.",
 "PostgreSQL: duplicate prevention under concurrency, state-machine, numbering, approval.","company","C","Sub-track 3.13-NC (owner 2026-12-11, D-576, SRS 4.6): Notification, Approval and Document Communication Center, docs/PHASE-NOTIFICATION-CENTER.md. Core slices S1-S3 (Claude) and S5-S6 (Codex, UI-MOD E1-E3) are migration-free; S4 (security notices) ships with 4.1 S5 (system 0047, authorized); S7 alert adapters ship with 3.17/3.19/3.21; optional S8 needs new SQL and separate authorization. Not a new phase (55-phase baseline unchanged)."),
P("3.14","Cash and bank accounts, vouchers and transfers","SRS 3.5, 10.1; RR-4 source",["3.13"],
 "Cashboxes and bank accounts per branch, receipt and payment vouchers (initially unallocated), transfers between cash/bank accounts, ledger integration, approval.",
 "Voucher posts once; balances reconcile to the ledger; branch authorization.",
 "PostgreSQL and web tests.","company, system","H","Owner decision 2026-11-22 (D-259, D-254): only the safely masked tail of an account number is stored outside the encrypted full number; during the configuration-only stage deactivation is a master-data operation without a balance check, and before cash or bank posting is activated deactivation must be refused when a nonzero balance, unsettled documents or unresolved dependent transactions exist; D-211 to D-214 are not reopened and financial posting is not activated early. The cash-account preset (X4-PRESET-ROLE, Option A) may proceed only after the migration guard is merged and the implementation is independently verified."),
P("3.15","Purchasing","SRS 7.1, 7.2, 7.5, 6.3, 8.4",["3.13","3.14"],
 "Purchase orders, goods receipts (posting through 3.7), supplier invoices (direct and separate modes), purchase returns, GRNI, tax and price snapshots.",
 "Scenario 21.1 for purchases; receipts cost from the invoice or receipt input; GRNI clears exactly; foreign-currency settlement refused (fail closed) until 3.18; counting hook called on posting.",
 "PostgreSQL end-to-end scenarios and concurrency; web tests.","company, system","C","Purchase-cost composition is decided (OD-2, D-218): a versioned landed-cost allocation contract, designed and independently reviewed before it is built. Owner decisions 2026-12-01 (D-313): the Phase 3.15 package is answered (P1-A, P3-A refuse for Release 1, P4-a1/b1/c1, P7-A all invoices credit, P8-B receipt without PO in separate mode, P11-2 receipt-correction document, P13-a-A/b-A/c-A, SC-Q1-A, SC-Q2-A, PW-A); future enhancements recorded: invoice variance and revaluation support, configurable rounding-difference handling; nothing is activated and Block B stays blocked until Phase 3.13 S3 and S4 are safe and reviewed. Owner decision 2026-11-22 (D-258): the reviewed conservative directions of docs/PHASE-3.15-LANDED-COST-CONTRACT.md (LQ-1 to LQ-19) are approved: late capitalization (LQ-8) needs a separately reviewed amendment of the revaluation mechanism and may not be enabled early; late freight is never silently expensed while claiming complete inventory costs; unsupported foreign-currency charges are refused until Phase 3.18; unsupported tax-recoverability capitalization is refused; unsupported financial posting paths stay disabled and the purchasing and landed-cost feature is not production-ready before its reconciliation and review gates pass."),
P("3.16","Sales","SRS 7.1, 7.2, 8.3, 8.4, 6.3",["3.13","3.14","3.11"],
 "Quotations, sales orders, delivery documents, invoices, returns, cash/credit/mixed payment, discounts, taxes, currencies, sales representatives, price snapshots, cost of goods sold through posted costing, credit-limit hook.",
 "Scenario 21.1; no duplicate stock/ledger effect; historic prices never recomputed; foreign-currency settlement refused (fail closed) until 3.18; counting hook called on posting.",
 "PostgreSQL end-to-end scenarios and concurrency; web tests.","company, system","C",""),
P("3.17","Receivables and payables","SRS 10.1-10.4, 5.5, 7.1; Scenario 21.6",["3.15","3.16"],
 "Customer and supplier ledgers, allocation of vouchers to invoices (manual and suggested), advances, unallocated amounts, un-allocation with audit, credit/debit notes, ageing, statements, credit-limit enforcement, reconciliation of control accounts to subledgers, close probes.",
 "Linking never creates a second entry; subledger equals control account; ageing correct; allocation across different currencies or rates refused (fail closed) until 3.18; counting hook called on posting.",
 "PostgreSQL: allocation, duplicate prevention, retry, reconciliation, authorization.","company","C",""),
P("3.18","Foreign-exchange differences","SRS 5.7, 10.3, 5.6, 19.8",["3.17"],
 "Realized and unrealized difference accounting, revaluation, rate source recorded, year-end close and opening balances for companies holding foreign-currency balances.",
 "Foreign-currency companies can close a year; exact base amounts; differences documented.",
 "PostgreSQL and unit arithmetic tests.","company","C",""),
P("3.19","Cheques","SRS 11.1, 11.2",["3.14","3.17"],
 "Incoming and outgoing cheque life cycle, entries, links to parties/invoices/receivables, due dates, notices, reports.",
 "Every state change creates at most one entry; reports reconcile.",
 "PostgreSQL state-machine and reconciliation tests.","company, system","C","Per-company policy settings (OD-13)."),
P("3.20","Bank reconciliation","SRS 11.3, 11.4; Scenario 21.6",["3.14","3.17","3.19","3.9C"],
 "Manual and smart reconciliation from CSV/Excel through the import framework, matching suggestions, partial/multiple matches, separate adjustment documents for fees and differences, approval.",
 "Matching never duplicates a recorded receipt entry; differences are separate approved documents.",
 "PostgreSQL matching and duplicate tests.","company","H",""),
P("3.21","Recurring documents and scheduler","SRS 12.1-12.4, 19.5; Scenario 21.7",["3.15","3.16","3.17"],
 "Templates and schedules, drafts by default, conditional auto approval/posting honouring permissions, separation of duties and periods, idempotent runs, history, pause, alerts.",
 "A run never creates the same cycle document twice; failures kept with reason; no bank transfers.",
 "PostgreSQL idempotency and gate tests.","company","H",""),
P("3.22","Inter-branch settlements","SRS 3.6",["3.17"],
 "Accounting settlements between branches of one company; branch financial reports.",
 "Entries balance per branch and in total; authorization by branch.",
 "PostgreSQL tests.","company","H",""),
P("3.23","Operational reports","RR-3 to RR-7, RR-12, SRS 13.1, 13.2",["3.17","3.14","3.8E"],
 "Customer statement, cash movement, invoice movement, daily transactions, profitability (gross), ageing, sales, purchases, tax, bank, cheque, branch and cost-centre reports on the shared export engine.",
 "Acceptance criteria 3 to 7 and 12 of docs/REPORTING-REQUIREMENTS.md.",
 "PostgreSQL correctness/authorization; export equals screen; both languages.","none","M","Uses the defaults of OD-3, OD-4 and OD-8."),
P("3.24","Multi-company aggregation reports","SRS 3.7, 3.8",["3.18","3.23"],
 "Backend aggregation across authorized companies with currency conversion; formal consolidation is deferred beyond Release 1 (OD-1, D-217) and aggregation is never presented as formal consolidated statements.",
 "No cross-database SQL; each company authorized separately.",
 "Integration tests across several company databases.","none","H","OD-1 is decided (D-217): simple aggregation only; formal consolidation is deferred beyond Release 1."),
P("3.25","Visual report designer","SRS 13.3",["3.23"],
 "Designer reusing the stable report definitions: fields, filters, grouping, formulas, charts, PDF/XLSX, authorization-safe execution.",
 "Cannot bypass database permissions or company isolation.",
 "Security tests, designer tests, both languages.","company","H",""),
P("3.26","Document and print designer","SRS 13.4",["3.15","3.16","3.12"],
 "Templates for invoices and documents, A4/A5/thermal, barcode, languages, historical template versions.",
 "A printed historic document reproduces its original template.",
 "Rendering tests and visual checks.","company","M",""),
P("3.27","Opening balances and legacy migration","SRS 14.1, 14.2",["3.17","3.8B","3.9C"],
 "Opening-balance adapter (draft journals through normal approval), opening receivables/payables, opening stock, optional full-history import, reusable templates, final import approval.",
 "No duplicate documents or balances on re-run; reconciliation to source totals.",
 "PostgreSQL import tests with reconciliation.","company","C",""),
P("4.0","Verification infrastructure","SRS 18.4, 18.5, 18.6; policy: CLAUDE.md autonomous CI repair",["3.7A"],
 "STATUS (PR #32, in review): BUILT and covered by tools/verify self-tests: (1) always-on documentation/traceability check, (3 partly) Playwright browser smoke tests of the Web bundle, (4) dependency and secret scanning, (5) review-record validator, (6) CI-weakening guard (registry counts, weakening patterns by occurrence, paths filters, renames/deletions, test-inventory decreases, skipped tests, protected files), (7) head-SHA verifier (paginated, GitHub Actions app only). NOT BUILT: Desktop smoke test, full-stack E2E with a real API and PostgreSQL, the seeded reference-data generator skeleton, a GitHub ruleset that enforces these checks (needs a plan with that API), and any binding of the owner approval label to a commit. Original scope follows. (1) Always-on documentation and traceability workflow: regenerates docs from tools/roadmap and fails on drift (node tools/roadmap/generate.js --check), validates links, required files and that every SRS requirement id is present exactly once. (2) Backend and PostgreSQL regression: the existing build-test and postgres-integration jobs stay and are covered by the required-check manifest. (3) Frontend and Desktop verification: existing typecheck, tests, production build and Tauri build stay; Web end-to-end tests (browser) and a Desktop smoke test are added. (4) Dependency vulnerability scanning and secret scanning on every PR. (5) Independent code-review support: a review-record template bound to the PR head SHA and a checklist script; it supports a separate reviewing context but cannot create one. (6) Protection against weakened CI: a guard that fails a PR which lowers the expected PostgreSQL test count, removes or skips tests, deletes or disables a required job, or edits the required-check manifest without an owner-labelled approval. (7) Head-SHA verification: a script that lists the required checks from the manifest and proves each is green on the exact PR head SHA before any merge, refusing when checks are pending, missing or stale. (8) Seeded reference-data generator skeleton and test-count registry.",
 "Each control demonstrably fails on a deliberately broken sample (lowered count, skipped test, drifted doc, planted fake secret, red check on an older SHA) and passes on a clean PR; a docs-only PR is checked; no mandatory check is weakened.",
 "Self-tests of every guard with negative cases; workflow dry runs on a throwaway branch; recorded evidence in the PR.","none","M","Must precede 3.8; the independent-review control remains a process gate that the tooling can only support (G-4, G-5)."),
P("4.1","Identity completion","SRS 4.1, 4.5",["3.7D"],
 "TOTP MFA, optional Active Directory/Kerberos, protected emergency account, second approval for sensitive administrative operations.",
 "MFA enforced where configured; emergency account audited.",
 "PostgreSQL, security and web tests.","system","H","Owner decision 2026-11-22 (D-240 to D-247, docs/IDENTITY-INTEGRITY-PLAN.md section 13): the identity-integrity protection (register item SEC-RT-SESSION) is approved in all eight points: key custody on the existing protected key ring, one controlled maintenance window with forced re-login and no compatibility mode, the existing-identity reconciliation by a named security operator designated by each installation owner (production rollout of a real installation stays blocked until that appointment), the append-only IdentityAnchor, the documented residual boundaries, rotation with a 12-hour session grace, cost-center assignments in scope, and neutral refusal responses. It is the first priority of the autonomous continuation."),
P("4.2","Licensing and Trial","SRS 15.1-15.7, 19.6",["3.17"],
 "Signed licences, named/concurrent seats with heartbeat and lease, annual/perpetual entitlement, read-only on expiry, Trial limits, support-window metadata, activation online/offline; Trial restrictions of SRS 15.6 (basic modules only: no designers, multi-currency, cheques or company aggregation; read and export after the limit; upgrade preserves data); one count per session regardless of browser tabs (SRS 15.2); the Trial transaction counter wired to the hook of 3.13 and the counted-document contract of OD-12 for every later posting phase (3.19, 3.20, 3.21, 3.22, 3.27 integrate with it in their own PRs).",
 "Trial limits and module restrictions cannot be bypassed from either client; drafts are kept after expiry; tabs of one session are not double counted; upgrading a Trial company keeps its data.",
 "PostgreSQL concurrency and security tests.","system","C","Counted unit is decided (OD-12 and T-2, D-215)."),
P("4.3","Backup and restore","SRS 14.4, 16.1, 16.2, 16.4; Scenarios 21.8, 21.10",["3.12","3.9A"],
 "Manual and scheduled backups, retention, destinations, encryption, monitoring, single-company and full restore with attachments, trial restore, measured RPO/RTO.",
 "Restore drill passes on a disposable cluster; other companies and the system database are untouched.",
 "Restore drills in CI where feasible; recorded manual drills otherwise.","none","C",""),
P("4.4","Signed manual updates","SRS 16.5",["4.3"],
 "Signed packages, compatibility and migration preflight, backup requirement, safe rollback, client compatibility.",
 "Tampered package refused; failed upgrade rolls back.",
 "Upgrade tests across versions.","none","H",""),
P("4.5","Installer and deployment models","SRS 2.2, 2.4-2.7, 17.1",["4.1","4.4"],
 "Installer and first-run wizard for the three deployment models, PostgreSQL local or external, certificates and secrets, first administrator and company, health checks, signed desktop package.",
 "Clean install and upgrade succeed on each model.",
 "Install and upgrade tests on clean machines or virtual machines.","none","H",
 "Execution-sequence note (2026-11-29, TEAM PROPOSAL, changes nothing above): only the independent, dependency-ready build slices (self-contained backend publish, Windows Service hosting, existing-PostgreSQL preflight) and the installer architecture decision may precede this phase, as an INTERNAL PREVIEW, per docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md. The wizard, licensing/Trial, key custody, signed updates and upgrade/rollback stay at this position behind their prerequisites (4.1, 4.4; licensing is 4.2 scope). Owner decision 2026-11-29 (D-273): the final wizard must support keyless Trial initialization, commercial activation, the perpetual and subscription models and secure online and offline workflows, and Phase 4.2 is a prerequisite of the licensing-dependent portions of this phase only; it does not block independent early slices (self-contained publish, Windows Service preparation, read-only PostgreSQL preflight); no temporary licensing bypass or placeholder."),
P("4.6","Diagnostics, operations and audit retention","SRS 17.3, 17.6; D-041",["4.5"],
 "Redacted logs, health, alerts, support bundle, audit export/retention and protected external copy, key rotation runbook.",
 "No secret in any log or bundle.",
 "Redaction tests, audit-chain verification after export.","none","M",""),
P("4.7","Desktop offline drafts","SRS 19.6; ARCHITECTURE 11; D-040",["3.17"],
 "Secure local draft storage in the Tauri client, resubmission with server revalidation; no offline posting.",
 "No ledger or stock effect without the server.",
 "Desktop adapter tests and shared interaction tests.","none","M",""),
P("4.8","Localization and UX completion","SRS 13.5-13.7, 2.1; Scenario 21.9",["3.26"],
 "Complete Arabic/English audit, shortcuts, menu completeness, Web/Desktop parity audit.",
 "No untranslated string; identical behaviour on Web and Desktop.",
 "Automated translation-key and parity checks.","none","L",""),
P("5.1","Performance and load validation","SRS 18.1-18.3, 16.4",["4.8"],
 "Reference environment, reference data, 60-minute load, P95 measurement.",
 "Measured against SRS targets; anything not run is recorded as NOT VERIFIED.",
 "Load scripts and recorded results.","none","M",""),
P("5.2","Security review and hardening","SRS 17, 4.5",["4.6"],
 "Security review of authentication, authorization, isolation, uploads, reports, designers, licence and updates; fixes.",
 "No open Critical/High finding.",
 "Security test suite and review record.","none","H",""),
P("5.3","Final validation and Release 1 acceptance","SRS 18.4, 18.5; docs/RELEASE1-ACCEPTANCE.md",["5.1","5.2"],
 "Full regression, scenario suite 21.1-21.10, traceability closure, visual review, recorded open items.",
 "docs/RELEASE1-ACCEPTANCE.md satisfied; unverified items marked NOT VERIFIED.",
 "Everything above.","none","C",""),
];
// 5.1 and 5.2 follow every functional and platform phase, and 5.3 follows all of them
const allBefore = PH.filter(x => /^(3|4)\./.test(x.id)).map(x => x.id);
for (const x of PH) if (x.id === "5.1" || x.id === "5.2") x.pre = [...new Set([...x.pre, ...allBefore])];
for (const x of PH) if (x.id === "5.3") x.pre = ["5.1", "5.2", ...allBefore];
const S = (id, s) => { PH.find(x => x.id === id).state = s; };
// Reconciled status of 2026-12-04 (one of: Not started, In progress, Implemented but not independently verified, Verified but not activated, Activated, Accepted, Blocked); evidence in docs/ROADMAP-RECONCILIATION-2026-12-04.md
S("3.7A", "MERGED; Activated (PR #31, merge commit 1b27ad2; company 0015, system 0017)");
S("3.7B", "MERGED; Activated (PR #33, merge commit 5e4d627)");
S("3.7C", "MERGED; Activated (PR #35, merge commit 484b4be)");
S("3.7D", "MERGED; Activated (PR #37, merge commit ab60b55)");
S("3.8A", "MERGED; Activated (PR #40, merge commit 9c43fc9)");
S("3.8B", "MERGED; Activated: 3.8B-1 stocktaking (PR #42, 84dbb4e), 3.8B-2 adjustments (PR #43, 981e991), 3.8B-3 negative-stock exception (PR #45, 4b79030)");
S("3.8C", "In progress (source-verified 2026-12-13 at 152851e2: S1a, S1b (0054), S2.0, S2a/S2b (0056/0057), S2c-S2e, S3a, S4a (0063), S3b (0059), S4b (0061) and S5 (trace reads, settings, shared screens) are merged; tracked posting stays behind the per-company gate, default OFF, activated only by the offline Hasm.Admin tool; S3b expiry correction and S4b reassignment have no route yet; open: S3c disposal exit (OQ-1), S6 returns (OQ-5), reservations R (D-257); the implementation plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md is historical; design PR #197; CQ-1..17 decided D-256)");
S("3.8D", "In progress (PR #48 company 0036, executor E1/E1b PRs #219/#221, T2 A1-A3 PRs #233/#236/#238; replay, revaluation and conversion closed by code gates; source-verified 2026-12-13: E1, E1b, E2a, E2b, E2c and E3 (internal CompensationPlanExecutor, unregistered, no endpoint) are merged but unwired; CompensationJournalWriter (CI), close-probe extension (P), E4/E5 wiring, revaluation Q3 and conversion Q4 are not built)");
S("3.8E", "In progress (PRs #356, #368, #384: movement report RR-1; valuation and cost-of-sales statement open)");
S("3.9A", "MERGED; Activated (PR #46, merge commit bd56a25; exact head 6f57651, all ten required checks green, independent review recorded; follow-ups PR #53)");
S("3.9B", "MERGED; Activated (PR #56; company 0023, system 0025)");
S("3.9C", "MERGED; Activated (PRs #63, #64; company 0025)");
S("3.10", "MERGED; Activated (PR #54; company 0022, system 0024; document tax wiring is 3.13 S4d-7)");
S("3.11", "MERGED; Activated (PRs #58, #65, #68, #69, #75 and follow-ups; company 0026, 0027; margin control moved to 3.13 S5b, D-207)");
S("3.12", "In progress (PRs #57, #66 and Phase R #131, #139; purge disabled; quota and malware slice D-223 open; 2026-12-11: 0072 rev8 (quota/scan) pending owner SQL authorization, independently approved, branch only; 2026-12-13: 0072 rev8 AUTHORIZED by the owner (D-586), Q3 = B code is merged on main (attachment_quarantined for unscanned legacy files, verified 2026-12-13), activation not authorized)");
S("3.13", "In progress (55 code PRs; 40 sub-slices merged but not activated, 1 activated (PR #200 duplicate-policy rule, also for journal policies), S4d-6d merged as PR #471 on 2026-12-04, 11 not started, S4d3-5k blocked on OQ-A (owner 2026-12-07 D-471: no advance authorization, request when 5k is ready; ODP-10 D-529: build and review the guard replacement, do not merge until all prerequisites and the exact owner authorization are met); P1-1..P1-3 answered 2026-12-07 (P1-1R reconciliation CONFIRMED 2026-12-09 by ODP-02 D-527: revenue at transfer of control, the 5i revenue-date design may proceed, cross-period cases stay Pending; 5j re-creation code and S4d-5b design unblocked, rounding reconciliation required before Release 1 acceptance V-12); production registers only purchase_order with no effect; 2026-12-11: Notification Center S1-S3 backend (D-576) merged inert in PR #749, not activated; the Notification Center shell UI (NotificationCenter.tsx, inbox API, E2E-015) exists on main, verified 2026-12-13)");
S("3.14", "In progress (accounts PR #206 and presets PR #229 activated; draft vouchers PR #247, transfers PR #250 and screens PR #252 verified but not activated, codes in no preset; posting closed by D-214; 2026-12-11: PA-2 (PR #732), PA-5 (PR #736) and PA-7 cash-approver preset (system 0046, PR #745) merged inert; D-214 still closed)");
S("3.15", "In progress (PRs #301 company 0046, #314: verified but not activated, purchasing codes in no preset; S3-S12 not started; 2026-12-11: S5 receipt valuation (company 0067, PR #745) merged inert; S6-S10 pure components merged inert, unwired, no migration, in PR #750 on 2026-12-12; S11 UI, S12, S6 register and activation open; 2026-12-13: owner answered Q-S6-1..7, Q-NEW-A/B and V-17 (D-601 to D-608); a NEW S6 design revision with its exact SQL hash is required, rev5 draft not authorized)");
S("3.16", "In progress (2026-12-11: S1 sales foundation company 0068 and sales service code merged inert in PR #745; no sales type registered, permissions in no preset; remaining slices open)");
S("3.17", "In progress (2026-12-11: R1/R2 open items, ageing, party statement and R3 allocation records company 0069/0070 merged inert in PR #745; no posting; remaining slices open)");
S("3.18", "In progress (2026-12-11: pure FX arithmetic and central rate validator merged inert in PR #740; posting, revaluation and accounting policy open, Q-FX decisions)");
S("3.19", "In progress (2026-12-11: cheque state machine PR #740 and cheque register company 0071 PR #745 merged inert; no entries, policy cannot be enabled, R-01/D-550 evidence pending)");
S("3.20", "In progress (2026-12-11: pure matching logic merged inert in PR #740; bank reconciliation 0074 rev5 pending owner SQL authorization; 2026-12-13: 0074 rev5 AUTHORIZED by the owner (D-587) with the five B.8 activation conditions; activation not authorized)");
S("3.21", "In progress (2026-12-11: pure recurring logic merged inert in PR #740; run ledger 0073 authorized but cannot integrate before 0072; 2026-12-13: 0072 authorized (D-586), integration 0072 -> 0073 -> 0074 -> 0075 unblocked subject to the C-1 protected step)");
S("3.22", "In progress (2026-12-11: pure inter-branch settlement logic merged inert in PR #740; posting and mapping open)");
S("3.23", "In progress (2026-12-11: branch, cost-centre and tax report engines merged inert in PR #740; remaining reports follow 3.17)");
S("3.24", "In progress (2026-12-11: same-currency aggregation engine merged inert in PR #740; mixed-currency refused fail-closed)");
S("3.25", "Not started");
S("3.26", "Not started on main (2026-12-11: print template versions 0075 draft reviewed on branch, authorized but cannot integrate before 0072/0074; 2026-12-13: 0072 and 0074 authorized (D-586, D-587), 0075 integrates after them)");
S("3.27", "In progress, M1 merged inert (2026-12-11: owner decisions D-578 recorded; data migration M1 and duty profiles merged in PR #749, inert, no financial writing slice; opening-balance SQL not authorized; accounting items PENDING-EVIDENCE)");
S("4.0", "In progress (PR #32; e2e-fullstack (E2E-001..016), ui-geometry and desktop-build are required checks in .github/required-checks.json, verified 2026-12-13; ruleset ProtectMain since 2026-11-16; V-7 preferences and assistance-guide scenarios open)");
S("4.1", "In progress (S0-S3b merged: PRs #72, #133, #157, #166, #172, #181, #185, identity integrity #227-#239; S4-S8 not started; 2026-12-11: S5/S6 security notice and emergency flag (system 0047/0048) and S7 DR-token verifier merged inert in PR #745/#746; 2026-12-13: S5 mark-read approved in principle, exact GRANT separate (D-597))");
S("4.2", "In progress (2026-12-11: inert licence verifier, identity and central-service code merged in PR #746, service outside the solution and not wired; licence state service L4a merged inert in PR #749; ACTIVATION BLOCKED by D-569 until all High/Medium findings are resolved and an independent exact-head security re-review exists; 2026-12-13: L4a over-limit = option A (D-595) for L4b; activation still blocked)");
S("4.3", "In progress (slices 1-6 and 8a-8d1 merged; slice 7 cutover not built; owner items 4.3-ACT and CUTOVER-ACT open)");
S("4.4", "In progress (2026-12-11: update preflight and live-facts reader merged inert in PR #740; plan PR #152; signing and install steps not started)");
S("4.5", "In progress (early-preview items E1 PR #272 and E3 PR #372, unsigned internal package; source-verified 2026-12-13: E2 Windows Service host (WindowsServiceHost, inert outside the Service Control Manager) and the E4 layout-check logic are also merged; E5-E11 not started)");
S("4.6", "In progress (2026-12-11: log redaction S1 and audit export S3 merged inert in PR #746; S4 audit retention report and copy (Hasm.Admin) also merged, verified 2026-12-13; S2 and S8 open)");
S("4.7", "Not started");
S("4.8", "In progress (UI specification v1.0 slices, Revision 4 R4-1..R4-7d, Revision 5 R5-1a..2b and B1-B2, workspace W1-W4 merged)");
S("5.1", "In progress (source-verified 2026-12-13: harness stage 1 PR #154, perf command with one baseline on a development machine, and the stage 2 soak harness are merged; the 60-minute run and reference-environment results are NOT VERIFIED)");
S("5.2", "In progress (2026-12-11: audit findings SA-01/02/03 and SA-06..SA-12 hardening merged in PR #746, SA-08 CSP is an HTTP header via preview and a hosting sidecar file (verified 2026-12-13); independent security review, SA-04 and SA-05 (protected workflow diffs) open; 2026-12-13: 5.2 M-1 = B, M-2 = A, M-3 = B, L-2 decided (D-596))");
S("5.3", "Not started");
// Preserve old implementation notes as history without presenting them as the current phase status.
for (const phase of PH) if (phase.state && phase.notes.startsWith("BUILT;"))
    phase.notes = "Historical checkpoint, superseded by the merged status above: " + phase.notes;
// Delivered phases that remaining phases name as prerequisites (docs/ROADMAP.md "Delivered"; PRs verified merged via the GitHub REST API).
// They carry delivered:true so tools/roadmap/generate.js keeps them out of the "remaining phases" outputs; scripts/ops/hasm-query.js reads them as MERGED prerequisites.
const D = (id, title, state) => PH.push({ id, title, srs: "", pre: [], deliver: "", accept: "", tests: "", mig: "none", risk: "L", notes: "", state, delivered: true });
D("3.2A", "Chart of accounts foundation", "MERGED (PR #16, merge commit f145f00)");
D("3.2B", "General ledger and journal posting", "MERGED (PR #17, merge commit d2d2a11)");
D("3.4", "Inventory master data and tabs standard; inventory master-data import (3.4B)", "MERGED (PR #24, merge commit d4038ed; 3.4B PR #25, merge commit 5f194d6)");
D("3.6", "Inventory costing engine foundation", "MERGED (PR #27, merge commit 2d2f187)");
module.exports = PH;
