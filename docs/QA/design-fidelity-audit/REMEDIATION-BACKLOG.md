# Prioritised remediation backlog (proposal; nothing here is approved or started)
Classes: P = process/gate, U = UI change (needs owner decision OD-DF-1 first), T = test/tracker. Order = priority.

| # | Item (finding) | Class | Severity | Depends on | Acceptance (measurable) |
|---|---|---|---|---|---|
| 1 | OD-DF-1: owner decides calculator default (side dock vs bottom), cap removal, reconciling Revision 3/5 vs 4 | P | High | none | decision recorded once in the owner-decision register |
| 2 | Add rows for DF-01..DF-09 to the R4 and R5 trackers; mark R4-1 acceptance "960x600 combined NOT MET" as open, not done (DF-09) | T | Medium | none | tracker rows exist with evidence links |
| 3 | Calculator clipping: box taller than 200 px region (fact 2) | U | High | none (independent of 1) | calculator fully visible (bottom edge <= region bottom) at 3 viewports, AR and EN |
| 4 | Side-docked calculator rail at inline end (DF-01), bottom/float as options; floating usable at 1366 and 960 (DF-02) | U | High | 1 | geometry assertions below (G2); states preserved |
| 5 | Remove or raise `--content-max` for operational screens (DF-03); keep reading width for prose pages | U | High | 1 | workspace utilisation >= 95% of available width at 1920 on journal and list screens (G3) |
| 6 | 960x600 with tools open: journal lines visible, height-aware tool layout (DF-04) | U | High | 4 | >= 1 journal line fully visible above sticky footer in combined state (G4) |
| 7 | Journal grid reflow below fixed minimum width (DF-06) | U | Medium | 5 | no horizontal scroll, no fixed 52rem minimum at 960 (G5) |
| 8 | Extend semantic field sizing beyond 71/379 uses with a per-screen allow-list (DF-05) | U | Medium | none | every Field in operational screens has a role or a recorded exception (G6) |
| 9 | Table body height cap review (DF-07), measure with realistic row counts | T | Low | none | measured, then keep or change |
| 10 | Geometry/fidelity gates in CI (DF-08): needs protected-file change | P | High | owner instruction for `.github/workflows/**`, `required-checks.json` | gates G1-G7 run on PRs touching UI paths |
| 11 | Reviewer protocol: side-by-side reference vs production images required in every UI review record (template change) | P | Medium | owner instruction if template is protected | record has image pairs and measured numbers |
| 12 | Native Windows/Tauri visual verification of the corrected layout | T | High | 3-8 | evidence from a real Windows run; never claimed otherwise |
