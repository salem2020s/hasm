# MASTER-03 reusable runtime candidate — review and verification record (2026-12-16)

Status: IMPLEMENTED CANDIDATE / INDEPENDENT REVIEW AND TARGET VALIDATION PENDING. Do not install or activate until the existing lead/owner gates are satisfied. Current lb-next and V4 files remain unchanged. Candidate runtime source/test set at 587530cdedc5829d1412d78d1e5933e4d6080ff6, based on the console/bridge blobs on chatgpt/console-v08 @ 219d8a6f23b7c492b1183dcd74840cfa1e31d36e.

| Candidate file under scripts/ops/local-sdk/console/ | Git blob | SHA256 (UTF-8 exact source) |
|---|---|---|
| hasm_console_packages.py | a34a409341ba411786755284adc40f1b5fe514a3 | cb642eb1a9e4ccf67ed320f5e7265f455317e2d60580e1dd4d9c0e0a15f87c96 |
| Invoke-HasmPackageOwnerBridge.ps1 | a3ed14e40238816a85215b461d6779f1305d6762 | 06770d07fe2ffc35a97e453019480ab5d5140df0daf6c08f6cede38aee9eb9d2 |
| test_hasm_console_packages.py | cbc6dc5a9096ae2dcb3975e57d2ee42c6637cd70 | be93c9cfcaf6f4f8cb1b1ab4003f11a6a7f7f979d3d6d78a70b4960bde154cba |

## Changes
The new console uses task id lb-master-<two to four digits>-full, derives its pinned ADMISSION.json and ASSIGNMENT.md paths from that id, accepts dynamic unique phase IDs, and enforces exact scope/assignment identity against the owner-pinned base and external kit copies. It does NOT allow a manifest to grant arbitrary paths or capabilities: this profile is new-only backend C# within a fixed outer module envelope plus Markdown guides, and separate text evidence. No UI, npm, E2E, migration, protected files, setup/registration/permission changes, existing-file edits or new agents. Direct PostgreSQL project test remains refused, sanctioned wrapper remains. Exact path, duplicate keys, phase disjointness/coverage, existing file and ancestor collision, Windows device name, regular mode and linear delivery checks. A common lb-next session lock is retained for old and new consoles in the same kit root. The old console is not replaced.
The new bridge uses the same validated task id, exact pinned base and manifest scope, independent structural audit of every commit, regular modes/identity, bundle checksums, backup, push guard, non-force exact-head publication, and task-specific intake and resume paths. Old bridge is unchanged; shared mutex retained. Explicit automatic intake mode remains opt-in, not enabled by this work.
Application guards are not an OS sandbox; all existing isolated worker and owner approval conditions remain binding. No tool or repository policy was changed in the running installation.

## Executed in ChatGPT's disposable Linux container
Eight isolated Python unit-test groups passed (0 failed): valid/dynamic phases, authority refusal, forbidden paths, duplicate/unallocated/overlapping phase scopes, duplicate JSON keys, pinned-base collisions, write allowlist, and delivery with a real disposable Git repository (normal added paths pass; symlink, unauthorized path and changed push URL fail).
The tested excerpts were manually transferred from the candidate and then matched by SHA256 against the GitHub source (one normalized trailing LF):
- PACKAGE_TASK_RE through base_scope_error: 5665 bytes, 2d3ec7aeeae98300f25b3e9872033186a7af6705556808b7623946fd278a665e.
- allowed_write: 803 bytes, 79c5e947c202fe4f378b35d4a2337910ddbf08b271931ab03b84306c36574c00.
- package_delivery_error: 1250 bytes, d20d222ee7366c4935fad1e5ac66955a0a60b35e3dc9b7385e435ac0deb0177c.
These are targeted tests, not execution of the full candidate console or Windows bridge. Full module transfer to the container was unavailable (GitHub DNS inaccessible); no PowerShell runtime in this container. Do not relabel as full suite pass, target-platform pass, independent review, SDK run, product build, PostgreSQL run, or launch approval.

## Source tree check
All 23 proposed new files of BACKEND-PACKAGE-ADMISSION-TEMPLATE.json absent on both exact trees (recursive API listings untruncated): Cloud 6dca455b9fdd964b300b1a3a207f14ff7e13615e (7220 entries, tree 1e7d13b7b4569a6022d33630db9c9b86bffb674e); Local 5f15237460ae4ccb83bb3e3a6cec305f1f501d64 (7304, tree b9a07bc83f18bc140e64e9acca88e87f92c2d1a4). No existing file/ancestor collision found.
No exact candidate path present on these six branch heads: phase-3.13-owner efbcaffb3a4c0d41ebfedd66616b57b41252c5eb; phase-3.8D-owner cc748cdb071976c5361069014102fe68ebbe1663; phase-4.1-owner 896fe8a3997cbf89132bf8dd5bd764990140a448; cloud-ops-1 2a64d7987b88299b659bdca29efe80ca4a639ea8; cloud-night-fin 99c71147d297e7144f43571aa918a965d2b070b6; cloud-night-data da09981ddeb87f4295e48565525d5df29e617244. This is path existence evidence only, not a reservation or proof no planned work overlaps. Lead rechecks final source and active assignments.

## Mandatory independent/target checks
1. Independent review of exact candidate runtime and bridge, diff against their original blobs. Verify no outer-envelope bypass, kit/manifest binding, protected paths, base tree conflicts, case/symlink/mode guards, completion and wait semantics, per-commit audit, exact-head publication, backup, common lock and no old runtime regression. Review handling of the owner-only /run and explicit opt-in auto publication separately. Fix findings; bind re-review to final changed bytes.
2. On Cloud or owner isolated Linux, with candidate files in same directory: `python3 -m py_compile hasm_console_packages.py test_hasm_console_packages.py` and `python3 test_hasm_console_packages.py -v`. The latter imports and exercises the whole candidate module, including a disposable real git setup fixture. Run existing lb-next/bridge regression suites unchanged. No hosted CI requested.
3. On actual Windows, PowerShell parser must return zero syntax errors; review/run disposable bridge fixtures for invalid manifest, scope, modes, history and exact-head bundle staging. Do not exercise Publish against the product remote as a test. Test the actual approved installation/owner bridge on the owner's existing WSL environment (phase-check/readiness, no API or product mutation), preserving original kit. Record outputs and exact hashes.
4. Only after these checks, M2 review/fixes/integration, and final scope/contract reconciliation may the lead pin an approved admission. Actual owner-mediated launch remains separate.
