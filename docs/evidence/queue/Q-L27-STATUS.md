# Q-L27 STATUS

- Work item: Q-L27 Local-actionable findings of the tree audit (docs/evidence/audit/TREE-AUDIT-2026-12-17.md) and the "Open Lows" of the COORDINATION audit line
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent A
- Working branch: local/q-l27-audit-findings
- Scope: reproduce/explain each finding with evidence; fix only Local-owned files/STATUS (append corrections); record the rest
- Status: DELIVERED

## Findings (docs/evidence/audit/TREE-AUDIT-2026-12-17.md at head 8778874d3505; current head ad2ff361a0ab)
| Finding | Verdict | Action | Evidence |
|---|---|---|---|
| D-6 Q-L3 42 pin tests vs static 45 | LOCAL STATUS ERROR, explained | correction appended to Q-L3-STATUS.md | 42 was the pre-merge file (23 rows); merge `72cb3e38c` added 3 rows to `LinuxDeploymentFilesTests.cs`; executed now: 45 passed, 0 failed, 0 skipped (`q27-linux` run, flock -o), static 26+7+12 = 45 |
| Open Low: Q-L8 tip 25ada3dda past reviewed head e740b4de9 | VALID, process | recorded; the new commits are 25ada3dda (claim), daf065b1a (Lows L1-L3 fix), a6a968f2a (docs, placeholders): need their own independent review (author must not self-approve); tip not integrated (`merge-base --is-ancestor` false) | `git log e740b4de95eb..origin/local/q-l8-installer-os-slice` |
| Open Low: Q-C1 pg-full8 4174 executed vs registry 4116 | CLOUD-OWNED, explained in the COORDINATION line (theory expansion; registry counts classes) | none by Local | COORDINATION line 371 |
| D-1 stale rows in COORDINATION (Q-L2, Q-L8, Q-L10, Q-L11, Q-L12, Q-L4, Q-C2) | VALID, PROTECTED FILE | request row (exact statuses below); Local STATUS files carry the true state | Q-L27-1 |
| D-2 INTEGRATED vs WIRED column | VALID wording | WIRED yes/no cross-reference appended to Q-L2 and Q-L7 STATUS; WIRED column was given for Q-L25 and the Q-L17/Q-L24 inventories | Q-L17, Q-L24, Q-L25 STATUS |
| D-3 Tauri `draft_store_*` commands missing | LOCAL ITEM OPEN | Q-L16 branch carries the six commands and capability grants (Rust build NOT VERIFIED); registration in the shell is Codex/Cloud (Q-L16-2) | Q-L16 STATUS |
| D-4 `messages.lwb1.*` not registered, 19-key failure | LOCAL ITEM, in progress | handled by Q-L14 (lead states it is being integrated) | Q-L14 |
| D-5 = Open Low Q-L8 | see above | | |
| D-7 registry vs static counts (10 classes below, 17 without PostgresFact) | CLOUD/REGISTRY (backend.yml protected) | none; request row with the finding | Q-L27-2 |
| D-8 count claims not statically checkable (70/70, 8324/494, 56/56) | INFO | none | audit |
| D-9 MASTER-03, Batch-1/2, LW-M* only ancestor-level | INFO | none (file-level audit is a possible later item) | audit |
| PARTIAL: MASTER-03 wiring | wiring items are the Q-L17 inventory (report discovery mapped, offline drafts mapped on branch; reservations, sales/purchase documents, designer, migration analysis BLOCKED with reasons) | cross-reference | q-l17/WIRING-INVENTORY.md |
| PARTIAL: LW-V3 recovery (2 allowlist files missing: `docs/evidence/lw-v3/PLAN.md`, `Lw16/kit/entityPicker.test.tsx`) | HYGIENE/Q-L9 scope (entity pickers wait on design clearance C3), not a defect of delivered code | none by this item | audit section 1 |
| PARTIAL: Batch-2 inert engines | by design (CP-4a/CP-9a inert, D-214) | none | audit |
| Q-L2/Q-L7/Q-L8/Q-L10/Q-L11/Q-C2 "NOT WIRED" | handled by Q-L17 (Q-L2), Q-L24 (Q-L7), Q-L25 and Q-L16 (Q-L10), Q-L14 (Q-L11, Q-C2); Q-L8 execution wiring remains disabled by design (CLOUD-REQUESTS Q-L8-1) | cross-reference | those STATUS files |

## NOT RUN
Hosted CI; no code changed (docs only), so no full test projects; only the three Linux pin classes were executed.
