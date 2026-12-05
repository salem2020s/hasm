# HASM Revision 6 · Localization owner review

Start with the [master review](Master-review.pdf), [design specification](Master-review.md), and [terminology workbook](HASM-R6-Localization-and-Terminology.xlsx). The [interactive trilingual lab](Lab/index.html) is a static prototype. Download the archive or serve this directory locally and open that file in a browser. The full screenshot set, test logs, recovery checkpoints, and reproducibility scripts are in [HASM-Revision-6.zip](HASM-Revision-6.zip). Three representative screenshots and summary evidence are also available in [Evidence](Evidence/).

## Recommended sequence

1. Reconcile current main and active PRs. Extend the existing translation provider, establish catalog validation and pseudo-localization, and introduce one registry. Preserve Arabic and English.
2. Pilot reviewed German, with de-AT and de-DE as separate display preferences. Keep translation, regional presentation, and accounting jurisdiction independent.
3. Extend the installer, language administration and independent report language against the same registry. Pursue independently signed packs if approved deployment needs justify them. Keep country-specific accounting separate.

## Review and release gates

Owner decisions are open on German release scope and reviewers, fallback and core-language policy, installer and preference compatibility, signed pack trust and removal rules, and immutable issued-output retention. Release acceptance requires catalog and placeholder parity, preserved drafts and permissions during switches, safe package failure and rollback, offline installer readiness, correct RTL/LTR rendering, and unchanged financial values and issued copies. Native Windows/Tauri, real installers, live backend pack operations, professional German review, and accounting and tax acceptance remain open.

The lab is completed synthetic evidence. The production baseline tested was `b182de0c36535a21873b2f3488dcc7dba30aa54c`. Findings and counts in the archive are historical. The two missing-error-label assertions at that baseline concerned `invoice_link_after_accounting`. PR #502 was subsequently merged at `5438a8450ec28c9f85f745a9311f288d912f98c7`, the base for this publication. No new implementation or retest was performed for publication.

**Claude Code starts with [CLAUDE-HANDOFF.md](CLAUDE-HANDOFF.md)** after separate owner authorization for production work.

Verify the original ZIP with `sha256sum -c HASM-Revision-6.zip.sha256`. The [file manifest](FILE-MANIFEST.csv) and [payload checksums](FILES.sha256) describe the extracted original archive, including its original README.
