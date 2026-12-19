-- Migration 0080: reversal dimension guard (PA-3, item (g) of docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md). See docs/PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md; number allocated by D-668 in docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md.
-- Forward-only and ADDITIVE: ONE new function and ONE new trigger on the journal entry table. NO existing function, trigger, constraint, table, column or row is replaced, dropped or modified; nothing is seeded. No SECURITY DEFINER.
--
-- WHAT IT ADDS. The posting-grade validation (f_ba4c6a0d, migrations 0008/0009) already requires every reversal (type 2) to mirror its original at submit, approve and post: line count, reverses_line, account, currency, rate, rate id,
-- swapped amounts and swapped base amounts, each original line reversed once. It does NOT compare the line BRANCH, the is_rounding flag, the rate override reason or the COST-CENTER ALLOCATIONS of the lines.
-- A direct SQL writer can therefore redirect the branch or the cost-center allocations of a reversal line while it is a draft (the account and money amounts stay the mirror). This trigger closes that:
-- when a reversal entry moves to Submitted, Approved or Posted, the reversal HEADER branch equals the original's and every reversal line must equal its original line in branch, is_rounding and rate override reason, and have exactly the allocations
-- (cost center, amount, base amount) of its original line. Journal lines and allocations can change only while the entry is a Draft (0008), so checking at the status transition is complete.

CREATE FUNCTION f_d04ab08a() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.c_59a672dc IS DISTINCT FROM (SELECT o.c_59a672dc FROM t_f3158869 o WHERE o.c_14f317c6 = NEW.c_e11acf50) THEN
        RAISE EXCEPTION 'a reversal must keep the branch, the rounding flag, the override reason and the cost-center allocations of its original';
    END IF;
    IF EXISTS (
        SELECT 1
        FROM t_783c8d98 l
        JOIN t_783c8d98 o ON o.c_5ffa4fb6 = l.c_b75ddd12 AND o.c_39596059 = NEW.c_e11acf50
        WHERE l.c_39596059 = NEW.c_14f317c6
          AND (l.c_147d3982 <> o.c_147d3982
               OR l.c_781e3043 <> o.c_781e3043
               OR l.c_7931ab9f IS DISTINCT FROM o.c_7931ab9f
               OR EXISTS (
                    SELECT 1 FROM (
                        (SELECT a.c_71376e84, a.c_f811132c, a.c_aacf931e FROM t_58417560 a WHERE a.c_0146172b = l.c_5ffa4fb6
                         EXCEPT ALL
                         SELECT b.c_71376e84, b.c_f811132c, b.c_aacf931e FROM t_58417560 b WHERE b.c_0146172b = o.c_5ffa4fb6)
                        UNION ALL
                        (SELECT b.c_71376e84, b.c_f811132c, b.c_aacf931e FROM t_58417560 b WHERE b.c_0146172b = o.c_5ffa4fb6
                         EXCEPT ALL
                         SELECT a.c_71376e84, a.c_f811132c, a.c_aacf931e FROM t_58417560 a WHERE a.c_0146172b = l.c_5ffa4fb6)
                    ) d))
    ) THEN
        RAISE EXCEPTION 'a reversal must keep the branch, the rounding flag, the override reason and the cost-center allocations of its original';
    END IF;
    RETURN NEW;
END;
$$;
-- fires only when a reversal entry moves INTO Submitted (2), Approved (3) or Posted (4); every other entry update is untouched (the WHEN clause is evaluated before the function is called)
CREATE TRIGGER r_b08413eb BEFORE UPDATE OF c_4e4c6448 ON t_f3158869 FOR EACH ROW
    WHEN (NEW.c_960dbf25 = 2 AND NEW.c_4e4c6448 IN (2, 3, 4) AND NEW.c_4e4c6448 IS DISTINCT FROM OLD.c_4e4c6448)
    EXECUTE FUNCTION f_d04ab08a();
