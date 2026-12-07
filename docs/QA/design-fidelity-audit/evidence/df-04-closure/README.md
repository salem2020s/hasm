# DF-04 permanent journal geometry acceptance

Status pending owner authorization. Base `09f294c543dbaace3d05711f09f9363d50e4c32a`. The rendering fix merged in PR #586 as `bb5b5220`. [Measured RM-6b evidence](../rm-6b/) records the production-bundle Chromium results for Arabic and English.

| State | Permanent assertion to retain |
| --- | --- |
| 960×600, calculator only, Arabic and English | Save fully in viewport and exactly one complete journal row above Save and the footer. |
| 960×600, calculator with Learning Mode and Information Panel, Arabic and English | Save fully in viewport and exactly one complete journal row above Save and the footer. |

The separate protected commit will move those requirements into the existing journal cases and remove the obsolete DF-04 gap entry. The 24-test geometry execution count, all unrelated pins, existing tolerances and integrity checks are retained. The geometry specification and known-gap manifest hashes will be updated together with the corresponding frozen expectations. The planned files are `src/frontend/e2e-geometry/geometry.spec.ts`, `src/frontend/e2e-geometry/known-gaps.json` and `tools/verify/tests/known-gaps.test.js`.

The scope is limited to the six existing exact assertions. The corrected DF-04 record will state one complete row in both languages in each tool state. Header, date and 1366×768 bottom-dock targets belong to a separate authorization scope. Native Windows/Tauri remains open.

The current draft records scope and evidence. The protected closure remains pending.
