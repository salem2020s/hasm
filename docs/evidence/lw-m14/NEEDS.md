# LW-M14 NEEDS

## N-0 start/milestone recheck of origin (global)
`git fetch` and any `git branch -a` are refused by the environment hooks (network / only `--show-current`). I therefore could NOT re-read `origin/main` or diff-check `origin/local/LW-M13`. Work proceeds on the checked-out base `5cfffc8e`. Cloud must check route/file overlap with LW-M13 at integration (route prefixes of this package are listed in each contract). NOT VERIFIED.

## N-E-1 (M-E) bank reconciliation report: matches are not listed
- Needed: a read that lists the matches of a session (the port `IReconciliationPort` has only `GetMatchAsync` by id; `BankReconciliationService` has no list-matches).
- Done instead: the report carries the engine's difference, the unmatched statement and ledger lines and the open flags; `matchesIncluded:false` and the notice `matches_not_listed` say so.
- Unblock: add `ListMatchesAsync(companyId, sessionId)` to the port/service (merged files; Cloud) and extend the report document.

## N-E-2 (M-E) one currency per bank account
The engine refuses a statement line whose currency differs from the account's (`statement_currency_mismatch`), so a report has one currency section in practice. The multi-section layout is implemented and unit-tested for the day a ledger line in another currency appears.
