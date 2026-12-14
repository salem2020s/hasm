# LW-M17 M-A (T-RPT-002): remaining operational reports, enumeration

Source: `docs/REPORTING-REQUIREMENTS.md` section 3A items 1-10, `docs/PHASE-3.23.md` slices (a)-(h), existing code and contracts.

| Req item | Report | State on this base | Evidence |
|---|---|---|---|
| 1 | Inventory movement | exists, wired, export | `StockBalanceEndpoints.cs:32,68-88` |
| 2 | Stocktaking and valuation | exists, wired, export | `stock-valuation-export.md:3` |
| 3 | Customer statement | route and document exist; production has no entry source (501) | `receivables-statement.md:17`; blocked by Q-PT-4 type registrations (Cloud) |
| 4 | Cash movement | merged (PHASE-3.23.md slice h) | |
| 5 | Invoice movement | LW-M14 functions (not wired) | `document-movement-report.md:3` |
| 6 | Daily transactions | LW-M14 functions (not wired) | `daily-transaction-report.md:3` |
| 7 | Profitability | NOT built; needs posted COGS and registered sales documents (D-214 closed, PHASE-3.23.md slice f BLOCKED), BATCH-1-PLAN 4.1 AFTER label | no code started |
| 8-10 | GL, trial balance, statements | wired | |
| - | Branch summary, cost-centre summary, tax report | wired with definitions in `OperationalReportDefinitions.cs` | |
| - | Open-items export | missing; delivered by M-B (`OpenItemsReportDocuments`) | |

Result: the only remaining 3.23 operational report is profitability (item 7); it is BLOCKED (gate and unregistered sales documents), recorded in NEEDS N-2. No definition file was added for open items: the export documents carry their own `ReportId` and no `ReportDefinition` was registered (registration is a shared list, Cloud).
Open question carried from PHASE-3.23.md: cost-centre roll-up of descendants (not Local's decision).
