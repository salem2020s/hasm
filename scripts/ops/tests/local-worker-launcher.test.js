'use strict';
// HASM-Worker launcher (scripts/ops/local-worker/Setup-HasmWorker.ps1): the runtime-state normaliser (run for real with bash) and static assertions.
// PowerShell itself is not available in CI; the launcher is NOT VERIFIED on Windows.
const test = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync, execFileSync } = require('node:child_process');
const crypto = require('node:crypto');
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path');
const PS1 = path.resolve(__dirname, '..', 'local-worker', 'Setup-HasmWorker.ps1');
const SRC = fs.readFileSync(PS1, 'utf8');

function hereString(src, name) {
  const start = src.indexOf('$' + name + " = @'");
  if (start < 0) return null;
  const from = src.indexOf('\n', start) + 1;
  const end = src.indexOf("\n'@", from);
  return end < 0 ? null : src.slice(from, end + 1);
}
const NORM = hereString(SRC, 'NormalizeRuntimeState');

// secret-looking values are assembled at runtime so this file holds no token literal
const fakeAnt = () => ['sk', 'ant', 'api03'].join('-') + '-' + 'A'.repeat(24);
const fakePat = () => 'gh' + 'p_' + 'B'.repeat(30);
const fakePem = () => '-----' + 'BEGIN RSA PRIVATE ' + 'KEY-----\nzzz\n';

function run(home, script = NORM) {
  const r = spawnSync('bash', ['-c', script], { encoding: 'utf8', env: { PATH: process.env.PATH, HOME: home } });
  return { code: r.status, out: r.stdout + r.stderr };
}
function mk(home, rel, content) { const f = path.join(home, rel); fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, content); return f; }
function hashTree(dir) {
  const h = crypto.createHash('sha256');
  const walk = (d) => { for (const e of fs.readdirSync(d, { withFileTypes: true }).sort((a, b) => a.name.localeCompare(b.name))) {
    const p = path.join(d, e.name); h.update(path.relative(dir, p) + '\0');
    if (e.isDirectory()) walk(p); else if (e.isSymbolicLink()) h.update('L' + fs.readlinkSync(p)); else h.update(fs.readFileSync(p)); } };
  walk(dir); return h.digest('hex');
}
const home = () => fs.mkdtempSync(path.join(os.tmpdir(), 'lwl-'));
const exists = (p) => fs.existsSync(p) || (() => { try { fs.lstatSync(p); return true; } catch { return false; } })();

test('the normaliser here-string is present and plain', () => {
  assert.ok(NORM && NORM.length > 500);
  assert.ok(!/sudo/.test(NORM));
});

test('three consecutive launches: offending state removed, benign state and unfinished workspace untouched, idempotent', () => {
  const h = home();
  let r = run(h); assert.equal(r.code, 0, r.out); assert.match(r.out, /NORMALIZED_OK/); // launch 1: clean home
  // the SDK and dotnet recreate runtime state
  const benign = {
    '.claude/settings.json': '{"theme":"dark"}\n', '.claude/history.jsonl': '{"p":"hello"}\n', '.claude/projects/x.jsonl': '{"m":"no secrets"}\n',
    '.claude.json': '{"numStartups":3}\n', '.nuget/NuGet/NuGet.Config': '<configuration><packageSources><add key="n" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>\n' };
  for (const [k, v] of Object.entries(benign)) mk(h, k, v);
  mk(h, '.claude/.credentials.json', '{"x":1}');
  mk(h, '.claude/projects/y.jsonl', 'said ' + fakeAnt() + ' end\n');
  mk(h, '.claude/sub/auth.json', '{}');
  mk(h, '.claude/sub/session.token', 't');
  mk(h, '.nuget/NuGet/NuGet.Config.bad', '<configuration><packageSourceCredentials><s/></packageSourceCredentials></configuration>');
  mk(h, '.nuget/NuGet/other.config', '<add key="Password" value="x" />');
  mk(h, '.nuget/NuGet/ct.config', '<add key="ClearTextPassword" value="x" />');
  mk(h, '.claude/url.txt', 'https://user:pw@example.invalid/x');
  mk(h, '.claude/pem.txt', fakePem());
  mk(h, '.claude/pat.txt', fakePat());
  mk(h, '.claude/aws.txt', 'AK' + 'IA' + '0123456789ABCDEF');
  mk(h, '.claude/id_rsa_backup', 'k');
  // an unfinished workspace with a dirty git repo
  const ws = path.join(h, 'hasm-local', 'LW-M1'); mk(ws, 'src/a.cs', 'class A{}\n'); mk(ws, '.local-worker/TASK.md', 'task\n');
  execFileSync('git', ['init', '-q', ws]); fs.writeFileSync(path.join(ws, 'dirty.txt'), 'uncommitted\n');
  const wsHash = hashTree(ws);
  const benignHash = () => Object.keys(benign).map((k) => fs.readFileSync(path.join(h, k), 'utf8'));

  r = run(h); assert.equal(r.code, 0, r.out); assert.match(r.out, /NORMALIZED_OK/);
  assert.match(r.out, /removed=12/); assert.match(r.out, /\.claude\/\.credentials\.json/);
  assert.ok(!r.out.includes(fakeAnt()) && !r.out.includes('pw@'), 'content never printed');
  for (const k of ['.claude/.credentials.json', '.claude/projects/y.jsonl', '.claude/sub/auth.json', '.claude/sub/session.token', '.claude/url.txt', '.claude/pem.txt', '.claude/pat.txt', '.claude/aws.txt', '.claude/id_rsa_backup', '.nuget/NuGet/NuGet.Config.bad', '.nuget/NuGet/other.config', '.nuget/NuGet/ct.config']) assert.ok(!exists(path.join(h, k)), k + ' should be removed');
  assert.deepEqual(benignHash(), Object.values(benign));
  assert.equal(hashTree(ws), wsHash);
  r = run(h); assert.equal(r.code, 0, r.out); assert.match(r.out, /removed=0/); assert.match(r.out, /NORMALIZED_OK/); // launch 3
  assert.deepEqual(benignHash(), Object.values(benign)); assert.equal(hashTree(ws), wsHash);
});

test('symbolic links are never followed; outside links are removed, targets survive', () => {
  const h = home(); const outside = path.join(h, 'outside.txt'); fs.writeFileSync(outside, fakeAnt());
  const odir = path.join(h, 'odir'); fs.mkdirSync(odir); fs.writeFileSync(path.join(odir, 'f'), 'keep');
  mk(h, '.claude/settings.json', '{}');
  fs.symlinkSync(outside, path.join(h, '.claude', 'link.txt')); fs.symlinkSync(odir, path.join(h, '.claude', 'dirlink'));
  fs.symlinkSync(path.join(h, '.claude', 'settings.json'), path.join(h, '.claude', 'inner'));
  const r = run(h); assert.equal(r.code, 0, r.out); assert.match(r.out, /NORMALIZED_OK/);
  assert.ok(!exists(path.join(h, '.claude/link.txt'))); assert.ok(!exists(path.join(h, '.claude/dirlink')));
  assert.ok(exists(path.join(h, '.claude/inner')));
  assert.equal(fs.readFileSync(outside, 'utf8'), fakeAnt()); assert.equal(fs.readFileSync(path.join(odir, 'f'), 'utf8'), 'keep');
  // a symlinked tree root is removed as a link only
  const h2 = home(); const real = path.join(h2, 'real'); fs.mkdirSync(real); fs.writeFileSync(path.join(real, 'a'), 'x');
  fs.symlinkSync(real, path.join(h2, '.claude')); const r2 = run(h2); assert.match(r2.out, /NORMALIZED_OK/);
  assert.ok(!exists(path.join(h2, '.claude'))); assert.equal(fs.readFileSync(path.join(real, 'a'), 'utf8'), 'x');
});

test('unreadable state fails closed', { skip: process.getuid && process.getuid() === 0 ? 'root can read everything' : false }, () => {
  const h = home(); const f = mk(h, '.claude/secret.txt', 'plain'); fs.chmodSync(f, 0);
  let r = run(h); assert.notEqual(r.code, 0); assert.match(r.out, /NORMALIZE_FAIL/); assert.ok(!/NORMALIZED_OK/.test(r.out));
  fs.chmodSync(f, 0o600);
  const d = path.join(h, '.claude', 'locked'); fs.mkdirSync(d); fs.writeFileSync(path.join(d, 'a'), 'x'); fs.chmodSync(d, 0);
  r = run(h); fs.chmodSync(d, 0o700); assert.notEqual(r.code, 0); assert.match(r.out, /NORMALIZE_FAIL/);
});

test('a credentials file that cannot be deleted fails closed', { skip: process.getuid && process.getuid() === 0 ? 'root can delete everything' : false }, () => {
  const h = home(); const d = path.join(h, '.claude'); mk(h, '.claude/credentials.json', '{}'); fs.chmodSync(d, 0o500);
  const r = run(h); fs.chmodSync(d, 0o700); assert.notEqual(r.code, 0); assert.match(r.out, /NORMALIZE_FAIL/);
});

// ---------- static assertions on the launcher ----------
const isoList = () => { const m = SRC.match(/for p in (\.ssh [^;]*); do/); assert.ok(m, 'isolation presence list'); return m[1].split(' '); };
function staticChecks(src) {
  const problems = [];
  const iso = (src.match(/for p in (\.ssh [^;]*); do/) || [, ''])[1].split(' ');
  if (!/dotnet restore src\/backend\/Hasm\.slnx/.test(src)) problems.push('restore path');
  if (/restore Hasm\.slnx/.test(src)) problems.push('bare restore');
  if (iso.includes('.claude') || iso.includes('.nuget/NuGet')) problems.push('presence list too weak');
  for (const p of ['.ssh', '.config/gh', '.git-credentials', '.netrc', '.npmrc', '.aws', '.azure', '.kube', '.gnupg', '.docker', '.config/gcloud']) if (!iso.includes(p)) problems.push('missing ' + p);
  const n = hereString(src, 'NormalizeRuntimeState') || '';
  if (!/grep -aqE -e "\$RE_ALL"/.test(n)) problems.push('content scan');
  if (!/sk-ant-\[A-Za-z0-9_-\]\{16,\}/.test(n) || !/packageSourceCredentials\|ClearTextPassword/.test(n)) problems.push('patterns');
  if (!/Normalize-Runtime\r?\n  \$r = |function Normalize-Runtime/.test(src) || !/Verify-Isolation \{[\s\S]*?Normalize-Runtime/.test(src)) problems.push('normalise in Verify-Isolation');
  if (!/Prepare-Package\r?\n  Normalize-Runtime\r?\n  \$run =/.test(src)) problems.push('normalise before launch');
  if (!/EXEC_RC=\(\\d\+\)/.test(src) || !/EFFECTIVE INTEROP/.test(src)) problems.push('interop test');
  if (!/\*" sudo "\*\|\*" docker "\*/.test(src) || !/passwordless sudo works/.test(src)) problems.push('group/sudo checks');
  if (!/TASK\.md \]; then echo "WORKSPACE_EXISTS \(kept\)"; else\r?\n  bash ~\/hasm-local\/core\/scripts\/ops\/local-worker\/setup\.sh/.test(src)) problems.push('workspace kept');
  if (/[^\x00-\x7F]/.test(src)) problems.push('non-ascii');
  return problems;
}

test('launcher static assertions hold', () => {
  assert.deepEqual(staticChecks(SRC), []);
  assert.ok(isoList().length >= 11);
});
test('per-package state keys differ and never touch another package', () => {
  assert.match(SRC, /\$sfx = if \(\$Package -eq 'LW-M1'\) \{ '' \} else \{ ':' \+ \$Package \}/);
  assert.match(SRC, /KIT_READY/); assert.doesNotMatch(SRC, /Done \('kit'/); assert.match(SRC, /Done \('workspace' \+ \$sfx\)/); assert.match(SRC, /Done \('restored' \+ \$sfx\)/);
  const key = (p) => (p === 'LW-M1' ? '' : ':' + p);
  assert.equal(new Set(['LW-M1', 'LW-M2', 'LW-M3'].map(key)).size, 3);
  // workspace paths are always the package's own directory
  assert.match(SRC, /\$ws = '\/home\/' \+ \$U \+ '\/hasm-local\/' \+ \$Package/);
  assert.ok(!/rm -rf [^\n]*hasm-local/.test(SRC) && !/Remove-Item[^\n]*hasm-local/.test(SRC));
});
test('the file is ASCII only', () => { assert.ok(!/[^\x00-\x7F]/.test(SRC)); });

// ---------- mutation checks: weakened copies of the launcher must be caught ----------
test('mutation: skipping the content scan is caught', () => {
  const m = SRC.replace('grep -aqE -e "$RE_ALL" -- "$1"; rc=$?', 'rc=1');
  assert.notEqual(m, SRC); assert.ok(staticChecks(m).includes('content scan'));
  const h = home(); mk(h, '.claude/projects/y.jsonl', fakeAnt());
  const r = run(h, hereString(m, 'NormalizeRuntimeState')); assert.ok(exists(path.join(h, '.claude/projects/y.jsonl')), 'mutant leaves the secret'); assert.match(r.out, /NORMALIZED_OK/);
  const good = run(h); assert.ok(!exists(path.join(h, '.claude/projects/y.jsonl'))); assert.match(good.out, /NORMALIZED_OK/);
});
test('mutation: restoring the bare solution path is caught', () => {
  const m = SRC.replace('dotnet restore src/backend/Hasm.slnx', 'dotnet restore Hasm.slnx'); assert.notEqual(m, SRC);
  assert.ok(staticChecks(m).includes('restore path'));
});
test('mutation: putting .claude back in the presence list or dropping .ssh is caught', () => {
  const a = SRC.replace('for p in .ssh ', 'for p in .ssh .claude '); assert.notEqual(a, SRC); assert.ok(staticChecks(a).includes('presence list too weak'));
  const b = SRC.replace('for p in .ssh .config/gh', 'for p in .config/gh'); assert.notEqual(b, SRC); assert.ok(staticChecks(b).some((x) => x === 'missing .ssh' || x === 'presence list too weak' || x === 'missing .ssh'));
});

// ---------- M4: shared ~/.claude of a live (legacy) agent is never modified; per-agent claude-home is scanned ----------
const cp2 = require('node:child_process');
test('M4: a live console protects the shared ~/.claude (report only, launch not blocked); an inactive agent claude-home is cleaned, an active one only reported', async () => {
  const h = home(); mk(h, '.claude/projects/y.jsonl', 'said ' + fakeAnt() + ' end\n'); mk(h, '.claude/.credentials.json', '{}');
  const idle = mk(h, 'hasm-local/agents/LW-I/claude-home/.credentials.json', '{}'); const busy = mk(h, 'hasm-local/agents/LW-B/claude-home/auth.json', '{}');
  const locks = path.join(h, 'hasm-local', 'locks'); fs.mkdirSync(locks, { recursive: true });
  const holder = cp2.spawn('flock', ['-x', path.join(locks, 'pkg-LW-B.lock'), 'sleep', '30'], { stdio: 'ignore' }); await new Promise((r) => setTimeout(r, 500));
  const live = cp2.spawn('node', ['-e', 'setInterval(()=>{},1000)', '--', 'hasm_console_v07.py', '--workdir', path.join(h, 'hasm-local', 'LW-L')], { stdio: 'ignore' }); await new Promise((r) => setTimeout(r, 300));
  try {
    const r = run(h); assert.equal(r.code, 0, r.out); assert.match(r.out, /NORMALIZED_OK/); assert.match(r.out, /live-agent=1/);
    assert.ok(exists(path.join(h, '.claude/projects/y.jsonl')) && exists(path.join(h, '.claude/.credentials.json')), 'shared tree untouched');
    assert.match(r.out, /QUARANTINE_REPORT: \.claude\/\.credentials\.json/); assert.ok(!r.out.includes(fakeAnt()));
    assert.ok(!exists(idle), 'inactive agent claude-home cleaned'); assert.ok(exists(busy), 'active agent claude-home only reported');
    assert.match(r.out, /QUARANTINE_REPORT: hasm-local\/agents\/LW-B\/claude-home\/auth\.json/);
  } finally { live.kill('SIGKILL'); holder.kill('SIGKILL'); }
  await new Promise((r) => setTimeout(r, 400));
  const r2 = run(h); assert.equal(r2.code, 0, r2.out); assert.match(r2.out, /live-agent=0/); assert.ok(!exists(path.join(h, '.claude/.credentials.json')), 'without a live agent the normal cleaning applies');
});
