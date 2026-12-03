# HASM design enhancement · Revision 4

This handoff preserves the verified design-lab archive and the earlier owner-approved Revision 3 Final baseline. The production reconciliation SHA is **a345d666c49e57691c14f7bb48c7a9b36cee6b62**. The handoff branch started from main at **b7e45980b5b251de284ff83d5f7c84e06eada087**. A path-limited diff between those commits found 22 added commercial-accounting catalog lines in the frontend and no change to the v1.0 specification. This source comparison did not rerun release tests. Refresh main and check ongoing work before implementation.

Start with the [Claude handoff](CLAUDE-HANDOFF.md), [classified backlog and implementation checklist](IMPLEMENTATION-CHECKLIST.md), and [acceptance criteria](REGRESSION-SPEC.md). The [master review](Master-review.pdf) summarizes the audit. The [workbook](specification/tab-placement.xlsx) contains the screen matrix and bilingual tab register. Its dispositions apply per record kind, state and permission.

The reference report [current-head.md](specification/current-head.md) and [24 measured comparisons](verification/current-head.csv) supersede earlier journal baseline numbers. The [initial findings](specification/findings.md) remain available for provenance. Read the [sizing, density and toolbar contract](specification/design.md), [tabs and guidance contract](specification/tabs-and-guidance.md), and [original acceptance handoff](specification/acceptance.md) alongside the classified checklist.

**66 targeted frontend QA checks passed using synthetic data** on the reconciliation SHA. Real-backend authorization, native Tauri accessibility, and operator task timings remain outstanding release acceptance requirements. The [verification record](verification/results.txt) identifies the test layers.

## Verify the package

Run these commands from this directory. The first checks the complete ZIP. The second verification covers the 141 payload members listed in the original manifest. The standalone review documents extracted from the archive are byte-identical to their archived counterparts. The handoff, classification and release checklist are companion documents outside that frozen archive.

```sh
sha256sum -c HASM-Workspace-Enhancement.zip.sha256
unzip -t HASM-Workspace-Enhancement.zip
unzip -q HASM-Workspace-Enhancement.zip -d revision-4-lab
(cd revision-4-lab && sha256sum -c FILES.sha256)
```

Open the extracted index.html for the master guide. For the interactive comparisons, serve the extracted directory over loopback as instructed there. Evidence and test paths cited in archived documents resolve from the extracted root. The [archive manifest](FILES.sha256) lists those exact paths.
