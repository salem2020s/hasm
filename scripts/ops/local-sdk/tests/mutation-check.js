'use strict';
// Mutation spot checks of the three critical rules. Each mutation is applied to a COPY of the tree; the matching test file must then FAIL (the mutant is killed).
// Output: one JSON object; exit 0 only if every mutant was killed and the unmutated copy passes.
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');

const SRC = path.resolve(__dirname, '..', '..', '..', '..');       // repository root
const MUTANTS = [
  { id: 'single-lock-admission-atomicity', file: 'scripts/ops/local-sdk/broker/broker.js', test: 'broker.test.js',
    from: "const a = await this.lock.acquire(timeoutMs === undefined ? this.cfg.lock.timeout_ms : timeoutMs, `broker-${process.pid}`);", to: 'const a = { handle: { lost: true } };' },
  { id: 'hash-pin', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: 'if (h !== pins.files[f])', to: 'if (false)' },
  { id: 'no-root-exec', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: 'if (!ROOT_BINARIES.has(bin) && !inPin) throw', to: 'if (false) throw' },
  // review H1: the cluster creation step gets its OWN network namespace (namespace split): the test step can no longer reach the cluster
  { id: 'namespace-split', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: "{ id: 'create-cluster', who: 'root', argv: [`${base}/scripts/test-pg/new-test-cluster.sh`]", to: "{ id: 'create-cluster', who: 'root', argv: ['/usr/bin/unshare', '--net', '--', `${base}/scripts/test-pg/new-test-cluster.sh`]" },
  // review H2: a caller-selected boundary config is accepted in production
  { id: 'caller-config-accepted', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: "if (env.HASM_SDK_ENV !== 'test') { const inst = installedConfigPath();", to: "if (false) { const inst = installedConfigPath();" },
  // review M4: the root wrapper ignores local_workers_enabled
  { id: 'workers-flag-ignored', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: '    verifyUnprivAccount(cfg);\n    assertWorkersEnabled(cfg);', to: '    verifyUnprivAccount(cfg);' },
  // admission interface: the SO_PEERCRED uid allow-list check is removed
  { id: 'peer-uid-check-removed', file: 'scripts/ops/local-sdk/broker/admission-front.py', test: 'admission.test.js', from: '            if uid not in allowed:                                   # PEER-UID CHECK (mutation-checked)\n                return\n', to: '            pass\n' },
  // owner decision 2: the dry-run Probe mutex name is accepted as a lock name
  { id: 'probe-mutex-name-accepted', file: 'scripts/ops/local-sdk/broker/config.js', test: 'kit.test.js', from: "if (/probe/i.test(String(l.name))) errs.push(", to: "if (false && /probe/i.test(String(l.name))) errs.push(" },
  // review NEW-H1: git option/command pass-through for the worker (the console allows a git command again)
  { id: 'worker-git-passthrough', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "    return False, f'tool {tool} is not allowed for a worker (no shell, no git, no network, no MCP)'", to: "    if tool == 'Bash' and str(inp.get('command', '')).startswith('git '): return True, ''\n    return False, f'tool {tool} is not allowed for a worker (no shell, no git, no network, no MCP)'" },
  // review NEW-H1: the repository config allow-list check of the broker-side git is skipped (core.fsmonitor and friends would run)
  { id: 'repo-config-check-skipped', file: 'scripts/ops/local-sdk/task/local-sdk-task.js', test: 'kit.test.js', from: 'if (!checked.has(cwd)) { checkRepoConfig(cwd); checked.add(cwd); }', to: 'if (!checked.has(cwd)) { checked.add(cwd); }' },
  // review NEW2-M2: the mount allow-list of the self-check is not enforced (an unexpected mount, e.g. a relocated drive, no longer refuses the step)
  { id: 'mount-allow-list-not-enforced', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: 'print "unexpected mount " mp " (" ft ")"; bad = 1', to: 'print "unexpected mount " mp " (" ft ")"' },
  // review NEW2-M2: the seccomp filter (AF_VSOCK etc.) is not installed before the worker command
  { id: 'seccomp-removed', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: '-- python3 -I /.seccomp.py -- "$@"', to: '-- "$@"' },
  // review NEW2-M1: the package cache is not compared with its manifest (a changed package would be restored)
  { id: 'cache-manifest-not-verified', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: 'if (m.files[f] !== h) throw refuse(`CACHE_CHANGED: ${f}`);', to: '' },
  // review NEW2-M3: the validation driver runs the boundary selfcheck from the checkout instead of the installed release
  { id: 'selfcheck-from-checkout', file: 'scripts/ops/local-sdk/tests/validate-driver.js', test: 'installed.test.js', from: "const sc = path.join(cur, 'scripts/ops/local-sdk/pg-boundary/selfcheck.js');", to: "const sc = path.join(REPO, 'scripts/ops/local-sdk/pg-boundary/selfcheck.js');" },
  // review NEW2-L2: a policy-decision timeout in the console hook ALLOWS the tool call (fail open)
  { id: 'hook-timeout-fails-open', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "    except Exception: return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'deny', 'permissionDecisionReason': 'the policy decision timed out (fail closed)'}}", to: "    except Exception: return {}" },
  // review NEW-M1: root writes the pg result into the broker-writable queue directory again (symlink follow)
  { id: 'root-write-through-broker-dir', file: 'scripts/ops/local-sdk/pg-boundary/drain.js', test: 'kit.test.js', from: "writeStatus(cfg.status_root, m[1], m[2], { exit: r.exit, summary: r.summary, at: new Date().toISOString() });", to: "fs.writeFileSync(path.join(dir, n.replace(/\\.req$/, '.done')), JSON.stringify({ exit: r.exit, summary: r.summary }));" },
  // review NEW-M5: a caller-supplied --summary is accepted in production
  { id: 'caller-summary-accepted', file: 'scripts/ops/local-sdk/broker/local-sdk-ctl.js', test: 'kit.test.js', from: "if (a.summary !== undefined && env.HASM_SDK_ENV !== 'test') throw", to: "if (false) throw" },
  // round 3 review R3-M1: io_uring (creates AF_VSOCK sockets without the socket system call), clone(CLONE_NEW*) and the x32 number range are not filtered
  { id: 'io-uring-allowed', file: 'scripts/ops/local-sdk/pg-boundary/seccomp-exec.py', test: 'boundary.test.js', from: 'io_uring_setup=425, io_uring_enter=426, io_uring_register=427, ', to: '' },
  { id: 'clone-newuser-allowed', file: 'scripts/ops/local-sdk/pg-boundary/seccomp-exec.py', test: 'boundary.test.js', from: 'prog += [ins(0x15, 0, len(clone_blk), NR_CLONE)] + clone_blk', to: '' },
  { id: 'x32-guard-removed', file: 'scripts/ops/local-sdk/pg-boundary/seccomp-exec.py', test: 'boundary.test.js', from: 'prog += [ins(0x35, 0, 1, 0x40000000), ins(0x06, 0, 0, RET_ERRNO)]', to: '' },
  // R3-M2: the existence of /usr/lib/wsl (present on every WSL2 distribution) refuses every step again
  { id: 'usr-lib-wsl-refused', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: 'for p in /init /run /mnt /sys /media /boot /mnt/c /run/WSL; do', to: 'for p in /init /run /mnt /sys /media /boot /mnt/c /run/WSL /usr/lib/wsl; do' },
  // R3-L1: inherited descriptors are not closed before the sandbox starts
  { id: 'inherited-fds-not-closed', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: "'--', ...closeFdsArgv(['/bin/sh'", to: "'--', ...(['/bin/sh'" },
  // R3-L2: the root stays writable; the stray-path walk is not enforced
  { id: 'root-left-writable', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: 'mount -o remount,rw /; rmdir /.old; mount -o remount,ro /\n', to: 'mount -o remount,rw /; rmdir /.old\n' },
  { id: 'stray-path-walk-not-enforced', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: 'print "unexpected path " $0; bad = 1', to: 'print "unexpected path " $0' },
  // R3-L5: exit 137 is always reported as a timeout; the drain has no overall limit; the console allows wildcard patterns that match .git
  { id: 'killed-reported-as-timeout', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: 'const fired = step.timeout_s && (Date.now() - t0) >= step.timeout_s * 1000 - 250;', to: 'const fired = true;' },
  { id: 'drain-limit-removed', file: 'scripts/ops/local-sdk/pg-boundary/drain.js', test: 'boundary.test.js', from: 'if (now() - t0 >= limitMs) {', to: 'if (false) {' },
  { id: 'git-wildcard-pattern-allowed', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "if c != '*' or recursive: return False", to: 'pass' },
  // follow-up L-4: the non-printable/separator character check is removed (also for path inputs)
  { id: 'unprintable-chars-allowed', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "def _unprintable(v): return any(", to: "def _unprintable(v): return False and any(" },
  // follow-up R4-L2/L3: the seccomp architecture check, the socketpair family rule and the new mount/LSM call numbers
  { id: 'seccomp-arch-check-removed', file: 'scripts/ops/local-sdk/pg-boundary/seccomp-exec.py', test: 'boundary.test.js', from: 'prog = [LD_ARCH, ins(0x15, 1, 0, AUDIT), ins(0x06, 0, 0, RET_KILL), LD_NR]', to: 'prog = [LD_NR]' },
  { id: 'seccomp-socketpair-allowed', file: 'scripts/ops/local-sdk/pg-boundary/seccomp-exec.py', test: 'boundary.test.js', from: 'prog += family_block(NR_SOCKETPAIR)\n', to: '' },
  { id: 'seccomp-new-mount-lsm-calls-allowed', file: 'scripts/ops/local-sdk/pg-boundary/seccomp-exec.py', test: 'boundary.test.js', from: 'open_tree_attr=467, listmount=458, statmount=457, lsm_get_self_attr=459, lsm_set_self_attr=460, lsm_list_modules=461, ', to: '' },
  { id: 'copy-tree-in-host-netns', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: "{ env: { PATH: '/usr/bin:/bin' }, net: 'private', ro: [src], rw: [copy] }) },", to: "{ env: { PATH: '/usr/bin:/bin' }, ro: [src], rw: [copy] }) }," },
  // follow-up R5-L1: whitespace/comma/control characters in a glob are accepted again (the tool splits on them)
  { id: 'glob-separators-allowed', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "if _unprintable(v): return False", to: 'pass' },
  { id: 'slash-free-glob-allowed', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "        if not anc: return False   # R5-L1", to: "        if False: return False   # R5-L1" },
  // follow-up R4-L1: a wildcard first component (`*/config`, `**`) is accepted without an explicit literal directory prefix; Grep without a path is accepted
  { id: 'unanchored-wildcard-allowed', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: '        anc = anchored(v)\n', to: '        anc = True\n' },
  { id: 'grep-without-path-allowed', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "if inp.get('path') is None: return False, 'Grep needs a path argument inside the worktree'\n            if inside(inp['path']) == '.'", to: "if inside(inp.get('path') or 'src') == '.'" },
  { id: 'locked-mode-not-used', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: "const locked = listFiles(plan0.ro).some((f) => /(^|\\/)packages\\.lock\\.json$/.test(f));", to: 'const locked = false;' },
  // follow-up V-23: the checkpoint [LOCAL-SYNC] text loses its Local-SDK-Fence line
  { id: 'sync-text-fence-line-removed', file: 'scripts/ops/local-sdk/task/local-sdk-task.js', test: 'kit.test.js', from: " `Local-SDK-Fence: ${rsv.reservation_id}:${token}`, ''].join", to: " ''].join" },
  // owner-side bundle transfer (F-04): export tool and Windows import script
  { id: "export-per-commit-path-check-removed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "    check(entries, `commit ${c.sha.slice(0, 12)}`);\n", to: "    // mutant: per-commit path check removed\n" },
  { id: "export-fence-check-removed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "if (fr.length) throw new Refused('FENCE'", to: "if (false) throw new Refused('FENCE'" },
  { id: "export-author-convention-removed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "if (an !== WORKER_IDENT.name || ae !== WORKER_IDENT.email || cn !== WORKER_IDENT.name || ce !== WORKER_IDENT.email) throw", to: "if (false) throw" },
  { id: "export-bundle-without-base-prerequisite", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "`refs/heads/${rsv.branch}`, `^${rsv.base_sha}`), 'git bundle create'", to: "`refs/heads/${rsv.branch}`), 'git bundle create'" },
  { id: "export-binary-cap-removed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "if (isBin && size >", to: "if (false && size >" },
  { id: "export-repo-config-allow-list-removed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "if (!ok) throw new Refused('REPO_CONFIG'", to: "if (false) throw new Refused('REPO_CONFIG'" },
  { id: "export-overwrite-check-removed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "if (fs.existsSync(path.join(transfer, n))) throw new Refused('EXISTS'", to: "if (false) throw new Refused('EXISTS'" },
  { id: "export-alternates-shallow-allowed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "if (fs.existsSync(path.join(g, f))) throw new Refused('REPO_CONFIG'", to: "if (false) throw new Refused('REPO_CONFIG'" },
  { id: "import-ps1-bundle-hash-not-compared", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($actual -ne $bsha) {", to: "if ($false) {" },
  { id: "import-ps1-protected-path-not-refused", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if (Test-Protected $path) {", to: "if ($false) {" },
  { id: "import-ps1-lease-not-checked", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($ExpectedOldSha.Trim().ToLowerInvariant() -ne $oldSha) {", to: "if ($false) {" },
  { id: "import-ps1-existing-branch-overwritten", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if (-not $ReplaceExisting) { Stop-Import", to: "if ($false) { Stop-Import" },
  // review fixes M-1/M-2/M-3/L-1/L-2/L-3 of the bundle transfer (raise-only)
  { id: "export-git-runs-on-worker-repo", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "try { snapshot = GC.createSnapshot(repo); }", to: "try { snapshot = { snap: repo, dirs: GC.createSnapshot(repo).dirs, cleanup() {} }; }" },
  { id: "export-expired-lease-allowed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "L.validateReservation(rsv, now, { allowExpired });", to: "L.validateReservation(rsv, now, { allowExpired: true });" },
  { id: "export-symbolic-branch-ref-followed", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "if (e instanceof L.InputError) throw new Refused('BRANCH_SYMBOLIC'", to: "if (false) throw new Refused('BRANCH_SYMBOLIC'" },
  { id: "export-expired-flag-not-in-manifest", file: "scripts/ops/local-sdk/broker/export-bundle.js", test: "export-bundle.test.js", from: "reservation_expired_at_export: now > L.ts(rsv.expires_at), commits", to: "reservation_expired_at_export: false, commits" },
  { id: "import-ps1-expected-head-not-compared", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($head -cne $wantHead) {", to: "if ($false) {" },
  { id: "import-ps1-expired-lease-not-refused", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($expired -and -not $AllowExpiredLease) {", to: "if ($false) {" },
  { id: "import-ps1-works-from-transfer-dir-not-copy", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "[System.IO.File]::Copy($srcBundle, $bundle)", to: "$bundle = $srcBundle" },
  { id: "import-ps1-prerequisite-not-compared", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($prereq.Count -ne 1 -or $prereq[0] -cne $base) {", to: "if ($false) {" },
  { id: "import-ps1-file-name-not-tied-to-head", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($bfile -cne ($taskId + '-' + $head.Substring(0, 12) + '.bundle')) {", to: "if ($false) {" },
  { id: "import-ps1-no-rollback-on-unexpected-error", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "} catch {\n  Restore-Import\n  throw", to: "} catch {\n  throw" },
  { id: "import-ps1-device-names-not-protected", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($stem -match '^(con|", to: "if ($false -and $stem -match '^(con|" },
  { id: "import-ps1-alternate-streams-not-protected", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($raw.Contains(':')) { return $true }", to: "" },
  { id: "import-ps1-trailing-dot-space-not-normalised", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "$t = $seg.TrimEnd('.', ' ')", to: "$t = $seg" },
  { id: "import-ps1-short-names-not-protected", file: "scripts/ops/local-sdk/windows/Import-HasmLocalSdkBundle.ps1", test: "export-bundle.test.js", from: "if ($t -match '~[0-9]') { return $true }", to: "" },
  // F-01/F-04 (Windows encodings): the kit policy reader no longer tolerates a BOM / UTF-16, the JSON text keeps a BOM, the console forwards a BOM reservation
  { id: 'kit-policy-bom-not-tolerated', file: 'scripts/ops/local-sdk/broker/kit-policy.js', test: 'kit.test.js', from: 'parseKitPolicy(L.readTextFileTolerant(file))', to: "parseKitPolicy(fs.readFileSync(file, 'utf8'))" },
  { id: 'utf16le-bom-not-decoded', file: 'scripts/ops/local-sdk/lib.js', test: 'kit.test.js', from: "if (buf.length >= 2 && buf[0] === 0xff && buf[1] === 0xfe) return", to: "if (false) return" },
  { id: 'reservation-json-bom-not-stripped', file: 'scripts/ops/local-sdk/lib.js', test: 'kit.test.js', from: "  text = stripBom(text);\n", to: "" },
  { id: 'console-reservation-bom-not-handled', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "'utf-16' if raw[:2] in (b'\\xff\\xfe', b'\\xfe\\xff') else 'utf-8-sig'", to: "'utf-8'" },
  // F-05: DNS (host resolver copy) must be given ONLY to the networked prefetch step, never to a worker step
  { id: 'dns-for-every-step', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'preflight.test.js', from: 'dns: dns === true,', to: 'dns: true,' },
  { id: 'dns-default-in-script', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'preflight.test.js', from: 'if [ "$DNS" = yes ]; then', to: 'if true; then' },
  // F-14: --prefix with the production account names must be refused
  { id: 'prefix-creates-real-accounts', file: 'scripts/ops/local-sdk/install/install-wsl.sh', test: 'preflight.test.js', from: 'if [[ -n "${PREFIX}" && "${PREFIX_REAL}" != yes ]]; then', to: 'if false; then' },
  // preflight: an old dotnet (9) is accepted as the .NET 10 SDK
  { id: 'preflight-dotnet-version-ignored', file: 'scripts/ops/local-sdk/install/preflight.js', test: 'preflight.test.js', from: 'major.includes(MIN.dotnet)', to: 'major.length > 0' },
  // lifecycle fixes: fenceCheck export (F-01), broker-derived facts (F-02), live status fact (F-03)
  { id: 'fence-check-export-removed', file: 'scripts/ops/local-sdk/lib.js', test: 'kit.test.js', from: 'fenceOf, checkFence, fenceCheck,', to: 'fenceOf, checkFence,' },
  { id: 'broker-trusts-worker-checkpoint-facts', file: 'scripts/ops/local-sdk/broker/broker.js', test: 'lifecycle.test.js', from: 'const derived = r0 ? await this.deriveFacts(this._derived(r0), hint) : null;', to: 'const derived = r0 ? hint : null;' },
  { id: 'derived-head-not-compared', file: 'scripts/ops/local-sdk/broker/broker.js', test: 'lifecycle.test.js', from: 'if (checkpoint && derived.git && checkpoint.head !== derived.git.head_sha) reasons.push(', to: 'if (false) reasons.push(' },
  { id: 'live-status-not-checked', file: 'scripts/ops/local-sdk-verify.js', test: 'kit.test.js', from: "if (typeof facts.live_status !== 'string' || facts.live_status !== 'IN_PROGRESS') reasons.push(", to: 'if (false) reasons.push(' },
  { id: 'attested-file-status-not-checked', file: 'scripts/ops/local-sdk-verify.js', test: 'kit.test.js', from: "if (rsv.status !== 'RESERVED') reasons.push(L.R('STATUS_NOT_ACTIVE', `attested file status", to: "if (false) reasons.push(L.R('STATUS_NOT_ACTIVE', `attested file status" },
  // review H1: git must never run against the worker-owned repository or read its config; the snapshot environment must forbid lazy fetch and every protocol
  { id: 'snapshot-config-copied-from-worktree', file: 'scripts/ops/local-sdk/broker/git-collect.js', test: 'lifecycle.test.js', from: "fs.writeFileSync(path.join(snap, 'config'), SNAP_CONFIG);", to: "fs.copyFileSync(path.join(dirs.commonDir, 'config'), path.join(snap, 'config'));" },
  { id: 'snapshot-lazy-fetch-allowed', file: 'scripts/ops/local-sdk/broker/git-collect.js', test: 'lifecycle.test.js', from: "GIT_NO_LAZY_FETCH: '1'", to: "GIT_NO_LAZY_FETCH: '0'" },
  { id: 'snapshot-protocols-allowed', file: 'scripts/ops/local-sdk/broker/git-collect.js', test: 'lifecycle.test.js', from: "GIT_ALLOW_PROTOCOL: 'none'", to: "GIT_ALLOW_PROTOCOL: 'ext:file:ssh'" },
  { id: 'process-ledger-ignored', file: 'scripts/ops/local-sdk/tests/cleanup.js', test: 'kit.test.js', from: '|| hasRunId(pid) || ledgerHas(pid); }', to: '|| hasRunId(pid); }' },
  // F-08: the residue cleanup of uids 59900-59999 kills processes of other runs; unknown flags start a full validation
  { id: 'cleanup-kills-foreign-processes', file: 'scripts/ops/local-sdk/tests/cleanup.js', test: 'kit.test.js', from: '&& isOurs(i.pid) === wantOurs) out.push(i);', to: ') out.push(i);' },
  // (no mutant for the driver's usage check: with it removed the mutated driver would start a real validation from inside its own test, recursively; the usage test in kit.test.js covers it directly)
  // review N1/N2 (delta): a FIFO swapped over .git/HEAD must never block the broker; a worktree with alternates or a .git pointer file is refused
  { id: 'snapshot-reads-block-on-fifo', file: 'scripts/ops/local-sdk/broker/git-collect.js', test: 'lifecycle.test.js', from: ' | fs.constants.O_NONBLOCK);', to: ');' },
  { id: 'snapshot-alternates-allowed', file: 'scripts/ops/local-sdk/broker/git-collect.js', test: 'lifecycle.test.js', from: "if (fs.existsSync(path.join(objs, 'info', 'alternates'))) throw", to: "if (false) throw" },
];
function copyTree(dst) {
  for (const rel of ['scripts/ops/local-sdk', 'docs/local-sdk']) fs.cpSync(path.join(SRC, rel), path.join(dst, rel), { recursive: true, filter: (s) => !s.includes('node_modules') });
  for (const f of ['scripts/ops/local-sdk-verify.js', 'scripts/ops/local-sdk-validate.sh']) fs.cpSync(path.join(SRC, f), path.join(dst, f));   // the verifier CLI (F-03) and the validate entry point (F-08) are exercised by kit.test.js
}
function run(root, test) {
  if (test.endsWith('.py')) {
    const py = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x)); const dir = path.join(root, 'scripts/ops/local-sdk/tests', path.dirname(test));
    const r = spawnSync(py, ['-W', 'ignore', '-m', 'unittest', path.basename(test, '.py')], { cwd: dir, encoding: 'utf8', env: { ...process.env, HASM_SDK_ENV: 'test' }, timeout: 960000 }); const n = /Ran (\d+) tests?/.exec(r.stderr || ''); const f = /failures=(\d+)/.exec(r.stderr || ''); const e = /errors=(\d+)/.exec(r.stderr || '');
    const fail = (f ? Number(f[1]) : 0) + (e ? Number(e[1]) : 0); return { pass: Math.max(0, (n ? Number(n[1]) : 0) - fail), fail: r.status === 0 ? 0 : Math.max(1, fail), skipped: 0, status: r.status };
  }
  const r = spawnSync('/usr/bin/timeout', ['-k', '15', '-s', 'TERM', '900', process.execPath, '--test', '--test-timeout=120000', path.join(root, 'scripts/ops/local-sdk/tests', test)], { encoding: 'utf8', env: { ...process.env, LSB_BROKER_DIR: '', LSB_BOUNDARY_DIR: '' }, timeout: 960000 });
  const m = (k) => Number((/^# (?:pass|fail) (\d+)/m.exec(r.stdout.replace(new RegExp(`^# (?!${k})\\w+ \\d+$`, 'gm'), '')) || [])[1] || 0);
  const num = (k) => { const x = new RegExp(`^# ${k} (\\d+)`, 'm').exec(r.stdout); return x ? Number(x[1]) : 0; };
  return { pass: num('pass'), fail: num('fail'), skipped: num('skipped'), status: r.status, timed_out: r.status === 124 || r.status === null, cancelled: num('cancelled'), total: num('tests'), _m: m };
}
const CL = require('./cleanup');
const results = []; const baseCache = {};
for (const m of MUTANTS.filter((x) => !process.env.MUT_ONLY || x.id === process.env.MUT_ONLY)) {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'lsmut-')); copyTree(tmp);
  const f = path.join(tmp, m.file); const src = fs.readFileSync(f, 'utf8');
  const base = baseCache[m.test] || (baseCache[m.test] = run(tmp, m.test));
  if (!src.includes(m.from)) { results.push({ id: m.id, status: 'ERROR', detail: 'mutation anchor not found' }); fs.rmSync(tmp, { recursive: true, force: true }); continue; }
  fs.writeFileSync(f, src.replace(m.from, m.to));
  const mut = run(tmp, m.test); if (mut.cancelled > 0) mut.fail += mut.cancelled;      // a cancelled (hung) test of a MUTANT counts as a failure; a cancelled baseline is an ERROR below
  const incomplete = (x) => x.timed_out || x.cancelled > 0 || (x.total !== undefined && x.total !== x.pass + x.fail + x.skipped);
  // the baseline must be complete; a mutant run may be cut short only when it already FAILED (a mutant that crashes or hangs the suite is killed), never when it looks green
  if (incomplete(base) || (mut.fail === 0 && (incomplete(mut) || (base.total !== undefined && mut.total !== base.total)))) { results.push({ id: m.id, status: 'ERROR', detail: 'the test run was incomplete (timed out, cancelled, or fewer tests ran than in the baseline): a partial result is never counted as survived or killed', base: { pass: base.pass, fail: base.fail, cancelled: base.cancelled, total: base.total }, mutant: { pass: mut.pass, fail: mut.fail, cancelled: mut.cancelled, total: mut.total } }); CL.killTestProcesses(0); CL.scrubFixtures(); fs.rmSync(tmp, { recursive: true, force: true }); continue; }
  const skippedAll = base.pass === 0;
  results.push({ id: m.id, test: m.test, baseline: { pass: base.pass, fail: base.fail, skipped: base.skipped }, mutant: { pass: mut.pass, fail: mut.fail }, killed: base.fail === 0 && mut.fail > 0, status: skippedAll ? 'NOT_VERIFIED' : (base.fail === 0 && mut.fail > 0 ? 'KILLED' : 'SURVIVED') });
  const left = CL.killTestProcesses(0).length;      // review R3-L4: a mutant that removes a kill mechanism leaves processes by construction: they are killed (pid + start time) and counted
  results[results.length - 1].killed_leftover_processes = left; CL.scrubFixtures();
  fs.rmSync(tmp, { recursive: true, force: true });
}
const ok = results.every((r) => r.status === 'KILLED');
process.stdout.write(JSON.stringify({ gate: 'mutation_spot_checks', status: ok ? 'PASS' : (results.some((r) => r.status === 'SURVIVED' || r.status === 'ERROR') ? 'FAIL' : 'NOT_VERIFIED'), results }) + '\n');
process.exitCode = ok ? 0 : 1;
