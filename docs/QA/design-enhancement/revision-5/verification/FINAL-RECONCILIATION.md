# Final reconciliation and verification

## Repository baseline

Production main resolved to `910786593bef769d851e012b60e104d5bd6250bb` at handoff. The only open implementation PR was #456 at `b8447c1a1f6ad0bd411a836a5755a4e8f93dd92c`. It adds unwired COGS effect-time, configuration and invoice-link judgment logic and introduces no competing shell or import UI changes.

Revision 4 work already merged includes stock-list table adoption (#442), axe QA (#444), field roles (#447), error targets (#448), sealed summary (#449), tab-strip hardening (#453) and guided Locate (#455). Keep master-form and 960 combined geometry follow-ups with the existing owners. Preserve the R4-5 list toolbar and R4-7 tab-adoption separation and keep R4-8 release checks open.

## Historic evidence

| Layer | Result |
|---|---|
| Production Web bundle | 214 synthetic QA checks passed, 372 captures, tested on clean main `910786593bef769d851e012b60e104d5bd6250bb`. Repository mock API and Chromium. |
| Revision 5 lab | 18 browser journeys across three modes, two languages and three viewports. 30 WCAG A/AA axe scans with zero detected violations. The lab is an uncommitted design artifact identified by the original ZIP SHA-256 `198269a444ac378e39c7330113a58c1507327756d722fb5159ff9dbf3ad2c8ac` and assessed against the production SHA above. |
| Measured lab shell chrome | Compact Hybrid 93 px, Classic Menu 136 px, Ribbon 170 px. Same lab fixtures, excluding the comparison controls. |
| Release evidence still open | Real-backend workflows, native Windows/Tauri accessibility, and accounting and tax acceptance. |

The full logs, manifest and lab measurements accompany this record. The original verification was reused. The live desktop smoke check opened the archived lab and switched between English and Arabic.

## Vendor-neutral identity

Rechecked the original archive manifest and reviewed the source-selection labels, bilingual command catalog, wizard wording, workbook and PDF text, prototype branding assets and archived representative captures. No competing accounting product names, logos or branding were found. The lab uses the HASM mark and neutral labels for migration and source formats. The proposed adapter presentation does not imply vendor compatibility. No artifact correction was required.

The [archive checksum](../HASM-Revision-5.zip.sha256) identifies the original ZIP. [FILES.sha256](../FILES.sha256) covers the archived payload files, and [FILE-MANIFEST.csv](../FILE-MANIFEST.csv) inventories the archive.
