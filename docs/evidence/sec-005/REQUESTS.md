# T-SEC-005 requests (Cloud part)

R-1 (owner confirmation, routine, not blocking): V-55 scope chosen autonomously. Refused downloads are audited (1612) and non-sensitive downloads served as not scanned are audited (1613); normal scanned downloads stay unaudited. Alternative: also audit every download (rejected: audit-stream volume). Say so if the owner wants a different scope.

R-2 (owner, NEW company migration, individual authorization needed): V-58 indexed evidence source for option A. Options: (a) partial index on the business-audit table over (event_type, subject_id) for event 1600, or (b) a stored scan-policy marker column on the attachment table. Not implemented: no migration, no SQL in this task. Until authorized the positive/negative memo bounds the cost. Cloud drafts the exact SQL and hash when the owner asks.

R-3 (lead, PostgreSQL validation): the changed PostgreSQL facts (`AttachmentQuotaScanTests` two facts, receivables/cheque read tests for the V-19 snapshot) need `scripts/test-pg/cloud-validate.sh` on a commit; the branch is not on origin/main, so only the lead may pass `--trusted-ref claude/sec-005`. Not run by this task: NOT VERIFIED.

R-4 (no action, record): the Local lows and launcher lows named in the T-SEC-005 row were NOT touched (owner froze scripts/ops/local-worker/** and scripts/ops/local-sdk/**).
