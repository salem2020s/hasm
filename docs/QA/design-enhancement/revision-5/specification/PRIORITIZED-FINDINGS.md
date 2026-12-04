# HASM Revision 5 · Visual finding

Codex, GPT-6, 4 December 2026 (Vienna). Tested commit `910786593bef769d851e012b60e104d5bd6250bb`. Command `QA_CHROMIUM_PATH=/usr/bin/chromium npm run qa:screens` in Debian 13, Node v24.22.3, Chromium 156.0.8078.79. Six selected production mock screenshots were opened and visually inspected. The suite exercised 214 synthetic checks. This finding applies to the mock-based layer. Windows and live backend results remain open.

### F-R5-001 · Wrapped account actions consume an extra header row

- Commit SHA: `910786593bef769d851e012b60e104d5bd6250bb`
- Severity: Medium
- Category: spacing
- Screen: workspace-journal
- Language: en (LTR), ar (RTL)
- Viewport: 960 × 600
- State: combined
- Screenshots: `qa-artifacts/en/960x600/workspace-journal--combined.png` and `qa-artifacts/ar/960x600/workspace-journal--combined.png`. Copies in Evidence use the `before-` prefix.
- Reproduction: run the workspace test for the combined tool state at 960 × 600 in both locales. Compare the signed-in header with the 1366 × 768 combined state.
- Observation: sign-out and language actions wrap below the primary header controls. The journal list and filters share the remaining viewport with navigation, the secondary region and calculator.
- Expected: keep essential context and command access reachable while preserving business space in the approved adaptive workspace layout.
- Recommended correction: consolidate personal notes, security and sign-out into the user group and keep company context visible. Measure the matched fixture and verify keyboard reach, language access and shared adaptive tool behavior before shipping.
- Confidence: High for wrapping at this size. No operator timing or release-device usability claim.

## Implementation priority

| Priority | Finding | Action |
|---|---|---|
| P0 | Header pressure and fragmented command entry | Pilot Compact Hybrid, a shared command registry and scoped navigation. |
| P1 | Workspace context and import discovery | Preserve dirty-state handling and expose existing import workflows through predictable menus, contextual actions and the center. |
| P2 | Unapproved financial migration controls | Isolate the proposed wizard, adapter policy and reconciliation gates from the independently deliverable shell. |
