# RM-8a-1 Stocktake first-paint geometry

[Issue #559](https://github.com/salem2020s/hasm/issues/559), R4-F11, Revision 4 tracker item 3. The saved Stocktake editor presents compact lines above supplemental instructions and exposes item tools above the grid, and preserves the header, visual column headings, accessible control names and sticky workflow actions.

[Before](../rm-8a/README.md) and after ([Arabic](ar-960x600-rm8a-S2.png), [English](en-960x600-rm8a-S2.png)) use synthetic records in the production Web bundle. With Calculator, Learning Mode and Information Panel active at 960×600, the first row bottom in Arabic/English moves from 723/682 to 530/516 CSS px. The actions start at 545 CSS px. All six [samples](measurements.json) across tools off, calculator only, and the three tools pass the vertical first-paint check at scroll zero. The wide table continues to use its existing local horizontal scroll.

The 24 workbook browser checks across three viewports and two languages and 16 Stocktake unit tests passed. Native Windows/Tauri and real-backend verification remain open. Base `0c334881d0bf2d75a53c9fe766eee3d2d415861f`.

| Approved requirement | Implementation | Verification |
| --- | --- | --- |
| R4-7c identity above Lines, with zero tab switches | Shared RecordHead and existing Save/Cancel remain in the editor | Saved, collapsed, validation and combined-tool workbook cases |
| RM-8a-1 complete first row at 960×600 | Compact row and line tools disclosure precede the grid; instructions follow it | Both languages in S0, S1 and S2; first row and actions measured at scroll zero |
| R4-7c access to saved-count editing tools | Generate and item search share a keyboard-operable disclosure above the grid | Keyboard opens the tools and the focused search stays above the sticky bar |
| Accounting boundaries | No change to snapshot, Save, approval or adjustment operations | Existing unit tests and no-write browser assertions |

The bilingual comparison images pair the previously measured production gap with this change. The [R4-7c implementation reference](../../../design-enhancement/revision-4-tracker/evidence/r4-7c/R4-7c-EVIDENCE.md) defines the header and tab pattern. The approved specification provides no separate Stocktake editor artwork. The 1920×1080 and 1366×768 captures show the combined-tool layout. For saved stocktakes the no-posting notice remains available by scrolling to the workflow section, and new stocktakes retain it above the fields.
