# Final migration numbering for the authorization package (lead decision D-659, D-048; 2026-12-15)

Status: DECISION OF THE LEAD UNDER D-048 AND THE OWNER DIRECTIVE OF 2026-12-15 (prepare the complete package, reconcile numbering against the repository and the gap rule). Numbers are DENSE (the loader refuses gaps: a number merges only after every lower number), licensing and D-569-gated items are LAST in each database. Nothing here authorizes SQL bytes, a protected-file change or an activation. Every number below is owner-reviewed individually with its exact hash; a number that CHANGED from an earlier proposal voids the earlier hash, and the owner is asked to approve the NEW number with the new bytes.

Repository facts at `origin/main` / the integration branch: company migrations 0001-0075 and system migrations 0001-0048 exist; the next free numbers are company 0076 and system 0049.

## Company database

| No. | Item | Source / state | Change versus earlier proposal |
|---|---|---|---|
| 0076 | S6 supplier-invoice clearing register rev6 (T-PUR-001, DP-15) | design approved by the owner (hash 861463f4...472abf, design only) | unchanged number (allocation file 0077 moved to 0076 because Trial counter leaves the head) |
| 0077 | cheque forward fix A: Q-CASH-004 identity key | to be drafted | new |
| 0078 | report designer persistence (T-RPT-006) | draft reviewed (Opus, no open Medium) | unchanged |
| 0079 | stock reservations (T-INV-003) | draft reviewed | unchanged |
| 0080 | recurring templates (T-PRT-002) | draft reviewed | unchanged |
| 0081 | PA-3 reversal dimension guard (T-CASH-001) | draft exists (renumbered from 0067) | unchanged (owner-approved number) |
| 0082 | FX rate sources and monetary classification (T-FX-001) | draft reviewed | unchanged |
| 0083 | cheque forward fix B: Q-CASH-005 re-presentation and Q-CASH-006 outgoing Returned/Stopped | to be drafted | new (one migration instead of the 0083-0085 range; 0084, 0085 released) |
| 0084 | stage persistence M4b (T-MIG-002) | to be drafted | was 0086 |
| 0085 | runtime INSERT grant (T-INV-007, Q-INV-008) | to be drafted | was 0087 |
| 0086 | migration evidence retention, encrypted originals (T-MIG-006 M8) | to be drafted | was 0088 |
| 0087 | indexed audit evidence source (V-58, option (a)) | draft exists as 0089 | RENUMBERED from 0089 (gap rule); owner approval of the number is re-requested |
| 0088 | Trial counter (T-LIC-002 L4b) | draft `0076_company_trial_counter` | LAST: gated by D-569, DP-13; was 0076 |

## System database

| No. | Item | Source / state | Change |
|---|---|---|---|
| 0049 | M2b `migration-analyst` preset (Q-MIG-002 option A: dedicated privileged preset, no automatic grants, no Company Administrator widening) | request exists | unchanged |
| 0050 | least-privilege operational presets (T-ADM-001, Q-ADM-001/003; prepared, never granted) | to be drafted | was 0053 |
| 0051 | migration permission seed (T-MIG-002 M4b codes, D-578) | to be drafted | was 0054 |
| 0052 | DR persistent stores (Identity R-1: installation id, key registry, nonce high-water; latest reviewed 0055 design, NOT the superseded draft bytes) | design reviewed (r1-r4), docs only | RENUMBERED from 0055; owner approval of the number is re-requested |
| 0053 | 4.1 S5 session-revoke reason widening | to be drafted | was 0051 |
| 0054 | backup cutover persistence R1 (T-BKP-001) | to be drafted | was 0052 |
| 0055 | licence state `status_token` (T-LIC-002 L4a) | draft | LAST: gated by D-569, DP-13; was 0050 |

## Rules
- Each item gets its own exact-hash authorization; the header of every final file names this numbering and the reviewed commit.
- If an item is dropped or delayed, the lead renumbers by this document's rules and every affected hash is void; the owner is told once in the consolidated package.
- Items not in this table that need a migration are allocated after the last number here, never inside it.
