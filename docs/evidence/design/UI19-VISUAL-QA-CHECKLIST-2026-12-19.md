# UI-19 sprint: consolidated real-browser and Windows Preview validation checklist (Cloud, 2026-12-19)

All items below have unit/component (jsdom) evidence only. Nothing was verified in a real browser, real backend or native Windows/Tauri (no browsers are installed in the Cloud sandbox). Each row needs: AR RTL + EN LTR, 1920x1080 / 1366x768 / 960x600, and Windows scaling 100/125/150 % for the shell rows. Do not close design-fidelity gates (G1) from this list.

| QA | What to look at | Expected result |
|---|---|---|
| QA-036 | Report Center: open every card (Balance Sheet, P&L, Trading, Trial Balance, General Ledger/account statement), refresh, Back | each opens its own tab; refresh and Back keep it |
| QA-016 | Sidebar hover, pin, leave pointer, keyboard, direct URL, RTL | hover group closes ~0.4 s after leaving; pinned/focused stays; active item visible and its group open |
| QA-041 | Settings nav entry and metric cards | gear, not sun |
| QA-014/QA-005 | Header: company name states (loading, none, selection required, long name), bell beside it, no badge at 0, switch company, phone width | correct text; ellipsis + tooltip; count of the ACTIVE company only |
| QA-011 | Status bar | real version/build/channel after Local H-1, otherwise "unavailable" |
| QA-023 | Information/learning panels, journal grid, totals, dialogs with large AR/EN amounts at narrow widths | amounts never split across lines, no clipped digits |
| QA-021 | Amount fields (journal, adopted screens): paste "1,234.50", Arabic-Indic digits, negatives, over-precision | emitted value exact; display grouped; refusals clear |
| QA-018 | Date fields: company format shown (yyyy-MM-dd, dd/MM/yyyy, MM/dd/yyyy), calendar button, typed entry, invalid dates | ISO stored; the native picker's own text follows the OS locale (documented limit) |
| QA-019 | Right (learning/information) panel splitter: drag, arrows, Home/End, double-click and Esc reset, RTL, narrow window; removed slider | resizable and reachable at 960x600 |
| QA-013/QA-006 | Arabic text +1 px steps: labels, tables, tooltips, info panels; mixed AR/EN; dots legibility | readable, no clipped controls, no layout break, geometry specs still pass |
| QA-033 | P&L, Trading, Balance Sheet with Hide zero rows, with and without comparison | empty groups gone; totals/headers with activity kept |
| QA-034 | Back from ledger, statements, cash movement, report screens | returns to the actual caller |
| QA-027 | Account statement account selector: type code/name, Arabic variants, keyboard | filtered, hierarchy hint, no free text |
| QA-025 | Aggregation date fields | invalid/inverted ranges refused locally |
| Q-L34 | Title above tabs, picker replacements, file-control labels | per audit |
| e2e specs | `e2e-qa/calculatorUnified.spec.ts`, `e2e-qa/toolColumn.spec.ts` (updated for the splitter, never run) | pass in CI |
| QA-037 | Journal reverse dialog (original entry card, swapped-sides preview, date edit) AR/EN, long descriptions, 960x600 | fits, scrolls inside the dialog, no clipping |
| QA-039 | New adjustment entry: title, original card + link, suggested description, posted details | as specified |
| QA-024 / QA-S03 | Info panel total labels per state; unbalanced journal explanation with exact difference | wording per state; difference exact |
| QA-020 | History/approval tables show names or "Unavailable user" | no raw ids |
| QA-040 | Parent-account statement: posting-account column and header | each row identifies the child account |
| QA-007 | Import wizard: choose file then CANCEL the real OS chooser (Windows WebView2 and browser) | wizard stays open, step and data kept |
| QA-012 | Import wizard and attachments: localized file button and label, keyboard | no English native text |
| QA-008 / QA-010 | Note editor Back with/without unsaved text; internal navigation with a dirty form in the desktop app | in-app Stay/Discard, never a browser-style prompt (owner to give a repro if it still appears) |
| QA-S02 | Chart template dialog preview and explicit Apply | nothing applied before Apply |
| QA-019 tables | Column resizing on ledger, statements, report tables (drag, keyboard, RTL, reset) | (appended after the table-resizing review) |
| QA-033 / H-4 | P&L, Balance sheet, Trading account, Trial balance: Hide zero rows OFF, ON, OFF on the same result | ON hides all-zero rows, empty groups with zero subtotals and bare headers above them; keeps rows with nonzero current/comparative/debit/credit and the grand totals; OFF restores the same rows; net profit and total assets unchanged; print preview matches the screen |
| QA-005 | Header bell beside the company name: 0, 1, many unread, mark read, switch company | count appears without any preference, no numeral at 0, bell stays, no previous company count after switching, AR RTL and EN LTR |
| QA-018 | Journal, cash vouchers, cash transfers date fields (still native until adopted) and every adopted screen | company format shown, ISO stored, Dec 4 never read as April 12 |
| QA-021 | Same amount in editor, after save and in totals | one consistent display; FX rate keeps its precision |
| QA-006 | Arabic sample at Windows 100/125/150 percent scaling | font comparison with a licensed alternative is NOT done yet; dots legible at actual size |
