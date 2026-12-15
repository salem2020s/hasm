# D-214 test-only composition (CU-6 step 1, D-644)

Status: helper and unit tests delivered; PostgreSQL facts NOT RUN here. No production gate is opened; no `src/`, protected file, migration or SQL is changed.

## What exists

`tests/support/Hasm.D214TestComposition` (namespace `Hasm.TestSupport.D214`), referenced only by `tests/unit/Hasm.Infrastructure.Tests` and `tests/integration/Hasm.Database.IntegrationTests`.

| Gate (explicit name) | How it is opened | Where |
|---|---|---|
| `D214Gate.CashPosting` | `OpenCashPostingAsync(ownerConnection)` inserts both review rows (kind 1 accounting, kind 2 security) into the cash posting review table, the only way the code and PostgreSQL recognise the gate as open | owner connection of a disposable cluster only |
| `D214Gate.CommercialCogsClearing` | `OpenCogsClearing()` returns `new CommercialClearingOptions(ClearingEnabled: true)` | passed by the test to a service it constructs (or test host override); `CommercialClearingOptions.Production` is never mutated |

Safety properties: the enum is exclusive (no flags, no "All"); the cash opener throws before any connection attempt unless the host is loopback and the port is exactly 5433; the project is `IsPackable=false`, `IsPublishable=false`, references only `Hasm.Infrastructure`.

No test-only opening exists (compile-time constant or per-call input in `src/`; opening would need a `src/` change): `InvoiceRoundingTolerance.Enabled` (D-472). CORRECTION (independent review cu6 L-1): the judge's reconciliation and the separate-delivery recognition CAN be opened by test composition through the public constructor inputs `reconcileSeparateInvoices` and `recognizeSeparateDeliveries` of `CommercialRevenueAccountingEffect` (existing tests use them); production registers neither, so the production default stays closed. Listed in `D214TestComposition.GatesWithoutTestOpening`.

## What pins isolation (`D214TestCompositionIsolationTests`, unit, no database)

- no file under `src/` (cs, csproj, props, targets, json; includes `Program.cs`) mentions the helper, its namespace or `D214Gate`;
- only projects under `tests/` reference the helper project; the helper references nothing but Infrastructure;
- production composition keeps closed: `CommercialClearingOptions.Production` false, the single API registration is `.Production`, no source enables the flag; `InvoiceRoundingTolerance` closed; no production code inserts the review rows; both cash posting services check `CashPostingGate.IsOpenAsync`;
- the helper refuses non-loopback hosts and port 5432.

The default-closed behaviour of the cash gate at database level (refusal `NotEnabled` with no rows) is already covered by existing PostgreSQL classes (`CashVoucherPostingTests`, `CashTransferPostingTests`); those were NOT RUN for CU-6.

## Prerequisites that REMAIN (not given here)

For every gate, before it may be opened anywhere outside a disposable test cluster: (1) the independent accounting review AND the independent security review, recorded and bound to the exact head; (2) the owner's explicit instruction for that gate (DP-11, Q-ACC-001); (3) the evidence chain `T-CASH-002 > T-ACC-001 > ... > T-ACC-008`; (4) the PA-3 company 0081 guard and renumbered hashes before reversal paths are exercised. This helper satisfies none of them and is not evidence for any.

## What Local may use it for

Writing and running (through `scripts/test-pg/local-pg-test.sh`, loopback 5433 only) LW-M28/M29 and posting QA tests that need a posting-enabled disposable company: call `OpenCashPostingAsync` on the owner connection, or pass `OpenCogsClearing()` to a test-constructed service, one named gate per test. Results are LOCAL EVIDENCE only and never demonstrate that a gate is approved. Local must not: reference the helper from `src/`, `Program.cs` or any non-test project; add gates or loosen the port/loopback check (Cloud change); open gates in a shared or non-5433 database; claim M28/M29 delivery before items (1)-(4) above exist.
