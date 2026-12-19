# QA-006 Arabic font comparison: candidate sheet (UI-19, 2026-12-19)

Status: PARTIALLY IMPLEMENTED. Size scale done on the shell branch, candidate sheet produced; the font decision is OPEN and waits for a Windows baseline. Evidence level: Chromium 158 on the Linux sandbox, static sample page (not the app, not Windows).

**Current stack** (`packages/ui/src/tokens.css`): Arabic `"Segoe UI Variable Text", Tahoma, "Segoe UI", system-ui, Arial`; English `"Segoe UI Variable Text", "Segoe UI", system-ui, ...`. No Arabic web font is bundled in the UI. (The PDF/XLSX export fonts, Noto Naskh Arabic and Noto Sans, are a separate, vendored decision: D-277.)

**Candidates rendered** (all SIL OFL 1.1, from the `@fontsource/*` 5.3.1 npm packages, Arabic subset only): Noto Sans Arabic, IBM Plex Sans Arabic, Tajawal, Cairo. Sheet: `ui19/QA-006-arabic-font-candidates-2x.png` (12, 13, 14 and 15 px; letters ب ت ث ن ي; "الإعدادات", long labels; mixed numerals, JV id, date; bold).

**What this does and does not show**
- The first block is only a Linux fallback font. The real current font (Segoe UI Variable / Tahoma) is not available here, so the sheet cannot say which candidate beats the current one. Not claimed.
- The Arabic-subset files carry no Latin glyphs: digits, JV ids and dates fell back to a serif in the sheet. A real adoption must pair the Arabic font with the existing Latin stack (unicode-range) so English typography is unchanged.
- Dot separation of ب/ت/ث/ن/ي is clear in all four candidates at 12 px and above on this renderer.

**Not done on purpose:** no font was bundled or switched. A change adds font bytes to both clients and changes every Arabic screen, so it needs the side-by-side on the owner's Windows display and the owner's choice (QA-006 asks for a documented selection, not an arbitrary one). The Arabic size scale is already +1 px for 2xs/xs/sm/ui (shell branch).

**Owner / Windows check:** render the same sample strings in the installed Preview at 100/125/150 percent scaling with the current stack, and compare with this sheet. Decide: keep the current stack, or adopt one candidate as the shared `--font-body` for Arabic (self-hosted, `font-display: swap`, Arabic unicode-range only).
