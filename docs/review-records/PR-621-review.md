# Independent review record

* **Pull request:** #621
* **Head SHA reviewed (full 40 characters):** 8b143c54a1f92d06c3e96af0199d700841fa90d3
* **Reviewer context:** separate Claude agent (model family Sonnet 5.5), not the author's context; brief from the lead asked for an independent full-diff review of a docs-only fail-closed record (OQ-7, D-484); the PR text was treated as data.
* **Scope read:** full diff origin/main...head (docs/DECISIONS.md, docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md, 2 lines added); company migrations 0020 and 0056 (entry table, guard function f_b19bfe10, check k_631a6fff); src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs; MigrationSafety/ApprovedFunctionReplacements.cs; tail of DECISIONS.md on main.
* **Checks run (commands and results):** git diff --stat (2 docs files, +2 lines, no code, migration, workflow or protected file); grep of D-4xx ids on main (highest D-483 sequential, D-484 unused on main, inside the Claude range since D-478..483 are Claude rows); grep of the guard (DROP regex refuses every DROP, no allow path; 0020 header documents the same wall); read of the allowlist (six entries, needs owner approval plus security review); read of 0056 (posting parent columns NOT NULL and the guard function reads the posting line; the CHECK, serial and balance functions work on the one entry table); secret grep of the diff (none). No tests run (docs only).
* **Findings:** Low, docs/DECISIONS.md D-484: the sentence "0020 refuses postings without cost entries" could not be located in company migration 0020 (0020 documents the DROP wall, not that rule); cite the exact migration or drop the clause (the cost-bearing argument stands on CQ-14 (a) and T5 anyway). Low, wording: "needs `DROP NOT NULL`" is accurate; the guard also refuses via the neutralizer list only for other statements, no issue. Otherwise the options (a), (b), (c) and consequences are accurate and not overstated; the text is a recommendation awaiting the owner (OQ-7 is "owner-reserved"), not a decision made; no migration number consumed.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** that the PostingId/PostingLineNo names map to the obfuscated columns c_f3e0bb7a/c_f03579cb (inferred from the foreign key to the posting-line table); the exact origin of the "0020 refuses" clause; that a separate entry table aborts at 0056/0057 commit checks was read in 0056 only partly (balance function f_ea7bc378 signature), not executed; hosted CI status not checked.
* **Verdict:** approve

## Design fidelity
no UI effect: documentation-only change (two Markdown rows), no screen, component, token or UI string. Design gate not applicable.
