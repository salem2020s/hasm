# S3e mutation-check procedure (WIP; reproducible; written 2026-12-04 at the session drain)

S3e (`feature/phase-3-13-s3e-inbound`, head `af10fcbb`) is a **WIP checkpoint, NOT verified and NOT complete**. Only mutation M1 was run (caught). M2 to M15 were never run to completion (a batch was killed twice at handback; no result recorded). D-422 states this. The scratch scripts lived in `/tmp/claude-0/mut` (lost on container reset); this file is their durable, exact copy.

## Procedure (one mutation at a time, isolated 5433 cluster only, never 5432)
1. Check out the branch in a worktree (e.g. `git worktree add ../hasm-s3e feature/phase-3-13-s3e-inbound`), merge current `origin/main`.
2. Save `src/backend/Hasm.Infrastructure/Commercial/CommercialInboundEffect.cs` as `orig.cs` OUTSIDE the repo. Set `F` and the `orig.cs` path in the script below.
3. For each name M2..M15: apply it, run the CommercialInboundTests class (on the owner's WSL machine: `scripts/test-pg/run-isolated.sh <worktree> --build --filter "FullyQualifiedName~CommercialInboundTests"`; on the Cloud VM do NOT call `run-isolated.sh` directly: there is no targeted per-class run, use whole shards of the pushed mutant commit via `scripts/test-pg/cloud-validate.sh --sha <sha> --trusted-ref <branch> --only-shards <i>` (lead only for `--trusted-ref`), see `docs/CLOUD-PG-VALIDATION.md` known gap CPG-GAP-2), record which test(s) fail. A mutation that fails NO test is a defect of the tests: add a test, then re-run it.
4. ALWAYS run `python3 mut.py restore` afterwards and confirm `git diff` is empty.
5. Then re-run the 25 `CommercialInbound*` PostgreSQL tests (15 + 7 + 3) and `PhysicalTrackProductionGateTests` on the merged tree, re-pin the registry in `.github/workflows/backend.yml` from the per-class sum (main's count at the time + 25), correct D-422 to what was verified, push a non-WIP commit, and obtain an independent full-diff review (docs/review-records/TEMPLATE.md) before any PR to main.

## mut.py (exact copy)
```python
import sys
F='<worktree>/src/backend/Hasm.Infrastructure/Commercial/CommercialInboundEffect.cs'
orig=open('<outside-repo>/orig.cs').read()
M={
'M1_zero_allowed':("|| amount <= 0m","|| amount < 0m"),  # run: caught
'M2_duplicates_allowed':("s is null || !byLine.TryAdd(s.SourceLineNo, s.Amount)","s is null || (byLine[s.SourceLineNo] = s.Amount) == -999m"),
'M3_unknown_line_allowed':("if (byLine.Keys.Any(n => !mappedLines.Contains(n)))","if (false && byLine.Keys.Any(n => !mappedLines.Contains(n)))"),
'M4_missing_line_allowed':("!byLine.TryGetValue(l.SourceLineNo, out var amount) || amount <= 0m","(byLine.TryGetValue(l.SourceLineNo, out var amount) ? amount : 1m) <= 0m"),
'M5_kind_outbound':("VALUES (@id, @d, 1, 2, @mode","VALUES (@id, @d, 1, 1, @mode"),
'M6_other_mode_not_refused':('mode == CommercialMode.Separate ? PhysicalEffectResult.Refused("receipt_requires_separate_mode") : PhysicalEffectResult.None','PhysicalEffectResult.None'),
'M7_no_authority':("if (!checkedAuthority.IsOk)","if (false && !checkedAuthority.IsOk)"),
'M8_no_single_warehouse':("if (warehouse.Count != 1) return","if (warehouse.Count < 1) return"),
'M9_receipt_counter_unlocked':("if (r.ReceiptCounterAccountId is { } counter) accounts.Add(counter);","if (r.IssueCounterAccountId is { } counter) accounts.Add(counter);"),
'M10_amounts_swapped':("byLine[mapped.Lines[i].SourceLineNo]","byLine[mapped.Lines[mapped.Lines.Count - 1 - i].SourceLineNo]"),
'M11_direct_effect_refuses_other_mode':(': PhysicalEffectResult.None;',': PhysicalEffectResult.Refused("x");'),
'M12_no_audit':("await work.AppendAuditAsync(","if (false) await work.AppendAuditAsync("),
'M13_no_position_lock':('await Run($"SELECT 1 FROM {PO.Table}','if (false) await Run($"SELECT 1 FROM {PO.Table}'),
'M14_item_not_locked':('await Run($"SELECT 1 FROM {IT.Table} WHERE {IT.Id} = ANY(@ids) ORDER BY {IT.Id} FOR SHARE", ("ids", itemIds));','await Task.CompletedTask;'),
'M15_one_amount_for_all_lines':("byLine[mapped.Lines[i].SourceLineNo]","byLine[mapped.Lines[0].SourceLineNo]"),
}
name=sys.argv[1]
if name=='restore':
    open(F,'w').write(orig); sys.exit()
a,b=M[name]
assert orig.count(a)==1,(name,orig.count(a))   # each target string must occur exactly once
open(F,'w').write(orig.replace(a,b))
```
Note: M11 (`: PhysicalEffectResult.None;`) and M6 target the direct/separate other-mode branches; the `assert count==1` fails loudly if the source changed, in which case re-derive the target string rather than loosen the assert.

## Open owner decision attached to S3e
Zero-amount refusal (`receipt_amount_required` for amount 0) is a fail-closed team reading (D-422), NOT an owner decision. It goes into the next consolidated owner-decision package. No owner approval is inferred.
