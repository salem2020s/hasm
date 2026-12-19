# Company 0083 (provisional): cheque identity key, design options for ONE owner answer (Q-CASH-004 = Q-CHQ-1)

Status: OPTIONS MEMO, 2026-12-15. NO SQL candidate exists for any variant and none will be written until the owner chooses (identity semantics is an OWNER / DP-22 decision). Pseudo-SQL below is explanatory prose in code form, NOT a candidate, never to be copied. Nothing is authorized, applied, compiled or run (no dotnet, no PostgreSQL). Base: `origin/feature/batch-1-2-cloud` 55b58034a.
Legend: [V] verified by reading the named file in this session; [A] assumption or unverified.

## 1. Verified facts [V]
- 0071 (`src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0071_company_cheque_register.sql`): table `t_8fa91771`; identity = `CREATE UNIQUE INDEX k_ba26b65f ON t_8fa91771 (direction, bank_name, cheque_number)` (columns c_32d7db02, c_a35528ca varchar(200), c_6a2ad908 varchar(64)). It is a plain unique INDEX, not a named CONSTRAINT. Bank and number are only trimmed (CHECK: non-empty, no control chars, `= btrim`); no case, space or spelling normalization. Second unique index (creator, idempotency key) `k_a3259583`.
- There is NO drawer-account, own-account or bank-master column. Existing optional columns: branch (FK, NOT NULL), party (FK, NULL), currency, amount, dates.
- The register guard `f_35a92cd5` (BEFORE INSERT/UPDATE/DELETE) lists every column that is immutable after registration; a new column is NOT frozen unless that function is replaced.
- 0071 header calls the identity "a PROPOSAL, owner question Q-CHQ-1". PHASE-3.19 Q-CHQ-1 and REVIEW-R2 M-4 (reconciliation R2, C3): keeping the key is the EXISTING state; what it cannot do is register a second legitimate cheque (same direction, bank name, number, different account); spelling variants evade it; forward scope = drawer/own account, a bank master, or a normalized bank key; each needs a forward-fix migration with exact-hash authorization. Register status: Q-CASH-004 ACCEPTED-CONDITIONAL.
- `MigrationGuard` (`SystemDatabase/MigrationGuard.cs`): every `DROP` is refused except the exact statement `ALTER TABLE t ALTER COLUMN c DROP NOT NULL` with an allowlist entry; there is NO allow path to drop an index or constraint (the D-661 request covers only system 0053/0054 and is not authorized). `ALTER TABLE ... ADD COLUMN` has precedent (company 0009, 0010, 0019) and is not in the guard's neutralizer list [A: not run through the guard here]. `CREATE OR REPLACE FUNCTION` of an existing function needs an `ApprovedFunctionReplacements` entry bound to file name and checksum (as 0084 DESIGN s.2/s.6).
- `ChequeRegisterService.RegisterAsync` (`Cheques/ChequeRegisterService.cs`): trims bank and number; payload hash = SHA-256 over length-prefixed `(direction, branch, bank, number, party, currency, amount, issue, due)`; a unique violation on `UqIdentity` (k_ba26b65f) maps to `duplicate_cheque` (409); on `UqIdempotency` to replay or `idempotency_key_reused`. Any new identity field must join the hash (otherwise a same-key retry with a different account would replay silently).
- 0084 (`cheque-b-design/DESIGN.md` s.5): 0084 encodes no identity variant, but replaces the same guard `f_35a92cd5` (copy of the 0071 body + one final check). If 0083 also replaces it (to freeze a new column), 0084 numbered later would silently undo it. Mitigation as stated there: regenerate 0084 on top of the 0083 body and authorize 0083 and 0084 together (owner question O8).

## 2. The structural constraint that decides everything [V by reading, reasoned]
A unique index can only ever be made STRICTER by adding another unique index; it can only be RELAXED by removing the old one. The old index `k_ba26b65f` refuses any second row with the same (direction, bank, number) regardless of any new column. Therefore:
- Variants that ADD A DISCRIMINATOR (drawer account, own account) to solve "second legitimate cheque" only work if `k_ba26b65f` is removed. No allow path exists. Such a variant needs a NEW PROTECTED guard change (an allow path for dropping one named index of one named migration, bound to checksum, owner approval, independent security review, `tools/**` / guard tests), the same class as the unauthorized D-661 request.
- A NORMALIZED key (case/space folded) is a STRICTER identity: it can be added as a second unique index with no DROP and no new allow path. It does not solve the false-refusal problem; it closes the spelling-variant gap.
- No non-dropping design can both keep the old key and accept a second same-(bank, number) cheque, except encoding the discriminator inside the existing free-text bank field (see A0).

## 3. Variants

### V-B. No migration (keep UNIQUE (direction, bank, number))
- Columns/normalization: none. Optionally a SERVICE-level normalized pre-check (fold case/inner spaces before the lookup; a read, not a constraint; races remain possible because the DB does not enforce it) [design choice, not required].
- Existing rows: untouched. Duplicates: none possible under the current index; spelling-variant "duplicates" can already exist and stay.
- Old key: unchanged; nothing protected touched. C#: none (optional pre-check + a better `duplicate_cheque` message naming the limitation). Tests: none new (optional unit tests of the pre-check).
- 0084: fully independent (DESIGN s.5); 0083 is released and the later provisional numbers close up. Reversibility: trivially reversible (no migration); a later forward fix stays possible.
- Cost: a legitimate second cheque with the same bank name and number (another account) stays unregisterable; the operator workaround is a distinguishing bank text such as "Bank X (acct 2)" (an operational convention, not enforced).

### A0 (non-dropping workaround, listed for completeness, NOT recommended). Discriminator inside the bank text
No migration: the service composes the stored bank value as `<bank> | <account>` (still <= 200 chars and passes the trim CHECK). Pollutes a field other code reads as a bank name (CashAccount/alerts/reports read bank names [V: `ChequeReadService`, `ChequeDueAlertSource`, files exist; contents not read]), makes identity depend on string format, no DB check of the account. Mentioned only because it is the one design that needs no DROP.

### V-A1. Drawer account number as identity (incoming) and own bank account as identity (outgoing)
- Columns (prose + pseudo only, NOT a candidate): `ADD COLUMN account_ref varchar(64) NULL` meaning drawer account number for direction 1 (free text from the cheque MICR/face) and, for direction 2, either a free-text own account number or an FK to the cash/bank account table (`CashAccount`, t_1f78861e) [owner choice a/b: FK gives integrity but couples to the bank-account setup; free text matches incoming symmetry]. A CHECK of the same trim/control-character shape as bank/number.
- New identity (pseudo): `UNIQUE (direction, bank_norm, account_ref, number)`; nullability: NULL for old rows [A]. PostgreSQL treats NULLs as distinct in a unique index, so old rows and new rows without an account would NOT collide: the rule "account required for new registrations" must be a service rule and/or CHECK that cannot cover old rows without a backfill [see existing rows].
- Existing rows: (i) leave `account_ref` NULL forever (legacy rows keep only the old identity; needs the guard allowance to not demand it); (ii) owner-supplied backfill (data task, no invented values); (iii) a sentinel value for legacy rows (invents data: not recommended). Which is an owner/DP-22 choice; backfill is NOT invented here.
- Old key: must be removed for the variant to have any effect (section 2). Protected change needed: an allow path in `MigrationGuard` for `DROP INDEX` of exactly `k_ba26b65f` in this migration (checksum-bound allowlist, owner exact-hash, independent security review, guard tests, `tools/verify`/CI pins) [new protected safeguard change]. No guard-free alternative exists. After the drop, legacy rows have no uniqueness unless a partial index keeps the old key for `account_ref IS NULL` rows: `CREATE UNIQUE INDEX ... (direction, bank, number) WHERE account_ref IS NULL` (non-dropping part of the design; keeps legacy rows safe) [design suggestion].
- Companion C#: `RegisterInput` + validation + hash (new field joins the length-prefixed hash; a request without the field must hash differently from one with it), insert column list, `duplicate_cheque` mapping to the new index name, view/DTO, list/read services, API, UI field (both locales, tests; the UI is in Codex/Claude UI tracks), CompanySchema dictionary + generator + pins.
- Guard: freezing the new column means replacing `f_35a92cd5` (second replacement; coordinate with 0084, section 4).
- Tests: new PostgreSQL facts (two cheques same bank+number, different account accepted; same account refused; legacy NULL rows; frozen column; hash change), schema/unit tests, mutation list; registry bump (DP-02, raise-only). Not enumerated further here.
- Duplicates already in data: cannot exist under the old key; the new index creation cannot fail from existing data (old rows have NULL account). Reversibility: the migration is permanent; the dropped index cannot be recreated by a later migration without a second allow path [consequence], a column cannot be removed (DROP COLUMN refused). Wrong identity semantics would need yet another forward fix.

### V-A2. Normalized bank key as identity (stricter, no discriminator)
- Columns (pseudo): `ADD COLUMN bank_key varchar(200) NOT NULL`? Not possible without a default for existing rows; therefore either (a) a stored GENERATED column `bank_key = lower(regexp_replace(btrim(bank), '\s+', ' ', 'g'))` [A: generated columns need PG 12+; the cluster version and guard acceptance are not verified; `regexp_replace` and the immutability of the expression are assumed IMMUTABLE-safe, unverified], or (b) an ordinary column set by the service and by a BEFORE INSERT trigger. Optionally fold accents/Arabic letter variants: that is a normalization RULE (what counts as the same bank spelling, Arabic/Latin) and is an owner/DP-22 decision, not engineering; the minimum is case and whitespace folding.
- Identity (pseudo): `CREATE UNIQUE INDEX ... ON t_8fa91771 (direction, bank_key, number)` added IN ADDITION to `k_ba26b65f`, which stays (no DROP, no new allow path).
- Existing rows: index creation FAILS the whole migration if two existing rows collide after normalization (spelling-variant duplicates already in data). A read-only pre-check query against each company database would be needed before authorization, and a collision has no automatic resolution (rows cannot be deleted; resolution choices: owner decides which variants stay, e.g. a non-unique index plus a service warning for legacy rows). This risk cannot be quantified from the repository [A: no production data inspected]. Number normalization (leading zeros) is a further, separate owner rule; not included.
- Companion C#: service computes the same normalization for a pre-check and error code; map the new index violation to `duplicate_cheque`; hash unchanged if the key is derived from bank (no new input field) [V: hash contains bank text already]. Guard: a generated column needs no freeze if it cannot be updated; option (b) needs the guard replacement.
- Tests: normalization facts, collision at migration time, unit/mutation. 0084: only interplay if option (b) replaces the guard.
- Solves spelling variants only; does NOT register a second legitimate cheque (that remains refused, now also for case variants). Reversibility: the extra index is permanent; stricter-only, so no accounting data can be corrupted by it, only registration refused.

### V-A3. Own bank account for outgoing only (drawer account for incoming only), or both, as one combined A1+A2
Combination of A1 (account) and A2 (normalization). Same protected change as A1 (drop of `k_ba26b65f`) and the data risks of A2; mentioned to show the options are composable; not separately costed.

## 4. Interplay with 0084 and order
- V-B, A2(a): 0084 independent; any order; no joint authorization.
- A1, A2(b): 0083 replaces `f_35a92cd5` (add the new column to the immutable list). 0084 (numbered after 0083, replaced guard = copy of the 0071 body + final check) must be REGENERATED on top of the 0083 guard body: generator order 0083 first, then 0084 built from the 0083 body; both file hashes and the `ApprovedFunctionReplacements` entries for `f_35a92cd5` (two entries, two checksums, one per file) authorized TOGETHER in one package (0084 O8). A renumbering of either voids both hashes. The 0084 PostgreSQL fact that enumerates register columns from the catalog already detects a missing freeze [V: DESIGN s.5 b].
- 0084 candidate artifacts currently carry hashes (STATUS-INDEX); regeneration would change them (its candidate is not authorized yet, so no authorization is voided).

## 5. Comparison
| | V-B no migration | A0 text workaround | A1 account | A2 normalized key | A1+A2 |
|---|---|---|---|---|---|
| Registers 2nd legitimate cheque (other account) | no | yes (by convention) | yes | no | yes |
| Closes spelling variants | no (service pre-check optional, racy) | no | no (unless A2) | yes | yes |
| New protected guard change | none | none | YES: DROP INDEX allow path | none | YES |
| Replaces `f_35a92cd5` | no | no | yes | only (b) | yes |
| 0084 coupling | none | none | regenerate + joint authorization | none/(b) joint | joint |
| Risk from existing data | none | none | none (NULLs), legacy rows keep weaker identity | migration fails on collisions | as A2 |
| Reversible | n/a | n/a | no (drop permanent, column permanent) | no (index permanent) | no |
| Needs owner/DP-22 semantics | no | no | yes (what account, FK or text, required?) | yes (normalization rules) | yes |
| Effort/review | none | small | large (protected + Opus security + UI + tests) | medium | largest |

## 6. RECOMMENDATION (lead, D-048 weighing; the identity choice itself is the owner's)
Answer B now: no migration, keep `UNIQUE (direction, bank, number)`, release provisional number 0083 (0084..0087 close up one number; renumbering is bookkeeping before any authorization), and record the limitation (a second legitimate same-bank/same-number cheque from another account cannot be registered; workaround = operational bank-text convention). Reasons: (1) the only variants that fix the real functional gap need a NEW protected safeguard (DROP INDEX allow path) the owner has not authorized and that is permanent; (2) the register's own proposed answer was B if no schema change allows A, and 0071 has no account column; (3) no cheque-practice evidence exists in the repository for what identifies a cheque (DP-22 specialist input pending), so choosing A now risks a permanent wrong identity; (4) B costs nothing, blocks nothing (T-CASH-008/005 registration routes proceed) and keeps A open as a later forward fix; (5) it removes the 0084 guard-undo hazard. If the owner nevertheless wants spelling variants closed cheaply, A2 is the only non-protected migration, but it needs a per-company collision pre-check first and an owner-approved normalization rule.

## 7. The single owner question
"Cheque identity (Q-CASH-004). Choose ONE:
- **B**: keep the identity as is (direction + bank name + cheque number); no migration; number 0083 is released. (recommended)
- **A1**: add a drawer-account (incoming) / own-account (outgoing) identity. Needs a new protected allow path to drop the old unique index, a DP-22 definition of the account field (free text or link to the bank-account setup, required or optional), a decision for existing cheques (leave without account, or you supply the values), and joint authorization with 0084.
- **A2**: add a stricter normalized-bank-name identity (case and spacing folded); old key stays; no protected change; needs your normalization rule and a check of existing company data for collisions first.
- **A1+A2**: both.
(If A1 or A1+A2: also state field type, requiredness and the legacy-row rule; I will then draft the candidate and the guard-change request. Choosing none by silence means B.)"

## 8. Not verified
No SQL parsed, no guard run, no dotnet, no PostgreSQL; production data not inspected; contents of ChequeReadService/ChequeDueAlertSource/CashAccount not read; PostgreSQL version and generated-column acceptance by the guard unverified; whether a partial unique index and `DROP INDEX` allow path can be expressed within the existing guard design is a design assumption for the protected-change request.
