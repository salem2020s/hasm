#!/usr/bin/env node
// Deterministic generator for COMPANY migration 0080, reversal dimension guard (PA-3, T-CASH-001, docs/PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md).
// 0080 is the number allocated by D-668 (docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md). Converted from docs/drafts/company-0067-reversal-dimension-guard.cjs.draft onto tools/schema/lib-b6-generator.cjs (pattern company-0075-print-templates.cjs); the SQL template is byte-for-byte the old TEMPLATE except the first line, and the opaque names (seed hasm.company.reversal-dimension-guard.v1:) are unchanged.
// Like the 0044 to 0066 functions: NOT SECURITY DEFINER, no search_path, no dynamic SQL (safe because the runtime role holds no CREATE and no TEMP privilege).
const { run } = require("./lib-b6-generator.cjs");
run({
  defaultNumber: "0080", slug: "reversal_dimension_guard", csName: "ReversalDimensionGuard", mapName: "ReversalDimensionGuardMap", seed: "hasm.company.reversal-dimension-guard.v1:",
  title: "the reversal dimension guard (PA-3, T-CASH-001)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: reversal dimension guard (PA-3, item (g) of docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md). See docs/PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md; number allocated by D-668 in docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md.
-- Forward-only and ADDITIVE: ONE new function and ONE new trigger on the journal entry table. NO existing function, trigger, constraint, table, column or row is replaced, dropped or modified; nothing is seeded. No SECURITY DEFINER.
--
-- WHAT IT ADDS. The posting-grade validation (f_ba4c6a0d, migrations 0008/0009) already requires every reversal (type 2) to mirror its original at submit, approve and post: line count, reverses_line, account, currency, rate, rate id,
-- swapped amounts and swapped base amounts, each original line reversed once. It does NOT compare the line BRANCH, the is_rounding flag, the rate override reason or the COST-CENTER ALLOCATIONS of the lines.
-- A direct SQL writer can therefore redirect the branch or the cost-center allocations of a reversal line while it is a draft (the account and money amounts stay the mirror). This trigger closes that:
-- when a reversal entry moves to Submitted, Approved or Posted, the reversal HEADER branch equals the original's and every reversal line must equal its original line in branch, is_rounding and rate override reason, and have exactly the allocations
-- (cost center, amount, base amount) of its original line. Journal lines and allocations can change only while the entry is a Draft (0008), so checking at the status transition is complete.

CREATE FUNCTION {{ReversalDimensionGuard.FnDimensions}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.[[JournalEntry.Branch]] IS DISTINCT FROM (SELECT o.[[JournalEntry.Branch]] FROM [[JournalEntry.Table]] o WHERE o.[[JournalEntry.Id]] = NEW.[[JournalEntry.Reverses]]) THEN
        RAISE EXCEPTION 'a reversal must keep the branch, the rounding flag, the override reason and the cost-center allocations of its original';
    END IF;
    IF EXISTS (
        SELECT 1
        FROM [[JournalLine.Table]] l
        JOIN [[JournalLine.Table]] o ON o.[[JournalLine.Id]] = l.[[JournalLine.ReversesLine]] AND o.[[JournalLine.Entry]] = NEW.[[JournalEntry.Reverses]]
        WHERE l.[[JournalLine.Entry]] = NEW.[[JournalEntry.Id]]
          AND (l.[[JournalLine.Branch]] <> o.[[JournalLine.Branch]]
               OR l.[[JournalLine.IsRounding]] <> o.[[JournalLine.IsRounding]]
               OR l.[[JournalLine.RateReason]] IS DISTINCT FROM o.[[JournalLine.RateReason]]
               OR EXISTS (
                    SELECT 1 FROM (
                        (SELECT a.[[JournalAllocation.CC]], a.[[JournalAllocation.Amount]], a.[[JournalAllocation.Base]] FROM [[JournalAllocation.Table]] a WHERE a.[[JournalAllocation.Line]] = l.[[JournalLine.Id]]
                         EXCEPT ALL
                         SELECT b.[[JournalAllocation.CC]], b.[[JournalAllocation.Amount]], b.[[JournalAllocation.Base]] FROM [[JournalAllocation.Table]] b WHERE b.[[JournalAllocation.Line]] = o.[[JournalLine.Id]])
                        UNION ALL
                        (SELECT b.[[JournalAllocation.CC]], b.[[JournalAllocation.Amount]], b.[[JournalAllocation.Base]] FROM [[JournalAllocation.Table]] b WHERE b.[[JournalAllocation.Line]] = o.[[JournalLine.Id]]
                         EXCEPT ALL
                         SELECT a.[[JournalAllocation.CC]], a.[[JournalAllocation.Amount]], a.[[JournalAllocation.Base]] FROM [[JournalAllocation.Table]] a WHERE a.[[JournalAllocation.Line]] = l.[[JournalLine.Id]])
                    ) d))
    ) THEN
        RAISE EXCEPTION 'a reversal must keep the branch, the rounding flag, the override reason and the cost-center allocations of its original';
    END IF;
    RETURN NEW;
END;
$$;
-- fires only when a reversal entry moves INTO Submitted (2), Approved (3) or Posted (4); every other entry update is untouched (the WHEN clause is evaluated before the function is called)
CREATE TRIGGER {{ReversalDimensionGuard.TrDimensions}} BEFORE UPDATE OF [[JournalEntry.Status]] ON [[JournalEntry.Table]] FOR EACH ROW
    WHEN (NEW.[[JournalEntry.Type]] = 2 AND NEW.[[JournalEntry.Status]] IN (2, 3, 4) AND NEW.[[JournalEntry.Status]] IS DISTINCT FROM OLD.[[JournalEntry.Status]])
    EXECUTE FUNCTION {{ReversalDimensionGuard.FnDimensions}}();
`,
});
