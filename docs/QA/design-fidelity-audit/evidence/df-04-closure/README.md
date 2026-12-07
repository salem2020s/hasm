# DF-04 permanent journal geometry acceptance

Status pending owner authorization. Base `5e24cb275d83b90ba512fe446663b552d0a30517`. The rendering fix merged in PR #586 as `bb5b5220`. [Measured RM-6b evidence](../rm-6b/) records the production-bundle Chromium results for Arabic and English.

| State | Permanent assertion to retain |
| --- | --- |
| 960×600, calculator only, Arabic and English | Save fully in viewport and exactly one complete journal row above Save and the footer. |
| 960×600, calculator with Learning Mode and Information Panel, Arabic and English | Save fully in viewport and exactly one complete journal row above Save and the footer. |

The separate protected commit will move those requirements into the existing journal cases and remove the obsolete DF-04 gap entry. The 24-test geometry execution count, all unrelated pins, existing tolerances and integrity checks are retained. The geometry specification and known-gap manifest hashes will be updated together with the corresponding frozen expectations. The planned files are `src/frontend/e2e-geometry/geometry.spec.ts`, `src/frontend/e2e-geometry/known-gaps.json` and `tools/verify/tests/known-gaps.test.js`.

Additional acceptance candidates for Claude and the owner to confirm in the authorization scope include the 960×600 combined header and date targets and two complete rows at 1366×768 with the real combined bottom dock. The existing [journal QA spec](../../../../../src/frontend/e2e-qa/journalCombined.spec.ts) already measures these cases in Chromium. Any protected harness changes for these additional cases require explicit scope confirmation. Native Windows/Tauri remains open.

The current draft records scope and evidence. The protected closure remains pending.
