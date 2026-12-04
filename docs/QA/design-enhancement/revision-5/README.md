# HASM Revision 5 · Owner review

Start with [Master-review.pdf](Master-review.pdf) for the assessment, comparison, specification, release criteria and Claude Code handoff. **HASM-R5-Command-and-Import-Mapping.xlsx** contains the bilingual command inventory, shortcuts, scoped lifecycle map, adapter dependencies and permission rules.

Open `Lab/index.html` in a browser to try the synthetic alternatives. If browser policy blocks local HTML, serve the unzipped folder on loopback with `python -m http.server 4175 --bind 127.0.0.1` and open `http://127.0.0.1:4175/Lab/index.html` on that same computer. Use the shell-design selector and language switch. In View, enable Calculator, Information Panel and Learning Mode. In Hybrid, open More to customize quick access. Use Go → Find commands to search either language. In File, try the routine import and migration flows, selecting a dependency error or reconciliation difference at dry run. The viewer role hides the lab’s import commands.

`Evidence/` includes representative before/after screenshots, machine-readable measurements, test scripts and separate production-bundle synthetic QA evidence. The screenshots use demo data. The lab accepts click-through selections and only uses the filename of a chosen file. Use the built-in sample to exercise the wizard.

`Checkpoints/` records the completed phases. Keep the ZIP checksum alongside the archive. Run `sha256sum -c HASM-Revision-5.zip.sha256` before extraction and `sha256sum -c FILES.sha256` inside the extracted folder.

## Owner review documents

- [Claude Code handoff and independent prompts](CLAUDE-HANDOFF.md)
- [Implementation checklist](IMPLEMENTATION-CHECKLIST.md)
- [Regression specification](REGRESSION-SPEC.md)
- [Design and architecture](specification/DESIGN-AND-ARCHITECTURE.md)
- [Prioritized findings](specification/PRIORITIZED-FINDINGS.md)
- [Acceptance criteria](specification/ACCEPTANCE.md)
- [Verification and final reconciliation](verification/FINAL-RECONCILIATION.md)

The ZIP, PDF, workbook, and the archive’s embedded manifests retain the original verified bytes. The standalone CSV uses LF line endings and has identical records. The standalone Markdown companions index the archive and document the owner handoff. The stored screenshots and reproducibility scripts are in the ZIP.

For the live review, open the **Desktop** panel in the originating Codex chat and select the **HASM · Revision 5 design lab** tab. Select a shell design and switch between Arabic and English in the lab header. Open **More** in Hybrid to customize quick access, **Go → Find commands** for the palette, and **Tools → Data Import Center** for the import flows. Use the sample data for field mapping, validation and reconciliation.

This PR submits design material for owner review. Production implementation requires separate owner authorization.
