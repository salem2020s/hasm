# RM-8a-2 Stock Documents first-paint geometry

[Issue #559](https://github.com/salem2020s/hasm/issues/559), R4-F11, Revision 4 tracker item 3. The saved transfer editor prioritizes editable lines before instructional content. The line grid reuses the shared DataTable scroll rail. Item, unit and quantity columns retain readable logical minimum widths. The user can reach the far end of the grid and return with the rail's End and Home keys in RTL and LTR.

[Before](../rm-8a/README.md) and after ([Arabic](ar-960x600-rm8a-S2.png), [English](en-960x600-rm8a-S2.png)) use synthetic records in the production Web bundle. The six [samples](measurements.json) at 960×600 cover tools off, calculator only, and Calculator plus Learning Mode and Information Panel. Each complete row fits above the sticky workflow actions at scroll zero. Before the fix, the combined-state first row ended below the actions in both languages.

24 workbook browser checks across three viewports and two languages and 45 Stock Documents unit tests passed. Native Windows/Tauri and real-backend verification remain open. Base `47370c728a4a84c3a44b00fca7ad8c5fbec88a60`.
