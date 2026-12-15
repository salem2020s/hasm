# Design input: company 0085, migration evidence retention (encrypted originals, legal hold)

Status: DESIGN INPUT (2026-12-15, Cloud, D-664). Documentation only: NOT a decision, NOT an authorization, no SQL, no hash issued, nothing applied or activated. Numbering per D-659/D-660 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Sources are cited by id; where they are silent this document says so. PostgreSQL: NOT RUN. Answered questions are not reopened; "Undecided" lists only what the approved sources leave open, each once, with a proposed configurable default (a proposal, never an approval).

## 1. Approved (sources)
- Q-MIG-004 (APPROVED): retain encrypted originals; verified backup before applying; professional validation still required (P1-15, V-13).
- `docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md` section 10 and lines 20, 153, 167: retain encrypted originals and immutable reconciliation evidence under reviewed retention/legal hold; NO automatic purge; SHA-256 of exact bytes and a deterministic evidence digest; M8 needs exact-SQL authorization plus a retention review; exports go through `SpreadsheetSafe.Neutralize`.
- Q-MIG-009 (per-slice exact SQL after independent accounting review; none authorized).
- Silent (design line 198 lists them as open): storage model (database bytea vs the existing attachment store with its own retention, company 0024/0031/0072), key custody, retention periods per jurisdiction, legal-hold semantics, who may place/release a hold.

## 2. Semantics the approvals imply
- Evidence and original-file records are immutable: no UPDATE of content or digest, no DELETE, no purge path (a retention period may only make an item eligible for a reviewed, separately authorized disposal; none is built here).
- Originals stored only encrypted; digest computed over exact bytes before encryption and stored with the record; record linked to the stage/evidence ids of 0084.
- Legal hold is a flag-like append-only fact (placed/released as events) that blocks any future disposal; placing and releasing are audited and separate-duty (a privileged action; code not yet defined: a catalog matter).
- Tests: immutability triggers (update/delete refused for runtime and owner role as far as the MigrationGuard model allows); digest equals recomputed digest; no disposal path exists; hold blocks eligibility; export neutralization; encryption-at-rest check (no plaintext column).

## 3. Genuinely undecided (listed once)
| # | Item | Proposed configurable default | Decides |
|---|---|---|---|
| U1 | Storage: reuse the attachment store or a dedicated table | reuse the attachment store with a migration-evidence class and immutable retention, avoiding a new bytea store | Lead (D-048), independent security review |
| U2 | Key custody and rotation | the existing application encryption keys and custody; no new key class | Owner (security/custody reserved) |
| U3 | Retention period | no period encoded: retain indefinitely until an owner-approved per-jurisdiction policy exists (setting default = no expiry) | Owner + legal/professional input |
| U4 | Legal-hold permission and who may release | one privileged permission pair, maker-checker, in no preset | Lead proposes, Owner approves exact hash |

## 4. Dependencies and ordering
- Depends on 0084 (stage/evidence record ids) and, for U1, on the attachment store migrations 0024/0031/0072 (merged). Number 0085 per D-660. Needs independent security and database review, protected generator `--check` line and runtime grants. Unlocks T-MIG-006 (M8); no apply stage before it (D-214 still closed).
