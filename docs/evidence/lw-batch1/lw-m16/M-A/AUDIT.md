# LW-M16 M-A contract-sufficiency audit (read-only)

Method: DS-01 registry rows (`docs/strategy/design/specs/DS-01-REPORT-REGISTRY.md` section 2) compared with the contract files in `docs/api-contracts/` and with the route registration in `src/backend/Hasm.Api/Program.cs:143-188` and `src/backend/Hasm.Api/Company/OperationalReportEndpoints.cs:31-37`. Checked: contract exists, status line, permission, refusal codes. Field-level column lists were not re-verified against every response type (NOT VERIFIED; done per slice).

| DS-01 unit | Contract | Contract status line | Registered in Program.cs | Finding |
|---|---|---|---|---|
| Branch / cost-centre summary, tax report | operational-reports.md:3 | WIRED | `MapHasmReportEndpoints` Program.cs:188 -> OperationalReportEndpoints.cs:34 | sufficient. No separate export permission (contract line 9). Startable when the lead names it |
| Stock valuation | stock-valuation-export.md:3 | WIRED | OperationalReportEndpoints.cs:35 | sufficient |
| Ageing / open items | cheques-receivables-read.md:3 | implemented | Program.cs:144 | DS-01 "UNCONFIRMED" resolves to WIRED. Both view permissions are in no preset (contract line 9): a UI user cannot reach it until Cloud grants. Gap G-1 |
| Receivables statement | receivables-statement.md:17 | route returns `501 statement_source_not_registered` in production | OperationalReportEndpoints.cs:36 | DS-01 "UNCONFIRMED" resolves to WIRED but GATED (PP-10 gated state mandatory). Gap G-2: no statement source registered |
| Cheque register report | cheque-report.md | see file | OperationalReportEndpoints.cs:37 | WIRED; sufficient |
| Aggregation trial balance | aggregation.md | contract line 25 "no UI" | Program.cs:178 | WIRED route; refusal list is long (aggregation.md:10); sufficient |
| Document movement | document-movement-report.md:3 | NOT WIRED | not found | contract complete; export boundary is temporary (line 31). Gap G-3 wiring |
| Daily transactions | daily-transaction-report.md:3 | NOT WIRED | not found | as above (line 27). Gap G-3 |
| Bank reconciliation report | bank-reconciliation-report.md | not re-read | route group not found in the report map | Gap G-3 (wiring) |
| Tracking balances / expiry / trace | tracking-reports.md | not re-read | not found | Gap G-3 |
| Numbering continuity | numbering-register.md:3 | NOT WIRED | not found | permission `company.numbering.view` temporary (line 26). Gap G-3 |
| Document flow | document-flow.md | not re-read | not found | Gap G-3 |
| Commercial reconciliation | commercial-reconciliation.md | - | Program.cs:185 | WIRED (DS-01 says NOT WIRED: stale). Gap G-4 documentation drift |
| Inter-branch clearing balance | inter-branch-clearing-balance.md | blocked by owner P11 | Program.cs:187 | WIRED route, mapping not configured state expected |

## Gaps for CLOUD-REQUESTS.md
- G-1 ageing and open-items permissions are in no preset role.
- G-2 statement source not registered: the UI can only show the gated state.
- G-3 STALE (refresh 2026-12-15, R-2): the LW-M14 report routes ARE wired on the refreshed base (C1b/D-638) with export gates `company.documentreports.export`, `company.numbering.export`, `company.reconciliation.export`; the table rows above marked NOT WIRED predate it and are re-audited in lw-m16/REAUDIT-2026-12-15.md. Superseded text: report routes not wired (movement, daily, bank-reconciliation report, tracking, numbering register, document flow): slices there may only be tested with mocks.
- G-4 DS-01 rows for commercial reconciliation, inter-branch balance, ageing, statement and cheque report carry stale status text.
- G-5 No registered view ids or launcher entries (SP-1, SP-3) and no LEAD-UNLOCK naming a screen exists, so no slice (M-B onward) starts.
