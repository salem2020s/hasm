# RM-8a-2 Stock Documents first-paint geometry

[Issue #559](https://github.com/salem2020s/hasm/issues/559), R4-F11, Revision 4 tracker item 3. The saved transfer editor prioritizes editable lines before instructional content. The line grid reuses the shared DataTable scroll rail. Item, unit and quantity columns retain readable logical minimum widths. The user can reach the far end of the grid and return with the rail's End and Home keys in RTL and LTR.

[Before](../rm-8a/README.md) and after ([Arabic](ar-960x600-rm8a-S2.png), [English](en-960x600-rm8a-S2.png)) use synthetic records in the production Web bundle. The six [samples](measurements.json) at 960×600 cover tools off, calculator only, and Calculator plus Learning Mode and Information Panel. Each complete row fits above the sticky workflow actions at scroll zero. Before the fix, the combined-state first row ended below the actions in both languages.

24 workbook browser checks across three viewports and two languages and 45 Stock Documents unit tests passed. Native Windows/Tauri and real-backend verification remain open. Base `0c334881d0bf2d75a53c9fe766eee3d2d415861f`.

| Approved requirement | Implementation | Verification |
| --- | --- | --- |
| R4-7b document identity and workflow | Existing RecordHead, tabs and sticky actions | Workbook cases preserve header content, focus, validation and no writes from tab navigation |
| RM-8a-2 first completed row | Compact grid with shared semantic size tokens on narrow columns | Six bilingual first-paint samples at 960×600, with actions at 545 CSS px |
| REQ-ADAPT-2 / issue #551 accessible editing | Add line precedes the grid; shared horizontal rail exposes remaining columns | Add line is above the action bar and creates a local row via Enter; rail End/Home work in both directions |
| Posting information | Existing notice remains with workflow and stays upfront for new documents | Workbook rendering, no change to posting gates or payloads |

The comparison images pair the prior measured production gap with the current browser capture. The [R4-7b implementation reference](../../../design-enhancement/revision-4-tracker/evidence/r4-7b/R4-7b-EVIDENCE.md) specifies the compact record-header pattern. The approved specification provides no separate Stock Document editor artwork. Bilingual 1920×1080 and 1366×768 combined-tool captures are included.
