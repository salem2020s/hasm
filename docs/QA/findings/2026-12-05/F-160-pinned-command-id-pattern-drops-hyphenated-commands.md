# F-160: Pinned-command id pattern rejects every hyphenated command id, so 20 palette commands cannot be pinned

- Finding ID: F-160
- Severity: Medium
- Classification: Confirmed defect
- Area: Revision 5 (R5-4a pinned commands / command registry), frontend, area 3
- Source commit: 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/frontend/apps/web/src/quickAccess/model.ts:11` (`const ID = /^[a-z][a-z0-9.]{0,39}$/;`) and `:19` (`readPins` filters with `ID.test(x)`)
- `src/frontend/apps/web/src/commands/registry.ts:32` (`ID_PATTERN = /^[a-z][a-z0-9]*(\.[a-z][a-z0-9-]*)+$/`, hyphen allowed)
- `src/frontend/apps/web/src/commands/navigationCommands.ts:10-44` (ids such as `go.cash-accounts`, `go.fiscal-years`, `go.stock-documents`)
- `src/frontend/apps/web/src/commands/screenCommands.ts` / `fileCommands.ts` (no hyphen there)
- `src/frontend/apps/web/src/quickAccess/usePins.ts:12` (`save` -> `setRaw` -> `effectivePins(raw)` -> `readPins`)

## Evidence
The registry (the single source of command ids) accepts hyphens in the part after the first dot:
```
registry.ts:32  const ID_PATTERN = /^[a-z][a-z0-9]*(\.[a-z][a-z0-9-]*)+$/;
```
The pinned-commands reader accepts only `[a-z0-9.]`:
```
model.ts:11  const ID = /^[a-z][a-z0-9.]{0,39}$/;
model.ts:19  for (const x of o.ids) if (typeof x === "string" && ID.test(x) && !out.includes(x)) out.push(x);
```
`node -e` check: `ID.test("go.cash-accounts") === false`, `ID.test("go.journal") === true`. A grep of `id: "...-..."` across `commands/*Commands.ts` finds 20 hyphenated ids (`go.cash-accounts`, `go.fiscal-years`, `go.exchange-rates`, `go.cost-centers`, `go.cost-center-policies`, `go.party-roles`, `go.attachment-retention`, `go.fiscal-closing`, `go.approval-policies`, `go.flow-mode`, `go.mfa-policy`, `go.party-proposals`, `go.cash-vouchers`, `go.cash-movement`, `go.cash-transfers`, `go.report-center`, `go.statement-mapping`, `go.stock-documents`, `go.stock-balances`, `go.negative-stock`).
`PinnedCommandsDialog.tsx:47-48` offers every available command (including these) as a tick box and `onSave([...sel, ...hidden])` stores the ids, but `usePins.save` immediately re-derives `pins` through `effectivePins(raw)` -> `readPins`, which discards them. The existing test (`quickAccess/quickAccessModel.test.ts:10`) only feeds `go.journal`, `view.info`, junk and duplicates, so the mismatch is not covered.

## Impact
A user can tick e.g. "Cash vouchers" or "Stock documents" in the "Customize pinned commands" dialog, press Save, and the pin silently vanishes (never shown first in the palette, no error). 20 of the 35 navigation commands (the large majority of module screens) cannot be pinned at all, contradicting the R5-4a / D-428 description that any command visible to the user can be pinned. Presentation only (no authorization or data effect), hence Medium rather than High.

## Recommended action
Align the two patterns (reuse the registry's exported `ID_PATTERN` or widen `model.ts` `ID` to `[a-z0-9.-]`, keeping the length cap), and add a parity test: every id in `listCommands(APP_COMMANDS)` must survive `readPins({v:1, ids:[id]})`.

## Owner approval required
No. Routine frontend defect fix under D-048; no accounting, security, schema or protected-file change.

## Confidence
High (both regexes and the call path read; regex behaviour confirmed with node).

## Proposed verification tests
- Unit: for every registered command id, `readPins({ v: 1, ids: [id] })` returns `[id]`.
- Component: open the pin dialog, tick `qa-opt-go-cash-accounts`, save, assert the palette lists "Cash accounts" in the pinned group after re-render and after a reload from the preference store.

## Duplicate check
Searched docs/DECISIONS.md, INTEGRATION-STATUS.md, RESTART-HANDOFF.md, OWNER-DECISION-PACKAGE-2026-12-05.md for "hyphen" with pin/id, D-428/R5-4a text: no known limitation of this kind. No other finding in docs/QA/findings/2026-12-05/ at the time of writing.
