# Residual questions resolution (Batch 0 final; PO resolution 2026-12-14/15, D-637)

Documentation only. Records the Product Owner's final resolution of the remaining OPEN/CONDITIONAL entries of `batch0/QUESTION-REGISTER.md`. It is NOT an exact-hash authorization, a migration/preset/SQL authorization, a financial activation, a legal opinion, a professional sign-off or test evidence. Every entry now carries a "Final resolution" line in the register. Rule applied: an implementation question is answered even when its later activation, validation or release gate is outstanding; missing legal research, professional sign-off, test evidence and exact-hash authorization are NEVER marked complete and are listed separately (tables C, D, E); unsupported operations stay fail-closed; OD-n/T-n owner-only items stay OPEN with the safe default of their Answer.

Scope: 169 non-approved entries (25 formerly OPEN, 144 PROPOSED/CONDITIONAL/RECOMMENDED); the 54 approved entries are untouched. Counts per table below.

## Q-AR-002 contradiction resolved
Original Answer: view ordinary, allocate/unallocate.request ordinary, unallocate.approve privileged, in operational presets, none in Company Administrator. ChatGPT line: repeated the Answer. Cloud Reconciled line (2026-12-14): codes "privileged, in no preset". Resolution: the original Answer is the PO's final classification; the Reconciled "privileged" classification is superseded; its limit "no preset grant without exact-hash authorization" remains.

Code/test follow-ups required (NOT implemented here): (1) permission catalogue: `company.allocations.view` ordinary again; `company.allocations.allocate` and `company.allocations.unallocate.request` ordinary; only `company.allocations.unallocate.approve` privileged (c1b/D-636 LW-M14 branch currently classifies the codes per the earlier Reconciled line); (2) update the catalogue pins/counts (ordinary vs privileged totals, catalogue hash/pin tests, route-to-code map tests, privileged-code lists); (3) tests: no preset or Company Administrator contains the codes, approver differs from requester (no self-approval), company/branch scope, allocate does not bypass independent financial approval; (4) reconcile D-636 numbering: `origin/claude/c1b-lwm14-wiring` uses D-636 for allocation codes while the base branch D-636 is HSAL1; the lead renumbers the c1b entry (next free number is D-638 after this D-637) and updates its text to this classification; (5) replace the temporary `company.receivables.view` boundary of the LW-M14 read surface only when the view code is wired; (6) preset grants only via the operational presets of Q-ADM-001/D-254/D-528 under an exact-hash authorization.

## A. Product/technical decisions resolved (169)

| Id | Title | Resolution |
|---|---|---|
| Q-ACC-001 | Order and form of the instruction that opens the D-214 posting gates | conditional (direction accepted, conditions open); Answer field is the implementation answer; OD/T item stays owner-only |
| Q-ACC-004 | Prior-period errors: correction only, or restatement of comparatives | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ACC-006 | What blocks a period close, and is there a materiality threshold | recommended; Answer field is the implementation answer |
| Q-ACC-007 | Year-end carry-forward of inventory layers, open items and open docume | recommended; Answer field is the implementation answer |
| Q-ACC-008 | Back-dated posting: date permissions and limits | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ACC-010 | Which transactions create inter-branch clearing entries | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ACC-011 | Must each branch have a self-balancing trial balance | recommended; Answer field is the implementation answer |
| Q-ACC-014 | Right-of-return model (ESC-2): how are expected returns estimated | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ACC-015 | Rounding-residual reconciliation mechanism for partial deliveries (V-1 | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ACC-016 | Applicability of IFRS to Syrian unlisted entities (R-01 to R-03) | Accounting requirements configurable (company-level reporting framework settings); no unsupported legal/IFRS compliance claim anywhere in product text... |
| Q-ACC-017 | Engagement of a qualified Syrian accounting specialist (V-13, V-48) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ACC-018 | Guard gap in migrations 0055/0058 for reversal rows inserted in status | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ACC-019 | Manual journals that credit a cash or bank account (overdraft check) | recommended; Answer field is the implementation answer |
| Q-CDF-003 | Numbering per branch and configurable prefixes for commercial types | recommended; Answer field is the implementation answer |
| Q-CDF-004 | Is gap-free continuous numbering a legal requirement in Syria | Sequential numbering per series; void records immutable; a number is never reused; auditable explanations for voids/gaps; no legal-compliance claim.... |
| Q-CDF-006 | Slice 5k guard replacement: exact body authorization | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CDF-007 | Production registration of sales and purchase document types | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CDF-008 | S4d-8 activation criteria R3 to R7 | recommended; Answer field is the implementation answer |
| Q-CDF-009 | Short close of orders (SHORT-CLOSE-READINGS) | recommended; Answer field is the implementation answer |
| Q-CDF-010 | Recurring documents: may runs auto-approve or auto-post | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CDF-011 | Recurring documents: catch-up window and stale-claim policy | recommended; Answer field is the implementation answer |
| Q-CDF-012 | Recurring documents: where the scheduler runs | recommended; Answer field is the implementation answer |
| Q-CDF-013 | Recurring document failure and approval alerts | recommended; Answer field is the implementation answer |
| Q-CDF-014 | Recurring template persistence migration | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CDF-018 | Document flow view: 404 versus 403 for uncovered branches | recommended; Answer field is the implementation answer |
| Q-SAL-002 | Cash and mixed sales: how the cash part produces a receipt | recommended; Answer field is the implementation answer |
| Q-SAL-003 | Credit-limit enforcement mode and exposure base for Release 1 | recommended; Answer field is the implementation answer |
| Q-SAL-004 | Sales of lot-, serial- or expiry-tracked items | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-SAL-005 | Service lines: revenue without cost of goods sold | recommended; Answer field is the implementation answer |
| Q-SAL-006 | Margin monitoring for services and returns | recommended; Answer field is the implementation answer |
| Q-PUR-001 | Partial supplier invoice whose net differs from the proportional recei | Purchase-price differences accounted by their effect on remaining inventory and on sold quantities under the approved costing rules; compositions not... |
| Q-PUR-002 | Receipt recognition date fact and link (Q-CP4a-2, E-5) | recommended; Answer field is the implementation answer |
| Q-PUR-003 | Who posts the uninvoiced-return journal (Q-CP4a-3, S8-2, V-43) | recommended; Answer field is the implementation answer |
| Q-PUR-004 | GRNI reconciliation: net debit equality (Q-CP4a-4, R6-2) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-PUR-006 | Switch receipt-share arithmetic to the exact derivation (Q-CP4a-7) | recommended; Answer field is the implementation answer |
| Q-PUR-007 | S6 revision 6 design and register SQL authorization | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-PUR-008 | Expected tax on supplier invoices and recoverable split (Q-CP4a-6, E-2 | Authorized, effective-dated tax rules and invoice evidence; recoverable and non-recoverable amounts separated; no tax treatment is invented; no rule c... |
| Q-PUR-010 | Free goods, bonuses and gifts on purchases | Approved same-purchase identical-bonus cost allocation preserved; independent gifts and unsupported zero-value goods fail closed.... |
| Q-PUR-011 | Foreign-currency landed charges after Phase 3.18 | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-INV-001 | Shape of the expiry-disposal account mapping (3.8C OQ-1) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-INV-002 | Is Phase 3.8C complete without reservations (OQ-4) | recommended; Answer field is the implementation answer |
| Q-INV-003 | Which 3.13 return slice carries tracking details of commercial returns | recommended; Answer field is the implementation answer |
| Q-INV-004 | Third parent for tracking entries of a stock adjustment (OQ-8) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-INV-006 | May a stock-reducing posting override a reservation (Q-R7) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-INV-007 | Valuation method conversion and its guard modification (3.8D Q4) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-INV-010 | Back-dated compensation journal writer contract (3.8D CI) | recommended; Answer field is the implementation answer |
| Q-INV-011 | Transfers between branches: one-step or with goods in transit | recommended; Answer field is the implementation answer |
| Q-INV-012 | Consignment stock (goods held for or at third parties) | recommended; Answer field is the implementation answer |
| Q-INV-016 | Opening tracking data at cutover (lots, serials, expiry) | recommended; Answer field is the implementation answer |
| Q-AR-002 | Allocation permission codes and presets | Final PO classification: view ordinary read-only; allocate ordinary (prepares/requests an allocation; never bypasses the existing independent financia... |
| Q-AR-003 | Customer advances and supplier prepayments | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-AR-004 | Unallocated receipts and overpayments | recommended; Answer field is the implementation answer |
| Q-AR-005 | Ageing bucket storage and the "invoice date" of purchase due dates | recommended; Answer field is the implementation answer |
| Q-AR-006 | Statement sign convention and base-currency totals (Q-PT-4) | recommended; Answer field is the implementation answer |
| Q-AR-007 | Set-off between receivable and payable of the same party | No automatic receivable/payable set-off without a documented legal and accounting basis; any set-off stays an explicit, approved, audited allocation.... |
| Q-AR-008 | Bad debts and write-offs in Release 1 | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-AR-009 | Credit-limit exposure in mixed currencies | recommended; Answer field is the implementation answer |
| Q-CASH-002 | Exact SQL of the PA-3 reversal-dimension guard and the PA-4 rejection  | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CASH-004 | Cheque identity (Q-CHQ-1) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CASH-005 | Re-presentation of a returned incoming cheque (Q-CHQ-2) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CASH-006 | Outgoing cheques: returned and stop-payment states (Q-CHQ-3) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CASH-007 | Cheque permission codes and policy maker-checker (Q-CHQ-4, Q-CHQ-5) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CASH-008 | Cheque endorsement (مظهّر) | Cheque endorsement retained in the approved functional scope; only supported safe foundations (data, state, audit) are implemented; no unsupported pos... |
| Q-CASH-010 | Bank reconciliation closing rule (N-320-3) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CASH-011 | Statement source store for imported bank files (N-320-4) and MT940/CAM | recommended; Answer field is the implementation answer |
| Q-CASH-012 | Correction of a reviewed reconciliation (V-37) | recommended; Answer field is the implementation answer |
| Q-CASH-013 | Bank charges and new FX differences found during reconciliation | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-CASH-014 | Reconciliation activation (0074) and LW-M12 reconciliation permissions | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-FX-003 | Hyperinflation (IAS 29) and the Syrian pound | Approved D2 policy preserved (Release 1 continues with the documented IAS 29 limitations); no hyperinflation restatement is implemented or claimed.... |
| Q-FX-004 | Remeasurement basis: reversal on the next day versus cumulative delta | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-FX-005 | Monetary versus non-monetary classification source | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-FX-006 | Lack of exchangeability and multiple official rates | Documented, effective-dated, approved exchange-rate sources; where exchangeability is lacking the operation fails closed until a methodology is verifi... |
| Q-FX-007 | Realized differences on partial settlements | recommended; Answer field is the implementation answer |
| Q-FX-008 | Mixed-currency aggregation and presentation currency (3.24) | recommended; Answer field is the implementation answer |
| Q-FX-011 | Replacement of the year-end foreign-balance guard (3.18 f) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-TAX-001 | Syrian indirect-tax regime applicable to sales and purchases (R-04) | Configurable, effective-dated tax rules; no statutory rate or legal claim is invented or shipped as fact.... |
| Q-TAX-002 | Tax rounding rule (per line or per document, increment) | Deterministic configurable rounding under the approved tax policy (per line or per document, configurable increment); statutory confirmation where req... |
| Q-TAX-003 | Tax-inclusive prices: back-calculation and discount interaction | recommended; Answer field is the implementation answer |
| Q-TAX-004 | Withholding tax on payments | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-TAX-005 | Explicit tax categories and the CHECK replacement of company 0022 | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-TAX-006 | Separate tax migration and second guard replacement for S4d-7 | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-RPT-002 | Net-profit report with expense allocation | recommended; Answer field is the implementation answer |
| Q-RPT-003 | LW-M14 export and view permission codes | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-RPT-004 | LW-M12 presets (print templates, reconciliation, recurring) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-RPT-005 | Report designer permission codes | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-RPT-006 | Report designer persistence migration | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-RPT-007 | Minimum scope of the "advanced visual report designer" | recommended; Answer field is the implementation answer |
| Q-RPT-008 | Large report reads and export admission | recommended; Answer field is the implementation answer |
| Q-RPT-009 | Aggregation cap and unavailable company databases | recommended; Answer field is the implementation answer |
| Q-PRT-001 | Which document types ship standard print templates in Release 1 | recommended; Answer field is the implementation answer |
| Q-PRT-002 | Printing of drafts and pro-forma documents | recommended; Answer field is the implementation answer |
| Q-PRT-003 | Reprints: copy marking and audit | recommended; Answer field is the implementation answer |
| Q-PRT-004 | Barcode symbologies and QR codes | recommended; Answer field is the implementation answer |
| Q-PRT-005 | Account labels on printed lines (N-326-10) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-PRT-006 | Thermal paper widths and Arabic rendering in PDF | recommended; Answer field is the implementation answer |
| Q-PRT-007 | Legally required invoice particulars | Configurable invoice templates that support legal particulars; mandatory Syrian particulars validated before any commercial release.... |
| Q-PRT-008 | Company logo and HASM logo on printouts | recommended; Answer field is the implementation answer |
| Q-MIG-001 | Control account named by an opening receivable line (M2b OQ-1) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-MIG-002 | Preset of `company.migration.analyze` (M2b OQ-2) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-MIG-003 | System migration 0049 (M2b permission seed) exact hash | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-MIG-005 | Which legacy products need export profiles in Release 1 | recommended; Answer field is the implementation answer |
| Q-MIG-006 | Opening inventory layers: one layer or dated legacy layers | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-MIG-007 | Post-dated cheques at cutover | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-MIG-008 | Open orders and other open documents at cutover | recommended; Answer field is the implementation answer |
| Q-MIG-009 | Exact SQL for financial-writing migration slices M4b to M11 | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-MIG-010 | Permission for the migration-template download | recommended; Answer field is the implementation answer |
| Q-ADM-001 | Operational preset roles shipped with Release 1 | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ADM-002 | Cost and price visibility permissions | recommended; Answer field is the implementation answer |
| Q-ADM-003 | Default approval policies for new companies | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-ADM-005 | Audit event code ranges and migration number allocation | recommended; Answer field is the implementation answer |
| Q-ADM-007 | Support bundle reading the system database (TR-4.6-BUNDLE-AUDIT-APPROV | recommended; Answer field is the implementation answer |
| Q-ADM-008 | Named security operator per customer installation | recommended; Answer field is the implementation answer |
| Q-ADM-009 | Trial and module restrictions for "basic modules only" | recommended; Answer field is the implementation answer |
| Q-ADM-010 | Allocation of system and company migration numbers for pending SQL | recommended; Answer field is the implementation answer |
| Q-ADM-011 | Owner Windows/WSL validation run of the Local-environment tooling bran | Validate only tooling genuinely required by the current approved process; abandoned tooling is not a product dependency and is not validated.... |
| Q-IDN-001 | Session-revoke reason for MFA recovery (4.1 S5) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-IDN-002 | Least-privilege mechanism for security-notice mark-read (D-597) | Narrowest authorized mechanism for user-bound read receipts; no broader table write is granted; exact protected/SQL artifacts are prepared if the mech... |
| Q-IDN-004 | Password policy | recommended; Answer field is the implementation answer |
| Q-IDN-006 | Session idle/absolute timeouts and concurrent-seat lease | recommended; Answer field is the implementation answer |
| Q-SEC-001 | Independent approver identity and workflow-file protection (V-10, V-11 | Independent approval and workflow-file protection are kept; a concrete compliant identity mechanism is prepared before release; gates are never bypass... |
| Q-SEC-002 | Consolidated protected diffs (C-1, C-3 SA-04/SA-05, C-5, C-6, stage-3  | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-SEC-003 | Legal retention basis for records, attachments and audit (D-600) | Configurable retention and legal hold; no destructive expiry without an approved legal basis.... |
| Q-SEC-005 | Server TLS certificate for LAN installations | recommended; Answer field is the implementation answer |
| Q-SEC-006 | TLS between backend and PostgreSQL on a single machine | recommended; Answer field is the implementation answer |
| Q-SEC-007 | Installation key custody (E5): attachment KEK, audit keys, TOTP ring,  | recommended; Answer field is the implementation answer |
| Q-SEC-008 | Malware scanner integration | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-SEC-009 | Activation of attachment quotas and scanning (0072) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-LIC-001 | D-569 activation blocker: remediation and independent exact-head re-re | recommended; Answer field is the implementation answer |
| Q-LIC-002 | Hosting of the central licensing service and key custody | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-LIC-003 | Licensing migrations (L4a status token, Trial counter, L4b selection t | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-LIC-004 | Licensing service tests in hosted CI | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-LIC-005 | Over-limit selection before any company is chosen; scope of writes (B8 | recommended; Answer field is the implementation answer |
| Q-LIC-006 | Price values and upgrade pricing | Commercial prices are configurable and outside hard-coded logic; actual pricing is a release/business decision, not an implementation blocker.... |
| Q-LIC-007 | Trial counting along a commercial chain and opening-data criteria | recommended; Answer field is the implementation answer |
| Q-LIC-009 | Numeric Trial attachment quota | recommended; Answer field is the implementation answer |
| Q-LIC-011 | Two-person approvers of licence operations (L3a) as verified principal | recommended; Answer field is the implementation answer |
| Q-BKP-001 | Restore cutover persistence migration (R1) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-BKP-002 | Approval operations for destination retirement and attestation (R2) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-BKP-003 | Lost-tail events at cutover: accounting review (R3) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-BKP-004 | Activation instructions 4.3-ACT, CUTOVER-ACT and REL-ACC | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-BKP-005 | How scheduled backups are triggered | recommended; Answer field is the implementation answer |
| Q-BKP-006 | Offline recovery key generation and custody at installation | recommended; Answer field is the implementation answer |
| Q-UPD-001 | Update-signing key generation ceremony and custodian | Dedicated publisher signing key under owner-controlled offline custody; the procedure is prepared; no production key is generated or exposed by agents... |
| Q-UPD-002 | Code-signing certificate for installers and the desktop app | Implement the supported Windows signing procedure; certificate procurement is a release-stage owner action.... |
| Q-UPD-003 | Distribution channel for update packages | recommended; Answer field is the implementation answer |
| Q-WIN-001 | Installer exemption patch exact hash | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-WIN-002 | Installer layout questions Q1-Q12: acceptance of the concrete S1b solu | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-WIN-003 | Scope of the installation wizard (E6) | recommended; Answer field is the implementation answer |
| Q-WIN-004 | Bundling PostgreSQL in the installer (E7) | recommended; Answer field is the implementation answer |
| Q-WIN-005 | Windows support matrix and validation environment | recommended; Answer field is the implementation answer |
| Q-LNX-001 | Linux server in Release 1 scope | recommended; Answer field is the implementation answer; OD/T item stays owner-only |
| Q-LNX-002 | Linux distributions and packaging format | recommended; Answer field is the implementation answer; OD/T item stays owner-only |
| Q-LNX-003 | Setup equivalence on Linux (no graphical wizard) | recommended; Answer field is the implementation answer |
| Q-LNX-004 | Key protection and licence installation binding on Linux | recommended; Answer field is the implementation answer |
| Q-DSK-002 | First-run backend address and the desktop CSP (E10) | recommended; Answer field is the implementation answer |
| Q-DSK-003 | Printing from the desktop client | recommended; Answer field is the implementation answer |
| Q-UI-001 | Human Arabic terminology and content sign-off (V-5, V-6) | Prepare complete Arabic content and terminology; qualified human review is mandatory before commercial release.... |
| Q-UI-002 | Authoritative Arabic IFRS terminology source (R-07) | Authoritative Arabic accounting terminology where verified; one consistent glossary; no claim of an official translation without evidence.... |
| Q-UI-003 | German interface in Release 1 | recommended; Answer field is the implementation answer |
| Q-UI-004 | Codex repository access and activation (V-52) | Codex is optional and not a dependency of any slice.... |
| Q-UI-005 | Baseline of the cash-voucher reference (CV-REF) for UI fidelity closur | Option B. Codex Revision 5 design system and the F-4 voucher pattern are the authoritative design baseline for cash receipt/payment vouchers; no stand... |
| Q-QA-001 | Reference environment and data for performance validation (5.1) | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-QA-003 | Milestone definitions and the acceptance signatory | conditional (direction accepted, conditions open); Answer field is the implementation answer |
| Q-QA-004 | Mapping of SRS scenarios 21.1-21.10 to automated tests | recommended; Answer field is the implementation answer |
| Q-QA-005 | User and administrator documentation | recommended; Answer field is the implementation answer |
| Q-QA-006 | Beta customers and real data | Synthetic test data only; no Beta customer or real data is required.... |
| Q-QA-007 | Upgrade path from preview installations | recommended; Answer field is the implementation answer |
| Q-QA-008 | Screen-reader evidence (V-3) | Real Windows screen-reader validation (web and desktop) is part of the final acceptance plan.... |
| Q-QA-009 | Security review closure for release (5.2) | recommended; Answer field is the implementation answer |

## B. Implementation work remaining (169; owning milestone = Batch/workstream)

| Id | Title | Batch / workstream | Scope |
|---|---|---|---|
| Q-ACC-001 | Order and form of the instruction that opens the D-214 posting gates | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-004 | Prior-period errors: correction only, or restatement of comparatives | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-006 | What blocks a period close, and is there a materiality threshold | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-007 | Year-end carry-forward of inventory layers, open items and open docume | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-008 | Back-dated posting: date permissions and limits | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-010 | Which transactions create inter-branch clearing entries | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-011 | Must each branch have a self-balancing trial balance | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-014 | Right-of-return model (ESC-2): how are expected returns estimated | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-015 | Rounding-residual reconciliation mechanism for partial deliveries (V-1 | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-016 | Applicability of IFRS to Syrian unlisted entities (R-01 to R-03) | both [WS-REL] | per Answer; fail-closed for unsupported cases |
| Q-ACC-017 | Engagement of a qualified Syrian accounting specialist (V-13, V-48) | BATCH-2 [WS-REL] | implement per Answer |
| Q-ACC-018 | Guard gap in migrations 0055/0058 for reversal rows inserted in status | BATCH-1 [WS-POST] | implement per Answer |
| Q-ACC-019 | Manual journals that credit a cash or bank account (overdraft check) | BATCH-1 [WS-POST] | implement per Answer |
| Q-CDF-003 | Numbering per branch and configurable prefixes for commercial types | BATCH-1 [WS-POST] | implement per Answer |
| Q-CDF-004 | Is gap-free continuous numbering a legal requirement in Syria | BATCH-1 [WS-REL] | per Answer; fail-closed for unsupported cases |
| Q-CDF-006 | Slice 5k guard replacement: exact body authorization | BATCH-1 [WS-POST] | implement per Answer |
| Q-CDF-007 | Production registration of sales and purchase document types | BATCH-1 [WS-POST] | implement per Answer |
| Q-CDF-008 | S4d-8 activation criteria R3 to R7 | BATCH-1 [WS-POST] | implement per Answer |
| Q-CDF-009 | Short close of orders (SHORT-CLOSE-READINGS) | BATCH-1 [WS-POST] | implement per Answer |
| Q-CDF-010 | Recurring documents: may runs auto-approve or auto-post | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CDF-011 | Recurring documents: catch-up window and stale-claim policy | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CDF-012 | Recurring documents: where the scheduler runs | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CDF-013 | Recurring document failure and approval alerts | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CDF-014 | Recurring template persistence migration | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CDF-018 | Document flow view: 404 versus 403 for uncovered branches | BATCH-1 [WS-RPT] | implement per Answer |
| Q-SAL-002 | Cash and mixed sales: how the cash part produces a receipt | BATCH-1 [WS-POST] | implement per Answer |
| Q-SAL-003 | Credit-limit enforcement mode and exposure base for Release 1 | BATCH-1 [WS-POST] | implement per Answer |
| Q-SAL-004 | Sales of lot-, serial- or expiry-tracked items | BATCH-1 [WS-INV] | implement per Answer |
| Q-SAL-005 | Service lines: revenue without cost of goods sold | BATCH-1 [WS-POST] | implement per Answer |
| Q-SAL-006 | Margin monitoring for services and returns | BATCH-1 [WS-POST] | implement per Answer |
| Q-PUR-001 | Partial supplier invoice whose net differs from the proportional recei | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-PUR-002 | Receipt recognition date fact and link (Q-CP4a-2, E-5) | BATCH-1 [WS-POST] | implement per Answer |
| Q-PUR-003 | Who posts the uninvoiced-return journal (Q-CP4a-3, S8-2, V-43) | BATCH-1 [WS-POST] | implement per Answer |
| Q-PUR-004 | GRNI reconciliation: net debit equality (Q-CP4a-4, R6-2) | BATCH-1 [WS-POST] | implement per Answer |
| Q-PUR-006 | Switch receipt-share arithmetic to the exact derivation (Q-CP4a-7) | BATCH-1 [WS-POST] | implement per Answer |
| Q-PUR-007 | S6 revision 6 design and register SQL authorization | BATCH-1 [WS-POST] | implement per Answer |
| Q-PUR-008 | Expected tax on supplier invoices and recoverable split (Q-CP4a-6, E-2 | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-PUR-010 | Free goods, bonuses and gifts on purchases | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-PUR-011 | Foreign-currency landed charges after Phase 3.18 | BATCH-1 [WS-FX] | implement per Answer |
| Q-INV-001 | Shape of the expiry-disposal account mapping (3.8C OQ-1) | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-002 | Is Phase 3.8C complete without reservations (OQ-4) | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-003 | Which 3.13 return slice carries tracking details of commercial returns | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-004 | Third parent for tracking entries of a stock adjustment (OQ-8) | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-006 | May a stock-reducing posting override a reservation (Q-R7) | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-007 | Valuation method conversion and its guard modification (3.8D Q4) | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-010 | Back-dated compensation journal writer contract (3.8D CI) | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-011 | Transfers between branches: one-step or with goods in transit | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-012 | Consignment stock (goods held for or at third parties) | BATCH-1 [WS-INV] | implement per Answer |
| Q-INV-016 | Opening tracking data at cutover (lots, serials, expiry) | BATCH-1 [WS-MIG] | implement per Answer |
| Q-AR-002 | Allocation permission codes and presets | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-AR-003 | Customer advances and supplier prepayments | BATCH-1 [WS-POST] | implement per Answer |
| Q-AR-004 | Unallocated receipts and overpayments | BATCH-1 [WS-POST] | implement per Answer |
| Q-AR-005 | Ageing bucket storage and the "invoice date" of purchase due dates | BATCH-1 [WS-POST] | implement per Answer |
| Q-AR-006 | Statement sign convention and base-currency totals (Q-PT-4) | BATCH-1 [WS-RPT] | implement per Answer |
| Q-AR-007 | Set-off between receivable and payable of the same party | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-AR-008 | Bad debts and write-offs in Release 1 | BATCH-1 [WS-POST] | implement per Answer |
| Q-AR-009 | Credit-limit exposure in mixed currencies | BATCH-1 [WS-POST] | implement per Answer |
| Q-CASH-002 | Exact SQL of the PA-3 reversal-dimension guard and the PA-4 rejection  | BATCH-1 [WS-POST] | implement per Answer |
| Q-CASH-004 | Cheque identity (Q-CHQ-1) | BATCH-1 [WS-POST] | implement per Answer |
| Q-CASH-005 | Re-presentation of a returned incoming cheque (Q-CHQ-2) | BATCH-1 [WS-POST] | implement per Answer |
| Q-CASH-006 | Outgoing cheques: returned and stop-payment states (Q-CHQ-3) | BATCH-1 [WS-POST] | implement per Answer |
| Q-CASH-007 | Cheque permission codes and policy maker-checker (Q-CHQ-4, Q-CHQ-5) | BATCH-1 [WS-POST] | implement per Answer |
| Q-CASH-008 | Cheque endorsement (مظهّر) | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-CASH-010 | Bank reconciliation closing rule (N-320-3) | BATCH-2 [WS-OPS] | implement per Answer |
| Q-CASH-011 | Statement source store for imported bank files (N-320-4) and MT940/CAM | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CASH-012 | Correction of a reviewed reconciliation (V-37) | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CASH-013 | Bank charges and new FX differences found during reconciliation | BATCH-1 [WS-OPS] | implement per Answer |
| Q-CASH-014 | Reconciliation activation (0074) and LW-M12 reconciliation permissions | BATCH-1 [WS-OPS] | implement per Answer |
| Q-FX-003 | Hyperinflation (IAS 29) and the Syrian pound | BATCH-1 [WS-FX] | per Answer; fail-closed for unsupported cases |
| Q-FX-004 | Remeasurement basis: reversal on the next day versus cumulative delta | BATCH-1 [WS-FX] | implement per Answer |
| Q-FX-005 | Monetary versus non-monetary classification source | BATCH-1 [WS-FX] | implement per Answer |
| Q-FX-006 | Lack of exchangeability and multiple official rates | BATCH-1 [WS-FX] | per Answer; fail-closed for unsupported cases |
| Q-FX-007 | Realized differences on partial settlements | BATCH-1 [WS-FX] | implement per Answer |
| Q-FX-008 | Mixed-currency aggregation and presentation currency (3.24) | both [WS-FX] | implement per Answer |
| Q-FX-011 | Replacement of the year-end foreign-balance guard (3.18 f) | BATCH-1 [WS-FX] | implement per Answer |
| Q-TAX-001 | Syrian indirect-tax regime applicable to sales and purchases (R-04) | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-TAX-002 | Tax rounding rule (per line or per document, increment) | BATCH-1 [WS-POST] | per Answer; fail-closed for unsupported cases |
| Q-TAX-003 | Tax-inclusive prices: back-calculation and discount interaction | BATCH-1 [WS-POST] | implement per Answer |
| Q-TAX-004 | Withholding tax on payments | BATCH-1 [WS-POST] | implement per Answer |
| Q-TAX-005 | Explicit tax categories and the CHECK replacement of company 0022 | BATCH-1 [WS-POST] | implement per Answer |
| Q-TAX-006 | Separate tax migration and second guard replacement for S4d-7 | BATCH-1 [WS-POST] | implement per Answer |
| Q-RPT-002 | Net-profit report with expense allocation | BATCH-1 [WS-RPT] | implement per Answer |
| Q-RPT-003 | LW-M14 export and view permission codes | BATCH-1 [WS-RPT] | implement per Answer |
| Q-RPT-004 | LW-M12 presets (print templates, reconciliation, recurring) | BATCH-1 [WS-RPT] | implement per Answer |
| Q-RPT-005 | Report designer permission codes | BATCH-1 [WS-RPT] | implement per Answer |
| Q-RPT-006 | Report designer persistence migration | BATCH-1 [WS-RPT] | implement per Answer |
| Q-RPT-007 | Minimum scope of the "advanced visual report designer" | both [WS-UI] | implement per Answer |
| Q-RPT-008 | Large report reads and export admission | BATCH-1 [WS-RPT] | implement per Answer |
| Q-RPT-009 | Aggregation cap and unavailable company databases | BATCH-1 [WS-FX] | implement per Answer |
| Q-PRT-001 | Which document types ship standard print templates in Release 1 | BATCH-1 [WS-RPT] | implement per Answer |
| Q-PRT-002 | Printing of drafts and pro-forma documents | BATCH-1 [WS-RPT] | implement per Answer |
| Q-PRT-003 | Reprints: copy marking and audit | BATCH-1 [WS-RPT] | implement per Answer |
| Q-PRT-004 | Barcode symbologies and QR codes | BATCH-1 [WS-RPT] | implement per Answer |
| Q-PRT-005 | Account labels on printed lines (N-326-10) | BATCH-1 [WS-RPT] | implement per Answer |
| Q-PRT-006 | Thermal paper widths and Arabic rendering in PDF | BATCH-1 [WS-RPT] | implement per Answer |
| Q-PRT-007 | Legally required invoice particulars | BATCH-1 [WS-RPT] | per Answer; fail-closed for unsupported cases |
| Q-PRT-008 | Company logo and HASM logo on printouts | BATCH-1 [WS-RPT] | implement per Answer |
| Q-MIG-001 | Control account named by an opening receivable line (M2b OQ-1) | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-002 | Preset of `company.migration.analyze` (M2b OQ-2) | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-003 | System migration 0049 (M2b permission seed) exact hash | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-005 | Which legacy products need export profiles in Release 1 | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-006 | Opening inventory layers: one layer or dated legacy layers | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-007 | Post-dated cheques at cutover | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-008 | Open orders and other open documents at cutover | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-009 | Exact SQL for financial-writing migration slices M4b to M11 | BATCH-1 [WS-MIG] | implement per Answer |
| Q-MIG-010 | Permission for the migration-template download | BATCH-1 [WS-MIG] | implement per Answer |
| Q-ADM-001 | Operational preset roles shipped with Release 1 | BATCH-1 [WS-POST] | implement per Answer |
| Q-ADM-002 | Cost and price visibility permissions | BATCH-1 [WS-POST] | implement per Answer |
| Q-ADM-003 | Default approval policies for new companies | BATCH-1 [WS-POST] | implement per Answer |
| Q-ADM-005 | Audit event code ranges and migration number allocation | BATCH-2 [WS-GOV] | implement per Answer |
| Q-ADM-007 | Support bundle reading the system database (TR-4.6-BUNDLE-AUDIT-APPROV | BATCH-1 [WS-PLAT] | implement per Answer |
| Q-ADM-008 | Named security operator per customer installation | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-ADM-009 | Trial and module restrictions for "basic modules only" | BATCH-2 [WS-LIC] | implement per Answer |
| Q-ADM-010 | Allocation of system and company migration numbers for pending SQL | BATCH-2 [WS-GOV] | implement per Answer |
| Q-ADM-011 | Owner Windows/WSL validation run of the Local-environment tooling bran | BATCH-1 [WS-GOV] | per Answer; fail-closed for unsupported cases |
| Q-IDN-001 | Session-revoke reason for MFA recovery (4.1 S5) | BATCH-2 [WS-SEC] | implement per Answer |
| Q-IDN-002 | Least-privilege mechanism for security-notice mark-read (D-597) | BATCH-2 [WS-SEC] | per Answer; fail-closed for unsupported cases |
| Q-IDN-004 | Password policy | BATCH-2 [WS-SEC] | implement per Answer |
| Q-IDN-006 | Session idle/absolute timeouts and concurrent-seat lease | BATCH-2 [WS-LIC] | implement per Answer |
| Q-SEC-001 | Independent approver identity and workflow-file protection (V-10, V-11 | BATCH-2 [WS-GOV] | per Answer; fail-closed for unsupported cases |
| Q-SEC-002 | Consolidated protected diffs (C-1, C-3 SA-04/SA-05, C-5, C-6, stage-3  | BATCH-2 [WS-GOV] | implement per Answer |
| Q-SEC-003 | Legal retention basis for records, attachments and audit (D-600) | BATCH-1 [WS-SEC] | per Answer; fail-closed for unsupported cases |
| Q-SEC-005 | Server TLS certificate for LAN installations | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-SEC-006 | TLS between backend and PostgreSQL on a single machine | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-SEC-007 | Installation key custody (E5): attachment KEK, audit keys, TOTP ring,  | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-SEC-008 | Malware scanner integration | BATCH-2 [WS-SEC] | implement per Answer |
| Q-SEC-009 | Activation of attachment quotas and scanning (0072) | BATCH-1 [WS-SEC] | implement per Answer |
| Q-LIC-001 | D-569 activation blocker: remediation and independent exact-head re-re | BATCH-2 [WS-LIC] | implement per Answer |
| Q-LIC-002 | Hosting of the central licensing service and key custody | BATCH-2 [WS-LIC] | implement per Answer |
| Q-LIC-003 | Licensing migrations (L4a status token, Trial counter, L4b selection t | BATCH-2 [WS-LIC] | implement per Answer |
| Q-LIC-004 | Licensing service tests in hosted CI | BATCH-2 [WS-GOV] | implement per Answer |
| Q-LIC-005 | Over-limit selection before any company is chosen; scope of writes (B8 | BATCH-2 [WS-LIC] | implement per Answer |
| Q-LIC-006 | Price values and upgrade pricing | BATCH-2 [WS-LIC] | per Answer; fail-closed for unsupported cases |
| Q-LIC-007 | Trial counting along a commercial chain and opening-data criteria | BATCH-1 [WS-LIC] | implement per Answer |
| Q-LIC-009 | Numeric Trial attachment quota | BATCH-2 [WS-LIC] | implement per Answer |
| Q-LIC-011 | Two-person approvers of licence operations (L3a) as verified principal | BATCH-2 [WS-LIC] | implement per Answer |
| Q-BKP-001 | Restore cutover persistence migration (R1) | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-BKP-002 | Approval operations for destination retirement and attestation (R2) | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-BKP-003 | Lost-tail events at cutover: accounting review (R3) | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-BKP-004 | Activation instructions 4.3-ACT, CUTOVER-ACT and REL-ACC | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-BKP-005 | How scheduled backups are triggered | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-BKP-006 | Offline recovery key generation and custody at installation | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-UPD-001 | Update-signing key generation ceremony and custodian | BATCH-2 [WS-PLAT] | per Answer; fail-closed for unsupported cases |
| Q-UPD-002 | Code-signing certificate for installers and the desktop app | BATCH-2 [WS-PLAT] | per Answer; fail-closed for unsupported cases |
| Q-UPD-003 | Distribution channel for update packages | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-WIN-001 | Installer exemption patch exact hash | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-WIN-002 | Installer layout questions Q1-Q12: acceptance of the concrete S1b solu | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-WIN-003 | Scope of the installation wizard (E6) | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-WIN-004 | Bundling PostgreSQL in the installer (E7) | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-WIN-005 | Windows support matrix and validation environment | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-LNX-001 | Linux server in Release 1 scope | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-LNX-002 | Linux distributions and packaging format | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-LNX-003 | Setup equivalence on Linux (no graphical wizard) | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-LNX-004 | Key protection and licence installation binding on Linux | BATCH-2 [WS-LIC] | implement per Answer |
| Q-DSK-002 | First-run backend address and the desktop CSP (E10) | BATCH-2 [WS-DSK] | implement per Answer |
| Q-DSK-003 | Printing from the desktop client | BATCH-2 [WS-DSK] | implement per Answer |
| Q-UI-001 | Human Arabic terminology and content sign-off (V-5, V-6) | BATCH-2 [WS-UI] | per Answer; fail-closed for unsupported cases |
| Q-UI-002 | Authoritative Arabic IFRS terminology source (R-07) | BATCH-2 [WS-UI] | per Answer; fail-closed for unsupported cases |
| Q-UI-003 | German interface in Release 1 | BATCH-2 [WS-UI] | implement per Answer |
| Q-UI-004 | Codex repository access and activation (V-52) | BATCH-2 [WS-UI] | per Answer; fail-closed for unsupported cases |
| Q-UI-005 | Baseline of the cash-voucher reference (CV-REF) for UI fidelity closur | BATCH-2 [WS-UI] | per Answer; fail-closed for unsupported cases |
| Q-QA-001 | Reference environment and data for performance validation (5.1) | BATCH-2 [WS-REL] | implement per Answer |
| Q-QA-003 | Milestone definitions and the acceptance signatory | BATCH-2 [WS-REL] | implement per Answer |
| Q-QA-004 | Mapping of SRS scenarios 21.1-21.10 to automated tests | both [WS-REL] | implement per Answer |
| Q-QA-005 | User and administrator documentation | BATCH-2 [WS-REL] | implement per Answer |
| Q-QA-006 | Beta customers and real data | BATCH-2 [WS-REL] | per Answer; fail-closed for unsupported cases |
| Q-QA-007 | Upgrade path from preview installations | BATCH-2 [WS-PLAT] | implement per Answer |
| Q-QA-008 | Screen-reader evidence (V-3) | BATCH-2 [WS-UI] | per Answer; fail-closed for unsupported cases |
| Q-QA-009 | Security review closure for release (5.2) | BATCH-2 [WS-SEC] | implement per Answer |

## C. External evidence remaining (52)

| Id | Title | Evidence outstanding |
|---|---|---|
| Q-ACC-004 | Prior-period errors: correction only, or restatement of comparatives | Recorded V-13 view + owner scope decision + passing reconciliation tests |
| Q-ACC-008 | Back-dated posting: date permissions and limits | Policy-engine tests incl. closed-period non-bypass; catalogue-only code reviewed; owner exact-hash authorization only if a preset grant is requested |
| Q-ACC-010 | Which transactions create inter-branch clearing entries | Review record on 3.22 design |
| Q-ACC-014 | Right-of-return model (ESC-2): how are expected returns estimated | Examples + tests; specialist view |
| Q-ACC-015 | Rounding-residual reconciliation mechanism for partial deliveries (V-1 | V-12 closure evidence |
| Q-ACC-016 | Applicability of IFRS to Syrian unlisted entities (R-01 to R-03) | Current consolidated laws R-02/R-03 and professional applicability determination by entity type (mandatory before any applicability statement) |
| Q-ACC-017 | Engagement of a qualified Syrian accounting specialist (V-13, V-48) | Signed specialist report on file |
| Q-CDF-004 | Is gap-free continuous numbering a legal requirement in Syria | Legal confirmation of statutory numbering requirements (R-04/R-06) |
| Q-CDF-010 | Recurring documents: may runs auto-approve or auto-post | tests |
| Q-SAL-004 | Sales of lot-, serial- or expiry-tracked items | owner record; new task (Part 5); PG facts |
| Q-PUR-001 | Partial supplier invoice whose net differs from the proportional recei | Accounting verification RP-03 plus independent accounting review (Opus); GRNI tie-out tests |
| Q-PUR-004 | GRNI reconciliation: net debit equality (Q-CP4a-4, R6-2) | review record, adversarial tests |
| Q-PUR-008 | Expected tax on supplier invoices and recoverable split (Q-CP4a-6, E-2 | Authoritative tax source for the rule content |
| Q-PUR-010 | Free goods, bonuses and gifts on purchases | Professional ruling RP-05 for the unsupported cases |
| Q-PUR-011 | Foreign-currency landed charges after Phase 3.18 | 3.18 design |
| Q-INV-001 | Shape of the expiry-disposal account mapping (3.8C OQ-1) | reviewed mapping design, accounting tests, PG facts |
| Q-INV-006 | May a stock-reducing posting override a reservation (Q-R7) | reviewed Q-R7 design, concurrency tests |
| Q-AR-003 | Customer advances and supplier prepayments | Reconciliation tests + review |
| Q-AR-007 | Set-off between receivable and payable of the same party | Official Civil Code text and specialist view on set-off |
| Q-AR-008 | Bad debts and write-offs in Release 1 | Specialist view; documented gap in release notes |
| Q-CASH-004 | Cheque identity (Q-CHQ-1) | design + exact-hash authorization |
| Q-CASH-005 | Re-presentation of a returned incoming cheque (Q-CHQ-2) | design, AUTH |
| Q-CASH-006 | Outgoing cheques: returned and stop-payment states (Q-CHQ-3) | design, AUTH |
| Q-CASH-008 | Cheque endorsement (مظهّر) | Specialist ruling on endorsement accounting |
| Q-CASH-010 | Bank reconciliation closing rule (N-320-3) | design, tests |
| Q-CASH-013 | Bank charges and new FX differences found during reconciliation | design |
| Q-FX-003 | Hyperinflation (IAS 29) and the Syrian pound | Specialist applicability determination and owner scope decision for any IAS 29 feature |
| Q-FX-004 | Remeasurement basis: reversal on the next day versus cumulative delta | Review record |
| Q-FX-005 | Monetary versus non-monetary classification source | Review record |
| Q-FX-006 | Lack of exchangeability and multiple official rates | Specialist estimation rule and legal rate-source evidence |
| Q-TAX-001 | Syrian indirect-tax regime applicable to sales and purchases (R-04) | Operative instruments (rates, tax point, base, exemptions, e-invoicing applicability, effective dates) |
| Q-TAX-002 | Tax rounding rule (per line or per document, increment) | Operative statutory rounding rule and exact tests |
| Q-TAX-004 | Withholding tax on payments | Research R-05 result or documented exclusion in release notes |
| Q-PRT-005 | Account labels on printed lines (N-326-10) | Security review record on exact head |
| Q-PRT-007 | Legally required invoice particulars | Operative particulars list and specialist view |
| Q-MIG-001 | Control account named by an opening receivable line (M2b OQ-1) | Tests |
| Q-MIG-006 | Opening inventory layers: one layer or dated legacy layers | M6 costing review record |
| Q-MIG-007 | Post-dated cheques at cutover | Review |
| Q-ADM-001 | Operational preset roles shipped with Release 1 | Owner-approved matrix + exact-hash migration authorization + SoD tests |
| Q-ADM-003 | Default approval policies for new companies | Approved seed matrix; tests per document type |
| Q-ADM-011 | Owner Windows/WSL validation run of the Local-environment tooling bran | Owner run on Windows/WSL only for tooling still in use |
| Q-SEC-001 | Independent approver identity and workflow-file protection (V-10, V-11 | Verified identity separation |
| Q-SEC-003 | Legal retention basis for records, attachments and audit (D-600) | Verified legal text and legal review for retention periods |
| Q-SEC-008 | Malware scanner integration | Owner decision on Defender adapter; V-54/V-55/V-58 closed |
| Q-LIC-002 | Hosting of the central licensing service and key custody | Owner provider/cost/region decision |
| Q-BKP-003 | Lost-tail events at cutover: accounting review (R3) | Recorded decision/answer + tests |
| Q-UPD-001 | Update-signing key generation ceremony and custodian | Named custodian and ceremony record |
| Q-UPD-002 | Code-signing certificate for installers and the desktop app | Provider selection and a real signing run |
| Q-UI-001 | Human Arabic terminology and content sign-off (V-5, V-6) | Signed qualified human review (V-5, V-6) |
| Q-UI-002 | Authoritative Arabic IFRS terminology source (R-07) | Recorded authoritative Arabic standard text and review (R-07) |
| Q-UI-005 | Baseline of the cash-voucher reference (CV-REF) for UI fidelity closur | Actual independent screenshot comparison and geometry measurements still to be produced |
| Q-QA-008 | Screen-reader evidence (V-3) | Real Windows screen-reader run and evidence (V-3) |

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

## E. Activation and release gates remaining (78)

| Id | Title | Gate |
|---|---|---|
| Q-ACC-001 | Order and form of the instruction that opens the D-214 posting gates | activation gate, needed at ACT |
| Q-ACC-004 | Prior-period errors: correction only, or restatement of comparatives | validation gate, needed at REL |
| Q-ACC-006 | What blocks a period close, and is there a materiality threshold | activation gate, needed at IMPL |
| Q-ACC-008 | Back-dated posting: date permissions and limits | activation gate, needed at ACT |
| Q-ACC-015 | Rounding-residual reconciliation mechanism for partial deliveries (V-1 | release gate, needed at REL |
| Q-ACC-016 | Applicability of IFRS to Syrian unlisted entities (R-01 to R-03) | REL: professional applicability verification |
| Q-ACC-017 | Engagement of a qualified Syrian accounting specialist (V-13, V-48) | release gate, needed at REL |
| Q-ACC-018 | Guard gap in migrations 0055/0058 for reversal rows inserted in status | activation gate, needed at ACT |
| Q-ACC-019 | Manual journals that credit a cash or bank account (overdraft check) | activation gate, needed at ACT |
| Q-CDF-003 | Numbering per branch and configurable prefixes for commercial types | activation gate, needed at M |
| Q-CDF-004 | Is gap-free continuous numbering a legal requirement in Syria | Validation: legal confirmation |
| Q-CDF-006 | Slice 5k guard replacement: exact body authorization | activation gate, needed at M |
| Q-CDF-007 | Production registration of sales and purchase document types | activation gate, needed at M |
| Q-CDF-008 | S4d-8 activation criteria R3 to R7 | activation gate, needed at M |
| Q-CDF-009 | Short close of orders (SHORT-CLOSE-READINGS) | activation gate, needed at M |
| Q-CDF-018 | Document flow view: 404 versus 403 for uncovered branches | activation gate, needed at M |
| Q-SAL-003 | Credit-limit enforcement mode and exposure base for Release 1 | activation gate, needed at M |
| Q-PUR-001 | Partial supplier invoice whose net differs from the proportional recei | Implementation of unsupported compositions blocked until RP-03 |
| Q-PUR-008 | Expected tax on supplier invoices and recoverable split (Q-CP4a-6, E-2 | ACT: rule content authorized |
| Q-PUR-010 | Free goods, bonuses and gifts on purchases | Validation: RP-05 |
| Q-AR-002 | Allocation permission codes and presets | ACT: preset migration |
| Q-AR-006 | Statement sign convention and base-currency totals (Q-PT-4) | activation gate, needed at IMPL |
| Q-AR-007 | Set-off between receivable and payable of the same party | Implementation of automatic set-off not started until basis exists |
| Q-AR-008 | Bad debts and write-offs in Release 1 | validation gate, needed at REL |
| Q-AR-009 | Credit-limit exposure in mixed currencies | activation gate, needed at IMPL |
| Q-CASH-002 | Exact SQL of the PA-3 reversal-dimension guard and the PA-4 rejection  | activation gate, needed at M |
| Q-CASH-007 | Cheque permission codes and policy maker-checker (Q-CHQ-4, Q-CHQ-5) | activation gate, needed at M |
| Q-CASH-008 | Cheque endorsement (مظهّر) | ACT: posting activation not authorized |
| Q-CASH-012 | Correction of a reviewed reconciliation (V-37) | activation gate, needed at M |
| Q-CASH-014 | Reconciliation activation (0074) and LW-M12 reconciliation permissions | activation gate, needed at M |
| Q-FX-003 | Hyperinflation (IAS 29) and the Syrian pound | REL: documented limitation |
| Q-FX-006 | Lack of exchangeability and multiple official rates | REL: methodology verified |
| Q-FX-011 | Replacement of the year-end foreign-balance guard (3.18 f) | activation gate, needed at ACT |
| Q-TAX-001 | Syrian indirect-tax regime applicable to sales and purchases (R-04) | ACT: rule content authorized |
| Q-TAX-002 | Tax rounding rule (per line or per document, increment) | ACT: statutory confirmation |
| Q-TAX-006 | Separate tax migration and second guard replacement for S4d-7 | activation gate, needed at ACT |
| Q-RPT-003 | LW-M14 export and view permission codes | activation gate, needed at ACT |
| Q-RPT-004 | LW-M12 presets (print templates, reconciliation, recurring) | activation gate, needed at ACT |
| Q-RPT-005 | Report designer permission codes | activation gate, needed at ACT |
| Q-RPT-008 | Large report reads and export admission | activation gate, needed at IMPL |
| Q-PRT-005 | Account labels on printed lines (N-326-10) | activation gate, needed at ACT |
| Q-PRT-007 | Legally required invoice particulars | REL: particulars validated |
| Q-MIG-001 | Control account named by an opening receivable line (M2b OQ-1) | activation gate, needed at ACT |
| Q-MIG-002 | Preset of `company.migration.analyze` (M2b OQ-2) | activation gate, needed at ACT |
| Q-MIG-003 | System migration 0049 (M2b permission seed) exact hash | activation gate, needed at ACT |
| Q-ADM-001 | Operational preset roles shipped with Release 1 | activation gate, needed at Sitting |
| Q-ADM-003 | Default approval policies for new companies | activation gate, needed at Sitting |
| Q-ADM-007 | Support bundle reading the system database (TR-4.6-BUNDLE-AUDIT-APPROV | activation gate, needed at before |
| Q-ADM-008 | Named security operator per customer installation | release gate, needed at RC |
| Q-ADM-011 | Owner Windows/WSL validation run of the Local-environment tooling bran | none for product |
| Q-IDN-002 | Least-privilege mechanism for security-notice mark-read (D-597) | ACT: before activation |
| Q-SEC-001 | Independent approver identity and workflow-file protection (V-10, V-11 | REL: identity mechanism in place |
| Q-SEC-002 | Consolidated protected diffs (C-1, C-3 SA-04/SA-05, C-5, C-6, stage-3  | activation gate, needed at before |
| Q-SEC-003 | Legal retention basis for records, attachments and audit (D-600) | none until a destructive expiry is proposed |
| Q-SEC-008 | Malware scanner integration | activation gate, needed at before |
| Q-SEC-009 | Activation of attachment quotas and scanning (0072) | activation gate, needed at before |
| Q-LIC-001 | D-569 activation blocker: remediation and independent exact-head re-re | activation gate, needed at before |
| Q-LIC-002 | Hosting of the central licensing service and key custody | activation gate, needed at before |
| Q-LIC-003 | Licensing migrations (L4a status token, Trial counter, L4b selection t | activation gate, needed at before |
| Q-LIC-004 | Licensing service tests in hosted CI | activation gate, needed at before |
| Q-LIC-006 | Price values and upgrade pricing | REL: owner price decision |
| Q-LIC-011 | Two-person approvers of licence operations (L3a) as verified principal | activation gate, needed at before |
| Q-BKP-003 | Lost-tail events at cutover: accounting review (R3) | activation gate, needed at before |
| Q-BKP-004 | Activation instructions 4.3-ACT, CUTOVER-ACT and REL-ACC | activation gate, needed at Beta |
| Q-UPD-001 | Update-signing key generation ceremony and custodian | REL: key ceremony |
| Q-UPD-002 | Code-signing certificate for installers and the desktop app | REL: certificate |
| Q-UPD-003 | Distribution channel for update packages | release gate, needed at RC |
| Q-WIN-005 | Windows support matrix and validation environment | validation gate, needed at before |
| Q-UI-001 | Human Arabic terminology and content sign-off (V-5, V-6) | RC: sign-off |
| Q-UI-002 | Authoritative Arabic IFRS terminology source (R-07) | Validation: terminology source |
| Q-UI-005 | Baseline of the cash-voucher reference (CV-REF) for UI fidelity closur | RC1: validation evidence |
| Q-QA-001 | Reference environment and data for performance validation (5.1) | validation gate, needed at RC |
| Q-QA-003 | Milestone definitions and the acceptance signatory | release gate, needed at RC |
| Q-QA-004 | Mapping of SRS scenarios 21.1-21.10 to automated tests | release gate, needed at RC |
| Q-QA-005 | User and administrator documentation | release gate, needed at RC |
| Q-QA-007 | Upgrade path from preview installations | validation gate, needed at RC1 |
| Q-QA-008 | Screen-reader evidence (V-3) | RC: acceptance |
| Q-QA-009 | Security review closure for release (5.2) | release gate, needed at RC |
