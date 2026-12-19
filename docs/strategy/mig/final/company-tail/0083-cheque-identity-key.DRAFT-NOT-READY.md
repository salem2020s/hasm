# Company 0083: cheque forward fix A, identity key (Q-CASH-004 = Q-CHQ-1)

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Provisional number company 0083 (D-668; was 0077 per D-659; the ready migrations 0077..0082 now take the numbers in front of it) (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
Q-CASH-004 is ACCEPTED-CONDITIONAL with the binding condition that a different identity needs a forward-fix migration with exact-hash authorization, but the DESIGN CHOICE is not made: the register offers 'drawer account number (incoming) / own bank account (outgoing)' (option A), a bank master, or a normalized bank key (R2 C3), and the proposed answer is 'A if 0071 allows without schema change, otherwise B (keep the key, service-level check)'. Facts: 0071 has NO drawer-account column and a free-text trimmed bank name (UNIQUE (direction, bank name, cheque number); creator+idempotency key unique), so A needs a schema change. Which column(s), nullability for existing rows, normalization rule (case/space), whether the old unique index is dropped (DROP INDEX/CONSTRAINT: refused by MigrationGuard) and the payload-hash/registration function consequences are undecided. Writing one of them would pick an accounting/business identity rule.

## What exists (inputs, read)
- `0071_company_cheque_register.sql` (merged; table `t_8fa91771`, UNIQUE (direction, bank, number)), `docs/PHASE-3.19.md` Q-CHQ-1, R2 C3, REVIEW-R2 M-4 (uniqueness claims overstated), `ChequeRegisterService` (payload hash is length-prefixed over the registration fields: any new identity field changes it).

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. Owner/specialist decision of the identity (columns, normalization, semantics for existing rows, uniqueness scope per direction) and whether duplicates already in data are possible.
2. A decision how the old unique key is replaced (guard has no allow path for DROP).
3. Companion C# change of registration (hash, validation) and tests; DP-22 specialist input (cheque practice).

## Protected changes this item will need (not applied, not drafted beyond this list)
- `MigrationGuard` allow path for the old unique-key drop (design TBD with 0084), generator `--check` line, count pins.

## Unlocks
T-CASH-008/T-CASH-005 (registration routes). Dense numbering: company 0084..0087 cannot merge before 0083 exists; the ready migrations 0077..0082 are contiguous after the S6 register 0076 and do not wait on this stub.
