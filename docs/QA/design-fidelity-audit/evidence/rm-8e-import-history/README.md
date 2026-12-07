# RM-8e Import History recovery

[Issue #559](https://github.com/salem2020s/hasm/issues/559), Revision 5 R5-B6. Previously the history card silently disappeared on a failed request and was indistinguishable from an empty history. The production view now labels loading, empty and failed states in both languages and exposes a keyboard-operable retry that re-reads only the history of the selected batch. The table uses the existing shared scroll behavior and preserves the server's event values and timestamps.

Arabic and English failure and recovered screenshots use the production Web bundle at 960×600 with a synthetic HTTP 503 followed by a successful read. Browser QA passed 22 checks (14 history journeys across seven viewport sizes and two languages, plus 8 mapping regressions). The focused Imports unit file passed 13 tests. An earlier two-file run also included seven mapping tests. Base `0c334881d0bf2d75a53c9fe766eee3d2d415861f`. Native Windows/Tauri and real-backend validation remain open.

| Approved requirement | Implementation | Verification |
| --- | --- | --- |
| R5-B6 readable status and recovery | EventsCard shows distinct loading, empty and failed states in both languages | Unit coverage of empty/error plus synthetic HTTP 503 browser journey |
| R5-B6 safe retry | Retry re-reads only the selected batch history and uses the existing primary action style | Enter retries successfully in Arabic and English without reloading the batch |
| REQ-ADAPT-2 / issue #551 | Shared DataTable carries event values and timestamp direction | History and retry shown at seven desktop sizes in both locales |
| Scope boundary | Existing import plan, approval, validation and posting paths remain unchanged | Mapping regressions; separate error-report views remain open |

The side-by-side images compare the approved Revision 5 Import Center reference with the failed and recovered production history states. They cover 1920×1080, 1366×768 and 960×600 in both languages. Revision 5 shows the surrounding history and recovery design. Its prototype does not depict this exact HTTP failure.
