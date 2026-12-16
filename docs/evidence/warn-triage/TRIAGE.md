# Build-warning triage (batch-1-2-cloud base f084c1ee8)

Scope: `Hasm.Api` (with `Hasm.Infrastructure`), clean build `--no-incremental`, and `Hasm.Infrastructure.Tests`.
No NoWarn, pragma, editorconfig or csproj change was made. The "419" in the backlog is not reproduced by this scope (Api + Infrastructure = 108 warnings, Infrastructure.Tests adds ~153 unique); the other test projects were not built.

## Hasm.Api / Hasm.Infrastructure (108 before, 106 after)

| Code | Count | Files | Classification |
|---|---|---|---|
| CS8604 | 106 lines in log (53 unique after) | `CompanyDatabase/CompanySchema.cs` (line 58), `SystemDatabase/SystemSchema.cs` (289): Concat of possibly-null maps (schema/migration generators); `BankReconciliation/BankReconciliationService.cs` (331, 361); `PrintTemplates/PrintTemplateService.cs` (162, 171); `Taxes/TaxConfigService.cs` (457); `Licensing/Identity/WindowsCngKeyStore.cs` (102) | risky / needs-judgment (schema, accounting, licensing; fix may change null behaviour) |
| CS9107 | 40 | primary-constructor parameter `code` captured and passed to base in ~40 services (Ledger, Inventory, Cash, Commercial, Parties, Taxes ...) | needs-judgment (changes capture semantics in accounting/inventory services; the fix is a design decision about the shared base) |
| CA1416 | 8 (16 log lines) | `Licensing/Identity/*`, `Diagnostics/SupportBundle.cs` (UnixCreateMode / Windows-only APIs) | risky (licensing/security, platform guards) |
| CS8629 | 2 | `Ledger/JournalService.cs` 487 (posting), `Taxes/TaxConfigService.cs` 504 | risky (accounting posting) |
| CS0618 | 2 | `PrintTextMetrics.cs`, `PdfReportRenderer.cs` (SkiaSharp `DrawShapedText` obsolete overload) | third-party API change; needs-judgment (alignment semantics) |
| CS8600 | 1 | `WindowsCngKeyStore.cs` 100 | risky (licensing) |
| CS9113 | 1 | `PrintLayoutEngine.Builder` unread `dict` | FIXED (private nested class, both call sites updated) |
| CS0649 | 1 | `ChartOfAccountsImportAdapter.Draft.Creates` never assigned or read | FIXED (removed unused field) |

## Hasm.Infrastructure.Tests (xUnit analyzers and nullable)

| Code | Before | After | Classification |
|---|---|---|---|
| xUnit2013 (`Assert.Equal(0/1, x.Count)`) | 58 | 0 | FIXED, mechanical (`Assert.Empty` / `Assert.Single`) |
| xUnit2029 (`Assert.Empty(x.Where(p))`) | 31 | 0 | FIXED (`Assert.DoesNotContain(x, p)`) |
| xUnit2000 (expected/actual swapped) | 9 | 0 | FIXED (arguments swapped, same equality) |
| xUnit2012 | 4 | 0 | FIXED (`Assert.DoesNotContain`) |
| xUnit2008 | 1 | 0 | FIXED (`Assert.DoesNotMatch`) |
| xUnit2031 | 1 | 0 | FIXED (`Assert.Single(x, pred)`) |
| CS0649 test `Port.Live` | 1 | 0 | FIXED (unused field) |
| xUnit1031 (blocking waits in tests) | 17 | 17 | needs-judgment (async conversion changes test timing/deadlock behaviour) |
| CA1416 | 19 | (platform APIs in tests) | risky (platform guards) |
| CS8631 / CS8601 / CS8602 / CS8618 / CS8604 | 10 | 10 | needs-judgment (test nullability design) |
| CS0649 `Copier.FailFor` | 1 | 1 | needs-judgment (test knob that is read but never set) |
| CS0618 `string.Copy` in AuditExportTests | 1 | 1 | needs-judgment (deliberate distinct-instance test) |

## Evidence
`Hasm.Infrastructure.Tests`: before 7685 passed / 0 failed / 0 skipped (total 7685); after 7685 / 0 / 0 (total 7685).
No PostgreSQL tests were run (Cloud policy: `scripts/test-pg/cloud-validate.sh` only).
