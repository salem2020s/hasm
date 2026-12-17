
## Delta review follow-up (lead, 2026-12-17)
- M-4 (list deleted a concurrent put's live temp file) fixed by the lead at 13a9abcf4a01: only temps older than 600 s are removed; new fresh-temp assertion fails when the age check is removed (rustc --test: 11 pass, mutant 10 pass 1 fail). The M-4 fix itself was not independently re-reviewed (about 20 lines, mutation-tested).
- Follow-ups for the Tauri/TS adapter wiring slice (Q-L10 / Cloud): L-4 `forkAsNew` drops documentId/baseRevision (a fork of a server-draft edit becomes a create: warn or offer discard); L-5 `edit` of a conflict draft clears currentRevision so rebase is no longer possible, a `failed` after start keeps maybeDelivered (fork only); L-6 case check is check-then-create without a lock.
