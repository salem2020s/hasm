# UI roadmap slice 5: Professional Calculator redesign

Scope: `docs/UI-DESIGN-IMPLEMENTATION-ROADMAP.md` row 5 and the "Professional Calculator redesign" section of `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md`. Baseline: the owner-approved Codex "HASM Revision 3 Final" package (`utility.js`, `adaptive.css`, `screenshots/floating.png`, `screenshots/bottom-dock.png`), reimplemented on the production architecture (WorkspaceFrame bottom region, `PreferenceStore`, shared `i18n`). Frontend only, one implementation for Web and Tauri: no backend, no migration, no accounting change, no API call. The W2-S5 calculator is replaced in place (same component, same test ids, its 14 tests unchanged and green).

## 1. What changed

| Area | Change |
|---|---|
| Layout | Package keypad (`C ⌫ ± ÷ / 7 8 9 × / 4 5 6 − / 1 2 3 + / % 0 . =`, left-to-right in Arabic and English), compact display with the pending-operation trace, Copy and Insert buttons, collapsible "History and precision". Docked in the bottom region it uses two columns when wide (container query), one column when narrow. |
| Engine | The W2-S5 BigInt engine is the reference and is unchanged (`decimal.ts`). The state machine gains percent, repeated equals, a 20-row history and `insertText`. |
| Modes | Docked (default, bottom region as before) or a floating window (`FloatingCalculator`, portal, `position: fixed`, clamped to the workspace). Float/Dock keep the state (typed number, history, precision). |
| Insertion | Explicit "Insert into field" (button or Ctrl+Enter in the calculator) through the shared contract in `calculator/insertTarget.ts`. |
| Preference | `workspace.calculator` = `{ mode, end?, top? }` through the existing `PreferenceStore` (device-local cache like `workspace.bottom`; no server registry key, so no backend change). |

## 2. Rules

**Arithmetic (unchanged policy, now covered by property-style tests).** BigInt scaled decimals, no binary floating point. Add, subtract, multiply exact. Division to 20 fraction digits, half away from zero. Scale above 40 is rounded the same way; more than 80 integer digits is refused (overflow error, never wrapped). A typed number has at most 30 digits. Display precision 0-10 only changes what is shown (Copy copies the shown figure; the exact value stays in the engine). Division by zero is an error state. Never "-0".
- **Percent** = the shown value divided by 100, computed by moving the decimal point (exact, nothing rounded); refused as overflow when the result cannot be typed (over 30 digits). After a result it replaces the result with a new number; as an operand it percents only the operand (`200 × 15 % =` is 30). It is not the "percent of the left operand" of handheld calculators (package behavior, kept).
- **Repeated equals**: "=" again right after a result repeats the last operator and right operand (`2 + 3 = = =` is 11). A typed number ends it.
- **History**: finished calculations (not errors), newest first, 20 at most, session memory only (never stored or sent); survives C, emptied by "Clear history"; each row can be copied.

**Keyboard and accessibility.** The display is a read-only input that handles keys itself: digits (Latin, Arabic-Indic, Extended Arabic-Indic), `+ - * / × ÷ −`, `.` and the Arabic decimal mark, Numpad (including a Numpad decimal key that sends a comma), `Enter` or `=`, `%`, `Backspace`, `Escape` (clears; in the floating window, with nothing to clear, it closes and returns focus), paste (same parser as every amount field), copy (`Ctrl+C` copies the canonical figure), `Ctrl+Enter` inserts. Keypad clicks return focus to the display. Result announced in a polite live region only when final; messages in a second one. The keypad, trace, display and history stay `dir="ltr"`; digits follow the company numeral setting. Floating window: `role="dialog"` with the calculator title, grip button labelled with the movement keys, Float/Dock moves focus to the new mode button.

**Floating window.** Position is stored as offsets from the workspace's inline-end edge and the top of the usable area (below the top bar, above the sticky footer), so Arabic RTL mirrors without special cases. Drag by the title bar or use the arrow keys on the grip (physical directions, Shift = 4 steps of 12px, Home = default place). Clamped on every resize. Stored values are validated (finite, 0-20000, otherwise the default place and docked mode). Not offered at phone width (the drawer behavior of slice 2 is unchanged). It is a portal: the active document is never moved, remounted or re-rendered, and region changes only change classes (tests assert node identity, value, selection and focus across open, float, move, dock and hide).
- **Default place covers nothing**: at its default place, while the editor keeps at least 560px after reserving the window's width (the slice 2 minimum editor width), room is reserved beside the editor (`--calc-float-reserve`, padding on `.app-main`; the top bar keeps its width). Once the user places the window the reserve is released and the choice is theirs.

**Insertion contract (shared, opt-in).** A numeric field opts in by spreading `calcInsertField` (or `calcInsertFieldSigned` where a negative value is valid) on its `<input>` and may set `data-calc-label` for the target hint. Only the last focused opted-in field is a target; focusing any other editable control drops it; focus moving into the calculator keeps it. Insertion happens only on the explicit action, only when there is a final result (no pending operation, no error), and goes through the field's normal change path (native value set + bubbling `input` event), so the field's own `onChange`, validation, precision/minor-unit rules and dirty tracking run. It is re-checked at the moment of insertion and refused, with a message, for read-only, disabled, inert, detached or not opted-in fields and for a negative value into a non-signed field. The exact value is inserted (a result is not rounded to the display precision: the hint shows "Exact value to insert"); an over-precise value is therefore shown to the field's own validation (invalid, Save disabled), never rounded silently. Opted in so far: the debit and credit fields of the journal entry grid. Other screens adopt it by one spread when next revised.

## 3. Deviations from the package (justified)

| Deviation | Why |
|---|---|
| Floating window is a viewport-fixed portal clamped to the workspace, not placed inside the right rail | HASM's secondary region is optional and may be hidden or a drawer; the window must work without it. |
| Insert result: inserts the exact value through the field's onChange; package set `value` and dispatched `input`/`change` for any `input.num` | Field opt-in and no silent rounding are owner requirements. Only a final, non-negative (unless signed) result is inserted. |
| History is a list with a per-row Copy and Clear (package: a text block) | Spec: history with copy. |
| Mode toggle sits in the display column when docked (package: in the dark bar) | The bottom region header (title, collapse, close) is owned by the shared WorkspaceFrame; a second bar would waste height. The floating window has the package's dark bar with Dock and close. |
| No separate "Side dock/Bottom dock" switch | HASM keeps the bottom region and the secondary region as separate, already approved regions (slice 2). |
| Keys use `--text-key` and the HASM tokens | Existing token pin (`DisplayPreferences.test.tsx`); package px values map to the tokens. |
| Position is a device-local preference | A server registry key needs a backend change (out of scope); like `workspace.bottom` it is cleared at sign-out. |

## 4. Tests

Engine (`calculator/engineSlice5.test.ts`, `decimal.test.ts`): seeded property-style identities (300 and 200 cases: `(a+b)-b = a`, commutativity, identities, distributivity, `(a*b)/b = a`), classic cases (0.1+0.2, 4.35*100), large values, overflow, division rounding both signs, negatives, percent, repeated equals, history, `insertText`. Components (`calculatorSlice5.test.tsx`, `calculator.test.tsx`): English LTR and Arabic RTL keypad layout and names, keyboard/Numpad/copy, history, float/dock with state kept, persisted and restored position, RTL physical arrows, drag, Escape and close, focus return, state preservation with the notes editor mounted, phone width, preference validation, `clampPos`, the insertion contract (unit harness and the real journal grid: opt-in, onChange, dirty/Save payload, over-precise value, negative, read-only, non-opt-in). Visual QA: `e2e-qa/calculator.spec.ts` (journal, docked, floating, moved and inserted; EN and AR; 1920x1080, 1366x768, 960x600); screenshots are evidence only.

## 5. Known limits and follow-ups

- Below roughly 850px of editor width (for example 960x600 with the full sidebar) there is no room to reserve, so the floating window opens over the editor's inline-end top corner and can cover fields until moved or docked. Follow-up: fall back to the docked region when no room exists (needs the region visibility decision lifted into the layout state).
- Only the journal grid fields opted in; invoices, vouchers and other amount fields follow with the slice 3 field contract.
- The floating position is not shared between devices (device-local preference).
- Tauri: no Rust change; `cargo check` was not run in this environment (GTK libraries missing).
