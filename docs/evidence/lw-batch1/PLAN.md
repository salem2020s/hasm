# LW-BATCH1 PLAN (one section per milestone)

Source of truth: `docs/local-worker/ASSIGNMENT-LW-BATCH1.md` section 5 (read per milestone when reached), `ASSIGNMENT-LW-M15.md` for M15.
Selection rule: next step of current milestone, else lowest dependency-ready Wave A (M15,16,17,18,19,20), then B, C, D, then alternates.
Pre-implementation audit table is added to each milestone section when it starts.

## LW-M15 (Wave A, T-ADM-004, gate: none)
Steps M-A conventions + conformance harness (docs/api-reference/{README,CONVENTIONS,TEMPLATE}.md, tests Lw15 parser + conformance), M-B ledger, M-C cash, M-D inventory, M-E parties/pricing/tax, M-F commercial, M-G imports/attachments/documents, M-H company/access/personal, M-I Hasm.Admin CLI reference + conformance, M-J permissions.md, error-codes.md, consolidation. Reserve R-1, R-3, R-2.
Files: docs/api-reference/**, docs/admin-guide/*, tests/**/Lw15/*. Tests: parser unit >=12 cases, API conformance, CLI conformance, permission conformance.
Done: all steps DONE or NEEDS; validation steps 1-3 (no PG, no frontend). Risk: size (~400 routes); document by group, machine-checked rows.

## LW-M16 (Wave A/C, UI reports T-UI-002)
M-A contract-sufficiency audit (read-only; gaps to CLOUD-REQUESTS.md), then one slice per report screen when its contract is on base AND lead names it (unlock). Needs P-27/P-25 for completion. Gate for slices: lead naming screens (LEAD-UNLOCK) -> none recorded yet.

## LW-M17 (Wave A) T-RPT-002, T-AR-004, T-ADM-005, T-CDF-004
M-A remaining operational reports, M-B ageing/statement export remainder, M-C diagnostics/operations, M-D notification settings. Inert unmapped code in Api/LocalWork; request files; PG classes via fixed entry.

## LW-M18 (Wave A) T-QA-003 (M-B gated by Q-QA-004 unlock), T-CDF-005 (M-A enumeration), T-ACC-010 Local part (M-C)

## LW-M19 (Wave A code only) T-MIG-001, T-FX-001, T-INV-003: code against ports + migration requests; no PG classes until schema.

## LW-M20 (Wave A QA M-A..M-D; Linux M-E..M-G only after LEAD-UNLOCK Q-LNX-001/002)

## LW-M21..M25 (Wave B): gated on Cloud C0/C1/C2/C3 prerequisites; verify in base before starting (migrations 0077+, permission catalog, wiring). Record in NEEDS.md if absent.

## LW-M26, LW-M27 (Wave C UI): per screen, when backend package on base and SP items exist/fallbacks.

## LW-M28 (Wave D): after C4 gates; fixtures only before.
## LW-M29 (Wave D): per task only on lead's instruction.

Validation per delivery: master section 3 item 5.
