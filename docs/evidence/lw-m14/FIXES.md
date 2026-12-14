# LW-M14 FIXES (defects found in my own work and how they were fixed)

- M-A..M-E: wrong namespaces; SetPrices expected-revision; tamper SQL check constraints; CSV substring collision in an assertion; `columns`/`lang` silently accepted on JSON (added `ExportOptionsInvalid` -> 400); decorator unit tests removed (unit project does not reference Hasm.Api, covered by PG tests); `Draft()` name collision; warehouse-scope grant needs `WarehouseScopeEpoch`; `StatementLine` ambiguity; statement_currency_mismatch (one currency per bank account, N-E-2).
- M-F: duplicate default `ConfigView` grant (23505) -> use another permission; nullable warning in `AllocationReadEndpoints`.
- M-G: `WarehouseView` has no `.Code`.
- M-H: register `id` is bigint (was read as uuid); implicit alias `year` invalid in SQL -> explicit aliases.
- M-J: hardening test: duplicate `ConfigView` grant again (23505); `%00` in a path is rejected by the TestServer before the app (removed; replaced by an encoded quote case).
