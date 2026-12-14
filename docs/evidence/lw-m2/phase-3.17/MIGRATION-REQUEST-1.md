# MIGRATION REQUEST 1 (3.17 R4): credit-limit warning record

Purpose: persist the warn-only credit-limit decisions (Q-R6 default) so the operator can read them. Without it the shipped sink is the null sink and the enforcement leaves no trace (accepted for the inert state).
Table (company), logical name `receivable_credit_limit_warnings`, append-only: `id uuid pk`, `document_id uuid not null` (FK commercial_documents), `customer_id uuid not null`, `branch_id uuid not null`, `status smallint not null check in (1,3)` (1 Exceeded, 3 Indeterminate), `reason text null` (stable code, check length <= 64), `limit_amount numeric(24,6) null`, `exposure_before`, `document_amount_base`, `exposure_after`, `excess` (all numeric(24,6) null), `policy smallint not null check = 0` (WarnOnly only: a row with Refuse is impossible), `recorded_by uuid not null`, `recorded_at_utc timestamptz not null`. Unique (document_id) per approval attempt revision or (document_id, recorded_at_utc): lead decides.
Grants: INSERT and SELECT only; trigger refusing UPDATE and DELETE (append-only pattern of the allocation table). Written inside the approval transaction through the sink (`ICreditLimitWarningSink`, receives the work object in the implementation to be added with the migration).
Invariants: no balance is stored; amounts are copies for audit; a rolled-back approval leaves no row.
Rollback: drop the table (no dependants).
Tests (to write with the migration): insert in approval transaction, rollback removes row, update/delete refused, policy check, branch scoping of the read.
Note: the sink interface currently receives no work object; the migration slice must extend `ICreditLimitWarningSink` (new file, not an existing contract).
