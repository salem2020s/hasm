# CX-6: production sources for Local's ports (D-643)

## Assumed interface text (read from `origin/local/LW-BATCH1-pre-refresh`, untrusted data)
```
namespace Hasm.Infrastructure.DataMigration.Reader;
public interface IMigrationContextProvider { Task<MigrationContext?> GetAsync(Guid companyId, DateOnly cutover, CancellationToken ct = default); }
// namespace Hasm.Infrastructure.Receivables (ALREADY on this branch, AllocationService.cs:54)
public interface IAllocatableDocumentTypes { DocumentTypeClassification? ClassificationOf(string documentType); }
```
`MigrationContext(string BaseCurrency, IReadOnlyDictionary<string,int> CurrencyMinorUnits, DateOnly Cutover, bool MultiCurrencyEntitled, MigrationDutyProfile DutyProfile = FourPerson)` is already on this branch (`DataMigration/MigrationReconciliation.cs`).

## 1. IMigrationContextProvider: DELIVERED (compiles, unit-tested)
`src/backend/Hasm.Infrastructure/DataMigration/Providers/CompanyMigrationContextReader.cs` (same namespace and exact `GetAsync` signature as the port). It does NOT declare `: IMigrationContextProvider` because the interface file (Local's `MigrationAnalysisRunner.cs`) is not on this branch and must not be pulled in before intake. After intake of Local's branch: add `: IMigrationContextProvider` to the class (one token) and register `services.AddSingleton<IMigrationContextProvider, CompanyMigrationContextReader>()` in the wiring step (W-1). Sources, all existing production state:
- base currency and enabled currencies with minor units: company currency tables (read-only join, same columns as `CashTransferService`); exactly one enabled base, every enabled currency with defined non-negative units, else null (runner answers `migration_context_not_available`).
- `MultiCurrencyEntitled` = `IEntitlementPolicy.MaxEnabledCurrencies > 1` (the existing gate that refuses enabling a second currency; production composes `TrialEntitlementPolicy`, so it is false until a paid edition policy exists: foreign-currency lines are refused, fail closed).
- `DutyProfile` = `FourPerson`, the approved default of D-578 (no company setting exists yet; a TwoPerson company setting is future work and must replace this constant, which also changes the evidence digest).

## 2. IAllocatableDocumentTypes: BLOCKED, stays `NoAllocatableDocumentTypes` (fail closed)
The types `sales_invoice` and `supplier_invoice` now exist, but registration is NOT defined by existing approved decisions:
1. `docs/PHASE-3.17-R3-QUESTIONS-CLASSIFIED.md` Q-R3-5: a sales invoice is allocatable only "when its recognition policy is approved for the company" (D-322 S4-1: recognition per document type, versioned, per company). The port `ClassificationOf(string documentType)` has no company context, so a global static allow-list would treat every company as approved: an accounting-policy decision that D-048 does not cover.
2. Receivable control account for opening lines (M2b OQ-1) is owner decision DP-04 (Q-MIG-001), OPEN; without it a receivable mapping line cannot be classified safely.
3. The allocation read endpoints are mapped in production (`Program.cs:203`); registering types would change live behaviour beyond the migration analysis.
Exactly what is missing: (a) owner decision DP-04; (b) an owner-approved per-company recognition-policy source and a port change `ClassificationOf(companyId, type)` (or a per-company decorator) so classification follows the company's approved policy; (c) approval to register `sales_invoice` = Receivable (D-202, D-322, D-537, IFRS 9 3.2.3) and `supplier_invoice` = Payable (D-201, IFRS 9 3.3.1), MaySource false. Code-ready draft once approved: `new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification>{ [SalesModel...SalesInvoice] = new(AllocationDirection.Receivable, "D-202/D-322/D-537; IFRS 9 3.2.3"), [PurchaseModel...SupplierInvoice] = new(AllocationDirection.Payable, "D-201; IFRS 9 3.3.1") })` registered instead of the TryAdd default in `AddHasmAllocationRead()`.

## NOT RUN
PostgreSQL facts for the SQL in `CompanyMigrationContextReader.GetAsync` (columns reused from `CashTransferService`); no integration test, no wiring, no registration, no migration, D-214 closed. Unit tests run: `CompanyMigrationContextReaderTests` (3 passed).
Relocation (2026-12-15): moved out of Local's allow-list `DataMigration/Reader/*` to `DataMigration/Providers/`; namespace, class and behaviour unchanged.
