# N-4 PostgreSQL facts: diagnosis of 2 failures (2026-12-15)

Run: LOCAL EVIDENCE, branch validation/n4-pgfacts @ c924684197369f685a46b15632a82a70d6f6af58 (471/473 passed, 0 skipped). Test file: tests/integration/Hasm.Database.IntegrationTests/EntityLookupPostgresTests.cs. No production defect found; both failures are test-code errors.

## A. Every_refusal_is_the_same_403_and_a_session_never_reads_another_company (Npgsql 23505 k_31fe7478)
Root cause: `Lw14TestBase.GrantAsync` creates the role with `[PermissionCatalog.Codes.ConfigView]` (Rbac.CreateRoleAsync) and then inserts every requested permission into role_permission. The test asked `Holder([ConfigView], ...)`, so (role_id, ConfigView) was inserted twice (primary key violation, Lw14EndpointTestSupport.cs:136). Production unaffected.
Fix: the "no lookup permission" holder uses `WarehousesView` (unrelated to party, recurringTemplate and unknown kinds), keeping every refusal assertion unchanged.

## B. Hostile_input_is_refused_cleanly_without_server_errors_or_leaks ("q=' OR 1=1 --: OK")
Root cause: wrong expectation. `ListPaging.TryCleanSearch` refuses only text longer than MaxSearchLength or containing control characters; `' OR 1=1 --` is a short printable string, so it is a legitimate literal search: parameterized (`@like`), wildcards escaped (`LikePattern`), matched as a case-insensitive substring. The documented behaviour (and fact 1: `q=%25` matches nothing) is 200 with no matching rows. The 5000-char text, control character (`%0A`), non-numeric/negative/overflow limit, over-long cursor, bad lang and unknown parameter remain 400 (refused paths).
Fix: the injection text is now asserted separately: 200, empty items although a party (ELH1) exists in the company, and body without Exception/stack/Npgsql/ELH1. The remaining hostile inputs keep the 400/403/414 plus no-leak assertions. No assertion weakened.

## Production defect
None. Residual risk: inputs after the first in the loop (`scope=%00`, `x=1`, etc.) were never reached by the failing run; they are verified only by the next run.
