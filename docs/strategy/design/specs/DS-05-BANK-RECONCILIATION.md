# DS-05 Bank reconciliation (two screens: session workbench, statement import)

Instance of PP-12 (matching workbench, new interaction) in [../PAGE-PATTERNS.md](../PAGE-PATTERNS.md), row 4; pattern rules (staged selection, keyboard, 960x600 stacking) live there. Label: CONTRACT-DERIVED (`bank-reconciliation.md`, `bank-reconciliation-report.md`), derived, needs fidelity review. Nearest approved analogue: shell/table baseline only (G1 OPEN for the two-table workbench). Route status: `bank-reconciliation.md` base routes are documented; the REPORT route `bank-reconciliation-report.md` is NOT WIRED. Task: T-UI-004 (2 units). CLOSING stays blocked (N-320-2..5, V-37, unauthorized 0074): no Close control is rendered; a disabled "Close" with the reason is allowed only as a gated hint.

## 1. Screen A: statement import (per bank account)
Fields: bank account `Combobox` L, file chooser (CSV only, canonical format, <= 10 MiB), template link (canonical CSV example). Result panel: lines created / all duplicates (200 vs 201), `409 statement_file_already_imported` with the original import reference, `413`, `415`, `501 statement_source_store_not_configured` = gated panel. Tab-less (simple screen).

## 2. Screen B: reconciliation session workbench
Tabs (`Tabs`, form-level sections): "Matching" (default), "Difference", "Flags", "History". Keep Save-like actions in the sticky bar (Review) and the session identity (account, state open/reviewed/closed, opener, revision) visible from every tab.
Matching tab: two synchronized `DataTable`s: unmatched statement lines (left) and journal lines of the account (right); suggestions panel (`dateWindowDays` S 0..31 default 3, `maxGroupSize` XS 1..6 default 2, `allowPartial` checkbox default off) with Apply suggestion; manual match = select one statement line + one journal line + amount `M` (server rejects invalid) -> POST match; matched list below with Void action (confirmation = shared `ConfirmDialog`). 1920: side-by-side tables 50/50 + suggestions rail; 1366: suggestions behind a toggle; 960: tables stack as an accordion, selection state shown as a sticky bar "1 statement line, 1 journal line selected".
Difference tab: exact decimals per currency from `GET /difference`, with the statement closing balance and the unmatched totals; no client calculation.
Flags tab: list (default onlyOpen) with Acknowledge (note 1..500 chars `Fluid`, required).
History tab: matches, voids, review events from the session read.

## 3. Review action
`Review` needs `If-Match`; reviewer must differ from opener (409 `reviewer_not_independent` shown as explanation, not a generic error); after review the session is read-only (`session_reviewed`).

## 4. Acceptance (plus DS-00 A1-A11; multi-select grouped matches limited by `maxGroupSize`)
Selecting never changes data until Match/Apply is pressed; Void asks confirmation; 960x600 shows one row of each table and the Match button; difference always equals the server value (test with decimals 0.1+0.2 style values stays exact strings); both locales.
Traceability: SRS 10.x bank reconciliation, ROADMAP 3.20, slices 3.20 (LW-M12 M-B); V-37 and N-320-2..5 gate the close screen (not specified).
