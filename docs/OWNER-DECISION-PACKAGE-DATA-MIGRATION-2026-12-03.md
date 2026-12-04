# Owner decision package: Data Migration Wizard and Phase 3.27 (2026-12-03)

Prepared for the owner (Revision 5 approval of 2026-12-03, `docs/QA/design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md`, workstream C; D-392). One consolidated package, not a series of questions. Every "Recommended" line is a PROPOSAL by the team: it is not approved, not an accounting rule and not a requirement until the owner answers. Where the approved SRS (14.1, 14.2, 15) or a recorded decision already settles a point, that is stated and is not re-asked.

## Scope of what is authorized today

Authorized: design refinement of the migration wizard and an isolated, READ-ONLY pilot (analysis of a supplied file; no write to any company ledger, stock or party table).

NOT authorized and NOT started: new financial import adapters, opening-balance posting, effective historical imports, replay, migration inventory movements, automatic posting, overwriting or merging existing records, production cutover. The registry holds exactly five master-data adapters (chart of accounts, parties, inventory units, inventory groups, inventory items); they are unchanged. Phase 3.27 (`docs/ROADMAP.md`, Critical risk, prerequisites 3.17, 3.8B, 3.9C) stays unimplemented until the answers below exist and each adapter is separately authorized.

What is already approved (not re-asked): SRS 14.1 (spreadsheet (XLSX)/CSV import with column mapping, staging, dry run, duplicate and consistency checks; opening journals, receivables/payables and stock balances) and SRS 14.2 (opening balances only OR full history when data exists; mandatory authorized approval before the final import; no duplicated documents or balances); the existing independent-approver rule of the import framework (the submitter or creator cannot approve); encrypted temporary evidence with retention defaults; Trial limits of SRS 15 (100 posted business transactions) and D-215 (each user-originated posted business transaction counts; automatic entries are not counted); whether MIGRATED opening items count is NOT settled by D-215 (its ambiguity A-5 names no imports of opening data) and is open, see topic 8.

Vendor neutrality: formats are described by neutral terms (spreadsheet (XLSX), CSV, "structured export of another system"); no other product is named and none is implied to be supported.

Terminology: "cutover date" = the date from which HASM is the book of record; "opening-only" = HASM starts from balances at the cutover date; "effective history" = prior transactions are loaded as real HASM documents with accounting and stock effects.

---

## 1. Supported source formats and versions

**Issue.** Which files may the wizard accept, and who certifies that a given export is read correctly?
**Practical example.** A customer exports an item list as CSV with a semicolon delimiter and Windows-1256 Arabic text; another supplies a single spreadsheet (XLSX) with the trial balance on sheet 2 and merged header cells; a third hands over a database dump from an older system.
**Options.**
- A. Only HASM canonical templates (CSV and spreadsheet (XLSX)) as defined per adapter; any other system must first be converted by the customer into these.
- B. A plus individually reviewed "structured export" profiles (a named, versioned profile per source format) added one at a time after an independent compatibility review.
- C. Open-ended detection of arbitrary exports.
**Implications.** Accounting: a wrongly read column (sign, decimal separator, date order) silently becomes a wrong balance, so each profile needs sample-based verification with a reconciled control total. Security: every added parser widens the attack surface of untrusted files; the existing bounded readers (size, time and row limits, no macros or active content, formula neutralization) must be reused, never bypassed; no direct database access to a source system. Product claim: listing a format implies support; wording must not promise compatibility that was not reviewed.
**Dependencies.** Existing import readers and encoding validation; per-adapter authorization (`company.imports.*` plus the adapter's create permission).
**RECOMMENDED (proposal): B**, starting with A only. A profile is enabled only after an independent compatibility review with fixture files and a recorded version range; unknown versions are refused with a clear message (fail closed); update, merge and overwrite stay out of scope.

## 2. Cutover date and historical scope

**Issue.** What date does the books' history start from, in whose timezone, and how much history comes across?
**Practical example.** Cutover 2027-01-01. The customer's last closed year is 2026; invoices from 2026 are still being paid. Does HASM hold 2026 documents, or only the 2026-12-31 balances?
**Options.**
- A. One cutover date per company, on a fiscal-period boundary (first day of a HASM fiscal period), in the company's configured timezone; history before it is out of scope.
- B. A, plus a reference-only archive of prior documents (read-only, no accounting effect).
- C. Cutover at any day inside a period.
**Implications.** Accounting: a mid-period cutover splits a period's reports between two systems and complicates period close; the opening entry must be dated inside an open HASM period and must not fall in a period that is already closed (existing closed-period restrictions stay). Security/audit: the cutover date, timezone and source snapshot hash are recorded once and frozen. Product: the timezone decides which side a transaction at 23:30 belongs to.
**Dependencies.** Fiscal years and periods (Phase 3.9C), company timezone setting.
**RECOMMENDED (proposal): A**, with B only if topic 3 chooses it. Cutover must lie on the first day of an OPEN fiscal period; changing it after approval requires cancelling the unexecuted stage.

## 3. Opening-only versus effective history

**Issue.** Does HASM start from balances, or replay history so that reports before the cutover come from HASM?
**Practical example.** Opening-only: accounts receivable at cutover are 14 open invoices totalling 48,250.000, loaded as open items. Effective history: 3 years of invoices, receipts, deliveries and stock movements are replayed so that 2025 reports match the old system.
**Options.**
- A. Opening-only: balances and open items at cutover; prior history not loaded as documents.
- B. Opening-only plus reference-only history (stored for lookup; cannot trigger posting, tax, stock or balance effects).
- C. Effective history for an explicitly reviewed, contiguous scope.
**Implications.** Accounting: C duplicates risk (a document counted in the opening balance AND replayed) and needs source event identity, effective-date handling, document numbering rules and tax recomputation per jurisdiction; replay of stock needs cost-layer reconstruction and pairing of physical deliveries with invoices (the open zero-value/COGS pairing work on main must not be copied into an adapter). A is simple and auditable but gives no history inside HASM. Security: C touches posting, stock and tax paths and needs the strongest review. Licensing: see topic 8.
**Dependencies.** Phase 3.27 adapters (none exist), the posting services of 3.8B/3.9C/3.17, cost and COGS design (Phase 3.13).
**RECOMMENDED (proposal): A first, B optionally; C deferred** to a later phase decision after A is proven in an acceptance run. Effective history is never enabled by default and never without owner approval of its exact scope.

## 4. General ledger, receivables, payables and inventory opening-balance reconciliation

**Issue.** How are opening amounts proven and kept consistent across the ledger and the subledgers so nothing is counted twice?
**Practical example.** The trial balance shows Receivables control 48,250.000. The open-invoice list sums to 48,250.000. Stock valuation sums to 120,400.000 against an Inventory account of 120,400.000. If the AR adapter AND the general-ledger opening file both post the 48,250.000, the ledger would show 96,500.000.
**Options.**
- A. The opening journal (a user-prepared draft that goes through normal approval, per ROADMAP 3.27) is the single authoritative posting of each control-account amount; subledgers must reconcile to their control accounts and the stage cannot complete if any control account differs. Subledger loads are NOT merely "non-posting detail": (i) AR/AP open items need an open-item record in the Phase 3.17 model so later receipts and payments can be allocated against them (without a ledger effect of their own); (ii) opening stock needs quantity and cost layers, which in HASM are created by inventory movements, so it needs a MIGRATION INVENTORY MOVEMENT, which is NOT authorized and is owner-reserved. Its design must state how its valuation is reconciled with the single opening journal without double posting, for example a movement that creates layers with no ledger effect while the opening journal carries the inventory control amount, or a movement whose valuation posts to an opening/clearing account that the opening journal offsets; the choice is an accounting decision for the owner and the independent reviewers, not made here.
- B. Subledger adapters post their own control-account effect and the ledger file excludes those accounts.
- C. Independent loads reconciled afterwards.
**Implications.** Accounting: A makes the control-account amount come from one place and turns subledger loading into a verification (difference = blocker); B spreads one opening across several postings and needs a rule for each control account; C allows a period where books disagree. Tolerance: none for amounts at posting precision; any residual needs a recorded owner policy and a reason (never hidden rounding), see topic 5. Security: the opening journal goes through the normal approval and posting path as a draft (roadmap: "draft journals through normal approval"); no direct posting.
**Dependencies.** Opening-balance adapter (not built), AR/AP open-item record in the 3.17 model (to be designed), a migration inventory movement and its cost-layer and ledger-effect design (3.8B; not authorized, owner-reserved), reconciliation reports per scope, account, currency and party.
**RECOMMENDED (proposal): A in intent (one authoritative control amount; a difference blocks)**, with the open-item record and the migration inventory movement design flagged here as OWNER-RESERVED parts of this decision, and with a mandatory reconciliation statement (control accounts versus subledger totals, by currency and branch where used) signed by a second person before the stage can apply.

## 5. Currency, precision and rounding

**Issue.** How are foreign-currency balances, exchange rates and decimal precision handled at cutover?
**Practical example.** A supplier balance of 1,000.00 USD with the company base currency JOD (3 decimals). The old system carried it at 0.709 for 709.000 JOD; the cutover-date rate in HASM is 0.7090 or 0.7095. Imported amounts have 2 decimals in the file; HASM stores more.
**Options.**
- A. Import transaction-currency amounts and the base-currency value from the source as stated; no revaluation at cutover; a difference to HASM's own rate is shown, not adjusted.
- B. Import transaction-currency amounts only and convert at the cutover-date HASM rate; the difference to the source base total becomes a reviewed adjustment.
- C. Allow a stated rounding tolerance.
**Implications.** Accounting: A preserves source values and reconciles exactly to the source trial balance; B makes HASM self-consistent but changes the books' value, needing an approved adjustment account and policy; C hides differences unless each is recorded with reason and approval. Any rounding must follow the domain's existing exact-precision rules; decimals never pass through binary floating point; text keys, leading zeros and original references round-trip as text.
**Dependencies.** Currencies and exchange rates (existing), multi-currency licensing (Trial excludes it), domain precision rules.
**RECOMMENDED (proposal): A**, tolerance 0 at posting precision; any material or non-zero residual blocks acceptance until the owner or a delegated role approves a recorded reason. The owner defines "immaterial" as a number if one is wanted.

## 6. Tax

**Issue.** How are tax balances, tax codes and tax bases treated in opening data?
**Practical example.** An open sales invoice of 1,160.000 includes 160.000 tax. Opening balance carries gross 1,160.000 to receivables; should HASM's tax reports show the 160.000 as output tax of the new period or not (it belongs to the old system's return)?
**Options.**
- A. Opening balances carry no tax effect: tax already declared stays with the old system; open items keep an informational tax breakdown; tax accounts open only with an explicit approved balance.
- B. Tax effects recomputed by HASM for loaded documents.
- C. Defer tax-bearing open documents.
**Implications.** Accounting and legal: jurisdiction-specific; wrong treatment can double-declare or omit tax. B recomputes under HASM rules that may differ from the original legal basis. Reconciliation must compare tax bases and totals by approved jurisdiction. Independent bilingual accounting AND jurisdiction-specific tax review are required and are distinct from software tests (no sign-off may be claimed unless it exists).
**Dependencies.** Tax module (existing), jurisdiction policy per company, accounting and tax reviewers.
**RECOMMENDED (proposal): A**, with the tax policy for opening items stated per jurisdiction by the qualified reviewer before any financial adapter is authorized.

## 7. Original references and destination numbering

**Issue.** Do imported documents keep their original numbers, get HASM numbers, or both?
**Practical example.** Source invoice "INV-2025-0412" is open at cutover. HASM issues numbers from its own gap-free sequences; an imported open item could be shown as "OPEN-0001 (source INV-2025-0412)".
**Options.**
- A. Always keep the source reference as separate searchable evidence; destination numbers come from HASM's numbering only when a real HASM document is created; open items carry the source number as their identity.
- B. Allow the imported number to occupy the HASM sequence.
- C. Renumber everything and discard source references.
**Implications.** Accounting/legal: duplicate or out-of-sequence statutory numbers are an audit finding; B can collide with HASM's allocation and break gap-free rules; C loses traceability. Security: references are untrusted text (render as text, bounded length). Idempotency: the stable source event identity (not the file hash) must catch the same transaction arriving in a different export.
**Dependencies.** Numbering service, document families, source-identity design.
**RECOMMENDED (proposal): A**, with a uniqueness rule on (source system label, source reference, document type) per company and no write into HASM sequences.

## 8. Trial and licensing

**Issue.** Do migrated items consume the Trial limit, and may a Trial company run a migration?
**Practical example.** Trial allows 100 posted business transactions (D-215: automatic entries are not counted). A migration with 2,000 open invoices would exceed it if each counted.
**Options.**
- A. Migration is a paid-licence capability; Trial companies may run only the read-only analysis.
- B. Opening-only loads do not count against the Trial limit (an owner interpretation that the opening journal is treated like an automatic entry); effective history counts or is blocked. Note: topic 4 and ROADMAP 3.27 make the opening journal a user-prepared draft through normal approval, so this treatment is NOT implied by D-215; it would be an explicit owner choice.
- C. Trial may migrate with a one-time allowance.
**Implications.** Commercial/licensing: an owner-reserved area; the SRS fixes the Trial limits (company, users, branch, warehouse, 100 posted business transactions, basic modules, no multi-currency) and upgrade preserves data. Technically, the server must enforce the policy (never frontend-only). A migration that bypasses the Trial limit would be a licensing weakness.
**Dependencies.** Licensing phase (Phase 4.x), D-215, entitlement checks in the import services.
**RECOMMENDED (proposal), limited to: A**: the read-only analysis is available in Trial; any applying stage requires a paid licence that includes the capability. Whether migrated opening items count under D-215 is OPEN (ambiguity A-5) and OWNER-RESERVED; no recommendation is made on it. This is a commercial-scope decision and is the owner's.

## 9. Migration authorization and segregation of duties

**Issue.** Who may start, approve, apply and accept a migration, and how separate must they be?
**Practical example.** An accountant prepares and uploads files; an administrator applies; the financial controller signs the reconciliation. May one person do all three?
**Options.**
- A. Four distinct duties (prepare/stage, approve plan, apply, accept reconciliation) with prepare and approve necessarily different users (existing rule) and acceptance by a third person where users allow.
- B. Existing import rule only (submitter cannot approve), apply by anyone with the permission.
- C. Owner-only migration.
**Implications.** Security/accounting: a single person controlling the whole chain can hide an error or fraud in an opening balance; small companies may not have three users, so a tested fallback (explicit owner sign-off recorded in audit) must exist instead of a silent bypass. New permissions (separate from `company.imports.*`) would be needed and must follow the permission catalog process.
**Dependencies.** Permission catalog, approval policies, audit.
**RECOMMENDED (proposal): A**, with the current independent-approver rule kept unchanged and, for one-user companies only, a named owner role as the recorded fallback for the third-person ACCEPTANCE duty. The fallback never applies to the independent-approver rule: the submitter or creator can never approve, in any company size.

## 10. Evidence retention and access

**Issue.** What source evidence is kept, for how long, and who may read it?
**Practical example.** The uploaded trial balance file and the reconciliation report support the opening entry. Existing batch evidence is encrypted and purged after a retention period; an auditor asks for it five years later.
**Options.**
- A. Keep the existing defaults (encrypted temporary evidence, purge after the configured period) and export an immutable reconciliation statement (manifest, counts, totals, hashes, approvals) that is retained with the books.
- B. Retain encrypted originals for the legal retention period with legal-hold support and controlled access.
- C. Keep nothing but the final statement.
**Implications.** Compliance: legal retention varies by jurisdiction. Security: originals contain personal and commercial data; access must be audited and role-limited; replicas, backups, logs and key custody are in scope; key loss makes evidence unreadable. Existing semantics (retention defaults, purge) stay authoritative unless changed by a decision; there is no existing route to retrieve an original file.
**Dependencies.** Attachment/evidence retention, key management, backup scope.
**RECOMMENDED (proposal): A now; B as a separate decision when the legal retention period per jurisdiction is known**, never keeping originals unencrypted and never in the repository or logs.

## 11. Backup, restore and recovery responsibilities

**Issue.** Who guarantees that a failed or wrong migration can be undone?
**Practical example.** Stage 3 of 5 applied, then a reconciliation error is found. Options are restoring the pre-migration backup (losing anything entered since) or posting authorized correcting documents.
**Options.**
- A. A verified restore point is a precondition of any applying stage (checked, not assumed); recovery is by tested restore OR authorized correcting documents, never by deleting records; the customer's administrator owns taking and verifying the backup, HASM support owns the procedure and tooling.
- B. Backup responsibility left to the customer without a precondition.
- C. Automatic rollback.
**Implications.** Accounting: posted documents are corrected by reversal, not deleted; restore has collateral effects (loses later work, may conflict with legal numbering). Operations: cross-adapter atomic execution is not assumed; each stage is its own unit with a recorded result and an idempotent retry. Needs a rehearsal in an acceptance run, including failed-restore-preflight and interruption before and after commit.
**Dependencies.** Backup and restore (Phase 4.3), the isolated test cluster for rehearsal.
**RECOMMENDED (proposal): A**, with the rehearsal recorded before the first financial adapter is authorized.

## 12. Post-cutover corrections

**Issue.** How is an error found after cutover fixed?
**Practical example.** One week after cutover a customer opening balance is found to be 5,000.000 too high.
**Options.**
- A. Corrections only through normal authorized documents in the open period (an adjusting journal or credit note) with the original opening entry retained and referenced; no editing or deletion of the opening entry.
- B. Allow a controlled re-run of the opening stage within a short window before the first operational posting.
- C. Free editing of opening data.
**Implications.** Accounting: A preserves the audit trail and is how closed or posted data is handled everywhere in HASM; B is convenient but is an overwrite path (explicitly not authorized) and needs idempotent replacement rules; C breaks integrity. Closed periods keep their restrictions.
**Dependencies.** Existing reversal/correction workflows, period controls.
**RECOMMENDED (proposal): A.** B is not recommended and stays unauthorized; C is rejected.

---

## What the owner may reply

For each topic: accept the recommendation, choose another option, or defer. "Accept all recommendations" is sufficient for topics 1 to 12 together, except topics 6 and 8 (qualified tax reviewer; commercial and licensing counting) and the owner-reserved parts of topic 4 (open-item record, migration inventory movement), which need their own explicit answers. Until answered:
- the read-only pilot and design refinement may continue;
- no financial adapter, opening-balance posting, effective-history import, replay, migration inventory movement, automatic posting, overwrite or cutover is built or enabled (fail-closed);
- File > Migrate stays disabled and unlisted;
- Workstream A (shell and commands) and Workstream B (existing five-adapter import experience) continue independently.

Answers are recorded once in the owner-decision register (`docs/INTEGRATION-STATUS.md`) and `docs/DECISIONS.md`. Independent technical, accounting and tax review and verified recovery readiness remain required before any financial execution, regardless of these answers.
