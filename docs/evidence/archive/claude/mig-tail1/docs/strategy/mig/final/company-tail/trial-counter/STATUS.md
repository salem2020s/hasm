# Trial counter company migration (provisional 0086; was 0087): D-569-GATED CANDIDATE, 2026-12-16

NOT AUTHORIZED, NEVER ACTIVATED, NEVER WIRED. Candidate only: the three files here are the generator (`company-0086-trial-counter.cjs.candidate`, defaultNumber 0086, override with HASM_MIGRATION_NUMBER), the generated SQL and the generated dictionary. They are deliberately NOT under `Migrations/` or `tools/schema/` (a loaded 0086 would create the counter tables in every company). The SQL body is the reviewed draft `../0087_company_trial_counter.sql.draft` with logical names replaced by opaque D-029 names (tokens only; the RAISE texts and the closed kind CHECK are unchanged). `--check` passes against the dictionary (generator run from a scratch tree on top of the 0076..0085 chain); the SQL is not parsed by PostgreSQL and the unit/PostgreSQL tests (the draft's section "GRANTS": `--G` lines, kept as comments) do not exist yet.

Number: 0086 because 0083 stage, 0084 evidence retention and 0085 cheque B are contiguous after 0082 (D-671); it becomes 0087 only if the owner chooses a cheque identity migration. Any renumber changes the header comment and the hash.

Still missing before it can be packaged (all blocked behind D-569 and DP-13, the licensing blocker, which requires all High/Medium findings resolved and an independent exact-head security re-review): CompanyRuntimePrivileges entries (SELECT both tables; INSERT(lineage_id) and UPDATE(n, events, head_hash) on the counter; INSERT of the six columns on the event table), the ApprovedTables entry with an IFinancialHistoryProbe decision, pins to the new journal count, `--check` step, DP-02 registry lines, PostgreSQL facts (chain, idempotency, append-only, consistency, grants), mirror of `Hasm.Infrastructure.Licensing.State.TrialChain`.

| File | sha256 |
|---|---|
| company-0086-trial-counter.cjs.candidate | 2d79b76c847cd744f77a0f64d0755a4aae631334906dbd335b369a5b19794811 |
| 0086_company_trial_counter.sql.candidate | f307e96d047a82cf114afe78283447414953972fe5e72d43aae6b18c3ba02f01 |
| CompanySchema.TrialCounter.cs.candidate | 05431347ed46fc0252c64af8c066e6d47bd0185d11993ed4e02dd8b85a4a94d0 |
