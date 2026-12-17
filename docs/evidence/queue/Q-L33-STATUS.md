# Q-L33 status

| Field | Value |
|---|---|
| Work item | Q-L33: the two Lows of the Q-L30/Q-L32 Opus delta review (L7, L8) |
| Status | ACTIVE |
| Branch | `local/q-l33-install-lows` (from `local/q-l32-install-rollback` 7fadd9cc4a1c, content-identical to what the lead is integrating; the integration head did not yet contain it when work started, merge forward later) |

- **L8:** `RemoveFileIfSha256` opens with READ sharing only (new open mode `OpenExistingNoFollowDenyWrite`, FILE_SHARE_READ), so an open writer makes the open fail (refusal, nothing deleted) and no writer can start while the handle lives.
- **L7:** fake cases where a link's or a folder's OWN bytes match the expected hash, and a plain file with matching bytes whose final location differs; each must be refused, so removing the plain-file or location check fails a test.
