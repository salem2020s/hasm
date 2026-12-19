# P0-1 console terminal-flood fix: real Windows/WSL runtime validation (owner-reported, 2026-12-14)

Fix: PR #800 (merge 124677b7). Installed console `hasm_console_v07.py` sha256 `afed798878b410fde7a4affa9feeac593ecbb0c359c07d198e997c8030ea472f`.
Source of the result: the owner's report of an isolated `P01` supervised workspace (separate root `~/hasm-p01`, kit and LW-M12 untouched) in a real Windows terminal.

| Row | Result |
|---|---|
| Console file hash equals the pinned value | PASS |
| No terminal flood / no `^[[..R` during the tested requests | PASS |
| Additional prompts during active work accepted, queued, executed | PASS |
| Security hook refused a chained Bash command | PASS (expected refusal) |
| `/status` | PASS (IDLE, sent=3, results=3, last=success) |
| `/cost` | PASS (normal SDK cost response) |
| `/exit` clean; no lead lock acquired, modified or released | PASS |
| Window resize | NOT VERIFIED |
| Five-minute idle stability / CPU | NOT VERIFIED |

Status: core runtime validation succeeded; the two NOT VERIFIED rows are not claimed. Residual: none known; re-run the two rows opportunistically.
