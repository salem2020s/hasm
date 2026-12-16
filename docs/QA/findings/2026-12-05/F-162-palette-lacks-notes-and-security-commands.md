# F-162: Command Palette claims to find every openable screen but has no commands for "My notes" and "Security"

- Finding ID: F-162
- Severity: Low
- Classification: Improvement opportunity (documentation claim is slightly broader than code)
- Area: Revision 5 (R5-3c navigation commands vs menus), area 3
- Source commit: 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/frontend/apps/web/src/App.tsx:100-101` (routes `/account/notes`, `/account/security`, open to every signed-in user)
- `src/frontend/apps/web/src/App.tsx:309-310` (user-menu entries `nav-notes`, `nav-security` that navigate to them)
- `src/frontend/apps/web/src/commands/navigationCommands.ts:3-8` and `pilotCommands.ts` (35 navigation commands; none targets these routes)
- `docs/DECISIONS.md:409` (D-430), `src/frontend/apps/web/src/commands/navigationCommands.ts:3`

## Evidence
A scan of every non-dev `path: "..."` in `App.tsx` ROUTES against `path:` values in `commands/*Commands.ts` finds exactly two openable routes with no command: `/account/notes` and `/account/security` (plus the alias `/company/details/general` and the three dev previews, which are intentionally absent). D-430 states the palette "finds every screen the user may open by its sidebar name", and the navigation-commands comment says "so the Command Palette finds every screen the user may open by name". The two account screens are reached from the user menu (not the sidebar), so by the literal sidebar wording nothing is wrong, but a user who types "security" or "notes" in the palette gets no result for pages that need no permission.

## Impact
Discoverability gap and a documentation claim that is broader than the code. No security or data effect: both pages are permission-free by design and the server scopes them to the user. Relevant also to MFA enrolment guidance ("Security" is the self-service entry).

## Recommended action
Either register two plain navigate commands (`go.notes`, `go.security`, `access: {}`, existing labels `nav.notes` / `nav.security`, group `go`) and extend the parity test to iterate all non-dev ROUTES, or narrow the D-430 / code comment wording to "sidebar screens" and record that the user-menu pages are intentionally excluded.

## Owner approval required
No (routine frontend/documentation decision under D-048).

## Confidence
High for the route-vs-command comparison; the intended scope (include or exclude account pages) is a product choice, hence Improvement opportunity.

## Proposed verification tests
Parity test: for every route in `ROUTES` that is not a dev preview or an alias, either a navigation command with the same path and access rule exists, or the path is on an explicit documented exclusion list.

## Duplicate check
Searched DECISIONS.md (D-410, D-430, D-432..D-437), the Revision 5 tracker (sections 0 and R5-3c), INTEGRATION-STATUS.md and RESTART-HANDOFF.md for notes/security palette entries: not mentioned as a known limitation.
