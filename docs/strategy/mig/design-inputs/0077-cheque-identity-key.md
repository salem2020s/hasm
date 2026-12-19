# Design input: company 0077, cheque forward fix A, identity key

Status: DESIGN INPUT (2026-12-15, Cloud, D-664). Documentation only: NOT a decision, NOT an authorization, no SQL, no hash issued, nothing applied or activated. Numbering per D-659/D-660 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Sources are cited by id; where they are silent this document says so. PostgreSQL: NOT RUN. Answered questions are not reopened; "Undecided" lists only what the approved sources leave open, each once, with a proposed configurable default (a proposal, never an approval).

## 1. Approved (sources)
- Q-CASH-004 (Q-CHQ-1), `docs/strategy/batch0/supplement/EXECUTION-ANSWER-REGISTER.md`: ACCEPTED-CONDITIONAL, responsible Lead + PO (AUTH). Answer: option A (identity by drawer account for incoming, own bank account for outgoing) for NEW rows if 0071 allows without a schema change, otherwise B (keep the key, uniqueness check in the service).
- Binding conditions: a different identity (drawer/own account, a bank master or a normalized bank key) needs a forward-fix migration with exact-hash authorization; until then the current UNIQUE key (direction, bank name, cheque number) stays, spelling variants evade it, and there must be no silent duplicates.
- Facts (stub, 0071 read by the stub author): no drawer-account column exists; bank name is free text, trimmed; creator + idempotency key are unique. Therefore the "without schema change" branch of A is false, so a migration (or B, service-level only) is the only route; this is a consequence of the cited facts, not a new rule.

## 2. Semantics the approvals imply
- Registration must refuse a second cheque with the same identity within the direction; the refusal is by database uniqueness, not only by the service (condition "no silent duplicates").
- Identity per direction: incoming = (direction, drawer account, cheque number); outgoing = (direction, own bank account, cheque number). The old key may only be replaced by a forward fix; existing rows must be handled explicitly (new column nullable for them, or backfilled): behaviour for legacy rows is undecided (section 3).
- New identity fields enter the registration payload hash (length-prefixed over registration fields in `ChequeRegisterService`), so the hash changes for new registrations; idempotent replay of an OLD request must keep matching its stored hash.
- State and audit rules of 0071 stay unchanged; this migration touches identity only.
- Privileges: no new permission code; runtime keeps its existing privileges on the register table (a new column needs no new grant unless INSERT/UPDATE column grants are per column: to be checked at drafting).
- Tests required (companion, non-SQL): duplicate registration refused in each direction; spelling variants of bank name no longer evade the key (if normalization is chosen); legacy rows unaffected; payload-hash golden test updated and replay of an old request still idempotent; MigrationGuard acceptance of the chosen replacement form.

## 3. Genuinely undecided (listed once)
| # | Item | Proposed configurable default | Decides |
|---|---|---|---|
| U1 | Which identity columns (drawer account text, own bank account reference, bank master, normalized bank key) | A: add nullable account column(s); outgoing uses the existing own-bank-account reference if the register already holds one (to be verified at drafting) | Lead + PO (Q-CASH-004 responsible) |
| U2 | Normalization (case, whitespace, digits-only) | trim + case-fold + remove inner whitespace, applied on write and stored | Lead, specialist input DP-22 |
| U3 | Legacy rows (NULL account): are they exempt from the new key? | new unique index partial on rows with non-NULL account; old key kept for legacy | Lead + PO |
| U4 | Replacement of the old unique key: DROP is refused by MigrationGuard, no allow path exists | keep the old key (additive new unique index only) so no DROP and no guard change is needed | Lead; a drop would need an owner-authorized protected guard change |
| U5 | Whether duplicates may already exist in data | assume possible; the migration must fail closed (abort) rather than delete or merge | Lead |

## 4. Dependencies and ordering
- Gap rule: 0077 must exist before 0078..0087 merge (D-659). Independent of 0083 in content but both touch the register; draft 0077 first, 0083 after 0082. If U4 default is accepted, 0077 needs no protected-file change besides the generator `--check` line and count pins; a guard allow path is requested only if the old key must be dropped.
- Unlocks T-CASH-008 registration routes. No dependency on 0084/0085.
