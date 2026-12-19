# Inherited protected changes on feature/batch-1-2-cloud (provenance record)

Status: record of an integration-process error, 2026-12-15. NOT an authorization. `main` is untouched; nothing here is authorized for `main`.

## What happened
Commit `bbe2d590a` ("validation(s6-delta8): delta-8 protected patch + 7 unregistered PG classes registry", a throwaway validation-branch commit, parent `e64a21788`) reached `feature/batch-1-2-cloud` through the merge of `claude/emergency-test-fix`, which was built on top of it (merges `7955ac3dd`, `11c68abf0`, `7badc74d2`). It therefore carries protected-path changes (Migrations SQL, `.github/workflows/backend.yml` registry, `CompanyRuntimePrivileges.cs`, schema derivation) onto the integration line without the owner's exact-hash authorization. Owner decision (2026-12-15): preserve the integration branch for now, do not revert disruptively, never merge an unauthorized protected change into `main`; reconcile exact hashes and provenance in the final authorization package.

The other protected-path commit ahead of `main`, `b5406f214` (CLAUDE.md and SESSION-ROTATION.md startup-consolidation patches), is owner-approved with hashes verified and is not part of this error.

## Files changed by bbe2d590a (protected-class entries first), sha256 at that commit
```
ef4a69b77392cbfa2a61b9fa1d5c35ff856c1001a381a9a8b9a223d4c0ec770d  .github/workflows/backend.yml
54224ae5a0fd42cf8d203792da325d1a4abaaebf4299c94fd17553a95071049e  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs
e640fd99d5b2225073526075c086a4632deba83a6bb58cde28e2523ccd267713  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.SupplierInvoiceClearing.cs
3776c6c6964cd04238cb63ef8db4c9484005f0603ff74d676d8ebc0b2fecbab9  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs
bb43eaf38fade7693d3c10bf56650dcc98285158491aadf22c6bf0e6c85daaa5  src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0076_company_supplier_invoice_clearing_register.sql
5177f79039bed3149a5b9e8541dd134aebe88878556f445ca01bf16a7b3bb3db  tests/integration/Hasm.Database.IntegrationTests/BranchTests.cs
8fd715926490a9317d29e3d854d62bdebbc54eb606f92a8a1ebd218e1d1768e8  tests/integration/Hasm.Database.IntegrationTests/ChartTests.cs
d171f34e1a28917522a3bdf3c2107d75101d36245ca17bb88519aded56adaec8  tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs
0e365225f8a2fed06d4017a02b28f046c87ff9df6d14bd2b1b73271875e4f683  tests/integration/Hasm.Database.IntegrationTests/CompanyConfigurationTests.cs
d2d9e8f91adc670ef5a4dafbab8942b5da4d7de70d626a50b9476122ed62df7b  tests/integration/Hasm.Database.IntegrationTests/CompanyProvisioningTests.cs
e533eb258d9786194558b02e5800a9739c621bff5b839d1440504a92232ba2fa  tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeIsolationTests.cs
bf4101e010bb543c30fe03080ce24f06f8c904c5482231a9a1cdc98848e90fe8  tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeTests.cs
983ed8d3cacd04eefe0dce30b284cb435ea88e4fbb3b470d56a950357379d09f  tests/integration/Hasm.Database.IntegrationTests/ExecutionIntegrityTests.cs
0256b28e01ad89bcf479c6637875925b9ae09e46027ae622502c9aa524354429  tests/integration/Hasm.Database.IntegrationTests/FiscalTests.cs
1e9c56668490b48e2caed1b13d7a02c35b3c2b6792243c4ef51af91b95a49f93  tests/integration/Hasm.Database.IntegrationTests/PurchaseFoundationTests.cs
03107c78b1bc4a03fd49cdf61dd6fe7838f830806691225a04fa6184c68147eb  tests/integration/Hasm.Database.IntegrationTests/ReceiptValuationTests.cs
93c9fc126a25ae9c43d651d4178b02023bfc3bdced8291b427f8037ea4d6dedb  tests/integration/Hasm.Database.IntegrationTests/SupplierInvoiceClearingRegisterCasesTests.cs
9dc21b6b36e83d8823c03f2c9375c4d81d6f67c9709b77e8822e718858eaeec9  tests/integration/Hasm.Database.IntegrationTests/SupplierInvoiceClearingRegisterTests.cs
2b4317ae6a2d39255c7760baf0d1c2885631fab7d29665132e89f2afa74146ce  tests/integration/Hasm.Database.IntegrationTests/WarehouseTests.cs
94ab62aadf1a8f191a1e18467ad921d2e03a5c810baff2ef979c91811b4e138b  tests/unit/Hasm.Infrastructure.Tests/CompanyConfigurationUnitTests.cs
e212def34c9c3f5eaa5afd7d6e789b6b4e7bb0eae76cd6a2c43595e309ab2498  tests/unit/Hasm.Infrastructure.Tests/CompanySchemaTests.cs
c9651252361c2c0b22a9367032a8ee082123c27d927072eabacd23db087fadbc  tests/unit/Hasm.Infrastructure.Tests/SupplierInvoiceClearingSchemaDerivationTests.cs
5b3bc095dcd0629e977a1629e8d0e45c7cd9ae050dd83336610130f1b6c4fbfc  tools/schema/company-0076-supplier-invoice-clearing-register.cjs
```

## Reconciliation rule for the final authorization package
Each protected-class file above is listed with its sha256 and must map to a hash in the r8 / S6 delta-8 authorization entry (0076 SQL `3e079def...`, generator, runtime privileges, schema derivation, registry lines). Anything that does not map is reverted or re-requested before the PR to `main`. The generator-exclusions patch (company-0028/0030/0046/0067/0073 `--check`) is part of the same package. Until the owner authorizes by exact hash, the integration branch is never merged into `main` as is.

## Hash comparison against the authorization candidate (validation/r8-run-a, which carries the r7/r8 delta-8 bytes)
| Protected file | integration head | r8-run-a (authorization candidate) | Status |
|---|---|---|---|
| Migrations/0076_company_supplier_invoice_clearing_register.sql | `bb43eaf38fade769...` | `3e079defbcf2c634...` | DIFFERS: integration holds the pre-cleanup delta-8 bytes; must be replaced by the authorized bytes (or the file removed) before any PR to `main` |
| tools/schema/company-0076-supplier-invoice-clearing-register.cjs | `5b3bc095dcd0...` | `692909d24d2f...` | DIFFERS: same treatment |
| .github/workflows/backend.yml | `ef4a69b77392...` | `da1562b2414f...` | DIFFERS: registry lines differ (r8 run branches carry the final registry; integration carries bbe2d590a's) |
| CompanyRuntimePrivileges.cs | `54224ae5a0fd...` | `54224ae5a0fd...` | MATCHES the candidate (still unauthorized for `main`) |

Pre-main action (Cloud lead, with the final authorization package): bring each differing file to the exact authorized bytes or revert it, then rerun the schema generator `--check` set and the registry verification. This is not done now so active development and validation are not disrupted.
