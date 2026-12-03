# Independent review record (delta review 2)

* **Pull request:** #438 (`docs/phase-3-13-s4d-6-design`, `docs/PHASE-3.13-S4D-6-DESIGN.md`)
* **Head SHA reviewed (full 40 characters):** c3616c04dc98bfa6b97100e16ab44c14f772a680
* **Reviewer context:** same separate reviewer agent as review 1 (not the author's context), own worktree, branch `review/pr-438-review-1`. Model family: Claude Opus. Prompt (summary): "Delta review of PR 438 at c3616c04 (fixes for H1, M1-M4, L1-L5). Verify on the exact head against the sources: that the H1 fix closes the gap (all journal mutation paths in code; whether code rule + pinned test + S4b backstop is adequate versus a DB trigger), M2 DB-enforced finality, M3 cumulative rounding, M4, the owner/routine OQ split and the OQ-3 default, the late-link ledger-row proposal, no invented accounting rule, and doc consistency." Review 1 (`PR-438-review-1.md`, at 1dea580d) stays the full-diff record; this is a delta confirmation on top of it.
* **Scope read:** `git diff origin/main...c3616c04` (PR diff is still the single design file; the other files in `1dea580d..c3616c04` come from merging `main` (PR 436) and are not part of the PR diff). The full new design text was read. Code: `JournalService.cs` (every public method; every `UPDATE`/`DELETE` on the journal tables; `ReverseInWorkAsync`, `PostAsync` reversal branch, `CancelInWorkAsync`, `ReturnToDraftAsync`, `LoadHeaderAsync`), the callers of `CancelInWorkAsync`/`ReverseInWorkAsync` (`StockPosting.Negative.cs`, `StockAdjustment.cs`, `StockPosting.Reversal.cs`), the 0045 link-guard locks, and D-348 (d).
* **Checks run (commands and results):** `git diff 1dea580d c3616c04 --stat -- src/backend` showed no backend change between heads; a grep for `UPDATE`/`DELETE` on the journal tables found every journal mutation inside `JournalService.cs` (lines 278, 421, 429, 691, 764, 773). No build or tests were run (docs-only PR).

## Review 1 findings: status at c3616c04
* M1 (late-link ledger row): FIXED. A6/A9 and 3.4 item 4 carry their own proposed row text, plus a fallback if D-354 is read as not covering it.
* M2 (finality): FIXED. The line guard refuses `final` unless it equals (cumulative quantity = recognized quantity), and it refuses a final line whose cumulative amount differs from the recognized net. I2 is DB-enforced.
* M3 (release rounding): FIXED. The cumulative release round(net x c1/qty) - round(net x c0/qty) is monotone, never exceeds net, and is exact at the final link. The doc no longer cites D-204 as the source. The method is put to the owner (OQ-2(a)), which is conservative and correct for an accounting-amount choice.
* M4 (returns): FIXED as a fail-closed scope limit (OQ-8, R3c, `accounting_return_not_supported`), with the dependency on S4f and O-3. No new rule is invented.
* L1, L2, L3, L4, L5: FIXED.
* H1: PARTLY FIXED. OQ-3 now requires a Posted recognition, and the DB line guard checks status 4 at insert. That removes the Draft-cancel and Draft-edit exposure. The reversal exposure is still open in the protection chosen in 3.5a; see H2-1 and H2-2.

## New findings

**High**
* H2-1 (3.5a, lock claim): the journal path "locks the delivery document row FOR SHARE first (the reconciliation writer holds it from the link step), so the two serialise". This is false: FOR SHARE does not conflict with FOR SHARE, and the 0045 link step takes the delivery document only FOR SHARE (with its lines FOR NO KEY UPDATE).
  * Under READ COMMITTED, a reversal and an invoice approval can both pass their check-then-act before either commits:
    * the reversal sees no kind-2 line;
    * the reconciliation sees a Posted journal with no reversal.
  * The design's own test "concurrent reverse vs invoice approval (one wins, never both)" would fail.
  * Fix: the journal path must take a lock that conflicts with what the reconciliation holds, for example the delivery document FOR UPDATE, or the delivery's document lines FOR NO KEY UPDATE in id order. It must take it BEFORE the dependent read. State that the reconciliation never locks the delivery's journal row, so no journal-to-document versus document-to-journal cycle exists.
* H2-2 (3.5a, path list): a reversal takes effect in `PostAsync`, not in `ReverseAsync`.
  * `ReverseInWorkAsync` only drafts a Type 2 entry and leaves the original Posted.
  * The original becomes Reversed (status 5) only when that entry is posted (`PostAsync`, the `cur.Type == JournalType.Reversal` branch, `UPDATE ... SET status = 5`).
  * Normal application path that bypasses the rule as written: draft a reversal of the delivery journal (no dependents yet, allowed); approve the invoice (the DB guard sees status 4, allowed); post the reversal (`PostAsync` is not in the 3.5a list). Result: a live reconciliation on a Reversed recognition, caught only by the derived S4b finding.
  * Fix:
    * add the dependent check to `PostAsync` when it posts a Reversal entry whose original carries a `commdoc:*:accounting:revenue` key;
    * keep the check in `ReverseInWorkAsync`, not only in the public `ReverseAsync`, so the stock callers pass through it;
    * make the reconciliation (service AND the DB kind-2 line guard) refuse when a non-Cancelled journal with `Reverses` = the recognition journal exists;
    * add both orders to the I2/I3-over-time tests.

**Medium**
* M2-1 (code rule versus DB trigger, the coordinator's question): once H2-1 and H2-2 are fixed, I judge the code rule adequate and a DB trigger on the journal table not required, for these reasons:
  * every journal status mutation is inside `JournalService` (verified), so a pinned enumeration is feasible;
  * the DB kind-2 guard enforces Posted with no live reversal at insert;
  * a direct-SQL bypass is detected and blocks the close (the S4b backstop);
  * D-354 authorizes guards but does not require a ledger trigger, and the S4d3-5 OQ-C precedent applies.

  Conditions:
  * The record must say plainly that the residual is DETECTION, not prevention, for direct SQL.
  * The pinned test must list the journal mutation methods by name and fail on a new one. Today those are `CancelInWorkAsync`, `UpdateDraftAsync`, `WithdrawAsync`, `DecideAsync` (reject), `PostAsync` (reversal branch) and `ReverseInWorkAsync`. The test must not rely on public-API reflection alone.
  * If the owner or the DB-safety reviewer takes the stricter CLAUDE.md integrity reading, option (b) needs its own D-354 ledger row.

**Low**
* L2-1: `accounting_effect_inconsistent` already exists as a seam REFUSAL code with another meaning (D-348 (d): a journal already exists under the key at approval). Give the new derived S4b finding a distinct code.
* L2-2: leftover text still says the migration realizes "D-354 rows 1 and 2" only: the 3.4 heading, 3.4 item 5, the 6c row of section 6, and OQ-5 ("both D-354 rows"). Align these with the third, late-link row of item 4.
* L2-3: the DB line guard should also refuse a negative link amount (implied by the cumulative method, but not stated).
* L2-4: OQ-3's Posted precondition changes the order in which users must act (post the delivery journal before approving the invoice). It is a fail-closed reading, not a new workflow, but it should be named as an operational consequence in the consolidated owner package. OQ-8 (returns refused) should likewise appear among the S4d-8 activation limitations.
* L2-5: OQ-8 is listed before OQ-7 (cosmetic). The 6a report should compare the cumulative and per-link release methods against the D-204 invoice amounts, so OQ-2(a) is answered with data.

* **Blocker or High findings open:** H2-1, H2-2 (both are design-text fixes; no owner input needed)
* **NOT VERIFIED:** whether `CommercialAccountingPending.Derived` can read the new record without a lock-order effect on the close probe (not traced); the D-363 account-lock pattern (as in review 1).
* **Verdict:** request changes (fix H2-1 and H2-2; M2-1 conditions recorded in 3.5a; Lows fixed or recorded).
