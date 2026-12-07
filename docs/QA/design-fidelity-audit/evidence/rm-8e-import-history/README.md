# RM-8e Import History recovery

[Issue #559](https://github.com/salem2020s/hasm/issues/559), Revision 5 R5-B6. Previously the history card silently disappeared on a failed request and was indistinguishable from an empty history. The production view now labels loading, empty and failed states in both languages and exposes a keyboard-operable retry that re-reads only the history of the selected batch. The table uses the existing shared scroll behavior and preserves the server's event values and timestamps.

Arabic and English failure and recovered screenshots use the production Web bundle at 960×600 with a synthetic HTTP 503 followed by a successful read. Browser QA passed 22 checks (14 history journeys across seven viewport sizes and two languages, plus 8 mapping regressions). Twenty unit tests and frontend typecheck passed. Base `47370c728a4a84c3a44b00fca7ad8c5fbec88a60`. Native Windows/Tauri and real-backend validation remain open.
