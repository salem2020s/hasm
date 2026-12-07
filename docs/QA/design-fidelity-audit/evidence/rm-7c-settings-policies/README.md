# RM-7c settings and policies

[Issue #558](https://github.com/salem2020s/hasm/issues/558), Revision 4 R4-1 and geometry rule G6. This slice covers company general settings, Flow Mode Policy, and the Approval Policy editor. It reuses the shared semantic field roles. Approval fields form wrapping groups. Flow Mode Policy uses the narrower shared list column so the editor retains adequate input width.

At 960×600, in both Arabic and English, the settings language selector changes from 319 to 192 CSS px. Flow selector and reason grow from 130 to 290 px. Approval threshold, branch and approver count change from 654 px each to 192, 256 and 128 px respectively.

[Measurements](measurements.json) cover 42 rendered screen visits in 14 Chromium tests across seven desktop viewports and two locales. The screenshot pairs show the 960×600 layout on base `47370c728a4a84c3a44b00fca7ad8c5fbec88a60` and this patch tested against main `0c334881`. Geometry uses the Web production build with synthetic API responses. Real backend and native Windows/Tauri remain unverified.

Run `npm run qa:screens -- settingsPolicyFieldGeometry.spec.ts` from `src/frontend`.

| Approved requirement | Implementation | Rendered verification |
| --- | --- | --- |
| R4-1 / G6 semantic widths | Settings, Flow Mode Policy, and Approval Policy editor use shared Field roles | Bilingual control measurements and token ranges at seven sizes |
| REQ-ADAPT-2 usable narrow workspace | Approval fields wrap in shared rows; policy drafts use the narrower shared list column | Control and wrapper bounds, no control intersections or document overflow |
| R4-1 labels, hints and edit order | Existing labels, validation and control order are retained | Field text fits the wrapper; hints may wrap across lines |

The policy drafts column uses the shared 14–22 rem track in place of its previous 18–32 rem track. This returns up to 160 CSS px to the editor. The drafts table retains its local horizontal scroll. The updated measurements include actual draft-column widths. The 1366×768 and 1920×1080 Flow Policy captures show the trade-off in both locales. Combined-tool and native verification remain open for these pages.
