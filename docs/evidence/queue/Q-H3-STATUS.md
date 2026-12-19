# Q-H3 STATUS: controlled historical branch retirement (preparation only)

- Owner: Claude Local (CLI); responsible: Local agent D (repository hygiene)
- Branch: local/q-h3-retirement (only writer: agent D); base: integration head (see git log)
- Scope: owner-accessible backups and verification, per-group read-only dry runs, owner-side expected-head conditional deletion commands for the 385 rows authorized by the owner decision of 2026-12-17 (A1-A7, B1, B2, C1, E03, E08), extra bundle for D1/D2/D3/E01/E10-E12/F01/F02 (stay UNAUTHORIZED), review of the 266 held rows.
- Reservations: docs/evidence/queue/hyg/DRYRUN-*, OWNER-RETIREMENT-COMMANDS.md, Q-H3-STATUS.md.
- Never: deletes, tries a deletion or deletion dry run through the agent proxy, force-updates or rewrites anything.
- Start UTC: 2026-12-17
- Status: DELIVERED (preparation complete; the owner runs the deletions)

## Delivered
Backups (full, integration, extra) created and verified outside the repository, HYG5 bundle verified; per-group read-only dry runs `docs/evidence/queue/hyg/DRYRUN-<group>.tsv` (385 rows: 382 PASS, 3 SKIP worktree); owner commands `OWNER-RETIREMENT-COMMANDS.md`; `RETIREMENT-SUMMARY.md`; held-row review `HELD-REVIEW-266.tsv` (37 release after backup, 9 owner-confirm, 81 defer 48 h, 139 keep after the review fixes H1/H2/M1/L1/L2/L3: preflight rewritten and tested against the real API and failure modes, 382 PASS rows re-checked against fresh ls-remote: 0 moved). NOT RUN: any real deletion or deletion dry run (owner side only). NOT VERIFIED: hosted CI.

- Lead correction (Q-H3 review delta M2/L4, author of this delta: lead): `docs/review-licensing-delta` RELEASE -> KEEP (D-569 blocker evidence); `docs/review-nc-s7-head9f4bf36` and `docs/review-strategy-docs` RELEASE -> OWNER-CONFIRM (quoted in review records); `claude/sp-1-3-shared` and `claude/v3-sp-audit` stay RELEASE with the reason "quoted only by 8-hex prefix in evidence documents". Counts now KEEP 140, DEFER-48H 81, OWNER-CONFIRM 11, RELEASE-AFTER-BACKUP 34. No deletion path changed (these rows are not in any authorized group).
