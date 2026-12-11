# B6/B8 notes: 3.20, 3.21, 3.22, 3.26 (implementation notes, no migration, 2026-12-10)

## Built (pure, unwired, inert; no preset codes, no tolerance defaults)
- 3.20(b) `BankReconciliation/StatementMatcher.cs`: suggestions 1:1, 1:many (<=6 lines), partial (difference stays visible, never written off); a ledger line is used once and only up to its remaining amount; currency and sign must agree; date window explicit.
- 3.21(b) `Recurring/RecurrenceSchedule.cs`: cycle dates computed from the start (no month-end drift), bounded catch-up with explicit truncation flag, idempotency key (template, cycle). Caller supplies the company-local date.
- 3.22(b) `InterBranch/ClearingBalanceReport.cs`: per clearing account and currency net by branch, `NetsToZero`; account ids supplied by caller.
- Tests: `tests/unit/.../B6PureDomainTests.cs` (8, passed). PostgreSQL: NOT RUN (none needed). Registry delta: none.

## Migration-bearing slices (NOT written; SQL sketches for the queue)
- 3.20(a) `bank_statement_import(id, company_id, bank_account_id, file_sha256, imported_at, imported_by, UNIQUE(bank_account_id,file_sha256))`, `bank_statement_line(id, import_id, line_no, value_date, amount numeric(19,4), currency, reference, external_id, dedup_key text NOT NULL, UNIQUE(bank_account_id, dedup_key))` (SUPERSEDED 2026-12-11 by the owner policy: the dedup_key, which silently skipped lines whose visible values matched, is REMOVED; every line is stored, PostgreSQL classifies it by bank transaction id, then statement sequence, then running balance, and ambiguous lines are held for manual review with a durable decision; one open session per bank account; flags for reversals after close. See Package B of PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md). Decision: parsers per bank format are an open question (which formats?) - OQ for owner.
- 3.20(c) `bank_match(id, statement_line_id, journal_line_id, matched_amount numeric(19,4) CHECK >0, ...)` with a trigger/constraint that SUM(matched_amount) per journal line <= its amount (invariant). Tolerances: ARQ.
- 3.21(b) `recurring_template(id, kind, rule jsonb, status, ...)`, `recurring_run(id, template_id, cycle_index int, status, failure_reason, document_id, UNIQUE(template_id, cycle_index))`. Draft-only; auto approval/posting stays an OQ (AR-34).
- 3.26(a) `print_template_version(id, template_id, version, body, sealed_at)`; documents reference the version sealed at approval/print; versions immutable (trigger).

## Not done
- 3.22(a) owner package (clearing mapping per company, approver; AR-35): open question, unanswered. 3.26(b) rendering engine: not started (needs layout decisions and, for UI parts, the Codex track); designer UI (3.26e) and all screens: UI track (Codex), not touched.
