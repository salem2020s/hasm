# RM-6b journal editor evidence

Base `83eb926be8da2d56cf908281754d2cf468ec729f`. [Issue #557](https://github.com/salem2020s/hasm/issues/557) implements the Revision 3 combined workspace reference and Revision 4 journal regression requirements. The changes are confined to journal layout rules.

- [Approved reference, production baseline and candidate](side-by-side/) for Arabic RTL and English LTR at 1920×1080, 1366×768 and 960×600.
- [Bottom-dock screenshots](production/) show the optional calculator placement with Learning Mode and Information Panel enabled.
- [Geometry readings](measurements/) capture 24 samples per build across both languages, three sizes and four tool states.

At 1366×768, optional bottom docking now leaves two complete editable journal lines above Save in each language. The Account column grew from 185 to 217 CSS pixels in the recorded panel-free case. At 960×600, the combined state keeps one complete line in view, a 168-pixel date field and a reachable Save action.

The focused synthetic Chromium suite passed all six viewport/language journeys. It checks first paint, row visibility, overflow, the compact date field and editing a 500-character description. Native Windows/Tauri and workflows against a real backend remain for release acceptance.
