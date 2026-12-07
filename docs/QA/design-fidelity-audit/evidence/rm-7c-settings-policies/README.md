# RM-7c settings and policies

[Issue #558](https://github.com/salem2020s/hasm/issues/558), Revision 4 R4-1 and geometry rule G6. This slice covers company general settings, Flow Mode Policy, and the Approval Policy editor. It reuses the shared semantic field roles. Approval fields form wrapping groups. Flow Mode Policy uses the narrower shared list column so the editor retains adequate input width.

At 960×600, in both Arabic and English, the settings language selector changes from 319 to 192 CSS px. Flow selector and reason grow from 130 to 290 px. Approval threshold, branch and approver count change from 654 px each to 192, 256 and 128 px respectively.

[Measurements](measurements.json) cover 42 rendered screen visits in 14 Chromium tests across seven desktop viewports and two locales. The screenshot pairs show the 960×600 layout on base `47370c728a4a84c3a44b00fca7ad8c5fbec88a60` and this patch. Geometry uses the Web production build with synthetic API responses. Real backend and native Windows/Tauri remain unverified.

Run `npm run qa:screens -- settingsPolicyFieldGeometry.spec.ts` from `src/frontend`.
