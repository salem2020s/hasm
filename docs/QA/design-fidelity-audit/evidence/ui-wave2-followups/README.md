# UI Wave 2 follow-ups (L-8, L-10, L-11)

Source/mock-API evidence (Chromium 1243 through the local shim, `--workers 1 --trace off`); no real-backend or native evidence. Hosted CI stays authoritative.

## L-8 field-role audit (G6), `apps/web/src/fieldRoleEligibility.test.ts`
Detection moved from regexes to a parsed syntax tree (rolldown/oxc `parseAst`; the TypeScript 7 package has no JS compiler API). Only real attributes of the element count: a `size` prop with a non-empty value (Field), a `fieldSizeAttrs(x)` spread with x not undefined/null, a literal non-empty `data-field-size` (div.field). `data-size`, `size={undefined|null|""}`, bare `size`, unknown spreads and child-element roles no longer count; `className` may be at any position, in string, template, conditional or multi-line form.

| | before (regex) | after (AST) |
|---|---|---|
| unroled `Field` (registered) | 13 | 13 |
| unroled `div.field` (registered, incl. ListToolbar 1) | 14 | 15 |
| total register | 27 | 28 |

Newly found: `PinnedCommandsDialog.tsx` (1 checkbox row per candidate, `key` came before `className`, so the old scan never saw it). It is a checkbox row with no value width, registered with that reason like the other checkbox rows; no role invented, no screen size changed. The whole app was scanned: no other difference.
Tests: 5 (was 3); 17 negative controls (data-size, undefined/null/empty/bare size, fieldSizeAttrs(undefined), child-only roles, other classes/elements) and 12 positive controls (attribute order, multi-line, template/conditional class, spread anywhere, dynamic size, siblings).

## L-10 sealed card-layout CSS (`apps/web/src/app.css`)
The two bands (lines wrapper 27..42.9 rem all documents; 42.9..47.85 rem sealed documents) cannot share rule bodies: container-query conditions cannot use custom properties and a style-query gate is not baseline in every engine, so the thresholds and the `.commercial-lines-sealed` gate stay. What is shared now is the one value that was repeated: the card-row column list, `--commercial-card-columns` on `.commercial-lines-wrap`, used by both bands. Honest scope: this removes the duplicated literal, not the 15 declarations; a fuller dedupe needs style container queries or a second class on the wrapper and is left as a design/technical decision.
Proof of unchanged geometry: new `e2e-qa/sealedCardGeometry.spec.ts` dumps every table/row/cell/label/button/input box (x, y, width, height, display) of the sealed lines wrapper at 12 widths (560, 640, 700, 760, 800, 860, 900, 960, 1000, 1100, 1366, 1920; wrapper 33.0 to 103.0 rem, covering both bands and the table layout), EN and AR, with and without the calculator docked: 1344 boxes. Before and after JSON files are byte-identical (`cmp`, 4 of 4 files). Existing specs after the change: `sealedSummary` + `workbookCommercial` (AR+EN, 960x600/1366x768/1920x1080) + the new probe: 36 passed; `e2e-geometry` 24 passed.
Screenshot (opened and inspected): `sealed-card-en-960x600-after.png`: the sealed card row (Item/Unit, Quantity/Line net, Remove) is intact and nothing is clipped.

## L-11 (tracker only)
Row `L11-QTY` added to `docs/UI-UX-MODERNIZATION-BATCH.md` (OPEN, owner slice: commercial document layout slice; acceptance: quantity >= S-role minimum or a documented adaptive exception approved by the design owner). Geometry not changed.
