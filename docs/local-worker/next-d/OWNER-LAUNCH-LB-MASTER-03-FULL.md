# MASTER-03 owner launch — existing LB-NEXT mechanism only

HOLD: source base independently approved; existing-tool compatibility candidate still needs independent review and target verification. No final launch reference, no active admission and no installation as of this record. Supersedes all previous instructions involving a new package console/bridge. Do not use the uninstalled alternative R1/R2 files.

## Exact inputs
- Approved source: b83fc1f6c8d79fff322954a01633900af378f6b1.
- Runtime candidate: chatgpt/console-v08 @ 23ab0bd9fedae193f511b7370cdd28c0be3879da, existing files only; checksums in RUNTIME-VALIDATION.md latest section.
- Assignment draft: LB-MASTER-03-FULL-ASSIGNMENT.md, SHA256 d5ef9c363776233082b419696675ec758939f579b1bf725a7e59fda14b490932.
- Admission draft: BACKEND-PACKAGE-ADMISSION-TEMPLATE.json, 17 exact paths + evidence, all five phases, PREPARED_NOT_ADMITTED.
- Source base review: docs/review-records/lbm-03-base-review-2026-12-16.md on integration 61aa59018bb6.

## Lead pin after independent runtime APPROVE
1. Verify final reservations on current active refs. The 17 paths must remain absent. Preserve approved source base bytes. Confirm assignment bytes and SHA256; update the template's lead_reservation_record with actual lead evidence, set APPROVED_FOR_LAUNCH and reference the exact runtime review. Do not alter scope, capabilities or edit_existing.
2. Create one direct child commit of b83fc1f6c8d79fff322954a01633900af378f6b1 with only these two newly added 100644 files:
   - docs/local-worker/packages/lb-master-03-full/ASSIGNMENT.md (exact assignment draft bytes)
   - docs/local-worker/packages/lb-master-03-full/ADMISSION.json (final manifest).
3. Verify parent, raw diff, hashes, machine validation and absence of every other change. Publish the new launch/lb-master-03-full ref at that exact commit, no force/rewrite. Record the full commit/tree/manifest/assignment hashes, runtime review SHA and reservation. Do not import prep history, earlier Local deliveries or unrelated Cloud changes. No need to wait for M2 merge.

## Owner target preflight after pin (no new tools)
Use the same Windows repo, HASM-Worker distro, Linux salem user, existing venv and kit. Fetch the exact runtime ref and launch ref using the Windows repo; stage exact bytes using existing git archive/extract, not a checkout or merge into the active repository. Compare SHA256 of the existing console and bridge candidate to the latest reviewed checksums. Parse the bridge with the built-in PowerShell parser and refuse any parse errors. Keep the existing install paths and preserve a rollback copy of the previous console/bridge. Do not overwrite or disrupt a running lb-next session or any old worker clone. No new venv or launcher. Compare common installed kit source bytes before calling existing setup.sh (see RUNTIME-VALIDATION.md; use source from reviewed runtime branch, not main's older v07). If different, stop and identify exact mismatch. Copy the reviewed existing console and bridge only to their established install locations after review/approval and target checks.

Read the exact pin's ADMISSION.json and ASSIGNMENT.md, verify assignment hash and scope. Use existing setup.sh from the reviewed runtime kit source with --task lb-master-03-full --base <final-pin-SHA> --no-venv --brief <exact-pinned-assignment-file> and one --allowed argument per entry in the manifest, in that exact order; no --executable, no --auto-delivery. Existing optional --pg-class ReportDiscoveryPgTests --pg-class ChequePrintSourcePgTests may populate /test, but Local must supply actual source-derived --expect to the fixed PG wrapper. New WSL workdir /home/salem/hasm-local/lb-master-03-full; do not overwrite any existing folder. Keep the existing no-push clone and kit copies.

Existing console commands (after exact install, no start until phase-check and readiness pass):
    wsl.exe -d HASM-Worker -u salem --exec /home/salem/hasm-local/.venv/bin/python /home/salem/hasm-local/kit/hasm_console_lb_next.py --supervised --workdir /home/salem/hasm-local/lb-master-03-full --phase-check
    wsl.exe -d HASM-Worker -u salem --exec /home/salem/hasm-local/.venv/bin/python /home/salem/hasm-local/kit/hasm_console_lb_next.py --supervised --workdir /home/salem/hasm-local/lb-master-03-full --readiness

Require exact final base, task, 18 entries, five phases, actual kit, SDK and existing test prerequisite checks. If owner-side validation passes, use the same previously used start command with the new workdir:
    $env:WSLENV='ANTHROPIC_API_KEY/u'
    wsl.exe -d HASM-Worker -u salem --exec /home/salem/hasm-local/.venv/bin/python /home/salem/hasm-local/kit/hasm_console_lb_next.py --supervised --workdir /home/salem/hasm-local/lb-master-03-full --autocontinue unlimited --start

Use existing owner bridge Stage (optional Watch) with -Task lb-master-03-full -ApprovedBase <exact-final-pin-SHA>. At empty clone it must report NO_LOCAL_COMMITS. Use exact-head Publish only after owner review of staged diff/content/secrets. No AutoPublishIntake for MASTER-03. Old lb-next invocation remains unchanged. Cloud handles independent intake and all post-delivery corrections; no product acceptance or merge by Local.
