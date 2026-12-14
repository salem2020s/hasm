# Independent review record (second delta confirmation plus full-diff re-read): CT-4 Batch D Lows and hardening (PR #814)

* **Pull request:** #814 (branch `claude/ct4-batchd-lows`)
* **Head SHA reviewed (full 40 characters):** 985cf40910cd417e68cf633f82b58e223d1e2348
* **Reviewer context:** Separate reviewer agent in its own worktree (`/home/user/wt-rev-ct4c`, detached at the head, read-only except one reverted mutation). It wrote none of the code under review and does not share the author's context. Model family: Claude Sonnet. Prompt summary (lead's brief): confirm closure of M5(a) logger injection and M5(b) PostgresException narrowing from `ct4-batchd-lows-review-delta.md` (e5260c24), verify tests fail under mutation, check backlog row V-63, check the full diff `origin/main...985cf409` for protected files or migrations, check that the merge of `origin/main` brought nothing unexpected, run Hasm.Infrastructure.Tests and Hasm.Api.Tests. No instruction-like text was found in the PR data.
* **Scope read:** the full diff `5cfffc8e...985cf409` (25 files; merge base `5cfffc8e9b26583a62456dde45eb87a9ff1ce502`), with the delta commit `985cf409` and the merge commit `93b65dd8` read line by line. The earlier code findings were verified in the first two records and not re-opened.
* **Checks run (commands and results):** (1) `git diff origin/main...985cf409 --stat`: 25 files, none under `.github/`, `tools/verify/`, `Migrations/` or `CLAUDE.md`. (2) `git diff 713769c2 93b65dd8 --stat`: the merge brought only four main documents (`INTEGRATION-STATUS.md`, `PHASE-3.27-DATA-MIGRATION-DESIGN.md`, `PHASE-3.27-M2B-DESIGN.md`, `3.27-M2B-PERMISSION-SQL-REQUEST.md`); nothing else. (3) `dotnet test tests/unit/Hasm.Infrastructure.Tests`: Passed 5436, Failed 0, Skipped 0. (4) `dotnet test tests/integration/Hasm.Api.Tests`: Passed 444, Failed 0, Skipped 0. (5) Mutation in my worktree, reverted with `git checkout` (status clean afterwards): replacing the `PostgresException` arm of `IsDatabaseUnavailable` with `true` made `An_unavailable_company_database_is_a_stable_code_not_an_exception` fail (message `42P01`; 1 failed, 6 passed in `AggregationReportTests`).
* **Findings:** status of the open items.
  - **M5(a) closed.** `LedgerSetup.cs:27` now passes `sp.GetService<ILogger<AggregationReportService>>()`. It is null-safe (`GetService`, nullable parameter, `logger?.`); `ILogger<T>` is resolvable from the host's open-generic registration. The warning logs only `ex.GetType().Name`, no message, connection string or secret. There is no constructor overload ambiguity: the `LedgerReportManagementService` overload forwards to the delegate overload.
  - **M5(b) closed.** `IsDatabaseUnavailable` treats a `PostgresException` as an outage only for SQLSTATE class 08, class 53, `3D000`, `57P01`, `57P02`, `57P03` (null `SqlState` is not an outage); every other server SQL error propagates. The `PostgresException` arm precedes `NpgsqlException`, so the subclass does not fall into the transport arm. The unit tests cover both sides (six outage states, five defect states, plus an end-to-end `ThrowsAsync<PostgresException>` for `42P01`) and fail under the mutation above.
  - **Backlog V-63 verified present** (two Low follow-ups: HTTP-level over-50 test = my L5, and the composite `print_layout_failed:<code>` = my L3). Both stay Low, tracked, not blocking.
  - **No new findings.** The merge introduced nothing unexpected.
* **Blocker or High findings open:** none. No open Medium. Open Lows are tracked in V-62 and V-63.
* **NOT VERIFIED:** the items below.
  - Execution of every PostgresFact (updated `AttachmentQuotaScanTests`, the V-54 fact, the four `AggregationEndpointTests` facts): I cannot pass `--trusted-ref`; the lead runs them. In particular which exception type a dropped database raises at runtime (the narrowing keeps `NpgsqlException` transport errors and class 08/3D000/57P0x states, so the 503 test should still hold, but this was not observed).
  - Registry counts in `.github/workflows/backend.yml` (pending with the lead).
  - Hosted CI on this head, and the exact-head `verify-head` gate.
  - Frontend typecheck, build and Playwright (no frontend logic change; catalog strings only); native Tauri.
* **Verdict:** approve

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none. No UI effect: the delta changes no frontend file; the PR as a whole only adds AR/EN error strings to existing catalogs.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable (no screen changed).
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source only. Browser, real-backend and native layers are NOT VERIFIED and not needed for catalog strings only.
* **Design verdict:** functional-only (references not inspected; no visible layout change, message strings only).
