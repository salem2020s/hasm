# LS-001 manual push procedure (owner decision F-04, direct owner message 2026-12-13)

For LS-001 ONLY the owner pushes the reviewed commits to GitHub manually, with THEIR existing GitHub authentication, from the Windows repository `C:\HASM\Repository` (Git Credential Manager). Workers and WSL never get GitHub credentials. This document is the procedure; the tools are `scripts/ops/local-sdk/broker/export-bundle.js` (trusted side, WSL) and `scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1` (owner side, Windows). No protected file is changed and nothing here activates workers.

```
WSL worker worktree (worker uid)  --(root tool: validate, path-check, bundle)-->  /mnt/c/HASM/transfer  --(owner PowerShell: verify, fetch, review)-->  local branch in C:\HASM\Repository
   --(owner types: git push origin local/<task>)-->  origin/local/<task>  --(Cloud lead: fetch, verifier check, normal PR)-->  main
```

## 1. Trusted side (WSL, as root or `hasm-broker`, OUTSIDE the worker sandbox)
Run it only after the worker has finished and the console has committed the final checkpoint (the worker has no shell and no git; it never runs this tool):

```
sudo node /opt/hasm-sdk/current/scripts/ops/local-sdk/broker/export-bundle.js --reservation /var/lib/hasm-sdk/state/inbox/<RSV-id>.json --repo /var/lib/hasm-sdk/workers/ls-001 --transfer-dir /mnt/c/HASM/transfer
```

- `--reservation` must be the ROOT-HELD copy you gave to `local-sdk-broker reserve`, never a Windows-writable file (outside `HASM_SDK_ENV=test` the tool refuses a group/world-writable reservation file). `--repo` defaults to the reservation `worktree`. `--transfer-dir` defaults to `/mnt/c/HASM/transfer`; `--strict-dir` refuses a group/world-writable directory; `--max-binary-bytes` (default 262144) and `--max-file-bytes` (default 2 MiB) tighten the size caps.
- What it does, in order, and refuses (exit 16, JSON `{"refused":true,"code":...}`, nothing written to the transfer directory) otherwise: (a) validates the reservation with the verifier (`validateReservation`; BLOCKED/STALE/AVAILABLE refused; an EXPIRED lease is refused with `RESERVATION_EXPIRED`, time basis = the moment of the export, unless `--allow-expired` is given for finished-but-expired work, see below); (b) refuses a branch that is not the reserved `local/LS-<n>-<slug>` (never `main`, `master`, `release*`, `head`) and any symbolic ref; git is NEVER run against the worker-owned repository (review M-1; the same audited snapshot implementation as the broker, `broker/git-collect.js` `createSnapshot`/`runGitSync`): the branch head is read from the plain ref files (loose or packed, regular files only, a symbolic ref is refused), a private broker-owned bare snapshot with a minimal config and `objects/info/alternates` pointing at the worker object store is created, and every git command (including `git bundle create`) runs on that snapshot with a scrubbed environment (`GIT_NO_LAZY_FETCH=1`, `GIT_ALLOW_PROTOCOL=none`, `protocol.*.allow=never`, `core.sshCommand=/bin/false`, no hooks, no replace objects, no global or system config, bounded time and output). A `.git` pointer FILE (`gitdir:`/`commondir`) and object-directory alternates are refused; a repository config off the allow-list is still refused early as defence in depth, but a config swapped after that check changes nothing because it is never read again. The worker may still be running (IN_PROGRESS is allowed): the head is read once and every later check and the bundle use that head, which is verified against the bundle header; (c) requires the commits `base_sha..head` to be strictly linear on the base (no merge, no extra root, no foreign parent), every commit authored and committed by `local-sdk-worker <local-sdk-worker@invalid>` and carrying the strict `Local-SDK-Fence: <id>:<token>` trailer with the reservation token; (d) runs the verifier path check (`checkDiff`) on EVERY file of EVERY commit and on the net diff: allowed files only, built-in forbidden list (`CLAUDE.md`, `.github/**`, `tools/verify/**`, protected docs, SQL/migrations ...), no symlink, submodule, mode or type change, deletions only when the reservation allows them; a file added and removed again is still refused; (e) size caps (a binary has its own, smaller cap); (f) `git bundle create` of ONLY `refs/heads/local/<task>` with the base as the only prerequisite, verified in a private scratch directory (header has exactly one ref and exactly the base as prerequisite, `git bundle verify`), then copied into the transfer directory without overwriting anything, re-hashed, plus the manifest JSON (reservation id, branch, base and head sha, commit list, file list with sizes, bundle sha256 and size, creation time, tool version).
- It never reads or writes a credential, never pushes and never contacts the network: it imports no network module, runs only local git subcommands, and the test runs it under `unshare -n` with a decoy credential file in a fake `HOME`.
- It prints one JSON line with `sha256`, `expected_head` and `powershell_import_command`. **Write the sha256 AND the head sha down from the WSL console**: they are the out-of-band values (`-ExpectedSha256`, `-ExpectedHead`) the import script compares with the manifest (a manifest or bundle swapped on the Windows side cannot match both).
- Lease time basis (review M-3): the export refuses an expired reservation (expiry measured at EXPORT time). `--allow-expired` is the documented override for already-worked reservations whose lease ran out before the export; it is recorded in the manifest (`reservation_expired_at_export: true`, `reservation_expires_at`) and the printed import command then carries `-AllowExpiredLease`, which the owner must consciously keep. The import refuses a manifest with `reservation_expired_at_export: true` unless `-AllowExpiredLease` is passed and prints a `LEASE:` line in the review output. The import time is NOT used (the owner's review latency is not the worker's lease); the Cloud intake (section 3) re-checks the reservation independently.

### Permission model of the transfer directory (NOT VERIFIED natively)
The worker runs as another WSL uid and must not be able to write `/mnt/c/HASM/transfer` (it could swap the bundle after the export). The tool creates a missing directory with mode 0700 and refuses a symlink, but on a Windows drive (`drvfs`) the Linux mode bits are a mount mapping: they depend on the `metadata`, `uid`, `gid`, `umask` options of `/etc/wsl.conf`, and the real protection is the NTFS ACL of `C:\HASM\transfer` (owner only, no other users) plus the fact that the worker uid has no `/mnt/c` access when the sandbox hides it. Neither was proven in the Cloud environment. Before the first use, as the worker uid in WSL: `sudo -u <worker-user> sh -c 'touch /mnt/c/HASM/transfer/x'` must FAIL; if it succeeds, do not use the directory (use `--strict-dir` and an ACL that excludes the worker). Because even then a swap is conceivable, the owner-side hash is the out-of-band one printed above, and the owner reviews the diff itself (below): the manifest is advisory.

## 2. Owner side (Windows PowerShell 5.1, one-liners, pure ASCII script)
First (the base must be known locally, and `origin/main` must exist):

```
git -C C:\HASM\Repository fetch origin
```

Import (the exact command is printed by the export tool; `-ExpectedSha256` is the value you wrote down):

```
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'C:\HASM\Repository\scripts\ops\local-sdk\windows\Import-HasmLocalSdkBundle.ps1' -Manifest 'C:\HASM\transfer\LS-001-<head12>.manifest.json' -ExpectedSha256 <sha256> -ExpectedHead <head sha>
```

(Until this script is on `main`, copy it from the reviewed branch to a folder outside the repository and give that path to `-File`.) The script: first copies the manifest and the bundle into a private owner-only temp directory (ACL: current user only; removed at the end) and uses ONLY that copy from then on, so a swap in the transfer directory after the copy cannot matter (review M-2); requires the manifest `head_sha` to equal `-ExpectedHead`, and verifies the bundle sha256 of the copy against the manifest AND `-ExpectedSha256`; ties the bundle file name to `<task_id>-<first 12 of head>.bundle` and the branch to the task id; requires the bundle header prerequisite to be exactly the manifest `base_sha`; refuses an expired lease without `-AllowExpiredLease`; validates the manifest shape before fetching and removes the imported branch again (only if this run created or replaced it) on ANY error after the fetch (review L-1); `git bundle verify`; requires exactly one ref in the bundle equal to the manifest branch and head; requires the base to be an ancestor of `origin/main`; fetches ONLY `refs/heads/local/<task>` with `git fetch <bundle> refs/heads/local/<task>:refs/heads/local/<task>` into a LOCAL branch (no hooks run: `core.hooksPath` points at a missing directory, `gc.auto=0`); refuses and removes the imported branch again when the diff `origin/main...local/<task>` touches a protected path (checked after normalising Windows path forms: trailing dots and spaces, `::$DATA` and any `:` in a path, 8.3 `~1` names, reserved device names CON PRN AUX NUL COMn LPTn, case; such a path is refused even where Git would accept it; a legitimate file name containing `~<digit>` is refused too, fail safe), a symlink, a submodule, a non-regular mode, or differs from the manifest file list; prints `git log --oneline` and `git diff --stat`; and NEVER pushes. A local branch of that name that already exists is refused; to replace it deliberately pass `-ReplaceExisting -ExpectedOldSha <sha it has now>` (lease semantics: it is replaced only if it still has exactly that sha; the checked-out branch is never replaced).

Then review the real diff yourself (`git diff origin/main...local/LS-001-pg-validation`; the manifest does not replace this), and push. The last line the script prints is the push command; it pushes ONLY the one branch, never `main`:

```
git push --dry-run origin refs/heads/local/LS-001-pg-validation:refs/heads/local/LS-001-pg-validation
git push origin refs/heads/local/LS-001-pg-validation:refs/heads/local/LS-001-pg-validation
```

(run from `C:\HASM\Repository`). Git Credential Manager uses your existing credentials; they never reach WSL, the broker or the worker. Do not push with `--force`, and never push `main`.

## 3. Cloud lead intake (after the owner's push)
Use a clone OWNED by the lead (never a worker path). `<head>` is the sha of `origin/local/LS-001-pg-validation`; `<token>` is the live fencing token the lead holds for the reservation; the commit list is the `{commits:[{sha,message}],comments:[]}` JSON of that range.
```
git fetch origin local/LS-001-pg-validation
git rev-parse origin/local/LS-001-pg-validation
git log --format=%H%x00%B%x01 <base_sha>..origin/local/LS-001-pg-validation      # build commits.json from it
node scripts/ops/local-sdk-verify.js check-diff --reservation <rsv.json> --repo <clone> --head <head> --branch local/LS-001-pg-validation
node scripts/ops/local-sdk-verify.js verify-push --reservation <rsv.json> --repo <clone> --head <head> --branch local/LS-001-pg-validation --commits commits.json --current-token <token> --lock-json <lock.json> --cloud-login <cloud-bot> --pushed
```
The full option semantics are in `docs/LOCAL-SDK-VERIFIER-CONTRACT.md` (`verify-push` also needs the reservation in status IN_PROGRESS and the trusted lock facts; if the broker already moved it to REVIEW_REQUIRED use `check-diff` and `check-fence`). Any violation is QUARANTINE (never reviewed or merged). Then a normal Pull Request from the branch (Cloud opens it), independent full-diff review, exact-head CI and the unchanged merge gates. There is no direct push to `main` and the bundle path never replaces review.

## 4. Verification status
- Executed here (Linux, Node 22, git 2.43, pwsh 7.4.6): `scripts/ops/local-sdk/tests/export-bundle.test.js` (export refusals and bundle content, network-free run, import script behaviour against a scratch Windows-like layout).
- NOT VERIFIED: Windows PowerShell 5.1, real `C:\HASM\...` paths, Git Credential Manager, drvfs ownership/ACL of the transfer directory, interaction with the real broker state files, real `git push`. The script is written for 5.1 (no PS7 syntax, ASCII, StrictMode, native calls with `$ErrorActionPreference='Continue'` and `$LASTEXITCODE`, `[string[]]` results inside an object so nothing unwraps) but ran only under pwsh 7.
