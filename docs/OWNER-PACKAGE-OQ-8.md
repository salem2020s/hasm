# Owner package OQ-8: a third parent for tracking entries (posting the net of a tracked stocktake)

Status: PRESENTATION ONLY (backlog A-12, 2026-12-09). No decision is taken here, no migration is added or allocated, no code or test is changed. Nothing in this document is executed. Owner decision register entry (when answered): one row in `docs/INTEGRATION-STATUS.md`, like OWNER-2026-12-08-OQ7-OQ3-L1 (D-485). Structure follows D-485 / D-490: request, exact effect, exact text, allowlist entries, tests, risks, forward-only implications, fail-closed default.

Sources read (file and line as of `origin/main` at the time of writing): `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` line 184 (OQ-8) and lines 130-131; `docs/DECISIONS.md` D-485 (line 504), D-487 (505), D-490 (508), D-491 (509); `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0056_company_tracking_ledger.sql` (entry table `t_4c535941` lines 101-128, guard `f_b19bfe10` and its triggers, ending line 167); `.../0061_company_tracking_reassignment.sql` (NOT NULL drops 156-157, parent columns and CHECK `k_b908b6a3` 159-170, replaced guard `f_b19bfe10` 171-229, commit-time function `f_431f72a7` 231-246); `.../0019*.sql` (adjustment tables); `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedFunctionReplacements.cs`, `ApprovedNotNullDrops.cs`; `src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs` (DROP refusal regex line 44); `tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs` (pinned lists lines 559-575 and 650-667, refusal tests 670-700); `tests/integration/Hasm.Database.IntegrationTests/TrackingReassignmentTests.cs` (drill class from line 630, CT15 at 683).

## 1. What is requested of the owner (one question, one consequential sub-question)

**OQ-8.** May the tracking entry table receive a THIRD, mutually exclusive parent: a line of a posted stock adjustment (the posting line of table `t_9d086874`), strictly limited exactly as D-485 limited the reassignment parent, so that the NET of a counted tracked item (item with lots or serials, OQ-2 option (b) naming, D-490/D-491) can be booked with tracking entries?

Today a non-zero net of a tracked item is refused (`tracked_adjustment_posting_not_available` with the gate ON, `tracked_item_not_supported_yet` with the gate OFF); a zero net posts nothing (CT25). Counting, variance and naming are built (migration 0063).

**Sub-question OQ-8b (found while reading the code; it is NOT in the plan text and is the reason this package exists as a separate decision).** The existing exactly-one-parent CHECK of migration 0061 (`k_b908b6a3`) is `num_nonnulls(posting parent, reassignment parent) = 1`. A third-parent entry has neither of those two set, so the CHECK must be REPLACED, not added to. PostgreSQL cannot loosen a CHECK in place: replacing means `ALTER TABLE ... DROP CONSTRAINT k_b908b6a3` followed by `ADD CONSTRAINT`. The migration guard refuses EVERY `DROP` (regex `\bDROP\b`, MigrationGuard.cs line 44; the test `Every_other_drop_and_every_other_form_...` lists `ALTER TABLE t_a DROP CONSTRAINT k_a;` as refused). The only DROP with an allow path is `DROP NOT NULL` (ApprovedNotNullDrops.cs). Therefore OQ-8 needs, besides the function replacement, either (i) a new narrow checksum-bound allowlist for exactly ONE `DROP CONSTRAINT` (recommended; section 4.3), or (ii) no third parent. Within the single entry table I found no way without the drop: an additive second CHECK cannot widen the old one; a trigger cannot override a CHECK; `ALTER CONSTRAINT` cannot change a CHECK expression; `NOT VALID` only skips validation of existing rows; reusing the existing parent columns would break their foreign keys (to stock posting lines resp. reassignment lines). A route WITHOUT any DROP does exist and is presented as **OQ-8-alt** (section 1a). The drop is a second, separate safeguard change and is requested explicitly, not implied by the first.

### 1a. Alternative OQ-8-alt: a separate adjustment tracking-entry table (no DROP CONSTRAINT)

A new table with its own parent FK to `t_9d086874`, its own guard function and commit trigger, and its own indexes, written only for a tracked adjustment net. No DROP, no CHECK replacement, no change to the 0056 entry table, so OQ-8b disappears. Cost: the functions of 0056 that read the single entry table would have to be REPLACED through the existing function-replacement allowlist, each with a security review: `f_ea7bc378` (lot balance), `f_87e0e1a7` and `f_0277ac4e` (the other readers of the entry table), and `f_b19bfe10` (the entry guard) if serial items are in scope (serial position and state are read from the one table); the ledger would be SPLIT in two tables (the plan rejected a second entry table, D-491, because balances, serial state and T1 read the single table). The 0057 reconciliation functions do NOT read entries, so a separate table would need only its own new trigger there, not a replacement. This is likely the larger and riskier safeguard surface (several security-function rewrites versus one constraint drop plus one function replacement), but it avoids the first DROP CONSTRAINT precedent. The list is from the independent review's reading of 0056/0057; the full behavioural analysis is NOT VERIFIED. The owner chooses (section 9); the other alternatives stay rejected as stated in D-491 (a synthetic stock document per adjustment: invents a movement and double accounting; reusing the reassignment parent: different cost and journal semantics, T5).

Recommendation (the plan's, line 184, unchanged): approve both, limited as below. The decision is the owner's; the default if unanswered is section 8.

## 2. Exact effect if approved

1. Two new NULLABLE columns on the entry table (adjustment posting id, adjustment line number) with a composite foreign key to `t_9d086874 (c_7286ee2d, c_f8909b7a)`. Additive; allowed by the guard today (ADD COLUMN is not a DROP).
2. The CHECK `k_b908b6a3` is replaced by a CHECK that keeps every old clause and requires EXACTLY ONE parent of three.
3. The entry guard function `f_b19bfe10` is replaced a second time (`CREATE OR REPLACE`). The posting-parent branch, the reassignment-parent branch and the serial block stay word for word; a third branch is added.
4. A commit-time (deferred constraint) trigger requires that each adjustment line with tracking entries carries entries whose quantities add up EXACTLY to the line quantity, in the direction of the line.
5. Two allowlist entries (section 4): one function replacement, one constraint drop. Pinned lists in `MigrationGuardTests` are extended in the same reviewed change.
6. Service layer (outside the migration, not part of this decision): `StockAdjustmentService` writes the entries of the NET named by the counter inside the posting transaction. Nothing writes the new columns unless the per-company tracking gate is ON and a tracked net is posted: production behaviour of every company is unchanged until then. No new permission, route or audit code is added by the database change.

NOT in scope: reassignment behaviour, costing, journals (the adjustment's own journal and operations stay as today), the gate, the OQ-3 acknowledgement, any weakening of any other guard.

## 3. The parent: what an adjustment entry means (mapping verified from the schema)

Adjustment posting line `t_9d086874` = (posting id `c_7286ee2d`, line no `c_f8909b7a`, amount). Its line number equals the adjustment line number (StockAdjustment.cs line 129 joins `pl.LineNo = l.LineNo`). Chain: posting line -> posting `t_fb4a8e51` (effective date `c_1d635eec`, posted-at `c_f9dda402`, adjustment `c_c4df29e1`) -> adjustment header `t_ef411fe9` (warehouse `c_79686333`) and adjustment line `t_98f8a941` (item `c_b47d52ef`, direction `c_4679f0ab` = 1 surplus / -1 shortage, quantity `c_d4b14b3f` > 0, key `(c_132a508f, c_17befa84)`). Entry direction code: 1 = IN, 2 = OUT (0056/0061 convention).

Facts the entry must take from this chain, never from the writer (the D-485 rule "nothing is trusted from the writer"): item, warehouse, effective date, direction (surplus = IN only, shortage = OUT only), and the per-line quantity total.

## 4. Exact text as it would appear (NOT a migration file, not executed)

Names: existing objects keep their real opaque names (D-029). New objects are written `<ADJ_POSTING_ID>`, `<ADJ_LINE_NO>`, `<NEW_CK>`, `<FK_ADJ>`, `<UQ_...>`, `<FN_...>`, `<TR_...>`: their physical names and the migration number are produced by the generator and allocated by the lead at implementation (`docs/INTEGRATION-STATUS.md` line 541 allocates 0063 and says the next free company migration is 0064; that is the registered next number at the time of writing, not an allocation to this change, and it is NOT allocated here). Generator, `--check` and `CompanySchema` constants follow the 0056-0063 pattern.

### 4.1 Columns and foreign key

```sql
ALTER TABLE t_4c535941 ADD COLUMN <ADJ_POSTING_ID> uuid NULL;
ALTER TABLE t_4c535941 ADD COLUMN <ADJ_LINE_NO> integer NULL;
ALTER TABLE t_4c535941 ADD CONSTRAINT <FK_ADJ> FOREIGN KEY (<ADJ_POSTING_ID>, <ADJ_LINE_NO>) REFERENCES t_9d086874 (c_7286ee2d, c_f8909b7a);
```

### 4.2 CHECK replacement (the old one is `k_b908b6a3`, 0061 lines 163-168)

Old definition, verbatim from 0061:

```sql
ALTER TABLE t_4c535941 ADD CONSTRAINT k_b908b6a3 CHECK (
    ((c_f3e0bb7a IS NOT NULL) = (c_f03579cb IS NOT NULL))
    AND ((c_3bc56fb5 IS NOT NULL) = (c_f85b9c12 IS NOT NULL))
    AND num_nonnulls(c_f3e0bb7a, c_3bc56fb5) = 1
    AND (c_3bc56fb5 IS NULL OR c_e5da5d67 IS NULL));
```

Replacement:

```sql
ALTER TABLE t_4c535941 DROP CONSTRAINT k_b908b6a3;   -- allowed ONLY through the new allowlist of section 4.3
ALTER TABLE t_4c535941 ADD CONSTRAINT <NEW_CK> CHECK (
    ((c_f3e0bb7a IS NOT NULL) = (c_f03579cb IS NOT NULL))
    AND ((c_3bc56fb5 IS NOT NULL) = (c_f85b9c12 IS NOT NULL))
    AND ((<ADJ_POSTING_ID> IS NOT NULL) = (<ADJ_LINE_NO> IS NOT NULL))
    AND num_nonnulls(c_f3e0bb7a, c_3bc56fb5, <ADJ_POSTING_ID>) = 1
    AND (c_3bc56fb5 IS NULL OR c_e5da5d67 IS NULL));
```

Every old clause is kept (a reassignment entry still names no serial; an adjustment entry may name a serial, because a serial item's net is counted per serial). The new CHECK is validated against every existing row when added (a table scan; every existing row has exactly the posting parent or the reassignment parent, so it passes: NOT VERIFIED on a populated database until the drill of section 7 runs). The loader runs each migration script and its journal row in ONE transaction (`MigrationRunner.cs` line 74) and PostgreSQL DDL is transactional, so no committed instant exists without a parent CHECK. The independent reviewer applied the DDL of 4.1/4.2 in one transaction on a scratch 5433 cluster with the real opaque names and the existing rows passed; the drill must still show the catalog before/after on a populated database.

Index: one entry per line, direction and lot (and the serial position uniqueness of 0056 stays):

```sql
CREATE UNIQUE INDEX <UQ_LOT> ON t_4c535941 (<ADJ_POSTING_ID>, <ADJ_LINE_NO>, c_32e6bf7f, c_c6a496d7) WHERE <ADJ_POSTING_ID> IS NOT NULL AND c_c6a496d7 IS NOT NULL;
```

### 4.3 Allowlist entries (safeguard changes; each bound to the migration NAME and the CHECKSUM of the exact reviewed file)

(a) `MigrationSafety/ApprovedFunctionReplacements.cs`: a new entry for `f_b19bfe10` (the function was already replaced once by 0061; the list keys on migration plus function, so a second entry is distinct; the existing completeness test, which finds every `CREATE OR REPLACE` of an earlier function independently, would find it):

```csharp
new("<00NN>_company_tracking_adjustment_parent.sql", "<sha256 of the reviewed file>", "f_b19bfe10",
    "Owner decision OQ-8: the entry guard keeps its posting-parent, reassignment-parent and serial rules word for word and additionally validates the stock adjustment line parent (posting exists, line exists, item, warehouse, date, direction and per-entry bounds taken from the adjustment, no expired source lot by its effective expiry, exactly one parent). Independent security and database-integrity review required."),
```

(b) NEW, mirroring `ApprovedNotNullDrops.cs` (new file `MigrationSafety/ApprovedConstraintDrops.cs`, new record type, new `Analyze` allow path): the ONLY accepted form is the whole top-level statement `ALTER TABLE t_4c535941 DROP CONSTRAINT k_b908b6a3` (no `IF EXISTS`, no `CASCADE`, no combined actions, not inside a DO block, function or string), bound to migration name, checksum, table AND constraint name. Every other DROP form, table, constraint, migration or content stays refused; no general exception. Required text of the entry: "Owner decision OQ-8b: the exactly-one-parent CHECK of 0061 is replaced by the three-parent CHECK in the same migration."

(c) Pinned lists in `MigrationGuardTests` extended in the same reviewed change: the list at lines 559-575 (function replacements) gains the new entry; a new pinned list for constraint drops contains exactly the one drop. The pinned `ApprovedNotNullDrops` list (lines 650-667) is unchanged (no new NOT NULL drop is needed: the posting columns are already nullable).

### 4.4 Guard function body (third branch; the rest is 0061's text)

The function `f_b19bfe10` is replaced again. The declarations, the two header guards, the `IF num_nonnulls(...)` check, the posting branch, the reassignment branch and the serial block are kept character for character; the changes are: the parent count check, the branch structure, and the new branch. Proposed text (names of old objects are real; new ones symbolic):

```sql
CREATE OR REPLACE FUNCTION f_b19bfe10() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    line_item uuid;
    serial_item uuid;
    last_dir smallint;
    last_wh uuid;
    seq_no integer;
    h_status smallint;
    h_wh uuid;
    h_date date;
    h_submitted timestamptz;
    l_item uuid;
    l_from uuid;
    l_to uuid;
    l_qty numeric;
    lot_exp date;
    operative date;
    a_item uuid;            -- new
    a_wh uuid;              -- new
    a_date date;            -- new
    a_posted timestamptz;   -- new
    a_dir smallint;         -- new
    a_qty numeric;          -- new
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking ledger is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'tracking ledger entries are append-only'; END IF;
    IF num_nonnulls(NEW.c_f3e0bb7a, NEW.c_3bc56fb5, NEW.<ADJ_POSTING_ID>) <> 1 THEN RAISE EXCEPTION 'a tracking entry has exactly one parent'; END IF;
    IF NEW.c_f3e0bb7a IS NOT NULL THEN
        SELECT l.c_7a455438 INTO line_item FROM t_7eb4c679 l WHERE l.c_ecf9865c = NEW.c_f3e0bb7a AND l.c_8c33b614 = NEW.c_f03579cb;
        IF line_item IS DISTINCT FROM NEW.c_511f5f2e THEN RAISE EXCEPTION 'a tracking entry names the item of its stock posting line'; END IF;
    ELSIF NEW.c_3bc56fb5 IS NOT NULL THEN
        [the 0061 reassignment branch, unchanged, as in 0061, starting at "IF NEW.c_e5da5d67 IS NOT NULL THEN RAISE EXCEPTION 'a tracking reassignment moves lots only'" and ending with the lot_exp / 'lot_expired' check]
    ELSE
        -- THIRD PARENT: a line of a posted stock adjustment (owner decision OQ-8)
        SELECT l.c_b47d52ef, h.c_79686333, p.c_1d635eec, p.c_f9dda402, l.c_4679f0ab, l.c_d4b14b3f
            INTO a_item, a_wh, a_date, a_posted, a_dir, a_qty
            FROM t_9d086874 pl
            JOIN t_fb4a8e51 p ON p.c_345ead50 = pl.c_7286ee2d
            JOIN t_ef411fe9 h ON h.c_a56d5ec0 = p.c_c4df29e1
            JOIN t_98f8a941 l ON l.c_132a508f = p.c_c4df29e1 AND l.c_17befa84 = pl.c_f8909b7a
            WHERE pl.c_7286ee2d = NEW.<ADJ_POSTING_ID> AND pl.c_f8909b7a = NEW.<ADJ_LINE_NO>
            ;   -- no row lock: adjustment postings are append-only and immutable (their guard refuses UPDATE and DELETE), and the runtime role holds only SELECT and INSERT on them; FOR SHARE would need UPDATE privilege
        IF NOT FOUND THEN RAISE EXCEPTION 'a tracking entry names an existing stock adjustment line'; END IF;
        IF NEW.c_511f5f2e <> a_item OR NEW.c_7d803671 <> a_wh OR NEW.c_9f58e631 <> a_date THEN
            RAISE EXCEPTION 'a tracking entry of a stock adjustment carries the item, warehouse and date of its line';
        END IF;
        IF NEW.c_32e6bf7f <> (CASE WHEN a_dir = 1 THEN 1 ELSE 2 END) THEN
            RAISE EXCEPTION 'a tracking entry of a stock adjustment follows the direction of its line (surplus in, shortage out)';
        END IF;
        IF NEW.c_6a20081e > a_qty THEN RAISE EXCEPTION 'a tracking entry of a stock adjustment cannot exceed the quantity of its line'; END IF;
        IF NEW.c_c982b601 < a_posted THEN RAISE EXCEPTION 'a tracking adjustment entry cannot precede the posting'; END IF;
        IF NOT EXISTS (SELECT 1 FROM t_fb4a8e51 p WHERE p.c_345ead50 = NEW.<ADJ_POSTING_ID> AND p.xmin = pg_current_xact_id()::xid) THEN
            RAISE EXCEPTION 'tracking entries of a stock adjustment are written only in the transaction that posted it';   -- REQUIRED (see below)
        END IF;
        PERFORM f_a26691bc(a_date, false);   -- same posting-availability function as 0061: Soft Closed, Final Closed, no period refused
        IF NEW.c_32e6bf7f = 2 AND NEW.c_c6a496d7 IS NOT NULL THEN
            SELECT COALESCE((SELECT x.c_cd943300 FROM t_76504118 x WHERE x.c_7bb3da95 = NEW.c_c6a496d7 ORDER BY x.c_36fced6b DESC LIMIT 1), lt.c_c7d54883) INTO lot_exp
                FROM t_e385f7b1 lt WHERE lt.c_7e5bb70c = NEW.c_c6a496d7;
            operative := GREATEST(a_date, (NEW.c_c982b601 AT TIME ZONE 'UTC')::date);
            IF lot_exp IS NOT NULL AND operative >= lot_exp THEN RAISE EXCEPTION 'lot_expired'; END IF;
        END IF;
    END IF;
    [the 0056/0061 serial block, unchanged: "IF NEW.c_e5da5d67 IS NOT NULL THEN ... END IF;"]
    RETURN NEW;
END;
$$;
```

The implementation file contains the complete text with no bracketed placeholders; the brackets above only avoid reprinting 40 unchanged lines in this presentation (the review compares old and new function lines, as `TrackingReassignmentSchemaDerivationTests` does for D-487). Points the reviewers must judge (this text is a proposal, NOT VERIFIED by execution):

- Posting timing. The adjustment posting row is inserted before its entries inside one transaction (StockAdjustment.cs line 348 inserts the posting, line 361 its lines); whether the entry insert can legitimately precede the posting line insert in the service is an implementation detail (the FK forces the posting line to exist first). The xmin condition in the guard text above is REQUIRED, not optional: it is true only for a posting inserted by the current transaction (readable with SELECT only, no lock or privilege needed; false for an old posting), so it closes late entries on an old adjustment line and two concurrent late writers; `pg_current_xact_id` is already on the guard's allowed system-function list (precedent: Phase 3.8D 'binds a row to the transaction that wrote it'). The exact expression `p.xmin = pg_current_xact_id()::xid` is NOT VERIFIED at runtime in the real schema (xid wraparound and 32/64-bit comparison are for the reviewers to confirm); the commit-time check below and the append-only posting tables remain as additional protection: a later addition cannot change the reconciled quantity, because the tracked-quantity check of 0057 compares ledger and cost position at commit.
- **Residual risk of the xmin condition (review F9, recorded, not decided).** `xmin` is a 32-bit transaction id and PostgreSQL keeps the raw xmin of frozen rows (the reviewer observed an old posting keeping xmin 962 after `VACUUM FREEZE`). After about 4.3 billion further transactions the current 32-bit id could equal an old posting's xmin; during that one transaction late entries on that one posting would be accepted by the xmin condition. What would still hold: the commit-time sum check refuses any line that already has entries, and the 0057 reconciliation still requires ledger = cost position. Alternative (owner/implementation choice, NOT decided here): store the full 64-bit `pg_current_xact_id()` in a new nullable column of the posting table, filled by a column default so a writer cannot supply it (an additive `ADD COLUMN`; the append-only guard of that table is unchanged), and compare that column in the guard instead of `xmin`. NOT VERIFIED: the default-expression form and its interaction with the append-only guard and the runtime-role INSERT grant.
- Quantity per entry is bounded by the line (`<=`); equality for the whole line is judged at commit (4.5), because a net is named across several lots/serials (D-490).
- A serial entry keeps its serial rules (quantity 1 by `k_631a6fff`, serial position assigned by the guard, in stock in one warehouse only, OUT only from the warehouse it is in).
- The OUT expiry rule is the reassignment rule (effective expiry, latest correction of 0059 else the register date, at the later of the adjustment date and the writing date): a shortage may not take stock out of an expired lot. A shortage of an EXPIRED lot's remaining stock therefore stays a disposal question, not an adjustment (the plan's expiry/disposal slice; unchanged by this decision).
- Whether a not-yet-registered lot or serial named by code may be registered by the adjustment posting (the counted-surplus case of D-491) uses the existing lot/serial registration guards: whether those guards need ANY change is NOT VERIFIED and would be a further, separate finding; this package requests none.

### 4.5 Commit-time agreement (new function and deferred constraint trigger, additive)

```sql
CREATE FUNCTION <FN_ADJ_CHECK>() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    a_qty numeric;
    entered numeric;
BEGIN
    SELECT l.c_d4b14b3f INTO a_qty FROM t_9d086874 pl JOIN t_fb4a8e51 p ON p.c_345ead50 = pl.c_7286ee2d
        JOIN t_98f8a941 l ON l.c_132a508f = p.c_c4df29e1 AND l.c_17befa84 = pl.c_f8909b7a
        WHERE pl.c_7286ee2d = NEW.<ADJ_POSTING_ID> AND pl.c_f8909b7a = NEW.<ADJ_LINE_NO>;
    SELECT COALESCE(sum(e.c_6a20081e), 0) INTO entered FROM t_4c535941 e
        WHERE e.<ADJ_POSTING_ID> = NEW.<ADJ_POSTING_ID> AND e.<ADJ_LINE_NO> = NEW.<ADJ_LINE_NO>;
    IF entered IS DISTINCT FROM a_qty THEN RAISE EXCEPTION 'the tracking entries of a stock adjustment line add up exactly to the quantity of the line'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER <TR_ADJ_CHECK> AFTER INSERT ON t_4c535941 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.<ADJ_POSTING_ID> IS NOT NULL) EXECUTE FUNCTION <FN_ADJ_CHECK>();
```

Together with the existing 0057 commit-time reconciliation (tracked quantity per item and warehouse against the cost position) this makes quantity neither created nor lost: the entries of a line sum to the line quantity, the lot balance check of 0056 keeps every lot non-negative, and the ledger agrees with the costing book. Also required by plan T5: no cost entry, no journal and no costing change comes from tracking entries; the adjustment's own cost operations and journal are unchanged. A tracked line of an adjustment that has NO entries is refused by the service now; at database level the 0057 reconciliation already refuses a tracked item whose ledger and cost position disagree (CT8 pattern); an explicit "tracked line must have entries" trigger is optional hardening (NOT VERIFIED whether 0057 covers every case without it; the implementer proves it by the raw-SQL tests below).

Runtime role: no new grant anywhere (the entry table has SELECT and INSERT; the adjustment posting tables have only SELECT and INSERT, `CompanyRuntimePrivileges.cs` line 114, which is why the guard takes no row lock on them: a `FOR SHARE` there raised `permission denied` in the reviewer's reproduction; no UPDATE grant on an append-only posting table is requested); no DELETE/TRUNCATE; the append-only guard is unchanged; new objects need no `CompanyRuntimePrivileges` entry beyond what the completeness test requires (NOT VERIFIED until implemented).

## 5. Risks

| # | Risk | Mitigation proposed |
|---|---|---|
| R1 | A function replacement is a rewrite of a security guard; a typo could weaken the posting or reassignment branches. | Old and new function lines compared by a unit test (as D-487); the allowlist is bound to the checksum; independent security AND database-integrity reviews of the whole body. |
| R2 | Dropping a CHECK is the only DROP the guard ever allows besides NOT NULL: a precedent. | Exactly one constraint, one table, one migration, checksum-bound, whole top-level statement only; every other form refused; tests below. If the owner refuses the drop, there is no third parent (section 1). |
| R3 | Forged entries: a writer with INSERT on the entry table naming an adjustment line. | The guard takes item, warehouse, date, direction and bounds from the adjustment; commit trigger requires exact line quantity; posting tables append-only; runtime-role test with raw SQL. |
| R4 | Entries for a shortage out of an expired lot. | Same effective-expiry rule as 0061 (finding N1 pattern). |
| R5 | Entry timestamps are writer supplied (the schema takes every timestamp from the application clock; accepted for 0061, D-487). | Bounded below by the posting instant; same recorded acceptance. |
| R6 | Locking: the guard takes no lock on the posting row (immutable); the service lock order (item rows, cost position first, then entries) is unchanged. | Lock order is documented and tested with the two-connection race tests; NOT VERIFIED until implemented. |
| R7 | Table scan when the new CHECK is added on a large production table. | Disclosed; production behaviour otherwise unchanged; the drill measures it. |
| R8 | Serial and registration side effects (section 4.4, last point). | Separate finding if reviewers find a needed change; this package requests no other safeguard change. |

## 6. Rollback and forward-only implications (a merged migration is permanent)

- Before merge: the PR is reverted or closed; nothing persists.
- After merge: the loader refuses DROP and generated names are never reused. The two nullable columns, the foreign key, the new CHECK, the unique index and the commit trigger remain forever in every company database. The function `f_b19bfe10` can only be replaced again through another owner-approved allowlisted replacement; the dropped CHECK cannot be restored (a later migration can only add another CHECK, under another drop approval if it replaces this one).
- Reversible switch: behaviour stays behind the per-company tracking gate (default OFF) and the service refusal; with no adjustment of a tracked item posted, no row uses the third parent, so a decision to stop using it needs no data change. Posted entries are append-only and cannot be removed; a posted adjustment is corrected only by its reversal (existing reversal table), whose tracking effect needs its own review (NOT VERIFIED: whether the reversal of an adjustment with tracking entries needs the entries of the opposite direction through the same parent; the implementer designs it with the same guard and states it before merge; this package does not decide it).
- One migration PR at a time (D-487/D-488 practice); the lead allocates the number in `docs/INTEGRATION-STATUS.md` at implementation.

## 7. Tests that would prove it (all on the isolated 5433 cluster; none run for this document)

1. `MigrationGuardTests`: the exact reviewed migration is accepted and carries exactly the allowlisted statements (one function replacement, one constraint drop); the pinned function-replacement list and a new pinned constraint-drop list; the independently found lists (regex over every embedded migration, comments removed) equal the allowlists; refusals: changed checksum, other name, other constraint, other table, a second drop appended, `IF EXISTS`/`CASCADE`/combined action forms, DROP inside a DO block, function or string, `DROP CONSTRAINT` in any other migration. (Pattern: lines 636-700.)
2. Catalog test (CT15 pattern, `TrackingReassignmentMigrationDrillTests`, line 683) on a POPULATED database at the previous version containing posting-parent rows, reassignment rows and a posted untracked adjustment: after the upgrade every old row is unchanged; functions: only `f_b19bfe10` differs plus the new function; triggers: only the new constraint trigger added; constraints: only `k_b908b6a3` removed and only the new CHECK, the new foreign key (and the new index) added; columns: only the two nullable columns added; row digests of every old table equal before and after; the previous build refuses the upgraded database (as CT15).
3. Word-for-word test: the posting-parent lines, reassignment lines and serial lines of the new function equal those of 0061 (unit test over the two texts).
4. Behaviour/adversarial (integration, runtime role): a tracked shortage across two lots and a surplus into a named lot post and reconcile (T1, 0057); a serial surplus and a serial shortage; entry with two parents, with none, with a mismatched item, warehouse, date, wrong direction, a quantity above the line, entries not adding up (commit refused), an entry for an adjustment not posted, a posting in a Soft Closed or Final Closed period, an OUT of a lot expired by its effective expiry (including a correction of the expiry), an OUT of more than the lot holds, an entry after the posting transaction; UPDATE, DELETE, TRUNCATE refused; two racing adjustments against one lot cannot both succeed; zero net writes no entry (CT25); reversal behaviour as designed; real runtime-role privileges; OVERRIDING SYSTEM VALUE changes nothing; company isolation.
5. Existing suites unchanged and green: the 0056/0057 ledger tests, 0061 reassignment tests (the old parent still works), 0063 stocktake count tests, the whole PostgreSQL suite and the exact-count verification; the unit `MigrationGuardTests`; schema generator `--check`.
6. Reviews: independent security and database-integrity reviews (D-485 class), recorded in `docs/review-records/`; owner decision recorded once.

## 8. Fail-closed default (no answer, or a refusal)

No third parent. The entry table, its CHECK, its guard and the allowlists stay exactly as merged. A non-zero net of a tracked item stays refused (`tracked_adjustment_posting_not_available` with the gate ON, `tracked_item_not_supported_yet` with the gate OFF); a zero net posts nothing; counting and naming (0063) stay available; S4a part 2 stays blocked and independent work continues. No agent treats silence as approval.

## 9. What the owner is asked to write back

One of: (A) approve OQ-8 and OQ-8b as presented (both safeguard changes, limited as stated, with the independent security and database-integrity reviews); (B) approve the third-parent need but choose OQ-8-alt (section 1a, a separate table, no DROP) or name another alternative for the CHECK problem; (C) refuse (default of section 8). Any added condition is recorded verbatim in `docs/INTEGRATION-STATUS.md` and `docs/DECISIONS.md` once.

## 10. NOT VERIFIED items (summary)

Execution of any SQL in this document; the new CHECK passing on a populated database; the xmin hardening at runtime; the SQL text was compiled and exercised only in a minimal reviewer reproduction (not on a company schema); the exact list of 0056/0057 functions OQ-8-alt would replace; whether 0057 covers a tracked line with no entries without an extra trigger; reversal of an adjustment with tracking entries; registration of new lots/serials by the posting under existing guards; locking order; the runtime-privilege completeness test. Everything cited with file and line was read in the repository at the time of writing; line numbers move with later commits.
