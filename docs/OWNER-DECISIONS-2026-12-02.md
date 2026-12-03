# Owner decisions of 2026-12-02 (D-336): one consolidated package

Recorded once, from the owner's message of 2026-12-02 (live instruction in the running development session). This document states what was decided and its consequences; it changes no approved requirement beyond what the owner states. Migration, independent-review, exact-head CI and activation gates of `CLAUDE.md` are unchanged. The agents do not ask again for decisions covered here.

## 1. S4d3, COGS clearing (`docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md`): OQ-1..OQ-7 approved as recommended
* Support both accounting shapes (shape 1 same-event first; shape 2 after the clearing account exists).
* A separate commercial issue clearing account (KC); the treatment of unrelated stock issues (manual, internal, the company counter K) does not change.
* Preserve original cost provenance (per-issued-line record), cumulative proportional allocation, deterministic rounding and final residual handling (the design's rule: whichever event finalizes a delivery line takes the residual).
* Never duplicate inventory movements, inventory credits or COGS.
* Legacy timing exposures (`issue_on_company_k`) are reported explicitly by the derived report; never hidden, rewritten or retrospectively modified.
* Manually recreating a cancelled reclass journal needs a separate permission and audit evidence (OQ-7).
* Reversed journals need separately reviewed correction operations (no automatic correction).
* [Later, D-354: the migration approval below is now a scoped advance authorization for the listed migrations, each recorded individually in the Migration authorization ledger of Addendum 2 B1.] Gates preserved: each migration of S4d3-5 (every migration listed in row S4d3-5 and OQ-6 of the design: the per-issued-line record, the accounting event record, the 0049 guard change, the counter column, the K-class rule) still needs its own approval; independent review of every slice; activation gates.

## 2. S4d0, tax recognition (`docs/PHASE-3.13-S4D0-TAX-RECOGNITION-MATRIX.md`)
* OQ-1, OQ-2, OQ-3, OQ-5, OQ-6 approved as recommended for the initial supported scope.
* OQ-4: NO universal legal confirmation that invoice-based or delivery-based recognition is permissible everywhere. HASM is general purpose: both triggers are designed as technically supported, explicitly configured COMPANY-SPECIFIC capabilities subject to independently approved accounting and tax policies. Before activation an explicit AUDITED company-level confirmation by an appropriately authorized accounting administrator that the selected treatment is applicable is required. A trigger is never globally enabled while unconfirmed.
* Unsupported scenarios stay fail closed. No automatic tax adjustment and no rounding tolerance without a separately reviewed accounting design (CONSEQUENCE derived by the team, not owner text: approving S4d0 OQ-6 as recommended plus the owner's no-tolerance rule means any mismatch between delivery-based and invoice tax is refused, as in S4d0 R3/OQ-6).

## 3. D-323 (previous decisions)
* O3-A, O5-A and O2-yes approved.
* O3-A (return stock value): requires an explicit, audited company policy confirming that the applicable statutory treatment is supported; use the original documented inventory cost and deterministic residual allocation; REFUSE returns with unprovable cost or unsupported statutory treatment.
* O5-A (direct-mode purchase stock value): preserve independent approval and valuation permissions, tax recoverability checks and the approved discount allocation rules.

## 4. Report export permission (Phase 3.8E)
* A separate export permission is created. It is NOT granted to any existing role preset. Authorized company administrators may assign it explicitly to appropriately scoped financial, accounting or warehouse roles through the approved RBAC model.
* Export never bypasses report-view, company, branch, warehouse or data-access restrictions; the same checks apply on the actual export endpoint, not only on the frontend button.

## 5. Number formatting and financial wording (F-009, F-006)
* Centralized, consistent number-formatting policies: monetary display precision follows the applicable configured currency and company policy; quantity precision follows the unit-of-measure configuration; unit costs, exchange rates and percentages keep their own independent precision; consistent thousands separators and locale-aware formatting; monetary values presented consistently across journals, trial balances, invoices and reports. Display formatting never alters stored amounts, accounting calculations or existing rounding contracts.
* F-006 is financial wording and presentation: verify BOTH the Arabic period date order and its meaning (slice 3 already fixed the order of the period dates; the meaning check is still to be done); classify misleading or incorrect financial information by its actual financial impact.

## 6. Arabic terminology (approved)
HASM: حسم. Warehouses: المستودعات. Inventory: المخزون. Items: المواد. Settings: الإعدادات. Company Settings: إعدادات الشركة. Company Details & Settings: بيانات وإعدادات الشركة. Group Account: حساب رئيسي. Postable Account: حساب فرعي قابل للترحيل. Flow Mode Policy: سياسة سير المستندات. General Ledger: دفتر الأستاذ العام. Account Statement: كشف حساب. Trial Balance: ميزان المراجعة. Moving Weighted Average: المتوسط المرجح المتحرك. Landed Cost: التكلفة الإجمالية للوصول. Stock Movement: حركة المخزون. Stock Documents: مستندات حركة المخزون. Input Tax: ضريبة المدخلات. Output Tax: ضريبة المخرجات.
* Confirm the actual meaning of each screen before applying a term; distinguish the general ledger from individual account statements; remove unused translation keys only after verifying they are obsolete. Further ordinary linguistic decisions are autonomous provided they do not change financial meaning or approved business rules. The glossary (`docs/QA/GLOSSARY.md`, `apps/web/src/qa/glossary.ts`) is updated from this list; ONLY the open terms covered by the list are closed. Still open (not covered by the owner's list): `retention-and-attachments` and the tax code / tax group terms of `tax-terms` [both closed later by D-359]; removing the unused `nav.settings` key needs its own verification first.

## 7. Protected-file authorization (narrow)
Authorized: add session-rotation regression tests and Visual/Localization QA checks to `verification.yml` and directly related verification infrastructure; add the permanent Visual and Localization QA policy reference to `CLAUDE.md`; apply the required `ci-change-approved` label where applicable; merge these scoped changes after mandatory independent review and green exact-head CI. Not authorized: unrelated workflow or security-policy changes; no weakening of any test, required check, accounting control or safeguard.

## 8. Repository and external-agent access
* The repository is intentionally public for now; visibility is not changed; the outdated "private" statement in `CLAUDE.md` is corrected. The `main` ruleset and the global session-lock policy are not changed without a separate approved design.
* Codex Cloud remains the only approved external reviewer, audit-only; no application-source write access and no merge authority; where technically enforced audit-only branch access is unavailable, read-only access and delivery of findings outside the repository for Claude to process. Gemini stays deferred.

## 9. Session rotation and cleanup
The owner synchronizes the stored routine prompt manually with the corrected repository version (`docs/SESSION-ROTATION-PROMPT.md`). The current ACTIVE session and its absolute shutdown deadlines are preserved (the times 2026-12-02 20:45 / 21:00 Europe/Vienna are taken from `docs/SESSION-ROTATION.md` and the lock, not from the owner message). The stray local commit `8ebf32d7` (a local-only commit on the old local branch `fix/main-errorcodes-installer`) was verified: its diff creates `docs/review-records/PR-376-review-1.md` with three lines (the final author response of PR 376) that are identical to the end of that file on `main`; it holds no unique work; it was never pushed; no reset or other destructive operation was performed.

## 10. Autonomous execution
Both roadmap workstreams continue; maximum three concurrent Claude agents including the lead; every accounting, database, security, independent-review and CI gate is preserved.

## Dependent work (the TEAM'S PLAN derived from the decisions above, not owner text; dependency-ready after this package; each as a separately reviewed slice)
1. Protected-file slice: session-rotation tests job and QA checks in `verification.yml` (+ `required-checks.json`, only if the guards require it and only to add the NEW job names: the team's reading of 'directly related verification infrastructure'; no other change to that file), CLAUDE.md QA policy reference and visibility correction, label `ci-change-approved`.
2. Terminology slice: apply section 6 to the Arabic catalogs after verifying each screen's meaning; glossary update; obsolete-key cleanup only after verification.
3. Export-permission slice (Phase 3.8E): new permission code, enforced in the export endpoint, not in any preset.
4. Number-formatting slice(s): central formatter policies (display only).
5. S4d3 slices not needing a migration (S4d3-1..4); S4d3-5 migrations each need their own approval [later D-354: scoped advance authorization applies to the listed migrations, each recorded individually in the ledger]. S4d0 implementation slices per the matrix.
6. D-323 O3-A/O5-A: audited company policy confirmation flows (O3-A: original documented inventory cost from the costing ledger, deterministic residual allocation, refuse returns with unprovable cost or unsupported statutory treatment); S4e/S4f unblocked by design, still gated by independent review and migrations.

## Addendum 2026-12-02 (evening): S4d plan Q1, Q9, Q10 and the S4d-4 gross question (D-350, D-351)

Recorded once from the owner's evening message; the quotes are the owner's words. Nothing here reopens the decisions above (O3-A, O5-A, O2, COGS clearing, tax confirmation).

### A1. S4d plan Q1, Q9, Q10: approved (D-350; register row `OWNER-2026-12-02-S4D-PLAN`)
* Q1: "At invoicing of a delivery-based sale, Dr receivable / Cr unbilled receivable for the amount previously recognized for the invoiced quantity. Never recognize revenue twice. Refuse unreconciled differences."
* Q9: "Apply deterministic proportional allocation to partial deliveries, using approved snapshots and assigning the residual to the final delivery. Define finality from verified execution quantities and approved source-document relationships, not a user-controlled flag. Prevent over-allocation."
* Q10: "Use the invoice type's receivable account and delivery type's unbilled receivable account, with the consistency checks against the original recognized event as recommended."

### A2. S4d-4 gross representability: conservative recommendation approved (D-351; register row `OWNER-2026-12-02-S4D-4-GROSS`)
* "Retain exact representability requirements and fail closed for inexact amounts. Implement the safe, permissioned and audited recovery path for pending documents. Do not silently invent a gross rounding or discount adjustment rule. Record the more flexible rounding design as a future enhancement."
* The recovery path is approved in principle only. Its concrete design is a technical design to be written and independently reviewed before implementation. Open design questions (not answered here): who may recover; which permission; which audit events; whether it re-runs the effect; interaction with the period close and the cancel guard.

### A3. Number formatting (Q-2a)
Recorded separately as D-352 (`docs/NUMBER-FORMATTING-POLICY.md`); not repeated here.

### A4. What is still open, by kind
* Missing OWNER decisions: none for Q1, Q9, Q10 or the gross question. Still owner-only: the explicit migration approvals (S4d-6 recognized-amount record and cancel guard; S4d3-5), each requested when its slice is ready [later D-354: replaced by a scoped advance authorization for the listed migrations, each recorded individually in the ledger of Addendum 2 B1]. Foreign currency in the first activation is not asked (scope limit, Q2: refused, `accounting_currency_not_supported`).
* Pending TECHNICAL implementation (no owner input needed): S4d-5 and S4d-6 slices; the recovery-path technical design and its slices; the flexible gross rounding is only a recorded future enhancement, not scheduled.
* Activation prerequisites (unchanged, S4d-8): independent full-diff review of each slice, the recovery path, the physical-track composition rule (the composition check refuses an accounting effect for a type with no physical effect), the S4d-3 items carried to S4d-4, closing the issue-counter re-read race, an independently approved mapping version, exact-head CI. Delivery-based revenue and the production effect stay disabled and fail closed until then.

## Addendum 2 2026-12-02 (evening, second message): migration authorization, export delegation, hosted CI, O-2/O-3, number formatting, glossary (D-354 to D-359)

Recorded once from the owner's second evening message; the quoted text is the owner's words, nothing is added to it. Nothing here reopens the decisions above (D-336) or Addendum 2026-12-02 (evening) (D-350, D-351; that addendum is already on `main`, PR 400).

### B1. Scoped migration approvals for S4d-6 and S4d3-5 (D-354; register row `OWNER-2026-12-02-MIGRATION-AUTH`)
"I explicitly authorize the necessary additive company-database migrations for S4d-6 and S4d3-5, limited to the previously reviewed accounting designs: Recognized-amount and invoice-link records where reliable derivation from existing journals and links is not sufficient. Required cancellation and late-link database guards. Commercial issue clearing account configuration. Per-issued-line cost-holder and accounting-event records. Required mapping and account-class validation changes. Lifting existing COGS refusals only when the reviewed implementation and activation prerequisites are satisfied. This is scoped advance authorization for the listed migrations, not unrestricted migration approval. Record each migration individually against this authorization and retain the one-migration-PR-at-a-time rule. Require independent database-safety reviews, migration tests, concurrency tests, rollback or recovery planning, company isolation and green exact-head CI. Do not delete or silently rewrite historical accounting data. Do not activate incomplete functionality."

Migration authorization ledger (each migration is recorded here individually when it is created; NO migration numbers are allocated by this decision):

| Migration | Slice | Authorization item | PR | Status |
|---|---|---|---|---|
| (not allocated) | S4d-6 | Recognized-amount and invoice-link records, only where reliable derivation from existing journals and links is not sufficient | none | NOT STARTED |
| (not allocated) | S4d-6 | Required cancellation database guard (plan `docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md` slice S4d-6 and risk item 9) | none | NOT STARTED |
| (not allocated) | S4d3-5 | Required late-link database guard (a PostgreSQL link guard in the style of 0045, recommended in the same migration as the accounting-event record: `docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md` section C and row S4d3-5) | none | NOT STARTED |
| company 0050 (`0050_company_commercial_issue_counter.sql`; number by merge order) | S4d3-5c (plan MIGRATION 1) | Commercial issue clearing account configuration: ONE added nullable column KC with its foreign key on the inventory accounting version table, TWO new functions and TWO new DEFERRED constraint triggers (the K-class guard on the version row and the same-rule trigger on the group child table); additive, no DROP/DELETE/trigger switching/dynamic SQL/SECURITY DEFINER, no function replaced, no backfill, nothing reads the column (decision D-364) | PR 417 (draft; Opus database-safety review and drills required before merge) | IN REVIEW: NOT MERGED |
| (not allocated) | S4d3-5 | Per-issued-line cost-holder and accounting-event records | none | NOT STARTED |
| (not allocated; the KC part is realized by company 0050, PR 417, see the row above) | the slice whose reviewed design requires it (S4d-6 or S4d3-5) | Required mapping and account-class validation changes (the K-class rule for KC is part of 0050; the mapping-side C validation remains for slice k) | none other | PARTLY: KC K-class rule in 0050, IN REVIEW |
| (not allocated) | S4d3-5 | Lifting existing COGS refusals (the `0049` guard change, design OQ-6), only when the reviewed implementation and activation prerequisites are satisfied | none | NOT STARTED |

### B2. Report export permission, RBAC gap of D-339: option C in its narrowest security-reviewed form (D-355; register row `OWNER-2026-12-02-EXPORT-RBAC`)
"Approve option C only in its narrowest security-reviewed form. Preserve the general rule that users cannot grant permissions they do not possess. Introduce a strictly controlled, audited delegation mechanism for explicitly allowlisted assignment-only permissions, initially limited to company.stockbalance.export. Requirements: Only appropriately authorized company administrators may delegate this permission. No unrestricted permission-granting bypass. No cross-company, branch or warehouse scope escalation. No self-escalation or indirect escalation through role editing or assignment. No automatic grants to existing role presets. Export access must remain the intersection of view and export authorization. Server-side enforcement, audit records, revocation and adversarial authorization tests are mandatory. Independently review the security design before implementation. If the narrow design cannot satisfy these requirements, retain fail-closed behavior and propose a dedicated controlled role instead."
* Consequence (team reading, not owner text): a written SECURITY DESIGN document and its independent review precede any implementation; until both are done the export stays fail-closed (offline grant only, as recorded in D-339).

### B3. Public repository and CI runner (D-356; register row `OWNER-2026-12-02-PUBLIC-RUNNER`)
"GitHub-hosted runners are the approved CI execution environment while HASM remains public. I will stop and deregister the existing self-hosted runner separately. The Windows vm-test machine remains available for manual application testing, but not for executing untrusted public-repository workflows. Keep the repository public for now. Preserve the existing hosted CI checks. Review the repository-side self-hosted configuration and recommend the smallest safe change necessary to establish a hosted-only posture. Do not silently remove or weaken any mandatory verification check. Do not assume GitHub-side settings have been verified. Report any remaining settings that require my manual action."
* What this record does and does not do: `docs/CI-RUNNER.md` states the approved posture and what was verified by reading the repository; NO workflow, `tools/verify/**`, `required-checks.json` or other protected file is changed here. The repository-side recommendation is a separate review.

### B4. Upstream O-2 / O-3 (D-357)
"D-336 already approves O3-A, O5-A and O2-yes. Reconcile docs/PHASE-3.13.md and all other stale upstream references with the recorded owner decisions. Do not reopen the same questions. Implement the remaining technical prerequisites, including verified cost provenance and audited company-specific statutory policy confirmation. If you mean different O-2 or O-3 decisions from another document, identify their exact source and substantive difference."
* Mapping verified by the team: D-336 section 3 (O3-A, O5-A, O2-yes) are the answer letters of `docs/OWNER-DECISION-PACKAGE-O3-O5.md` (questions O2, O3, O5), whose items are the O-2, O-3, O-5 rows of `docs/PHASE-3.13.md` section 7. Same decisions; no different O-2 or O-3 decision exists in another document. ONE substantive wording difference for O-3 (O3-A): the package (`docs/OWNER-DECISION-PACKAGE-O3-O5.md` section 2, row O3-A) says HASM applies NO jurisdiction-specific statutory treatment of its own and that a company with such a rule keeps refusing by not approving the return (the company's approval of the return is the evidence), whereas the owner's D-336 section 3 wording of O3-A (line 22 of this file) requires "an explicit, audited company policy confirming that the applicable statutory treatment is supported" (close to the alternative the package mentions only in its Consequence column). D-336's wording governs; `docs/PHASE-3.13.md` already follows it, so no requirement changes. `docs/PHASE-3.13.md`, the S4 and S4d3 designs, the D272 design and the package were reconciled in this PR.
* Pending implementation (not owner decisions): verified original-cost provenance from the costing ledger (the costing engine's exposure of the original line amount per base quantity is still an UNVERIFIED code fact); the audited company-specific statutory policy confirmation flow (O3-A). Returns stay refused with `return_cost_unprovable` until both exist.

### B5. Number formatting Q-1, Q-3, Q-4, Q-5, Q-6 (D-358; `docs/NUMBER-FORMATTING-POLICY.md`)
"Q-1: Use consistent locale-aware separators matching the selected numeral system, in both display and input. Preserve canonical internal numeric representations and unambiguous parsing. Q-3: Reports must use the configured company-currency minor units when available, consistently with journals. ISO currency metadata is the fallback. Q-4: Approve the two-decimal default minimum for unit prices and unit costs when no applicable configured precision exists. Preserve all significant stored digits. Q-5: Provide the minimum currency-formatting metadata needed by authorized screens without granting broader currency-management or financial-data permissions. Q-6: Monetary stock values, inventory totals and GL reconciliation amounts should use the applicable currency's monetary display formatting. Unit costs retain their independent precision. These are presentation policies only. Do not change stored amounts, accounting calculations, pricing calculations or tax-rounding contracts."

### B6. Glossary terms (D-359; `docs/QA/GLOSSARY.md`)
Owner words: approve exactly: Attachments: المرفقات; Retention Policy: سياسة الاحتفاظ; Retention Period: مدة الاحتفاظ; Legal Hold: تعليق الإتلاف لأسباب قانونية; Tax Code: رمز الضريبة; Tax Group: مجموعة الضرائب; Contra Account: حساب مقابل. "For Contra Account, add a clear explanation that its normal balance is opposite to that of the related account, with accumulated depreciation as an example. Distinguish contra accounts from adjustment accounts. Apply ordinary linguistic and editorial improvements autonomously without changing financial meaning or accounting behavior."

### B7. Still needing the owner (manual action; listed once)
* Stop and deregister the self-hosted runner (the owner said they will do it separately).
* GitHub-side settings, all NOT VERIFIED by the agents: the checklist in `docs/CI-RUNNER.md` ("Owner manual checklist").
* Team reading of B1 (not owner text): a migration outside the listed scope still needs its own owner approval.
