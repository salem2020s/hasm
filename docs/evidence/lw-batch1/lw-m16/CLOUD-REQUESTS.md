# LW-M16 requests for Cloud or the lead

Source: `docs/evidence/lw-batch1/lw-m16/M-A/AUDIT.md`.

| # | kind | request |
|---|---|---|
| C-1 | permissions | `company.receivables.view` and `company.cheques.view` are in no preset role (cheques-receivables-read.md:9): the ageing and cheque screens are unreachable for a normal user until Cloud grants. |
| C-2 | gated | Statement route answers `501 statement_source_not_registered` in production (receivables-statement.md:17): the UI can only render the gated state until a source is registered. |
| C-3 | wiring | Not mapped: document movement, daily transactions, bank-reconciliation report, tracking reports, numbering register, document flow. Slices use mocks only until wired. |
| C-4 | documentation drift | DS-01 section 2 status cells for commercial reconciliation, inter-branch balance, ageing, statement and cheque report are stale or UNCONFIRMED (see audit table). |
| C-5 | unlock | No `LEAD-UNLOCK` naming a report screen exists; M-B onward does not start (recorded in STATE.md). SP-1 and SP-3 registrations are also needed before wiring. |
