# DF-04 permanent journal geometry acceptance

Status: exact scope authorized in merged PR #605 (OWNER-2026-12-07-DF04-DF05-PINS); implementation awaits exact-head CI, independent review and the owner label. Base `09f294c543dbaace3d05711f09f9363d50e4c32a`. The rendering fix merged in PR #586 as `bb5b5220`. [Measured RM-6b evidence](../rm-6b/) records the production-bundle Chromium results for Arabic and English.

| State | Permanent assertion to retain |
| --- | --- |
| 960×600, calculator only, Arabic and English | Save fully in viewport and exactly one complete journal row above Save and the footer. |
| 960×600, calculator with Learning Mode and Information Panel, Arabic and English | Save fully in viewport and exactly one complete journal row above Save and the footer. |

The separate final protected commit retains the existing hard Save-bar assertion, adds the exact one-row assertion in both 960x600 tool states, and retires only the obsolete six-case DF-04 gap entry. The 24-test geometry execution count, all unrelated pins, existing tolerances and integrity checks are retained. The geometry specification and known-gap manifest hashes are updated together with the corresponding frozen expectations. The planned files are `src/frontend/e2e-geometry/geometry.spec.ts`, `src/frontend/e2e-geometry/known-gaps.json` and `tools/verify/tests/known-gaps.test.js`.

The scope is limited to the six existing exact assertions. The corrected DF-04 record will state one complete row in both languages in each tool state. Header, date and 1366×768 bottom-dock targets belong to a separate authorization scope. Native Windows/Tauri remains open.

Merge dependency: this PR is stacked on exact #585 head 7ffcc1ec1e7d3f22168de95ba82d01fddd0fa691 so the shared manifest and integrity-test updates preserve DF-05 without a hash conflict. Merge #585 first. Review this PR's own DF-04 delta separately; do not merge until both independent review and exact-head CI pass. No fresh browser or full Node test run is claimed for this handoff.
