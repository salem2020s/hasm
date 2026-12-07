# RM-8a-1 Stocktake first-paint geometry

[Issue #559](https://github.com/salem2020s/hasm/issues/559), R4-F11, Revision 4 tracker item 3. The saved Stocktake editor presents the existing lines before supplemental instructions and item tools, and preserves the header, visual column headings, accessible control names and sticky workflow actions.

[Before](../rm-8a/README.md) and after ([Arabic](ar-960x600-rm8a-S2.png), [English](en-960x600-rm8a-S2.png)) use synthetic records in the production Web bundle. With Calculator, Learning Mode and Information Panel active at 960×600, the first row bottom in Arabic/English moves from 723/682 to 495/483 CSS px. The actions start at 545 CSS px. All six [samples](measurements.json) across tools off, calculator only, and the three tools pass the vertical first-paint check at scroll zero. The wide table continues to use its existing local horizontal scroll.

The 24 workbook browser checks across three viewports and two languages and 16 Stocktake unit tests passed. Native Windows/Tauri and real-backend verification remain open. Base `47370c728a4a84c3a44b00fca7ad8c5fbec88a60`.
