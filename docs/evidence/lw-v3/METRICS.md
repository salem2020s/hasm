# LW-V3 metrics

| Item | Value |
|---|---|
| Base HEAD | c73d06c20e1d9c54bc91c9dd43c542b78846b0a4 |
| N-1 cleared by owner `dotnet restore` (exit 0). Commands: `dotnet test --no-restore --no-build -v q --filter FullyQualifiedName~<Class> tests/unit/Hasm.Infrastructure.Tests/Hasm.Infrastructure.Tests.csproj` (build step before it compiled the changes) | |
| LinuxDeploymentFilesTests | Passed 26, Failed 0, Skipped 0 |
| Entity filter bounds (MAX_ENTITY_OPTIONS/SELECTED = 50, client-side guards, no new contract or translation key) | web 3020 passed / 3 failed (same 3 as before: messages.test, errorCodes x2; baseline comparison still pending); 2 new entityPicker tests pass (12/12 in file); api-client 118/118, ui 445/445; typecheck clean |
| RecurringSchedulerTests | Passed 17, Failed 0, Skipped 0 (was 15; +2 null-element tests, after the SweepAsync null fix) |
| test-linux-package.sh after review fixes | owner-run: exit 0, passed=44 failed=0 (synthetic secret fixtures, scanner kept; 4 new manifest refusals pass). The build-time backslash refusal has no behavioural test (needs dotnet publish); it is covered only by review of the code and the `bash -n` syntax check. |
| `node tools/verify/scan-secrets.js` (owner-run, after fragmenting the patterns in test-linux-package.sh) | exit 0: "Secret scan passed (6105 tracked files, 2 documented allowances)"; scanner not modified. Package suite rerun after the fragmenting still pending (expect passed=44 failed=0). |
| V3-health-smoke-test.sh (extended, hardened) | owner-run 1: passed=38 failed=1 (empty-string URL fell back to the default via `${1:-}`; real defect, fixed with `${1-}`). owner-run 2 after the fix: exit 0, passed=39 failed=0 (loopback stub server only; NOT native deployment validation). Owner-observed earlier health-smoke stub run: passed=11 failed=0 (stub only). |
| CostOfSalesDerivationTests | Passed 9, Failed 0, Skipped 0 |
| Shell suite test-linux-package.sh | owner run 1: passed=36 failed=2 (valid-package dry-run; bug found and fixed in install-layout.sh); owner run 2 after fix: passed=38 failed=0, exit 0 |
| Continuous phase (base 078a9dea3) results seen | RealizedFxSettlementPlannerTests 17/17; Lw22 filter 23/23; OpenItemsReportDocumentsTests 10/10; NegativeStockObligationAlertSourceTests 7/7; V3PurchaseReturnLineageResidualTests 9/9; V3MigrationReconciliationResidualTests 6/6; Lw20 filter 38/38; V3LinuxBackupUnitsPinTests 7/7. Examined with no genuine gap found (already covered): CostOfSalesDerivation (I03), LandedCostAllocator (12 tests), LogRedactor (116 refs), MigrationReconciliation M1 (16 tests, residual added), cheque register/receivables UI (exists as cr.* screens outside Lw dirs). |
| Strict local PG gates (local-pg-test.sh, registry-expected, 0 skipped) | CogsReclassEffectTests 12/12; CommercialDeliveryRevenueEffectTests 13/13; CogsReclassPostGuardTests 9/9; CommercialCogsPendingTests 4/4; RecoveryRecheckSeparateEffectsTests 3/3; CommercialRevenueEffectTests 18/18; CommercialRevenueEffectAtomicityTests 11/11 |
| Commits | I01 d0538fae0, I02+I03 03513ca4e, I04 b71e91af5, I05 + final: see git log |
| Frontend typecheck (after owner npm ci) | clean, exit 0 (web, api-client, ui, e2e) |
| Frontend build | succeeded (vite, 298 modules) |
| Frontend tests, `npm --prefix src/frontend run test` | web: 3018 passed, 3 failed (191/193 files); api-client 118/118; ui 445/445. All I04 tests pass (entityPicker 10/10 after fixing one test that read `release` before the zero-delay timer fired). |
| Continuous phase close (commits b70f72f70, 2b04c5bd5 + STATE/FINAL rewrite) | New V3PrintDictionaryCoverageTests 12/12; web re-run identical: 3018 passed / 3 failed, api-client 118/118, ui 445/445. 72 parents classified, 0 NOT-STARTED/IN-PROGRESS; blockers N-1..N-13. |
| Remaining 3 failures | messages.test "defines every literal translation key" (35 lwb1.* keys missing from base catalog, mostly pre-existing keys such as lwb1.run, lwb1.state.forbidden: the lwb1 catalogs are merged by Cloud, my 5 new lwb1.entity.* keys join that list); errorCodes.test x2 (backend service codes without client text, e.g. allocation_posting_*, dr_registry_*, none touched by me). Both categories are unrelated to my edits but a pre-change baseline run was not made, so "pre-existing" is argued, not proven. |
