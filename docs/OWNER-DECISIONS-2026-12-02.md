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
* Gates preserved: each migration of S4d3-5 (every migration listed in row S4d3-5 and OQ-6 of the design: the per-issued-line record, the accounting event record, the 0049 guard change, the counter column, the K-class rule) still needs its own approval; independent review of every slice; activation gates.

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
* Confirm the actual meaning of each screen before applying a term; distinguish the general ledger from individual account statements; remove unused translation keys only after verifying they are obsolete. Further ordinary linguistic decisions are autonomous provided they do not change financial meaning or approved business rules. The glossary (`docs/QA/GLOSSARY.md`, `apps/web/src/qa/glossary.ts`) is updated from this list; ONLY the open terms covered by the list are closed. Still open (not covered by the owner's list): `retention-and-attachments` and the tax code / tax group terms of `tax-terms`; removing the unused `nav.settings` key needs its own verification first.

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
5. S4d3 slices not needing a migration (S4d3-1..4); S4d3-5 migrations each need their own approval. S4d0 implementation slices per the matrix.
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
* Missing OWNER decisions: none for Q1, Q9, Q10 or the gross question. Still owner-only: the explicit migration approvals (S4d-6 recognized-amount record and cancel guard; S4d3-5), each requested when its slice is ready. Foreign currency in the first activation is not asked (scope limit, Q2: refused, `accounting_currency_not_supported`).
* Pending TECHNICAL implementation (no owner input needed): S4d-5 and S4d-6 slices; the recovery-path technical design and its slices; the flexible gross rounding is only a recorded future enhancement, not scheduled.
* Activation prerequisites (unchanged, S4d-8): independent full-diff review of each slice, the recovery path, the physical-track composition rule (the composition check refuses an accounting effect for a type with no physical effect), the S4d-3 items carried to S4d-4, closing the issue-counter re-read race, an independently approved mapping version, exact-head CI. Delivery-based revenue and the production effect stay disabled and fail closed until then.
