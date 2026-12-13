'use strict';
// Installer tests: pure logic, bash installer in a sandbox prefix (root), static checks of the PowerShell files (no Windows here: NOT VERIFIED on Windows).
require('./tmpguard');
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const REPO = path.resolve(__dirname, '..', '..', '..', '..');
const INST = path.join(REPO, 'scripts/ops/local-sdk/install');
const I = require(path.join(INST, 'install-logic.js'));
const { normalizeConfig } = require('../broker/config.js');
const IS_ROOT = process.getuid && process.getuid() === 0;
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'lsinst-'));

// ------------------------------------------------------------- generated config (policy mapping itself is tested in kit.test.js)
const OWNER = { wsl_distribution: 'Ubuntu-24.04', sample_interval_seconds: 5, low_cpu_window_seconds: 30, high_cpu_window_seconds: 15, scale_out_cpu_below_percent: 65, pause_cpu_above_percent: 85, minimum_wsl_available_gib: 4,
  minimum_windows_available_gib: 4, minimum_windows_disk_free_gib: 20, windows_workspace: 'C:\\HASM\\Repository', default_pg_capacity: 2, maximum_pg_capacity: 3, idle_pg_workers: 0, maximum_heavy_builds: 1, maximum_local_agents: 2 };
const mkKit = (P, over = {}) => { fs.mkdirSync(path.join(P, 'kit'), { recursive: true }); fs.writeFileSync(path.join(P, 'kit', 'hasm_resource_policy.json'), JSON.stringify({ ...OWNER, ...over })); };
test('config: generated broker config is valid, workers disabled, owner policy mapped, production mutex, hash-pinned adapters', () => {
  const d = tmp(); mkKit(d); const k = I.readKit(path.join(d, 'kit')); const man = I.adapterManifest(path.join(INST, 'adapters'));
  const c = I.buildConfig({ kitPolicy: k.policy, stateDir: '/var/lib/hasm-sdk/state', releaseAdapterDir: '/opt/hasm-sdk/current/scripts/ops/local-sdk/install/adapters', manifest: man, socketPath: '/var/lib/hasm-sdk/sock/admission.sock' });
  const n = normalizeConfig(c); assert.equal(n.policy.local_workers_enabled, false);
  assert.deepEqual([n.policy.pg_workers_idle, n.policy.pg_workers_default, n.policy.pg_workers_max, n.policy.cpu_admit_below_pct, n.policy.cpu_stop_above_pct, n.policy.ram_min_gib, n.policy.local_agent_limit], [0, 2, 3, 65, 85, 4, 2]);
  assert.equal(n.lock.provider, 'command'); assert.equal(n.lock.name, 'Global\\HASM-BuildLock-v1'); assert.deepEqual(n.lock.command, []); assert.match(n.lock.adapter.sha256, /^[0-9a-f]{64}$/); assert.equal(n.lock.adapter.sha256, man.files['hasm-mutex-adapter.ps1']);
  assert.equal(n.sampler.provider, 'wsl-host'); assert.equal(n.sampler.adapter.sha256, man.files['hasm-sampler-adapter.ps1']); assert.equal(n.test_mode, false); assert.deepEqual(n.admission.allowed_uids, [1000]);
});
test('merge: an existing config is never replaced; differences are only reported', () => {
  const d = tmp(); mkKit(d); const k = I.readKit(path.join(d, 'kit')); const man = I.adapterManifest(path.join(INST, 'adapters'));
  const fresh = I.buildConfig({ kitPolicy: k.policy, stateDir: '/s', releaseAdapterDir: '/a', manifest: man, socketPath: '/s/a.sock' }); const ex = JSON.parse(JSON.stringify(fresh)); ex.policy.local_agent_limit = 1; ex.policy.cpu_admit_below_pct = 50; ex.custom = true;
  const m = I.mergeDecision(ex, fresh); assert.equal(m.action, 'keep'); assert.equal(m.config.policy.cpu_admit_below_pct, 50); assert.ok(m.tuned.some((t) => t.key === 'policy.local_agent_limit'));
  assert.equal(I.mergeDecision(null, fresh).action, 'create'); assert.equal(I.mergeDecision(fresh, fresh).tuned.length, 0);
  const ex2 = JSON.parse(JSON.stringify(fresh)); delete ex2.policy.ram_min_gib; const m2 = I.mergeDecision(ex2, fresh); assert.equal('ram_min_gib' in m2.config.policy, false); assert.ok(m2.tuned.some((t) => t.key === 'policy.ram_min_gib'));
});
test('paths: Windows to WSL conversion', () => { assert.equal(I.winToWsl('C:\\HASM\\AgentSDK'), '/mnt/c/HASM/AgentSDK'); assert.throws(() => I.winToWsl('/x')); });

// ------------------------------------------------------------- bash installer in a sandbox prefix
const inst = (P, extra = []) => { if (!fs.existsSync(path.join(P, 'kit', 'hasm_resource_policy.json'))) mkKit(P); return spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', REPO, '--kit-dir', path.join(P, 'kit'), '--prefix', path.join(P, 'root'), '--skip-user', '--worker-user', T.worker, '--group', T.group, '--broker-user', T.broker, '--broker-uid', String(T.buid), ...extra], { encoding: 'utf8' }); };
const lastJson = (r) => JSON.parse(r.stdout.trim().split('\n').pop());
// Review NEW-M4: the sandbox installs use TEST names/uids (59900-59999) for the worker, the broker and the group; they never touch the production names (hasm-broker, hasm-sdk, uid 59870/59871) and
// delete ONLY what this run created. If a test name or uid is held by an account this run did not create, the sandbox-install tests are skipped (NOT VERIFIED), never forced.
const T = { worker: 'lsinstw', wuid: 59915, group: 'lsdkinsg', broker: 'lsdkinsb', buid: 59916 };
const has = (...a) => spawnSync('/usr/bin/getent', a, { encoding: 'utf8' }).status === 0;
const FOREIGN = IS_ROOT && [['passwd', T.worker], ['passwd', String(T.wuid)], ['group', T.worker], ['group', String(T.wuid)], ['group', T.group], ['passwd', T.broker], ['passwd', String(T.buid)], ['group', T.broker], ['group', String(T.buid)]].some((x) => has(...x));
const made = [];
if (IS_ROOT && !FOREIGN) { if (spawnSync('/usr/sbin/groupadd', ['-g', String(T.wuid), T.worker]).status === 0) made.push(['groupdel', T.worker]); if (spawnSync('/usr/sbin/useradd', ['-u', String(T.wuid), '-g', String(T.wuid), '-M', '-N', '-s', '/usr/sbin/nologin', T.worker]).status === 0) made.unshift(['userdel', T.worker]); }
const rt = IS_ROOT && !FOREIGN ? test : (n) => test(n, { skip: IS_ROOT ? 'NOT VERIFIED: a test account is held by an account this run did not create (never forced)' : 'NOT VERIFIED: needs root' });
const doClean = () => { for (const g of [['/usr/sbin/groupdel', T.group], ['/usr/sbin/userdel', T.broker], ['/usr/sbin/groupdel', T.broker]]) if (IS_ROOT && !FOREIGN && has(g[0].endsWith('userdel') ? 'passwd' : 'group', g[1])) spawnSync(g[0], [g[1]]); /* created by the installer in THIS run: none existed at start */ for (const m of made.splice(0)) spawnSync(`/usr/sbin/${m[0]}`, [m[1]]); };
test.after(doClean); require('./cleanup').onExit(doClean);
rt('install-wsl: fresh install creates root-owned pinned release, configs with workers disabled', () => {
  const P = tmp(); mkKit(P); const r = inst(P); assert.equal(r.status, 0, r.stderr); const j = lastJson(r); assert.equal(j.workers_enabled, false);
  const root = path.join(P, 'root'); const rel = path.join(root, 'opt/hasm-sdk/releases', j.release);
  assert.ok(fs.existsSync(path.join(rel, 'SHA256SUMS'))); assert.equal(spawnSync('sha256sum', ['--quiet', '-c', 'SHA256SUMS'], { cwd: rel }).status, 0);
  const walk = (d) => fs.readdirSync(d, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? [path.join(d, e.name), ...walk(path.join(d, e.name))] : [path.join(d, e.name)]));
  for (const f of [rel, ...walk(rel)]) { const s = fs.statSync(f); assert.equal(s.uid, 0, f); assert.equal(s.mode & 0o022, 0, f); }
  const cfg = JSON.parse(fs.readFileSync(path.join(root, 'etc/hasm-sdk/broker.json'), 'utf8')); assert.equal(cfg.policy.local_workers_enabled, false); normalizeConfig(cfg); assert.equal(cfg.lock.name, 'Global\\HASM-BuildLock-v1'); assert.equal(JSON.parse(fs.readFileSync(path.join(rel, 'adapters.manifest.json'), 'utf8')).files['hasm-mutex-adapter.ps1'], cfg.lock.adapter.sha256);
  assert.ok(fs.existsSync(path.join(rel, 'scripts/ops/local-sdk/task/local-sdk-task.js')) && fs.existsSync(path.join(rel, 'scripts/ops/local-sdk/console/hasm_console_v07.py')) && !fs.existsSync(path.join(rel, 'scripts/ops/local-sdk/console/baseline')), 'task CLI and console v07 are installed, the v06 fixture is not');
  assert.equal(fs.readlinkSync(path.join(root, 'opt/hasm-sdk/current')), rel);
  assert.ok(!fs.existsSync(path.join(rel, 'scripts/ops/local-sdk/tests')), 'tests are not installed');
  fs.rmSync(P, { recursive: true, force: true });
});
rt('install-wsl: idempotent (second run changes nothing) and an owner-tuned config is never overwritten (backup + .new)', () => {
  const P = tmp(); mkKit(P); const a = lastJson(inst(P)); const b = inst(P); assert.equal(b.status, 0, b.stderr); assert.equal(lastJson(b).release, a.release); assert.match(b.stdout, /unchanged/);
  const cf = path.join(P, 'root/etc/hasm-sdk/broker.json'); const c = JSON.parse(fs.readFileSync(cf, 'utf8')); c.policy.cpu_admit_below_pct = 50; fs.writeFileSync(cf, JSON.stringify(c)); const before = fs.readFileSync(cf, 'utf8');
  const r = inst(P); assert.equal(r.status, 0, r.stderr); assert.equal(fs.readFileSync(cf, 'utf8'), before); assert.ok(fs.existsSync(cf + '.new')); assert.match(r.stdout, /owner-tuned values preserved/);
  const bk = fs.readdirSync(path.join(P, 'root/var/backups/hasm-sdk')).filter((x) => /^\d{8}T/.test(x) && fs.existsSync(path.join(P, 'root/var/backups/hasm-sdk', x, 'broker.json'))); assert.ok(bk.length >= 1); assert.equal(JSON.parse(fs.readFileSync(path.join(P, 'root/var/backups/hasm-sdk', bk[0], 'broker.json'), 'utf8')).policy.cpu_admit_below_pct, 50);
  fs.rmSync(P, { recursive: true, force: true });
});
rt('install-wsl: the owner policy is mapped, backed up (never modified), a bad policy fails closed, the source checkout is not modified', () => {
  const P = tmp(); mkKit(P, { default_pg_capacity: 1, maximum_pg_capacity: 2, scale_out_cpu_below_percent: 60 }); const pf = path.join(P, 'kit', 'hasm_resource_policy.json'); const orig = fs.readFileSync(pf);
  const before = spawnSync('git', ['-C', REPO, 'status', '--porcelain'], { encoding: 'utf8' }).stdout; const r = inst(P); assert.equal(r.status, 0, r.stderr);
  const cfg = JSON.parse(fs.readFileSync(path.join(P, 'root/etc/hasm-sdk/broker.json'), 'utf8')); assert.equal(cfg.policy.pg_workers_default, 1); assert.equal(cfg.policy.pg_workers_max, 2); assert.equal(cfg.policy.cpu_admit_below_pct, 60);
  assert.ok(fs.readFileSync(pf).equals(orig), 'the owner file is untouched'); const bk = fs.readdirSync(path.join(P, 'root/var/backups/hasm-sdk')).filter((x) => /^\d{8}T/.test(x)); assert.ok(bk.some((x) => fs.existsSync(path.join(P, 'root/var/backups/hasm-sdk', x, 'hasm_resource_policy.json'))));
  assert.equal(spawnSync('git', ['-C', REPO, 'status', '--porcelain'], { encoding: 'utf8' }).stdout, before); fs.rmSync(P, { recursive: true, force: true });
  const Q = tmp(); mkKit(Q, { mutexName: 'Global\\X' }); const r2 = inst(Q); assert.notEqual(r2.status, 0); assert.match(r2.stderr + r2.stdout, /not part of the owner policy/); assert.ok(!fs.existsSync(path.join(Q, 'root/etc/hasm-sdk/broker.json')));
  const Z = tmp(); fs.mkdirSync(path.join(Z, 'kit')); assert.notEqual(spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', REPO, '--kit-dir', path.join(Z, 'kit'), '--prefix', path.join(Z, 'root'), '--skip-user', '--worker-user', T.worker, '--group', T.group, '--broker-user', T.broker, '--broker-uid', String(T.buid)], { encoding: 'utf8' }).status, 0, 'no policy file = refused');
});
rt('install-wsl: a changed source creates a new release and keeps the previous one (rollback)', () => {
  const P = tmp(); mkKit(P); const S = path.join(P, 'src'); fs.cpSync(path.join(REPO, 'scripts/ops/local-sdk'), path.join(S, 'scripts/ops/local-sdk'), { recursive: true }); fs.cpSync(path.join(REPO, 'docs/local-sdk'), path.join(S, 'docs/local-sdk'), { recursive: true });
  const run = () => spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', S, '--kit-dir', path.join(P, 'kit'), '--prefix', path.join(P, 'root'), '--skip-user', '--worker-user', T.worker, '--group', T.group, '--broker-user', T.broker, '--broker-uid', String(T.buid)], { encoding: 'utf8' });
  const a = lastJson(run()); fs.appendFileSync(path.join(S, 'scripts/ops/local-sdk/broker/util.js'), '\n// change\n'); const b = lastJson(run());
  assert.notEqual(a.release, b.release); assert.ok(fs.existsSync(path.join(P, 'root/opt/hasm-sdk/releases', a.release))); assert.ok(fs.readdirSync(path.join(P, 'root/var/backups/hasm-sdk')).some((x) => x.startsWith('previous-release-')));
  fs.rmSync(P, { recursive: true, force: true });
});
rt('install-wsl: refuses bad arguments, a non-checkout source, a symlinked source file and an install dir inside the source', () => {
  const P = tmp(); mkKit(P);
  assert.notEqual(spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--bogus'], { encoding: 'utf8' }).status, 0);
  assert.notEqual(spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', P, '--prefix', P + '/r', '--skip-user'], { encoding: 'utf8' }).status, 0);
  assert.notEqual(inst(P, ['--uid', '0']).status, 0); assert.notEqual(inst(P, ['--user', 'Bad User']).status, 0);
  assert.notEqual(spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', REPO, '--prefix', REPO + '/x', '--skip-user'], { encoding: 'utf8' }).status, 0);
  fs.rmSync(P, { recursive: true, force: true });
});
test('install-wsl: bash syntax is valid and the script never writes to protected repository paths', () => {
  assert.equal(spawnSync('bash', ['-n', path.join(INST, 'install-wsl.sh')]).status, 0);
  const s = fs.readFileSync(path.join(INST, 'install-wsl.sh'), 'utf8'); for (const p of ['CLAUDE.md', '.github', 'tools/verify']) assert.ok(!new RegExp(`>>?\\s*"?\\$\\{?SRC\\}?[^\\n]*${p.replace('.', '\\.')}`).test(s), p);
  assert.ok(!/sudo|visudo|sudoers|NOPASSWD/.test(s.replace(/#.*$/gm, '')), 'installer must not grant sudo');
});

// ------------------------------------------------------------- PowerShell static checks (cannot be executed here: NOT VERIFIED on Windows)
const ps = (f) => fs.readFileSync(path.join(INST, f), 'utf8');
const PS_FILES = ['HasmSdkCommon.ps1', 'Install-HasmLocalSdk.ps1', 'Validate-HasmLocalSdk.ps1', 'Activate-HasmLocalSdk.ps1', 'Deactivate-HasmLocalSdk.ps1', 'Start-HasmLocalSdk.ps1', 'Status-HasmLocalSdk.ps1', 'Pause-HasmLocalSdk.ps1', 'Resume-HasmLocalSdk.ps1', 'Shutdown-HasmLocalSdk.ps1', 'Test-HasmLocalSdkWindows.ps1', 'adapters/hasm-mutex-adapter.ps1', 'adapters/hasm-sampler-adapter.ps1'];
const stripPs = (t) => t.replace(/<#[\s\S]*?#>/g, '').replace(/#.*$/gm, '').replace(/'[^']*'/g, "''");
test('powershell: every entry point exists with the documented parameters and defaults', () => {
  for (const f of PS_FILES) assert.ok(fs.existsSync(path.join(INST, f)), f);
  const i = ps('Install-HasmLocalSdk.ps1'); assert.match(i, /\$Target = 'C:\\HASM\\AgentSDK'/); assert.match(i, /SupportsShouldProcess/); assert.match(i, /install-wsl\.sh/); assert.match(i, /'root'/); assert.match(i, /hasm_console_v06\.py\.bak-/); assert.match(i, /Set-OwnerOnlyAcl/);
  const v = ps('Validate-HasmLocalSdk.ps1'); assert.match(v, /local-sdk-validate\.sh/); assert.match(v, /windows-wsl-kit/); assert.match(v, /exit 1/); assert.match(v, /Assert-AdapterHashes/);
  assert.match(ps('Activate-HasmLocalSdk.ps1'), /\[switch\]\$ConfirmActivation/); assert.match(ps('Activate-HasmLocalSdk.ps1'), /exit 17/); assert.match(ps('Activate-HasmLocalSdk.ps1'), /'activate', '--confirm-activation'/);
  assert.match(ps('Start-HasmLocalSdk.ps1'), /workers_enabled\\?":true/); assert.match(ps('Start-HasmLocalSdk.ps1'), /hasm_console_v07\.py/);
});
test('powershell: WSL is ALWAYS called with --exec and argument arrays (no shell, no -- <command line>), review L2', () => {
  assert.match(ps('HasmSdkCommon.ps1'), /'--exec'/);
  for (const f of PS_FILES.filter((x) => x.endsWith('.ps1') && !x.startsWith('adapters'))) { const t = stripPs(ps(f)); assert.ok(!/wsl(\.exe)?\s+[^\n]*\s--\s/.test(t), `${f}: wsl ... -- <command>`); assert.ok(!/bash\s+-c|sh\s+-c|Invoke-Expression|iex\s/.test(t), `${f}: shell string`); }
  assert.match(ps('Start-HasmLocalSdk.ps1'), /'--exec'/);
});
test('powershell: balanced braces/parentheses and no destructive commands or privilege grants; ACL only RESTRICTS', () => {
  for (const f of PS_FILES) {
    const t = stripPs(ps(f)); const cnt = (c) => (t.match(new RegExp(`\\${c}`, 'g')) || []).length;
    assert.equal(cnt('{'), cnt('}'), f + ' braces'); assert.equal(cnt('('), cnt(')'), f + ' parens');
    assert.ok(!/Remove-Item|Set-ExecutionPolicy|Start-Process\s+.*-Verb\s+RunAs|net\s+user|Add-LocalGroupMember|icacls|Everyone|BUILTIN\\Users|Authenticated Users/i.test(t), f + ' destructive/privilege command');
    assert.ok(!/CLAUDE\.md|\.github|tools[\\/]verify/.test(t), f + ' mentions protected paths');
  }
  assert.match(ps('HasmSdkCommon.ps1'), /SetAccessRuleProtection\(\$true, \$false\)/); assert.match(ps('HasmSdkCommon.ps1'), /S-1-5-18/); assert.match(ps('HasmSdkCommon.ps1'), /S-1-5-32-544/);
});
test('powershell: install never overwrites an owner-modified file (.new), backs up first, never touches v06 beyond a copy, verifies adapter hashes', () => {
  const i = ps('Install-HasmLocalSdk.ps1'); assert.match(i, /\.new/); assert.ok(i.indexOf('Copy-Item -LiteralPath $dst -Destination (Join-Path $backupDir') < i.indexOf('Copy-Item -LiteralPath $f.FullName -Destination $dst -Force'));
  assert.match(i, /Copy-Item -LiteralPath \$v06 -Destination "\$v06\.bak-\$stamp"/); assert.ok(!/Set-Content[^\n]*\$v06|Move-Item[^\n]*\$v06|Out-File[^\n]*\$v06/.test(i)); assert.match(i, /does not match the release manifest/);
});
test('powershell: the mutex adapter speaks protocol v1 ops, holds the mutex until release or EOF, accepts only the production name', () => {
  const m = ps('adapters/hasm-mutex-adapter.ps1'); for (const op of ["'acquire'", "'release'", "'probe'", "'info'"]) assert.ok(m.includes(op), op); assert.match(m, /AbandonedMutexException/); assert.match(m, /System\.Threading\.Mutex/); assert.match(m, /Global\\HASM-BuildLock-v1/);
});
test('powershell adapters (review NEW-M3): system module path first, strict mode, only module-qualified cmdlets, no user-writable import, AllSigned', () => {
  for (const f of ['adapters/hasm-mutex-adapter.ps1', 'adapters/hasm-sampler-adapter.ps1']) {
    const t = stripPs(ps(f)); const code = t.split('\n').filter((l) => l.trim());
    assert.match(code[0], /\$env:PSModulePath = \[System\.IO\.Path\]::Combine\(\$PSHOME, ''\)/, `${f}: PSModulePath is the first statement`); assert.match(code[1], /Set-StrictMode -Version Latest/);
    const bare = (t.match(/(?<![\\\w-])(?:Get|Set|New|Out|Test|Join|Split|Convert[A-Za-z]*|Remove|Add|Write|Read|Start|Invoke|Import|Select|Where|ForEach)-[A-Za-z]+/g) || []).filter((x) => x !== 'Set-StrictMode');
    assert.deepEqual(bare, [], `${f}: unqualified cmdlets ${bare}`); assert.ok(!/Import-Module|Add-Type|\.\s+\$|Invoke-Expression|\[Reflection\.Assembly\]::Load/i.test(t), f);
  }
  const a = require('../broker/adapter.js'); const argv = a.adapterCommand({ file: path.join(INST, 'adapters/hasm-mutex-adapter.ps1'), sha256: require('crypto').createHash('sha256').update(fs.readFileSync(path.join(INST, 'adapters/hasm-mutex-adapter.ps1'))).digest('hex') }, { HASM_SDK_ENV: 'test' });
  assert.deepEqual(argv.slice(1, 6), ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'AllSigned', '-EncodedCommand']); assert.ok(!argv.includes('Bypass'));
  const t = ps('Test-HasmLocalSdkWindows.ps1'); assert.match(t, /adapter_ignores_shadowing_module_on_psmodulepath/); assert.match(t, /negative_control_check_fails_on_the_host_view/); assert.match(t, /-EncodedCommand \$b64/);
});
test('powershell: the sampler adapter fails closed, takes no path and executes nothing', () => {
  const s = ps('adapters/hasm-sampler-adapter.ps1'); assert.ok(!/KitSampler|param\(/.test(s)); assert.match(s, /status = 'error'/); assert.match(s, /exit 3/);
});
const PWSH = spawnSync('sh', ['-c', 'command -v pwsh']).stdout.toString().trim();
const WINPS = '/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe';   // on the owner machine the Windows PowerShell parses the files through WSL interop
const PARSER = PWSH ? { exe: PWSH, conv: (p) => p } : (fs.existsSync(WINPS) ? { exe: WINPS, conv: (p) => spawnSync('/usr/bin/wslpath', ['-w', p], { encoding: 'utf8' }).stdout.trim() } : null);
test('powershell: parser check with pwsh or Windows PowerShell when available (NOT VERIFIED, skipped, when neither exists)', { skip: PARSER ? false : 'NOT VERIFIED: neither pwsh nor Windows PowerShell is available here' }, () => {
  for (const f of PS_FILES) {
    const r = spawnSync(PARSER.exe, ['-NoProfile', '-Command', `$e=$null;[System.Management.Automation.Language.Parser]::ParseFile('${PARSER.conv(path.join(INST, f))}',[ref]$null,[ref]$e)|Out-Null;if($e){$e|%{$_.Message};exit 1}`], { encoding: 'utf8' }); assert.equal(r.status, 0, f + r.stdout);
  }
});
test('docs consistency: every mutant id named in the design doc exists in the mutation gate; locked mode is described as conditional (the repository has no packages.lock.json); no "used automatically" claims', () => {
  const root = path.resolve(__dirname, '..', '..', '..', '..'); const design = fs.readFileSync(path.join(root, 'docs/LOCAL-SDK-EXECUTION-DESIGN.md'), 'utf8'); const inst = fs.readFileSync(path.join(root, 'docs/LOCAL-SDK-INSTALL.md'), 'utf8');
  const mut = fs.readFileSync(path.join(__dirname, 'mutation-check.js'), 'utf8'); const ids = new Set([...mut.matchAll(/id: '([a-z0-9-]+)'/g)].map((m) => m[1]));
  for (const m of design.matchAll(/mutants? `([a-z0-9-]+)`(?:, `([a-z0-9-]+)`)*/g)) assert.ok(ids.has(m[1]), `design names a mutant that does not exist: ${m[1]}`);
  for (const m of design.matchAll(/`([a-z0-9]+(?:-[a-z0-9]+){2,})`/g)) if (/^(io-uring|clone-newuser|x32-guard|usr-lib-wsl|inherited-fds|root-left|stray-path|killed-reported|drain-limit|git-wildcard|mount-allow|seccomp-removed|cache-manifest|selfcheck-from|hook-timeout|root-write|caller-summary|locked-mode)/.test(m[1])) assert.ok(ids.has(m[1]), `unknown mutant ${m[1]}`);
  assert.ok(!/used automatically/i.test(inst + design), 'no "used automatically" claim');
  for (const t of [inst, design]) assert.match(t, /no `packages\.lock\.json`|has none today|has no `packages\.lock\.json`/);
  const code = fs.readFileSync(path.join(root, 'scripts/ops/local-sdk/pg-boundary/boundary.js'), 'utf8'); assert.ok(code.includes("locked ? '--locked-mode'"), 'the documented locked mode exists in code');
});
test('mutex self-check structure (owner Windows run): a non-owning handle keeps the kernel mutex alive across the holder crash; abandoned assertion unchanged; crash check without a surviving handle', () => {
  const t = ps('Test-HasmLocalSdkWindows.ps1');
  const iKeep = t.indexOf('$keep = New-Object System.Threading.Mutex($false, $name, [ref]$keepCreated)');
  const iC = t.indexOf("$c = Start-AdapterProcess $mx; $r4"); const iD = t.indexOf("$d = Start-AdapterProcess $mx; $r5"); const iFin = t.indexOf('finally { if ($keep)');
  assert.ok(iKeep > 0 && iKeep < iC && iC < iD && iD < iFin, 'handle opened before $c, kept through $d, disposed in finally');
  assert.match(t, /\$keep\.Dispose\(\)/); assert.ok(!/\$keep\.WaitOne|\$keep\.ReleaseMutex/.test(t), 'the non-owning handle never owns the mutex');
  assert.ok(t.includes("Add-Check 'mutex_abandoned_recovery_reported' $(if ($r5 -and $r5.status -eq 'acquired' -and $r5.abandoned -eq $true)"), 'abandoned assertion unchanged');
  assert.match(t, /Add-Check 'mutex_crash_recovery_without_surviving_handle'/); assert.match(t, /\$r10\.status -eq 'acquired' -and \$r11 -and \$r11\.status -eq 'acquired'/); assert.ok(!/\$r1[01]\.status -eq 'busy'/.test(t));
  assert.ok(/[^\x00-\x7f]/.test(t) === false, 'ASCII only');
});
test('mutex adapter: stale_holder_info is a non-authoritative additive hint computed from the holder-info file, never influencing acquiring; ASCII only', () => {
  const m = ps('adapters/hasm-mutex-adapter.ps1'); assert.match(m, /stale_holder_info = \[bool\]\$stale/); assert.match(m, /\[System\.Diagnostics\.Process\]::GetProcessById/); assert.match(m, /GetProcessById\(\$hpid\) \} catch \{ return \$true \}/, 'a missing process means a stale holder');
  assert.ok(m.indexOf('$stale = StaleHolderInfo') < m.indexOf('WriteHolderInfo ([string]') , 'read before the info file is overwritten');
  assert.ok(m.indexOf('$stale = StaleHolderInfo') > m.indexOf('$mutex = $r.mutex'), 'computed only after the acquire decision');
  const fn = m.slice(m.indexOf('function StaleHolderInfo'), m.indexOf('function ClearHolderInfo')); assert.ok(!/WaitOne|WriteAllText|Delete\(/.test(fn), 'the hint writes nothing and never acquires'); assert.ok(!/[^\x00-\x7f]/.test(m));
});
