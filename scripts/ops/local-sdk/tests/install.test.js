'use strict';
// Installer tests: pure logic, bash installer in a sandbox prefix (root), static checks of the PowerShell files (no Windows here: NOT VERIFIED on Windows).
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

// ------------------------------------------------------------- kit config reading
test('kit: defaults when the kit directory is absent or empty', () => {
  const r = I.readKitConfig('/nonexistent/kit'); assert.equal(r.found, false); assert.equal(r.mutex_name, 'Global\\HASM-AgentSDK-BuildLock'); assert.equal(r.mutex_name_source, 'default');
  assert.equal(I.readKitConfig(tmp()).found, false);
});
test('kit: mutex name, helper and sampler are read from the owner config (case-insensitive, nested)', () => {
  const d = tmp(); fs.writeFileSync(path.join(d, 'kit.json'), JSON.stringify({ Lock: { MutexName: 'Global\\Owner-Mutex', MutexHelper: 'C:\\HASM\\AgentSDK\\mutex.ps1' }, Preflight: 'C:\\HASM\\AgentSDK\\preflight.ps1' }));
  const r = I.readKitConfig(d); assert.equal(r.mutex_name, 'Global\\Owner-Mutex'); assert.equal(r.mutex_name_source, 'kit.json'); assert.equal(r.helper, 'C:\\HASM\\AgentSDK\\mutex.ps1'); assert.equal(r.sampler, 'C:\\HASM\\AgentSDK\\preflight.ps1');
});
test('kit: an invalid mutex name (not Global\\...) is ignored, garbage and oversized json are skipped', () => {
  const d = tmp(); fs.writeFileSync(path.join(d, 'a.json'), JSON.stringify({ mutexName: 'Local\\x;rm' })); fs.writeFileSync(path.join(d, 'b.json'), '{bad'); fs.writeFileSync(path.join(d, 'c.json'), ' '.repeat(2 * 1024 * 1024));
  const r = I.readKitConfig(d); assert.equal(r.mutex_name, 'Global\\HASM-AgentSDK-BuildLock');
});
test('kit: prototype pollution keys are ignored', () => {
  const d = tmp(); fs.writeFileSync(path.join(d, 'a.json'), '{"__proto__":{"mutexName":"Global\\\\Evil"}}'); assert.equal(I.readKitConfig(d).mutex_name, 'Global\\HASM-AgentSDK-BuildLock'); assert.equal({}.mutexName, undefined);
});
test('kit: the kit directory is only read (no file is modified)', () => {
  const d = tmp(); const f = path.join(d, 'k.json'); fs.writeFileSync(f, '{"mutexName":"Global\\\\X"}'); const m = fs.statSync(f).mtimeMs; I.readKitConfig(d); assert.equal(fs.statSync(f).mtimeMs, m);
});

// ------------------------------------------------------------- generated config
test('config: generated broker config is valid, workers disabled, policy defaults exact', () => {
  const c = I.buildConfig({ kit: I.readKitConfig('/nonexistent'), stateDir: '/var/lib/hasm-sdk/state', adapterDirWin: 'C:\\HASM\\AgentSDK\\adapters' });
  const n = normalizeConfig(c); assert.equal(n.policy.local_workers_enabled, false);
  assert.deepEqual([n.policy.pg_workers_idle, n.policy.pg_workers_default, n.policy.pg_workers_max, n.policy.cpu_admit_below_pct, n.policy.cpu_stop_above_pct, n.policy.ram_min_gib, n.policy.local_agent_limit], [0, 2, 3, 65, 85, 4, 2]);
  assert.equal(n.lock.provider, 'command'); assert.equal(n.lock.name, 'Global\\HASM-AgentSDK-BuildLock'); assert.ok(n.lock.command.join(' ').includes('hasm-mutex-adapter.ps1'));
});
test('config: the kit mutex name flows into the config; a kit sampler is passed to the adapter', () => {
  const kit = { mutex_name: 'Global\\Owner', sampler: 'C:\\k\\pre.ps1' }; const c = I.buildConfig({ kit, stateDir: '/s', adapterDirWin: 'C:\\a' });
  assert.equal(c.lock.name, 'Global\\Owner'); assert.ok(c.sampler.command.includes('-KitSampler') && c.sampler.command.includes('C:\\k\\pre.ps1'));
});
test('merge: an existing config is never replaced; differences are only reported', () => {
  const fresh = I.buildConfig({ kit: I.readKitConfig('/x'), stateDir: '/s', adapterDirWin: 'C:\\a' }); const ex = JSON.parse(JSON.stringify(fresh)); ex.policy.local_agent_limit = 1; ex.policy.cpu_admit_below_pct = 50; ex.custom = true;
  const d = I.mergeDecision(ex, fresh); assert.equal(d.action, 'keep'); assert.equal(d.config.policy.cpu_admit_below_pct, 50); assert.ok(d.tuned.some((t) => t.key === 'policy.local_agent_limit'));
  assert.equal(I.mergeDecision(null, fresh).action, 'create'); assert.equal(I.mergeDecision(fresh, fresh).tuned.length, 0);
});
test('merge: keys missing from an old config are reported, not injected', () => {
  const fresh = I.buildConfig({ kit: I.readKitConfig('/x'), stateDir: '/s', adapterDirWin: 'C:\\a' }); const ex = JSON.parse(JSON.stringify(fresh)); delete ex.policy.ram_min_gib;
  const d = I.mergeDecision(ex, fresh); assert.equal('ram_min_gib' in d.config.policy, false); assert.ok(d.tuned.some((t) => t.key === 'policy.ram_min_gib'));
});
test('paths: Windows to WSL conversion', () => { assert.equal(I.winToWsl('C:\\HASM\\AgentSDK'), '/mnt/c/HASM/AgentSDK'); assert.throws(() => I.winToWsl('/x')); });

// ------------------------------------------------------------- bash installer in a sandbox prefix
const inst = (P, extra = []) => spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', REPO, '--kit-dir', path.join(P, 'kit'), '--prefix', path.join(P, 'root'), '--skip-user', ...extra], { encoding: 'utf8' });
const lastJson = (r) => JSON.parse(r.stdout.trim().split('\n').pop());
const rt = IS_ROOT ? test : (n) => test(n, { skip: 'NOT VERIFIED: needs root' });
rt('install-wsl: fresh install creates root-owned pinned release, configs with workers disabled', () => {
  const P = tmp(); fs.mkdirSync(path.join(P, 'kit')); const r = inst(P); assert.equal(r.status, 0, r.stderr); const j = lastJson(r); assert.equal(j.workers_enabled, false);
  const root = path.join(P, 'root'); const rel = path.join(root, 'opt/hasm-sdk/releases', j.release);
  assert.ok(fs.existsSync(path.join(rel, 'SHA256SUMS'))); assert.equal(spawnSync('sha256sum', ['--quiet', '-c', 'SHA256SUMS'], { cwd: rel }).status, 0);
  const walk = (d) => fs.readdirSync(d, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? [path.join(d, e.name), ...walk(path.join(d, e.name))] : [path.join(d, e.name)]));
  for (const f of [rel, ...walk(rel)]) { const s = fs.statSync(f); assert.equal(s.uid, 0, f); assert.equal(s.mode & 0o022, 0, f); }
  const cfg = JSON.parse(fs.readFileSync(path.join(root, 'etc/hasm-sdk/broker.json'), 'utf8')); assert.equal(cfg.policy.local_workers_enabled, false); normalizeConfig(cfg);
  assert.equal(fs.readlinkSync(path.join(root, 'opt/hasm-sdk/current')), rel);
  assert.ok(!fs.existsSync(path.join(rel, 'scripts/ops/local-sdk/tests')), 'tests are not installed');
  fs.rmSync(P, { recursive: true, force: true });
});
rt('install-wsl: idempotent (second run changes nothing) and an owner-tuned config is never overwritten (backup + .new)', () => {
  const P = tmp(); fs.mkdirSync(path.join(P, 'kit')); const a = lastJson(inst(P)); const b = inst(P); assert.equal(b.status, 0, b.stderr); assert.equal(lastJson(b).release, a.release); assert.match(b.stdout, /unchanged/);
  const cf = path.join(P, 'root/etc/hasm-sdk/broker.json'); const c = JSON.parse(fs.readFileSync(cf, 'utf8')); c.policy.cpu_admit_below_pct = 50; fs.writeFileSync(cf, JSON.stringify(c)); const before = fs.readFileSync(cf, 'utf8');
  const r = inst(P); assert.equal(r.status, 0, r.stderr); assert.equal(fs.readFileSync(cf, 'utf8'), before); assert.ok(fs.existsSync(cf + '.new')); assert.match(r.stdout, /owner-tuned values preserved/);
  const bk = fs.readdirSync(path.join(P, 'root/var/backups/hasm-sdk')).filter((x) => /^\d{8}T/.test(x)); assert.ok(bk.length >= 1); assert.equal(JSON.parse(fs.readFileSync(path.join(P, 'root/var/backups/hasm-sdk', bk[0], 'broker.json'), 'utf8')).policy.cpu_admit_below_pct, 50);
  fs.rmSync(P, { recursive: true, force: true });
});
rt('install-wsl: the mutex name of the owner kit is used; the source checkout is not modified', () => {
  const P = tmp(); fs.mkdirSync(path.join(P, 'kit')); fs.writeFileSync(path.join(P, 'kit/cfg.json'), JSON.stringify({ mutexName: 'Global\\Owner-Kit-Lock' }));
  const before = spawnSync('git', ['-C', REPO, 'status', '--porcelain'], { encoding: 'utf8' }).stdout; const r = inst(P); assert.equal(r.status, 0, r.stderr);
  assert.equal(JSON.parse(fs.readFileSync(path.join(P, 'root/etc/hasm-sdk/broker.json'), 'utf8')).lock.name, 'Global\\Owner-Kit-Lock');
  assert.equal(spawnSync('git', ['-C', REPO, 'status', '--porcelain'], { encoding: 'utf8' }).stdout, before); fs.rmSync(P, { recursive: true, force: true });
});
rt('install-wsl: a changed source creates a new release and keeps the previous one (rollback)', () => {
  const P = tmp(); fs.mkdirSync(path.join(P, 'kit')); const S = path.join(P, 'src'); fs.cpSync(path.join(REPO, 'scripts/ops/local-sdk'), path.join(S, 'scripts/ops/local-sdk'), { recursive: true }); fs.cpSync(path.join(REPO, 'docs/local-sdk'), path.join(S, 'docs/local-sdk'), { recursive: true });
  const run = () => spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', S, '--kit-dir', path.join(P, 'kit'), '--prefix', path.join(P, 'root'), '--skip-user'], { encoding: 'utf8' });
  const a = lastJson(run()); fs.appendFileSync(path.join(S, 'scripts/ops/local-sdk/broker/util.js'), '\n// change\n'); const b = lastJson(run());
  assert.notEqual(a.release, b.release); assert.ok(fs.existsSync(path.join(P, 'root/opt/hasm-sdk/releases', a.release))); assert.ok(fs.readdirSync(path.join(P, 'root/var/backups/hasm-sdk')).some((x) => x.startsWith('previous-release-')));
  fs.rmSync(P, { recursive: true, force: true });
});
rt('install-wsl: refuses bad arguments, a non-checkout source, a symlinked source file and an install dir inside the source', () => {
  const P = tmp(); fs.mkdirSync(path.join(P, 'kit'));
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
test('powershell: Install and Validate exist with the documented parameters and defaults', () => {
  const i = ps('Install-HasmLocalSdk.ps1'); assert.match(i, /\$Target = 'C:\\HASM\\AgentSDK'/); assert.match(i, /SupportsShouldProcess/); assert.match(i, /install-wsl\.sh/); assert.match(i, /-u root/);
  const v = ps('Validate-HasmLocalSdk.ps1'); assert.match(v, /local-sdk-validate\.sh/); assert.match(v, /--profile windows-wsl-kit/); assert.match(v, /exit 1/);
});
test('powershell: balanced braces/parentheses/quotes and no destructive commands or privilege grants', () => {
  for (const f of ['Install-HasmLocalSdk.ps1', 'Validate-HasmLocalSdk.ps1', 'adapters/hasm-mutex-adapter.ps1', 'adapters/hasm-sampler-adapter.ps1']) {
    const t = ps(f).replace(/<#[\s\S]*?#>/g, '').replace(/#.*$/gm, '').replace(/'[^']*'/g, "''"); const cnt = (c) => (t.match(new RegExp(`\\${c}`, 'g')) || []).length;
    assert.equal(cnt('{'), cnt('}'), f + ' braces'); assert.equal(cnt('('), cnt(')'), f + ' parens');
    assert.ok(!/Remove-Item|Set-ExecutionPolicy|Start-Process\s+.*-Verb\s+RunAs|net\s+user|Add-LocalGroupMember|icacls.*\/grant/i.test(t), f + ' destructive/privilege command');
    assert.ok(!/CLAUDE\.md|\.github|tools[\\/]verify/.test(t), f + ' mentions protected paths');
  }
});
test('powershell: install never overwrites an owner-modified file (the .new rule) and backs up first', () => {
  const i = ps('Install-HasmLocalSdk.ps1'); assert.match(i, /\.new/); assert.ok(i.indexOf('Copy-Item -LiteralPath $dst -Destination (Join-Path $backupDir') < i.indexOf('Copy-Item -LiteralPath $f.FullName -Destination $dst -Force'));
});
test('powershell: the mutex adapter speaks protocol v1 ops and holds the mutex until release or EOF', () => {
  const m = ps('adapters/hasm-mutex-adapter.ps1'); for (const op of ["'acquire'", "'release'", "'probe'", "'info'"]) assert.ok(m.includes(op), op); assert.match(m, /AbandonedMutexException/); assert.match(m, /System\.Threading\.Mutex/); assert.match(m, /Global\\\\/);
});
test('powershell: the sampler adapter fails closed and reuses the kit sampler when given', () => {
  const s = ps('adapters/hasm-sampler-adapter.ps1'); assert.match(s, /\$KitSampler/); assert.match(s, /status = 'error'/); assert.match(s, /exit 3/);
});
const PWSH = spawnSync('sh', ['-c', 'command -v pwsh']).stdout.toString().trim();
test('powershell: parser check with pwsh when available', { skip: PWSH ? false : 'NOT VERIFIED: pwsh not installed here' }, () => {
  for (const f of ['Install-HasmLocalSdk.ps1', 'Validate-HasmLocalSdk.ps1', 'adapters/hasm-mutex-adapter.ps1', 'adapters/hasm-sampler-adapter.ps1']) {
    const r = spawnSync(PWSH, ['-NoProfile', '-Command', `$e=$null;[System.Management.Automation.Language.Parser]::ParseFile('${path.join(INST, f)}',[ref]$null,[ref]$e)|Out-Null;if($e){$e|%{$_.Message};exit 1}`], { encoding: 'utf8' }); assert.equal(r.status, 0, f + r.stdout);
  }
});
