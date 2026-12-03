# Verification record

- Clean production branch SHA at clone and final check: `910786593bef769d851e012b60e104d5bd6250bb`. Original supplied checkout remained clean.
- Verified Revision 3 Final artifact SHA (Git commit): `a2e4d157cc8b9685617b376d9f9a917178d88151`. Revision 3 and 4 reference ZIP CRC tests passed. Their scripts were not executed.
- PR #456 latest `b8447c1a1f6ad0bd411a836a5755a4e8f93dd92c`; compare merge `8739a73e685be8e26f7c03aa699ef2d91f750664` against its first parent, the tested main. Diff contains decision/review files plus inert judge library and tests. No production frontend paths changed.
- Production mock Visual QA: 214 passed, 372 images. The 6 combined workspace captures here were visually inspected in a contact sheet. No visual baseline approval. Full manifest and log are included.
- Lab: 18 end-to-end synthetic journeys. All six language / viewport pairs in each of three modes. 30 WCAG A/AA axe scans with 0 violations. Combined tools asserted visible and the draft persisted. See `lab-results.json` for raw geometry. Calculator buttons or modal footers may require vertical scrolling at 960 × 600 in the combined state.
- Reproduce lab: install `playwright` and `axe-core` in the verification environment, run the extracted folder’s loopback server and execute `node Evidence/verify-lab.cjs`. Set `QA_CHROMIUM_PATH` or `LAB_URL` where needed. The test script will regenerate evidence files, so run on a copy if retaining signed checksums.
- Workbook generation: `python Evidence/build-workbook.py /path/to/clean/hasm` with openpyxl. Run at the exact reviewed SHA or relabel the provenance in a new revision.
- Environment: Debian 13, Node v24.22.3, Chromium 156.0.8078.79. Real backend and native desktop checks remain release work.
- Branding review: reviewed lab copy, workbook, PDF text, download labels, source display choices and the selected screenshots. HASM brand mark and shared tokens are from the repository. User-facing identifiers and source choices are neutral. Example format names are generic CSV, Excel/XLSX and HASM templates. No external-system compatibility is claimed.
