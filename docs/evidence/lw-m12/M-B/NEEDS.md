# NEEDS (M-B)

- N-320-2 (MT940/CAMT raw records), N-320-3 (closing rule), N-320-4 (durable statement source store: import answers 501), N-320-5, V-37 (correction/reopen): untouched; no close or decide endpoint exists.
- Unmatched statement lines are listed by the engine's `UnmatchedStatementLinesAsync`; there is no listing of already matched lines or of imports (no engine operation); invented none.
- Errors: engine `principal_required`/`permission_denied` map to 403 `forbidden` through the shared mapper.
