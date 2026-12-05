# Measurable design acceptance gates and proposed permanent UI/UX Definition of Done (PROPOSAL, not adopted)
Adoption into CLAUDE.md or docs/VISUAL-LOCALIZATION-QA.md needs the owner's explicit instruction. Web, real-backend and native Windows/Tauri evidence are reported separately and never merged; a claim without its own evidence is NOT VERIFIED.

## Gates (each measured with getBoundingClientRect at 1920x1080, 1366x768, 960x600; AR RTL and EN LTR; states: no tools, calculator, calculator+learning+information panel)
| Gate | Assertion |
|---|---|
| G1 Reference parity | Approved reference and production screenshot pair, same viewport, state and locale, committed or attached; reviewer records differences with numbers |
| G2 Calculator placement | Placement equals the approved default (side rail at inline end, width within the reference +-10%); fully inside its region (no clipping); mirrored in RTL |
| G3 Workspace utilisation | Content width / available width >= 0.95 on operational screens (journal, lists, documents); prose pages may keep a reading cap; unused horizontal px reported |
| G4 Editing visibility | At every viewport and tool state, >= 1 editable journal line and the primary action are fully visible without scrolling; no region covers content |
| G5 Reflow | No horizontal scroll; no fixed minimum width that exceeds the viewport |
| G6 Semantic field widths | Date/code fields XS/S, names M/L, descriptions fluid; asserted per role in px ranges |
| G7 Combined states | Calculator, learning and information panel usable together; unsaved input, selection, filters and focus preserved |
| G8 Separation of evidence | Report lists Web (mock), Web + real backend, native Windows/Tauri separately |

## Proposed Definition of Done for any UI PR
1. The requirement IDs the PR claims are listed; deferred items have a tracker row and an owner-visible reason (a deferral to "another slice" must name that slice's tracker row).
2. Gates G1-G8 pass for the touched screens, with measured numbers in the PR (not only "screenshot captured").
3. Geometry assertions are automated in a test that CI actually runs (not only an opt-in script).
4. The independent reviewer reruns the measurements and compares side by side; a review that only checks function is recorded as functional-only and the visual gate stays open.
5. Conflicts between approved references are reported to the owner before implementation.
6. Final acceptance is a separate recorded step by the owner; merged/green never implies accepted.
