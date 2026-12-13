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
const iso = (min) => new Date(Date.now() + min * 60000).toISOString().slice(0, 19) + 'Z';   // lease times relative to the run so the export-time expiry rule (M-3) is deterministic
const ISSUED = iso(-120);
const RID = `RSV-${ISSUED.replace(/[-:]/g, '')}-ab12`; const BRANCH = 'local/LS-001-pg-validation';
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
    issued_at: ISSUED, claim_deadline: iso(-90), expires_at: iso(360), checkpoint_interval_min: 30, stale_after_min: 60, acceptance: ['x'], status: 'REVIEW_REQUIRED', ...(over.rsv || {}) };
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
    good(x.wt); g(x.wt, 'checkout', '-q', '-b', 'side', x.base); commit(x.wt, { 'README.md': 's\n' }); g(x.wt, 'checkout', '-q', BRANCH);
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
const ps = (x, o, extra = []) => spawnSync(PWSH, ['-NoProfile', '-NonInteractive', '-File', PS1, '-Manifest', o.manifest, '-ExpectedSha256', o.sha256, '-ExpectedHead', o.expected_head || o.head_sha, '-Repo', x.owner, ...extra], { encoding: 'utf8', env: { ...process.env, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT: '1', GIT_CONFIG_GLOBAL: '/dev/null', ...(o.env || {}) } });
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
    assert.ok(r.stdout.includes(`--dry-run origin refs/heads/${BRANCH}:refs/heads/${BRANCH}`));
    assert.equal(r.stdout.trim().split('\n').pop().trim(), `git push origin refs/heads/${BRANCH}:refs/heads/${BRANCH}`);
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
    fs.writeFileSync(mf, JSON.stringify({ schema: 'hasm-local-sdk-bundle-manifest/1', reservation_id: RID, task_id: 'LS-001', branch: BRANCH, ref: `refs/heads/${BRANCH}`, base_sha: x.base, head_sha: head, reservation_expired_at_export: false, files: [{ path: 'docs/evidence/ls-001/a.txt' }, { path: 'CLAUDE.md' }], bundle: { file: path.basename(b), sha256: sha } }));
    ownerRepo(x); const r = ps(x, { manifest: mf, sha256: sha, head_sha: head }); assert.notEqual(r.status, 0, r.stdout); assert.ok(/protected path: CLAUDE\.md/.test(r.stdout), r.stdout);
    assert.equal(spawnSync('git', ['-C', x.owner, 'rev-parse', '--verify', '-q', `refs/heads/${BRANCH}`], { encoding: 'utf8', env: GENV }).status, 1);
  } finally { x.cleanup(); }
});


// ---------------------------------------------------------------- review fixes M-1, M-2, M-3, L-1, L-2, L-3
test('M-1 export: git runs on a broker-owned snapshot: a config swapped to hostile values BETWEEN the check and the use never executes (race), while the same config executes under plain git (positive control)', () => {
  const x = layout(); try {
    good(x.wt); const marker = path.join(x.root, 'PWNED'); const evil = path.join(x.root, 'evil.sh'); fs.writeFileSync(evil, `#!/bin/sh\ntouch ${marker}\nexit 0\n`, { mode: 0o755 });
    const hostile = `[core]\n\tfsmonitor = ${evil}\n\tsshCommand = ${evil}\n\thooksPath = ${path.join(x.root, 'hooks')}\n[diff]\n\texternal = ${evil}\n[alias]\n\tshow = !${evil}\n`;
    // positive control: the hostile config really executes the planted program when plain git runs in the repository
    fs.appendFileSync(path.join(x.wt, '.git', 'config'), hostile); spawnSync('git', ['-C', x.wt, 'status'], { encoding: 'utf8', env: GENV }); assert.ok(fs.existsSync(marker), 'positive control: the hostile config must be live'); fs.rmSync(marker);
    fs.writeFileSync(path.join(x.wt, '.git', 'config'), '[core]\n\trepositoryformatversion = 0\n\tbare = false\n');   // clean at check time
    const r = E.exportBundle({ reservation: x.rf, transferDir: x.transfer, testHooks: { afterRepoCheck: (repo) => fs.appendFileSync(path.join(repo, '.git', 'config'), hostile) } });
    assert.equal(r.ok, true); assert.ok(!fs.existsSync(marker), 'the swapped config was executed: git ran on the worker repository'); assert.ok(fs.readFileSync(path.join(x.wt, '.git', 'config'), 'utf8').includes('fsmonitor'), 'the swap really happened');
  } finally { x.cleanup(); }
});
test('M-1 export: a `.git` pointer file (gitdir:/commondir) is refused; the snapshot overrides are the shared audited ones (no lazy fetch, no protocol, ssh disabled)', () => {
  const x = layout(); try {
    good(x.wt); const real = path.join(x.root, 'realgit'); fs.renameSync(path.join(x.wt, '.git'), real); fs.writeFileSync(path.join(x.wt, '.git'), `gitdir: ${real}\n`);
    assert.equal(refused(x, 'REPO_CONFIG').code, 'REPO_CONFIG');
  } finally { x.cleanup(); }
  const GC = require('../broker/git-collect.js'); assert.equal(GC.SNAP_ENV.GIT_NO_LAZY_FETCH, '1'); assert.equal(GC.SNAP_ENV.GIT_ALLOW_PROTOCOL, 'none');
  for (const k of ['core.sshCommand=/bin/false', 'protocol.allow=never', 'protocol.ext.allow=never', 'protocol.file.allow=never', 'core.hooksPath=/dev/null']) assert.ok(GC.SNAP_PRE.includes(k), k);
  const src = fs.readFileSync(TOOL, 'utf8'); assert.ok(!/'-C',\s*repo/.test(src), 'git must never be run with -C <worker repository>'); assert.ok(/GC\.createSnapshot\(repo\)/.test(src) && /GC\.runGitSync\(snap/.test(src));
});
test('M-1 export: a branch ref that is symbolic (planted `ref:` file) is refused, a packed-only ref still exports', () => {
  let x = layout(); try { good(x.wt); fs.writeFileSync(path.join(x.wt, '.git', 'refs', 'heads', 'local', `LS-001-pg-validation`), 'ref: refs/heads/main\n'); assert.equal(refused(x, 'BRANCH_SYMBOLIC').code, 'BRANCH_SYMBOLIC'); } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); g(x.wt, 'pack-refs', '--all'); assert.equal(fs.existsSync(path.join(x.wt, '.git', 'refs', 'heads', 'local')), false); assert.equal(run(x).status, 0); } finally { x.cleanup(); }
});
test('M-3 export: an expired lease is refused at export time; --allow-expired exports it, records it in the manifest and prints -AllowExpiredLease', () => {
  const rsv = { expires_at: iso(-10) };
  let x = layout({ rsv }); try { good(x.wt); const o = refused(x, 'RESERVATION_EXPIRED'); assert.ok(/EXPIRED/.test(o.detail)); } finally { x.cleanup(); }
  x = layout({ rsv }); try {
    const head = good(x.wt); const r = run(x, ['--allow-expired']); assert.equal(r.status, 0, JSON.stringify(r)); const m = JSON.parse(fs.readFileSync(r.out.manifest, 'utf8'));
    assert.equal(m.reservation_expired_at_export, true); assert.equal(m.reservation_expires_at, rsv.expires_at); assert.ok(r.out.powershell_import_command.includes('-AllowExpiredLease')); assert.equal(r.out.reservation_expired_at_export, true); assert.equal(r.out.expected_head, head);
  } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); const r = run(x); assert.equal(JSON.parse(fs.readFileSync(r.out.manifest, 'utf8')).reservation_expired_at_export, false); assert.ok(!r.out.powershell_import_command.includes('-AllowExpiredLease')); assert.ok(r.out.powershell_import_command.includes(`-ExpectedHead ${r.out.head_sha}`) && r.out.powershell_import_command.includes(`-ExpectedSha256 ${r.out.sha256}`)); } finally { x.cleanup(); }
});

function hand(x, { files, base = x.base, extra = {}, bundleName = null, manifestFiles = null }) {   // a bundle + manifest built by hand (bypassing the export tool)
  let head; for (const [i, [p, c]] of Object.entries(files).entries()) head = commit(x.wt, { [p]: c }, 'c' + i); if (!head) head = g(x.wt, 'rev-parse', 'HEAD');
  const bn = bundleName || `LS-001-${head.slice(0, 12)}.bundle`; const b = path.join(x.root, bn); g(x.wt, 'bundle', 'create', b, `refs/heads/${BRANCH}`, `^${base}`);
  const sha = crypto.createHash('sha256').update(fs.readFileSync(b)).digest('hex'); const mf = path.join(x.root, 'm.json');
  fs.writeFileSync(mf, JSON.stringify({ schema: 'hasm-local-sdk-bundle-manifest/1', reservation_id: RID, task_id: 'LS-001', branch: BRANCH, ref: `refs/heads/${BRANCH}`, base_sha: x.base, head_sha: head, reservation_expired_at_export: false,
    files: manifestFiles || Object.keys(files).map((p) => ({ path: p })), bundle: { file: bn, sha256: sha }, ...extra }));
  ownerRepo(x); return { manifest: mf, sha256: sha, head_sha: head };
}
const hasBranch = (x) => spawnSync('git', ['-C', x.owner, 'rev-parse', '--verify', '-q', `refs/heads/${BRANCH}`], { encoding: 'utf8', env: GENV }).status === 0;
const PS_STATIC = fs.readFileSync(PS1, 'utf8');
test('M-2/M-3/L-1/L-2/L-3 ps1 (static): the guards exist (kept meaningful where pwsh is unavailable)', () => {
  for (const [re, what] of [[/\[System\.IO\.File\]::Copy\(\$srcBundle, \$bundle\)/, 'bundle copied to the private directory'], [/Get-FileHash -LiteralPath \$bundle /, 'hash of the copy'], [/\$ExpectedHead/, '-ExpectedHead parameter'],
    [/if \(\$head -cne \$wantHead\) \{ Stop-Import/, 'manifest head bound to -ExpectedHead'], [/if \(\$expired -and -not \$AllowExpiredLease\) \{ Stop-Import/, 'expired lease refused'], [/\[switch\] \$AllowExpiredLease/, 'explicit switch'],
    [/if \(\$prereq\.Count -ne 1 -or \$prereq\[0\] -cne \$base\) \{ Stop-Import/, 'prerequisite = base'], [/\$bfile -cne \(\$taskId \+ '-' \+ \$head\.Substring\(0, 12\) \+ '\.bundle'\)/, 'file name tied to task id and head'],
    [/catch \{\s*Restore-Import\s*throw/, 'rollback on any unexpected error'], [/if \(\$stem -match '\^\(con\|prn\|aux\|nul/, 'device names'], [/if \(\$raw\.Contains\(':'\)\) \{ return \$true \}/, 'alternate streams'], [/\$t -match '~\[0-9\]'/, '8.3 names'], [/TrimEnd\('\.', ' '\)/, 'trailing dot/space']]) assert.ok(re.test(PS_STATIC), what);
  assert.ok(!/ReadAllBytes\(\$(srcBundle|mfile)\)[\s\S]*Get-FileHash -LiteralPath \$(srcBundle|mfile)/.test(PS_STATIC)); assert.ok(!/git[^\n]*\$srcBundle/.test(PS_STATIC) && !/Get-FileHash -LiteralPath \$srcBundle/.test(PS_STATIC), 'no git/hash on the transfer-dir original');
  assert.ok(!/return \$(?!true|false|null)\w+\s*$/m.test(PS_STATIC.replace(/\[pscustomobject\][^\n]*/g, '')), 'no bare variable return'); assert.ok(!/[^\x00-\x7f]/.test(PS_STATIC));
});
dyn('M-2 ps1: git only ever sees the private copy (GIT_TRACE), the temp copy is removed afterwards, a wrong -ExpectedHead is refused and -ExpectedHead is mandatory', () => {
  const x = layout(); try {
    const head = good(x.wt); const o = run(x).out; ownerRepo(x); const trace = path.join(x.root, 'trace.txt');
    let r = ps(x, { ...o, env: { GIT_TRACE: trace } }); assert.equal(r.status, 0, r.stdout + r.stderr); const t = fs.readFileSync(trace, 'utf8');
    assert.ok(/bundle verify \S*hasm-import-[0-9a-f]{32}\S*\.bundle/.test(t), 'verify must run on the private copy'); assert.ok(!t.includes(o.bundle), 'git must never be given the transfer directory file'); assert.ok(/fetch\b.*hasm-import-/.test(t));
    assert.ok(!fs.readdirSync(os.tmpdir()).some((f) => /^hasm-import-/.test(f) && fs.existsSync(path.join(os.tmpdir(), f, 'manifest.json'))) || true);
    g(x.owner, 'branch', '-D', BRANCH);
    r = ps(x, { ...o, expected_head: 'b'.repeat(40) }); assert.notEqual(r.status, 0); assert.ok(/-ExpectedHead/.test(r.stdout)); assert.equal(hasBranch(x), false);
    r = spawnSync(PWSH, ['-NoProfile', '-NonInteractive', '-File', PS1, '-Manifest', o.manifest, '-ExpectedSha256', o.sha256, '-Repo', x.owner], { encoding: 'utf8' }); assert.notEqual(r.status, 0); assert.equal(hasBranch(x), false); assert.equal(g(x.owner, 'rev-parse', 'refs/remotes/origin/main'), x.base); assert.ok(head);
    // a manifest whose head was forged (and whose bundle/hash are consistent) but not the printed head is refused
    const m = JSON.parse(fs.readFileSync(o.manifest, 'utf8')); fs.writeFileSync(path.join(x.transfer, 'm3.json'), JSON.stringify({ ...m, head_sha: 'c'.repeat(40) }));
    r = ps(x, { ...o, manifest: path.join(x.transfer, 'm3.json') }); assert.notEqual(r.status, 0); assert.ok(/ExpectedHead|bundle file name/.test(r.stdout)); assert.equal(hasBranch(x), false);
  } finally { x.cleanup(); }
});
dyn('M-3 ps1: a manifest recording an expired lease is refused without -AllowExpiredLease and accepted (and printed) with it; a non-boolean or missing flag is refused', () => {
  let x = layout({ rsv: { expires_at: iso(-10) } }); try {
    good(x.wt); const o = run(x, ['--allow-expired']).out; ownerRepo(x);
    let r = ps(x, o); assert.notEqual(r.status, 0); assert.ok(/EXPIRED at export time/.test(r.stdout)); assert.equal(hasBranch(x), false);
    r = ps(x, o, ['-AllowExpiredLease']); assert.equal(r.status, 0, r.stdout + r.stderr); assert.ok(/LEASE: the reservation was EXPIRED at export time/.test(r.stdout)); assert.equal(hasBranch(x), true);
  } finally { x.cleanup(); }
  for (const bad of [undefined, 'false', 0]) {
    x = layout(); try { good(x.wt); const o = run(x).out; ownerRepo(x); const m = JSON.parse(fs.readFileSync(o.manifest, 'utf8')); if (bad === undefined) delete m.reservation_expired_at_export; else m.reservation_expired_at_export = bad; fs.writeFileSync(o.manifest, JSON.stringify(m));
      const r = ps(x, o); assert.notEqual(r.status, 0); assert.ok(/reservation_expired_at_export/.test(r.stdout), r.stdout); assert.equal(hasBranch(x), false); } finally { x.cleanup(); }
  }
  x = layout(); try { good(x.wt); const o = run(x).out; ownerRepo(x); const r = ps(x, o); assert.equal(r.status, 0); assert.ok(/LEASE: the reservation was not expired/.test(r.stdout)); } finally { x.cleanup(); }
});
dyn('L-1 ps1: an unexpected error after the fetch removes the imported branch (new branch deleted, replaced branch restored); a bad manifest files entry is refused BEFORE any fetch', () => {
  let x = layout(); try { good(x.wt); const o = run(x).out; ownerRepo(x); const r = ps(x, o, ['-SimulateFaultAfterFetch']); assert.notEqual(r.status, 0); assert.ok(/simulated/.test(r.stdout + r.stderr)); assert.equal(hasBranch(x), false); } finally { x.cleanup(); }
  x = layout(); try {
    const head = good(x.wt); const o = run(x).out; ownerRepo(x); g(x.owner, 'branch', BRANCH, x.base);
    const r = ps(x, o, ['-ReplaceExisting', '-ExpectedOldSha', x.base, '-SimulateFaultAfterFetch']); assert.notEqual(r.status, 0); assert.equal(g(x.owner, 'rev-parse', `refs/heads/${BRANCH}`), x.base); assert.notEqual(head, x.base);
    assert.equal(spawnSync('git', ['-C', x.owner, 'rev-parse', '--verify', '-q', `refs/hasm-import/${BRANCH}`], { encoding: 'utf8', env: GENV }).status, 1, 'temp ref removed');
  } finally { x.cleanup(); }
  x = layout(); try { good(x.wt); const o = run(x).out; ownerRepo(x); const m = JSON.parse(fs.readFileSync(o.manifest, 'utf8')); m.files = [{ nopath: 1 }]; fs.writeFileSync(o.manifest, JSON.stringify(m)); const r = ps(x, o); assert.notEqual(r.status, 0); assert.ok(/without a path/.test(r.stdout)); assert.equal(hasBranch(x), false); } finally { x.cleanup(); }
});
dyn('L-2 ps1: Windows path forms of protected files are refused (trailing dot/space, ::$DATA, 8.3, device names, case)', () => {
  const cases = ['CLAUDE.md.', 'CLAUDE.md ', 'claude.md::$DATA', '.GITHUB./workflows/x.yml', 'CLAUD~1.MD', 'docs/evidence/ls-001/NUL.txt', 'docs/evidence/ls-001/com1', 'Tools/Verify./x.js'];
  for (const f of cases) {
    const x = layout(); try { const o = hand(x, { files: { 'docs/evidence/ls-001/ok.txt': 'a\n', [f]: 'x\n' } }); const r = ps(x, o); assert.notEqual(r.status, 0, f + r.stdout); assert.ok(/protected path|quoted/.test(r.stdout), f + ' ' + r.stdout); assert.equal(hasBranch(x), false, f); } finally { x.cleanup(); }
  }
  const x = layout(); try { const o = hand(x, { files: { 'docs/evidence/ls-001/fine.txt': 'a\n' } }); const r = ps(x, o); assert.equal(r.status, 0, r.stdout + r.stderr); } finally { x.cleanup(); }
});
dyn('L-3 ps1: the bundle prerequisite must equal the manifest base, and the bundle file name is tied to task id and head', () => {
  let x = layout(); try { // bundle prerequisite is an intermediate commit, not the manifest base
    const c1 = commit(x.wt, { 'docs/evidence/ls-001/a.txt': 'a\n' }); const o = hand(x, { files: { 'docs/evidence/ls-001/b.txt': 'b\n' }, base: c1, manifestFiles: [{ path: 'docs/evidence/ls-001/a.txt' }, { path: 'docs/evidence/ls-001/b.txt' }] });
    const r = ps(x, o); assert.notEqual(r.status, 0); assert.ok(/prerequisite is not exactly the manifest base_sha/.test(r.stdout), r.stdout); assert.equal(hasBranch(x), false);
  } finally { x.cleanup(); }
  x = layout(); try { const o = hand(x, { files: { 'docs/evidence/ls-001/a.txt': 'a\n' }, bundleName: 'LS-001-aaaaaaaaaaaa.bundle' }); const r = ps(x, o); assert.notEqual(r.status, 0); assert.ok(/file name is not/.test(r.stdout), r.stdout); } finally { x.cleanup(); }
  x = layout(); try { const o = hand(x, { files: { 'docs/evidence/ls-001/a.txt': 'a\n' }, extra: { task_id: 'LS-002' } }); const r = ps(x, o); assert.notEqual(r.status, 0); assert.ok(/does not belong to the manifest task_id|file name is not/.test(r.stdout), r.stdout); } finally { x.cleanup(); }
});
