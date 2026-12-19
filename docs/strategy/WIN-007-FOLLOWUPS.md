# T-WIN-007 follow-up rows (from the independent review of fe492b63)

| Row | Item | Slice | Status |
|---|---|---|---|
| WIN-007-F1 | Option B of Q-DSK-002 (machine-wide, installer-time address): the native store is a per-user file (`%APPDATA%\com.hasm.desktop\backend-origin.txt`); a machine-wide installer running as another user cannot reach it. Option B is NOT delivered. | T-WIN-007b (to be scheduled with the installer work, 4.5 E5-E11) | OPEN |
| WIN-007-F2 | `set_backend_origin` and `get_backend_origin` have no command-level capability/ACL restriction (any script in the main window can call them). Mitigated by the strict CSP, origin validation and the per-user file. Add an app permission manifest in a hardening slice. | T-WIN-007b / T-SEC-005 | OPEN |
| WIN-007-F3 | Non-atomic write of the origin file (a crash leaves a truncated file, which fails validation and re-asks: fail-safe). Write to a temp file and rename. | T-WIN-007b | OPEN (Low) |
