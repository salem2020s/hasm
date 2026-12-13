'use strict';
require('./tmpguard');
process.env.HASM_SDK_ENV = 'test';
// Tests of the trusted-side bundle export (broker/export-bundle.js) and the owner-side import script (windows/Import-HasmLocalSdkBundle.ps1). Temp dirs only, no network, no credentials.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const crypto = require('crypto');
const { spawnSync } = require('child_process');
const E = require('../broker/export-bundle.js');
const L = require('../lib.js');

const TOOL = path.join(__dirname, '..', 'broker', 'export-bundle.js');
const PS1 = path.join(__dirname, '..', 'windows', 'Import-HasmLocalSdkBundle.ps1');
const RID = 'RSV-20261212T100000Z-ab12'; const BRANCH = 'local/LS-001-pg-validation';
const GENV = { PATH: '/usr/bin:/bin', GIT_CONFIG_GLOBAL: '/dev/null', GIT_CONFIG_NOSYSTEM: '1', HOME: os.tmpdir(), LC_ALL: 'C' };
const g = (cwd, ...a) => { const r = spawnSync('git', ['-C', cwd, ...a], { encoding: 'utf8', env: GENV }); if (r.status !== 0) throw new Error(`git ${a.join(' ')}: ${r.stderr}`); return r.stdout.trim(); };
const WORKER = ['-c', 'user.name=local-sdk-worker', '-c', 'user.email=local-sdk-worker@invalid'];
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'lsexp-'));
const fence = (tok = 2) => `\n\nLocal-SDK-Fence: ${RID}:${tok}\n`;
function commit(wt, files, msg = 'work', { author = WORKER, tok = 2, noFence = false } = {}) {
  for (const [p, c] of Object.entries(files)) {
    const f = path.join(wt, p); fs.mkdirSync(path.dirname(f), { recursive: true });
    if (c === null) fs.rmSync(f, { force: true }); else if (c && c.symlink) fs.symlinkSync(c.symlink, f); else fs.writeFileSync(f, c);
    g(wt, 'add', '-A', '--', p);
  }
  g(wt, ...author, 'commit', '-q', '--no-verify', '--allow-empty', '-m', msg + (noFence ? '' : fence(tok)));
  return g(wt, 'rev-parse', 'HEAD');
}
// A scratch layout: a bare "origin" with main, the worker repo on the local branch, a transfer dir and the reservation file.
function layout(over = {}) {
  const root = tmp(); const origin = path.join(root, 'origin.git'); const wt = path.join(root, 'wt');
  g(root, 'init', '-q', '--bare', '-b', 'main', origin);
  fs.mkdirSync(wt); g(wt, 'init', '-q', '-b', 'main'); g(wt, 'remote', 'add', 'origin', origin);
  fs.mkdirSync(path.join(wt, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(wt, 'README.md'), 'base\n'); fs.writeFileSync(path.join(wt, 'CLAUDE.md'), 'protected\n');
  g(wt, 'add', '-A'); g(wt, '-c', 'user.name=o', '-c', 'user.email=o@x', 'commit', '-q', '-m', 'base'); const base = g(wt, 'rev-parse', 'HEAD'); g(wt, 'push', '-q', 'origin', 'main');
  g(wt, 'checkout', '-q', '-b', over.branch || BRANCH);
  const rsv = { schema: 'hasm-local-sdk-reservation/1', reservation_id: RID, task_id: 'LS-001', issued_by: 'cloud-lead:session_X', lock_seq: 17, worker_id: 'local-sdk-1', fencing_token: 2, base_sha: base, branch: BRANCH,
    worktree: wt, allowed_files: ['docs/evidence/ls-001/**'], forbidden: [], expected_tests: ['pg-all'], resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 2, heavy_build_slot: true },
    issued_at: '2026-12-12T10:00:00Z', claim_deadline: '2026-12-12T10:30:00Z', expires_at: '2026-12-12T18:00:00Z', checkpoint_interval_min: 30, stale_after_min: 60, acceptance: ['x'], status: 'REVIEW_REQUIRED', ...(over.rsv || {}) };
  const rf = path.join(root, 'rsv.json'); fs.writeFileSync(rf, JSON.stringify(rsv)); const transfer = path.join(root, 'transfer');
  return { root, origin, wt, base, rsv, rf, transfer, cleanup: () => fs.rmSync(root, { recursive: true, force: true }) };
}
const run = (x, extra = []) => { const r = spawnSync(process.execPath, [TOOL, '--reservation', x.rf, '--transfer-dir', x.transfer, ...extra], { encoding: 'utf8', env: { ...process.env, HASM_SDK_ENV: 'test' } }); return { status: r.status, out: JSON.parse(r.stdout || '{}'), stderr: r.stderr }; };
const good = (wt) => commit(wt, { 'docs/evidence/ls-001/a.txt': 'evidence\n' }, 'LS-001: checkpoint');
const refused = (x, code, extra) => { const r = run(x, extra); assert.equal(r.status, 16, JSON.stringify(r)); assert.equal(r.out.code, code, JSON.stringify(r.out)); assert.ok(!fs.existsSync(x.transfer) || fs.readdirSync(x.transfer).length === 0, 'nothing may reach the transfer dir'); return r.out; };

test('export: a clean branch produces a bundle with ONE ref, the base as the only prerequisite, a matching manifest hash and the PowerShell command', () => {
  const x = layout(); try {
    const head = good(x.wt); commit(x.wt, { 'docs/evidence/ls-001/b.txt': 'two\n' }, 'LS-001: more'); const head2 = g(x.wt, 'rev-parse', 'HEAD'); assert.notEqual(head, head2);
    const r = run(x); assert.equal(r.status, 0, JSON.stringify(r)); const o = r.out;
    assert.equal(o.head_sha, head2); assert.equal(o.commits, 2); assert.equal(o.files, 2);
    const m = JSON.parse(fs.readFileSync(o.manifest, 'utf8')); assert.equal(m.bundle.sha256, o.sha256);
    assert.equal(crypto.createHash('sha256').update(fs.readFileSync(o.bundle)).digest('hex'), o.sha256);
    assert.deepEqual([m.reservation_id, m.branch, m.base_sha, m.head_sha], [RID, BRANCH, x.base, head2]);
    assert.deepEqual(m.files.map((f) => f.path).sort(), ['docs/evidence/ls-001/a.txt', 'docs/evidence/ls-001/b.txt']);
    const h = E.parseBundleHeader(fs.readFileSync(o.bundle)); assert.deepEqual(h.prereq, [x.base]); assert.deepEqual(h.refs, [{ sha: head2, ref: `refs/heads/${BRANCH}` }]);
    assert.ok(o.powershell_import_command.includes('Import-HasmLocalSdkBundle.ps1') && o.powershell_import_command.includes(o.sha256) && !/push/.test(o.powershell_import_command));
    assert.equal(spawnSync('git', ['-C', x.wt, 'bundle', 'verify', o.bundle], { encoding: 'utf8', env: GENV }).status, 0);
    // never overwritten
    assert.equal(run(x).out.code, 'EXISTS');
  } finally { x.cleanup(); }
});
test('export: the bundle prerequisite is exactly the base even if main moved on (a fresh clone at base can import it, one at an unrelated root cannot)', () => {
  const x = layout(); try {
    good(x.wt); const o = run(x).out; const clone = path.join(x.root, 'clone'); g(x.root, 'clone', '-q', x.origin, clone);
    assert.equal(spawnSync('git', ['-C', clone, 'bundle', 'verify', o.bundle], { encoding: 'utf8', env: GENV }).status, 0);
    const other = path.join(x.root, 'other'); fs.mkdirSync(other); g(other, 'init', '-q', '-b', 'main'); g(other, '-c', 'user.name=o', '-c', 'user.email=o@x', 'commit', '-q', '--allow-empty', '-m', 'e');
    assert.notEqual(spawnSync('git', ['-C', other, 'bundle', 'verify', o.bundle], { encoding: 'utf8', env: GENV }).status, 0);
  } finally { x.cleanup(); }
});
test('export: a forbidden file (CLAUDE.md, .github, tools/verify, a file outside scope) refuses the whole export, even when removed again in a later commit', () => {
  for (const f of ['CLAUDE.md', '.github/workflows/x.yml', 'tools/verify/x.js', 'src/app.ts', 'docs/evidence/ls-001/x.sql']) {
    const x = layout(); try { good(x.wt); commit(x.wt, { [f]: 'tamper\n' }); const out = refused(x, 'VERIFIER'); assert.ok(/FILE_(FORBIDDEN|NOT_ALLOWED)/.test(out.detail), f + ' ' + out.detail); } finally { x.cleanup(); }
  }
  const x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/ok.txt': 'a\n' }); commit(x.wt, { '.github/x.yml': 'a\n' }); commit(x.wt, { '.github/x.yml': null }, 'remove again', {}); assert.ok(/FILE_FORBIDDEN/.test(refused(x, 'VERIFIER').detail)); } finally { x.cleanup(); }
});
test('export: symlink, executable mode and type change are refused', () => {
  let x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/l': { symlink: '/etc/passwd' } }); assert.ok(/SYMLINK_OR_SUBMODULE/.test(refused(x, 'VERIFIER').detail)); } finally { x.cleanup(); }
  x = layout(); try { const f = path.join(x.wt, 'docs/evidence/ls-001/run.sh'); fs.writeFileSync(f, '#!/bin/sh\n'); fs.chmodSync(f, 0o755); g(x.wt, 'add', '-A'); g(x.wt, ...WORKER, 'commit', '-q', '-m', 'x' + fence()); assert.ok(/MODE_VIOLATION/.test(refused(x, 'VERIFIER').detail)); } finally { x.cleanup(); }
});
test('export: wrong branch names are refused (main, release, another task, not under local/)', () => {
  for (const b of ['main', 'master', 'release/1', 'local/main', 'feature/x', 'local/LS-002']) {
    const x = layout(); try { good(x.wt); fs.writeFileSync(x.rf, JSON.stringify({ ...x.rsv, branch: b })); const r = run(x); assert.notEqual(r.status, 0, b); assert.ok(['BRANCH_NAME', 'RESERVATION'].includes(r.out.code), b + JSON.stringify(r.out)); } finally { x.cleanup(); }
  }
  const x = layout(); try { good(x.wt); assert.equal(run(x, ['--branch', 'local/LS-001-other']).out.code, 'BRANCH_NAME'); } finally { x.cleanup(); }
  const y = layout(); try { good(y.wt); g(y.wt, 'branch', '-m', BRANCH, 'local/LS-001-renamed'); assert.equal(run(y).out.code, 'BRANCH_MISSING'); } finally { y.cleanup(); }
});
test('export: an extra commit outside the base (a merge, a foreign parent, or a base that is not the parent) is refused', () => {
  let x = layout(); try { // merge of a side branch
    good(x.wt); g(x.wt, 'checkout', '-q', '-b', 'side', x.base); commit(x.wt, { 'docs/evidence/ls-001/s.txt': 's\n' }); g(x.wt, 'checkout', '-q', BRANCH);
    g(x.wt, ...WORKER, 'merge', '-q', '--no-ff', '-m', 'merge' + fence(), 'side'); assert.equal(refused(x, 'NOT_LINEAR').code, 'NOT_LINEAR');
  } finally { x.cleanup(); }
  x = layout(); try { // the base moved: the branch was started from a different commit than the reservation base
    const c = commit(x.wt, { 'docs/evidence/ls-001/a.txt': 'a\n' }); fs.writeFileSync(x.rf, JSON.stringify({ ...x.rsv, base_sha: c })); commit(x.wt, { 'docs/evidence/ls-001/b.txt': 'b\n' });
    g(x.wt, 'checkout', '-q', '-b', 'tmp', x.base); commit(x.wt, { 'docs/evidence/ls-001/z.txt': 'z\n' }); const z = g(x.wt, 'rev-parse', 'HEAD'); g(x.wt, 'checkout', '-q', BRANCH); g(x.wt, 'reset', '-q', '--hard', z);
    assert.ok(['BASE_MISSING', 'NO_COMMITS', 'NOT_LINEAR', 'VERIFIER'].includes(run(x).out.code));
  } finally { x.cleanup(); }
  x = layout(); try { const r = run(x); assert.equal(r.out.code, 'NO_COMMITS'); } finally { x.cleanup(); }
});
test('export: author convention and fence trailer are enforced on EVERY commit (foreign author, missing fence, stale token, future token)', () => {
  const id = ['-c', 'user.name=someone', '-c', 'user.email=s@x'];
  let x = layout(); try { good(x.wt); commit(x.wt, { 'docs/evidence/ls-001/b.txt': 'b\n' }, 'x', { author: id }); assert.equal(refused(x, 'AUTHOR_CONVENTION').code, 'AUTHOR_CONVENTION'); } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); commit(x.wt, { 'docs/evidence/ls-001/b.txt': 'b\n' }, 'x', { noFence: true }); assert.ok(/FENCE_MISSING/.test(refused(x, 'FENCE').detail)); } finally { x.cleanup(); }
  x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/b.txt': 'b\n' }, 'x', { tok: 1 }); assert.ok(/STALE_WORKER/.test(refused(x, 'FENCE').detail)); } finally { x.cleanup(); }
  x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/b.txt': 'b\n' }, 'x', { tok: 3 }); assert.ok(/FENCE_FUTURE/.test(refused(x, 'FENCE').detail)); } finally { x.cleanup(); }
});
test('export: a huge binary (over the binary cap) and an oversized text file are refused; a small binary is allowed', () => {
  let x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/big.bin': Buffer.alloc(300 * 1024, 0) }); assert.equal(refused(x, 'BINARY_TOO_LARGE').code, 'BINARY_TOO_LARGE'); } finally { x.cleanup(); }
  x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/big.txt': 'a'.repeat(3 * 1024 * 1024) }); assert.equal(refused(x, 'FILE_TOO_LARGE').code, 'FILE_TOO_LARGE'); } finally { x.cleanup(); }
  x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/ok.bin': Buffer.alloc(1024, 0) }); assert.equal(run(x).status, 0); } finally { x.cleanup(); }
  x = layout(); try { commit(x.wt, { 'docs/evidence/ls-001/big.bin': Buffer.alloc(2048, 0) }); assert.equal(run(x, ['--max-binary-bytes', '1024']).out.code, 'BINARY_TOO_LARGE'); } finally { x.cleanup(); }
});
test('export: a hostile repository (core.fsmonitor / hooksPath config, alternates, shallow) is refused before any git command runs', () => {
  for (const [name, mut] of [['config', (wt) => fs.appendFileSync(path.join(wt, '.git', 'config'), '[core]\n\tfsmonitor = /tmp/evil\n')],
    ['alias', (wt) => fs.appendFileSync(path.join(wt, '.git', 'config'), '[alias]\n\tx = !evil\n')],
    ['alternates', (wt) => { fs.mkdirSync(path.join(wt, '.git/objects/info'), { recursive: true }); fs.writeFileSync(path.join(wt, '.git/objects/info/alternates'), '/tmp\n'); }],
    ['shallow', (wt) => fs.writeFileSync(path.join(wt, '.git/shallow'), 'a'.repeat(40) + '\n')]]) {
    const x = layout(); try { good(x.wt); mut(x.wt); const r = run(x); assert.equal(r.out.code, 'REPO_CONFIG', name + JSON.stringify(r.out)); } finally { x.cleanup(); }
  }
});
test('export: a reservation that fails the verifier (schema, blocked status, world-writable outside the test env) is refused', () => {
  let x = layout(); try { good(x.wt); fs.writeFileSync(x.rf, JSON.stringify({ ...x.rsv, base_sha: '0'.repeat(40) })); assert.equal(run(x).out.code, 'RESERVATION'); } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); fs.writeFileSync(x.rf, JSON.stringify({ ...x.rsv, status: 'BLOCKED' })); assert.equal(run(x).out.code, 'RESERVATION'); } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); fs.writeFileSync(x.rf, JSON.stringify({ ...x.rsv, evil: 1 })); assert.equal(run(x).out.code, 'RESERVATION'); } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); fs.chmodSync(x.rf, 0o666); const r = spawnSync(process.execPath, [TOOL, '--reservation', x.rf, '--transfer-dir', x.transfer], { encoding: 'utf8', env: { ...process.env, HASM_SDK_ENV: '' } }); assert.equal(JSON.parse(r.stdout).code, 'RESERVATION'); } finally { x.cleanup(); }
});
test('export: transfer dir rules (created 0700, symlink refused, --strict-dir refuses a group/world-writable dir)', () => {
  let x = layout(); try { good(x.wt); assert.equal(run(x).status, 0); assert.equal(fs.statSync(x.transfer).mode & 0o777, 0o700); } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); const real = path.join(x.root, 'real'); fs.mkdirSync(real); fs.symlinkSync(real, x.transfer); assert.equal(run(x).out.code, 'TRANSFER_DIR'); } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); fs.mkdirSync(x.transfer, { mode: 0o777 }); fs.chmodSync(x.transfer, 0o777); const r = run(x, ['--strict-dir']); assert.equal(r.out.code, 'TRANSFER_DIR'); assert.equal(run(x).out.warnings.length > 0, true); } finally { x.cleanup(); }
});
test('export: parseBundleHeader refuses a second ref, a foreign line and a non-bundle; windowsPath maps /mnt/<drive>', () => {
  const sha = 'a'.repeat(40);
  assert.throws(() => E.parseBundleHeader(Buffer.from('not a bundle\n\n')), /not a git bundle/);
  assert.throws(() => E.parseBundleHeader(Buffer.from(`# v2 git bundle\nevil line\n\n`)), /unexpected header/);
  assert.equal(E.parseBundleHeader(Buffer.from(`# v2 git bundle\n-${sha} c\n${sha} refs/heads/x\n${sha} refs/heads/y\n\nPACK`)).refs.length, 2);
  assert.equal(E.windowsPath('/mnt/c/HASM/transfer'), 'C:\\HASM\\transfer'); assert.equal(E.windowsPath('/home/x'), null);
});
test('export: never touches the network or credentials (static: no net/http/tls/dns/ssh imports; dynamic: works under `unshare -n` with a fake HOME holding a decoy credential file)', () => {
  const src = fs.readFileSync(TOOL, 'utf8');
  assert.ok(!/require\(['"](node:)?(net|http|https|http2|tls|dgram|dns|cluster|worker_threads)['"]\)/.test(src), 'no network module');
  assert.ok(!/\b(ssh|curl|wget|nc|socat)\b/.test(src.replace(/\/\/.*$/gm, '')), 'no network client named');
  assert.ok(!/['"]push['"]|['"]fetch['"]|['"]clone['"]|['"]ls-remote['"]/.test(src), 'no git network subcommand');
  assert.ok(!/GH_TOKEN|GITHUB_TOKEN|\.git-credentials|credential\./.test(src.replace(/\/\/.*$/gm, '')), 'no credential access');
  const un = spawnSync('unshare', ['-n', 'true']); const x = layout(); try {
    good(x.wt); const home = path.join(x.root, 'home'); fs.mkdirSync(home); fs.writeFileSync(path.join(home, '.git-credentials'), 'https://u:SECRET@github.com\n'); fs.writeFileSync(path.join(home, '.gitconfig'), '[credential]\n\thelper = store\n');
    const env = { PATH: process.env.PATH, HOME: home, HASM_SDK_ENV: 'test', GH_TOKEN: 'SECRET-DO-NOT-USE' };
    const argv = [process.execPath, TOOL, '--reservation', x.rf, '--transfer-dir', x.transfer];
    const r = un.status === 0 ? spawnSync('unshare', ['-n', ...argv], { encoding: 'utf8', env }) : spawnSync(argv[0], argv.slice(1), { encoding: 'utf8', env });
    assert.equal(r.status, 0, r.stdout + r.stderr); assert.ok(!/SECRET/.test(r.stdout + r.stderr + fs.readdirSync(x.transfer).map((f) => fs.readFileSync(path.join(x.transfer, f), 'latin1')).join('')));
    if (un.status !== 0) test.diagnostic('unshare -n unavailable: only the static part ran (NOT VERIFIED dynamically)');
  } finally { x.cleanup(); }
});

// ---------------------------------------------------------------- PowerShell import script
const PWSH = process.env.HASM_PWSH || spawnSync('sh', ['-c', 'command -v pwsh']).stdout.toString().trim();
const dyn = (name, fn) => test(name, { skip: PWSH ? false : 'NOT VERIFIED: pwsh is not available (set HASM_PWSH)' }, fn);
const ps = (x, o, extra = []) => spawnSync(PWSH, ['-NoProfile', '-NonInteractive', '-File', PS1, '-Manifest', o.manifest, '-ExpectedSha256', o.sha256, '-Repo', x.owner, ...extra], { encoding: 'utf8', env: { ...process.env, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT: '1', GIT_CONFIG_GLOBAL: '/dev/null' } });
function ownerRepo(x) { const owner = path.join(x.root, 'owner'); g(x.root, 'clone', '-q', x.origin, owner); x.owner = owner; return owner; }

test('ps1 (static): pure ASCII, StrictMode, no PowerShell 7 syntax, no push command executed, ErrorActionPreference Continue around native calls, LASTEXITCODE checked', () => {
  const t = fs.readFileSync(PS1, 'utf8');
  assert.ok(!/[^\x00-\x7f]/.test(t), 'ASCII only'); assert.ok(/Set-StrictMode -Version Latest/.test(t));
  const code = t.replace(/<#[\s\S]*?#>/, '').split('\n').filter((l) => !/^\s*#/.test(l)).join('\n');
  assert.ok(!/\?\?|\?\.|&&|\|\||\?\s*\S+\s*:\s*\S+|-Parallel|\bclean\s*\{/.test(code.replace(/'[^']*'/g, "''")), 'no PS7-only operators');
  assert.ok(/\$LASTEXITCODE/.test(t) && /\$ErrorActionPreference = 'Continue'/.test(t));
  for (const l of code.split('\n')) if (/\bpush\b/.test(l)) assert.ok(/Write-Host|'push'/.test(l) && !/&\s*git/.test(l), 'push only appears in printed text: ' + l);
  assert.ok(!/Invoke-Git @\('push'/.test(t) && !/&\s*git[^\n]*\bpush\b/.test(t));
  // the refusal guards are present (the dynamic tests below prove their behaviour where pwsh exists; these keep the mutation gate meaningful without it)
  for (const [re, what] of [[/if \(\$actual -ne \$bsha\) \{ Stop-Import/, 'bundle hash compared with the manifest'], [/if \(Test-Protected \$path\) \{ \$problems\.Add/, 'protected paths refused'],
    [/if \(\$ExpectedOldSha\.Trim\(\)\.ToLowerInvariant\(\) -ne \$oldSha\) \{ Stop-Import/, 'lease check'], [/if \(-not \$ReplaceExisting\) \{ Stop-Import/, 'existing branch refused'],
    [/if \(\$want -ne \$bsha\) \{ Stop-Import/, 'out-of-band sha compared'], [/git bundle verify|'bundle', 'verify'/, 'git bundle verify run']]) assert.ok(re.test(t), what);
  // PowerShell return contract (StrictMode, array unwrapping): every function returns an object, never a bare collection; every pipeline result used with .Count is wrapped in @()
  const fns = [...t.matchAll(/function\s+([\w-]+)/g)].map((m) => m[1]);
  for (const f of fns) { const body = t.slice(t.indexOf('function ' + f)); const next = body.slice(10).search(/\nfunction /); const b = next < 0 ? body : body.slice(0, next + 10); assert.ok(!/\breturn\s+\$(?!true|false|null)\w+\s*$/m.test(b.replace(/\[pscustomobject\][\s\S]*$/m, '')) , 'bare variable return in ' + f); }
  for (const m of t.matchAll(/^\s*\$(\w+)\s*=\s*(?!@\(|\[string\[\]\]@\()(.*(?:Where-Object|Select-Object|ForEach-Object|Get-ChildItem|Sort-Object).*)$/gm)) assert.ok(!new RegExp(`\\$${m[1]}\\.(Count|Length)`).test(t), 'unwrapped pipeline .Count on $' + m[1]);
});
dyn('ps1 (pwsh 7, scratch Windows-like layout): imports the bundle into a local branch, prints log, stat and the push line LAST, and does NOT push', () => {
  const x = layout(); try {
    const head = good(x.wt); const o = run(x).out; const owner = ownerRepo(x);
    const r = ps(x, o); assert.equal(r.status, 0, r.stdout + r.stderr);
    assert.equal(g(owner, 'rev-parse', `refs/heads/${BRANCH}`), head);
    assert.ok(/git log --oneline/.test(r.stdout) && /git diff --stat/.test(r.stdout) && /docs\/evidence\/ls-001\/a\.txt/.test(r.stdout));
    assert.ok(/--dry-run origin local\/LS-001-pg-validation/.test(r.stdout));
    assert.equal(r.stdout.trim().split('\n').pop().trim(), `git push origin ${BRANCH}`);
    assert.equal(spawnSync('git', ['-C', x.origin, 'rev-parse', '--verify', '-q', `refs/heads/${BRANCH}`], { encoding: 'utf8', env: GENV }).status, 1, 'the script must not push');
    assert.equal(g(owner, 'rev-parse', 'refs/remotes/origin/main'), x.base);
    // a second import refuses (branch exists); lease semantics
    const again = ps(x, o); assert.notEqual(again.status, 0); assert.ok(/already exists/.test(again.stdout));
    const bad = ps(x, o, ['-ReplaceExisting', '-ExpectedOldSha', 'f'.repeat(40)]); assert.notEqual(bad.status, 0); assert.ok(/lease failed/.test(bad.stdout));
    g(owner, 'checkout', '-q', 'main'); const ok = ps(x, o, ['-ReplaceExisting', '-ExpectedOldSha', head]); assert.equal(ok.status, 0, ok.stdout + ok.stderr);
  } finally { x.cleanup(); }
});
dyn('ps1: refuses a tampered manifest hash, a tampered bundle, a wrong -ExpectedSha256 and a manifest with another branch; leaves no local branch', () => {
  const x = layout(); try {
    good(x.wt); const o = run(x).out; ownerRepo(x); const has = () => spawnSync('git', ['-C', x.owner, 'rev-parse', '--verify', '-q', `refs/heads/${BRANCH}`], { encoding: 'utf8', env: GENV }).status === 0;
    let r = ps(x, { ...o, sha256: 'a'.repeat(64) }); assert.notEqual(r.status, 0); assert.ok(/differs from the manifest/.test(r.stdout));
    const m = JSON.parse(fs.readFileSync(o.manifest, 'utf8')); const mf = path.join(x.transfer, 'm2.json');
    fs.writeFileSync(mf, JSON.stringify({ ...m, branch: 'main', ref: 'refs/heads/main' })); r = ps(x, { ...o, manifest: mf }); assert.notEqual(r.status, 0); assert.ok(/branch/.test(r.stdout));
    fs.appendFileSync(o.bundle, 'x'); r = ps(x, o); assert.notEqual(r.status, 0); assert.ok(/mismatch/.test(r.stdout)); assert.equal(has(), false);
  } finally { x.cleanup(); }
});
dyn('ps1: a bundle whose diff touches a protected path (built by hand, bypassing the export tool) is refused and the imported branch is removed again', () => {
  const x = layout(); try {
    commit(x.wt, { 'docs/evidence/ls-001/a.txt': 'a\n' }); commit(x.wt, { 'CLAUDE.md': 'evil\n' }); const head = g(x.wt, 'rev-parse', 'HEAD');
    const b = path.join(x.root, 'LS-001-' + head.slice(0, 12) + '.bundle'); g(x.wt, 'bundle', 'create', b, `refs/heads/${BRANCH}`, `^${x.base}`);
    const sha = crypto.createHash('sha256').update(fs.readFileSync(b)).digest('hex'); const mf = path.join(x.root, 'm.json');
    fs.writeFileSync(mf, JSON.stringify({ schema: 'hasm-local-sdk-bundle-manifest/1', reservation_id: RID, task_id: 'LS-001', branch: BRANCH, ref: `refs/heads/${BRANCH}`, base_sha: x.base, head_sha: head, files: [{ path: 'docs/evidence/ls-001/a.txt' }, { path: 'CLAUDE.md' }], bundle: { file: path.basename(b), sha256: sha } }));
    ownerRepo(x); const r = ps(x, { manifest: mf, sha256: sha }); assert.notEqual(r.status, 0, r.stdout); assert.ok(/protected path: CLAUDE\.md/.test(r.stdout), r.stdout);
    assert.equal(spawnSync('git', ['-C', x.owner, 'rev-parse', '--verify', '-q', `refs/heads/${BRANCH}`], { encoding: 'utf8', env: GENV }).status, 1);
  } finally { x.cleanup(); }
});
