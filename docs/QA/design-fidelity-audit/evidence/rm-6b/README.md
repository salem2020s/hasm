# RM-6b journal editor evidence

[Issue #557](https://github.com/salem2020s/hasm/issues/557) implements the Revision 3 combined workspace reference and Revision 4 journal regression requirements. Review revision based on main `ea7c65b38e0c96babda0906f0af06c531614dba4`.

- [Approved reference, production baseline and candidate](side-by-side/) for Arabic RTL and English LTR at 1920×1080, 1366×768 and 960×600.
- [Corrected bottom-dock screenshots](production/) show the calculator in the bottom dock and both Learning Mode and Information Panel tabs enabled at 1366×768.
- [Geometry readings](measurements/) capture 24 candidate samples. The main baseline contains 18 comparable cases. The original bottom samples toggled both panels off and have been withdrawn. `pre-review-combined-bottom.json` measures the real combined state on the first revision of the PR.

At 1366×768 both complete lines fit above Save with all three tools enabled. In Arabic the second row bottom moved from 537.6 to 440.1 CSS pixels and Save starts at 445. In English the row bottom moved from 528.8 to 431.3 and Save starts at 447. The line memo remains at least 144 CSS pixels wide. A scroll action reveals the complete totals above Save in both languages. At 960×600 a bottom-placement request uses the approved side fallback. Both languages show one complete row in the combined state, retain a 168-pixel date field and keep Save reachable.

The six focused synthetic Chromium journeys passed. Native Windows/Tauri and workflows against a real backend remain for release acceptance.

| Open item | Tracking | Verification needed |
| --- | --- | --- |
| Spare space beside the bounded bottom calculator | [#557](https://github.com/salem2020s/hasm/issues/557), D-446 | The space remains visible beside the approved 800-pixel dock. The journal layout uses the existing workspace surface. Any alternative use of that space needs independent design review. |
| Permanent DF-04 geometry and automated bottom/header/date coverage | [#586](https://github.com/salem2020s/hasm/pull/586) | Keep protected assertions intact until the owner authorizes a separate final commit. |
