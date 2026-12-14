'use strict';
// Supervised Claude Local worker kit (scripts/ops/local-worker/setup.sh and finish.sh): real git, scratch repositories, no network.
const test = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync, execFileSync } = require('node:child_process');
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path');
const KIT = path.resolve(__dirname, '..', 'local-worker');
const sh = (script, args, opts = {}) => spawnSync('bash', [path.join(KIT, script), ...args], { encoding: 'utf8', env: { ...process.env, HOME: opts.home || process.env.HOME }, cwd: opts.cwd });
const git = (cwd, ...a) => execFileSync('git', a, { cwd, encoding: 'utf8' }).trim();

function fixture() {
  const t = fs.mkdtempSync(path.join(os.tmpdir(), 'lw-'));
  const origin = path.join(t, 'origin'); fs.mkdirSync(origin);
  git(origin, 'init', '-q', '-b', 'main'); git(origin, 'config', 'user.email', 'o@example.invalid'); git(origin, 'config', 'user.name', 'o');
  fs.mkdirSync(path.join(origin, 'tests/ops'), { recursive: true }); fs.mkdirSync(path.join(origin, '.github'), { recursive: true });
  fs.writeFileSync(path.join(origin, 'README.md'), 'x\n'); fs.writeFileSync(path.join(origin, 'CLAUDE.md'), 'rules\n'); fs.writeFileSync(path.join(origin, '.github/w.yml'), 'a: 1\n');
  git(origin, 'add', '.'); git(origin, 'commit', '-q', '-m', 'init'); git(origin, 'update-ref', 'refs/remotes/origin/main', 'HEAD');
  // a clone sees the default branch as origin/main
  return { t, origin, root: path.join(t, 'root'), transfer: path.join(t, 'transfer') };
}
function setup(f, task = 'T1', extra = []) {
  return sh('setup.sh', ['--task', task, '--origin', f.origin, '--root', f.root, '--allowed', 'tests/ops/*.test.js', '--allowed', 'docs/evidence/t1/*', '--test', 'tests/ops/a.test.js', '--no-venv', ...extra], { home: f.t });
}
const commit = (dir, rel, content, msg = 'work') => { fs.mkdirSync(path.dirname(path.join(dir, rel)), { recursive: true }); fs.writeFileSync(path.join(dir, rel), content); git(dir, 'add', rel); git(dir, 'commit', '-q', '-m', msg); };

test('setup: isolated clone, no push path, no credential helper, no hooks, fixed identity, allow-list written', () => {
  const f = fixture(); const r = setup(f); assert.equal(r.status, 0, r.stderr);
  const d = path.join(f.root, 'T1');
  assert.match(git(d, 'remote', 'get-url', '--push', 'origin'), /^no-push:/);
  assert.equal(git(d, 'config', '--get', 'credential.helper'), '');
  assert.equal(git(d, 'config', '--get', 'core.hooksPath'), '/dev/null');
  assert.equal(git(d, 'config', '--get', 'user.email'), 'claude-local@hasm.invalid');
  assert.equal(git(d, 'rev-parse', '--abbrev-ref', 'HEAD'), 'local/T1');
  assert.deepEqual(fs.readFileSync(path.join(d, '.local-worker/allowed-paths.txt'), 'utf8').trim().split('\n'), ['tests/ops/*.test.js', 'docs/evidence/t1/*']);
  assert.ok(!fs.existsSync(path.join(d, '.claude')), 'no Claude Code CLI settings: the SDK console guard replaces them');
  assert.deepEqual(JSON.parse(fs.readFileSync(path.join(d, '.local-worker/commands.json'), 'utf8')).commands, [{ id: 'test-1', kind: 'node-test', argv: ['node', '--test', 'tests/ops/a.test.js'], timeout_s: 600, network: false }]);
  assert.equal(fs.readFileSync(path.join(d, '.local-worker/FINISH'), 'utf8').trim(), path.join(f.root, 'kit/finish-v2.sh'));
  assert.equal(fs.readFileSync(path.join(f.root, 'kit/tasks/T1.allowed'), 'utf8'), fs.readFileSync(path.join(d, '.local-worker/allowed-paths.txt'), 'utf8'), 'review M2: kit copy outside the clone');
  assert.equal(fs.readFileSync(path.join(f.root, 'kit/tasks/T1.base'), 'utf8'), fs.readFileSync(path.join(d, '.local-worker/BASE_SHA'), 'utf8'));
  assert.match(fs.readFileSync(path.join(KIT, 'setup.sh'), 'utf8'), /'claude-agent-sdk==\d+\.\d+\.\d+' 'prompt_toolkit==\d+\.\d+\.\d+'/, 'review L3: pinned versions');
  for (const k of ['finish-v2.sh', 'hasm_console_v07.py']) assert.ok(fs.existsSync(path.join(f.root, 'kit', k)), k);
  assert.ok(fs.existsSync(path.join(d, '.local-worker/TASK.md')));
  assert.match(fs.readFileSync(path.join(d, '.local-worker/STARTED_AT'), 'utf8'), /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ\n$/);
  assert.match(r.stdout, /\$env:WSLENV='ANTHROPIC_API_KEY\/u'; wsl\.exe -d \S+ --cd \S+ --exec \S+\/\.venv\/bin\/python \S+\/kit\/hasm_console_v07\.py --supervised --workdir \S+T1/);
  assert.equal(git(d, 'status', '--porcelain'), '', 'kit files are excluded from the clone status');
  assert.match(fs.readFileSync(path.join(d, '.git/info/exclude'), 'utf8'), /\.local-worker\//);
});

test('setup refuses: existing dir, root under /mnt, bad task id, missing or unsafe allowed globs', () => {
  const f = fixture(); assert.equal(setup(f).status, 0);
  assert.equal(setup(f).status, 2, 'existing dir never overwritten');
  assert.equal(sh('setup.sh', ['--task', 'T2', '--origin', f.origin, '--root', '/mnt/c/x', '--allowed', 'a'], { home: f.t }).status, 2);
  assert.equal(sh('setup.sh', ['--task', '../x', '--origin', f.origin, '--root', f.root, '--allowed', 'a'], { home: f.t }).status, 2);
  assert.equal(sh('setup.sh', ['--task', 'T3', '--origin', f.origin, '--root', f.root], { home: f.t }).status, 2);
  assert.equal(sh('setup.sh', ['--task', 'T4', '--origin', f.origin, '--root', f.root, '--allowed', '../x'], { home: f.t }).status, 2);
  for (const bad of ['../x.test.js', 'a b.js', 'x.js;id', '/tmp/x.js']) assert.equal(sh('setup.sh', ['--task', 'T5', '--origin', f.origin, '--root', f.root, '--allowed', 'a', '--test', bad, '--no-venv'], { home: f.t }).status, 2, bad);
});

test('finish: exports a verifiable bundle for an in-scope linear commit; the owner can fetch it', () => {
  const f = fixture(); assert.equal(setup(f).status, 0); const d = path.join(f.root, 'T1');
  commit(d, 'tests/ops/classify.test.js', 'ok\n');
  const r = sh('finish.sh', ['--dir', d, '--transfer', f.transfer]); assert.equal(r.status, 0, r.stderr);
  const m = /bundle=(\S+) sha256=([0-9a-f]{64}) head=([0-9a-f]{40})/.exec(r.stdout); assert.ok(m, r.stdout);
  assert.equal(execFileSync('sha256sum', [m[1]], { encoding: 'utf8' }).split(' ')[0], m[2]);
  const owner = fs.mkdtempSync(path.join(f.t, 'owner-')); git(owner, 'init', '-q'); git(owner, 'fetch', f.origin, 'main'); git(owner, 'fetch', m[1], 'local/T1:local/T1');
  assert.equal(git(owner, 'rev-parse', 'local/T1'), m[3]);
  assert.match(r.stdout, /git -C 'C:\\HASM\\Repository' push origin 'local\/T1'/);   // review M3: every PowerShell argument single-quoted
});

for (const [name, mutate, re] of [
  ['protected path', (d) => commit(d, 'CLAUDE.md', 'changed\n'), /protected path|outside the allowed/],
  ['.github path', (d) => commit(d, '.github/w.yml', 'a: 2\n'), /protected path|outside the allowed/],
  ['path outside the allow-list', (d) => commit(d, 'README.md', 'y\n'), /outside the allowed/],
  ['deletion', (d) => { git(d, 'rm', '-q', 'README.md'); git(d, 'commit', '-q', '-m', 'rm'); }, /only added or modified/],
  ['binary file', (d) => { fs.mkdirSync(path.join(d, 'tests/ops'), { recursive: true }); fs.writeFileSync(path.join(d, 'tests/ops/b.test.js'), Buffer.from([0, 1, 2, 0, 255, 0])); git(d, 'add', '.'); git(d, 'commit', '-q', '-m', 'bin'); }, /binary/],
  ['foreign author', (d) => { fs.mkdirSync(path.join(d, 'tests/ops'), { recursive: true }); fs.writeFileSync(path.join(d, 'tests/ops/a.test.js'), 'x\n'); git(d, 'add', '.'); execFileSync('git', ['-c', 'user.name=Mallory', '-c', 'user.email=m@example.invalid', 'commit', '-q', '-m', 'x'], { cwd: d }); }, /not the fixed identity/],
  ['dirty tree', (d) => { commit(d, 'tests/ops/a.test.js', 'x\n'); fs.writeFileSync(path.join(d, 'tests/ops/u.test.js'), 'untracked\n'); }, /not clean/],
  ['no commits', () => {}, /no commits/],
  ['tampered clone allow-list with a migration (review M2 PoC)', (d) => { fs.appendFileSync(path.join(d, '.local-worker/allowed-paths.txt'), 'src/*\n'); commit(d, 'src/m/migrations/1.sql', 'x\n'); }, /differs from the kit copy/],
  ['branch name with PowerShell metacharacters (review M3 PoC)', (d) => { commit(d, 'tests/ops/a.test.js', 'x\n'); git(d, 'branch', '-m', 'local/x;&("calc")'); }, /safe task id/],
  ['symlink (review L1 PoC)', (d) => { fs.mkdirSync(path.join(d, 'tests/ops'), { recursive: true }); fs.symlinkSync('/root/.ssh/id_rsa', path.join(d, 'tests/ops/k.test.js')); git(d, 'add', '.'); git(d, 'commit', '-q', '-m', 'l'); }, /symlink/],
  ['executable file (review L1)', (d) => { commit(d, 'tests/ops/a.test.js', 'x\n'); fs.chmodSync(path.join(d, 'tests/ops/a.test.js'), 0o755); git(d, 'commit', '-q', '-am', 'x'); }, /mode change|mode 100755/],
  ['merge commit', (d) => { commit(d, 'tests/ops/a.test.js', 'x\n'); git(d, 'checkout', '-q', '-b', 'side', 'HEAD~1'); commit(d, 'docs/evidence/t1/n.md', 'n\n'); git(d, 'checkout', '-q', 'local/T1'); git(d, 'merge', '-q', '--no-ff', '-m', 'm', 'side'); }, /merge commits/],
]) {
  test(`finish refuses: ${name}`, () => {
    const f = fixture(); assert.equal(setup(f).status, 0); const d = path.join(f.root, 'T1');
    mutate(d); const r = sh('finish.sh', ['--dir', d, '--transfer', f.transfer]);
    assert.equal(r.status, 1, r.stdout + r.stderr); assert.match(r.stderr, re); assert.ok(!fs.existsSync(f.transfer) || fs.readdirSync(f.transfer).length === 0, 'nothing exported');
  });
}

test('finish refuses an already exported bundle (never overwrites) and a non-worker directory', () => {
  const f = fixture(); assert.equal(setup(f).status, 0); const d = path.join(f.root, 'T1'); commit(d, 'tests/ops/a.test.js', 'x\n');
  assert.equal(sh('finish.sh', ['--dir', d, '--transfer', f.transfer]).status, 0);
  assert.equal(sh('finish.sh', ['--dir', d, '--transfer', f.transfer]).status, 1);
  assert.equal(sh('finish.sh', ['--dir', f.origin, '--transfer', f.transfer]).status, 1);
});

test('setup --pg-class writes fixed pg-test entries after the node tests; unsafe class names are refused', () => {
  const f = fixture(); const r = setup(f, 'T9', ['--pg-class', 'CashAccountTests', '--pg-class', 'AlphaTests']); assert.equal(r.status, 0, r.stderr);
  const c = JSON.parse(fs.readFileSync(path.join(f.root, 'T9/.local-worker/commands.json'), 'utf8')).commands;
  assert.deepEqual(c.map((e) => e.id), ['test-1', 'pg-1', 'pg-2']);
  assert.deepEqual(c[1], { id: 'pg-1', kind: 'pg-test', argv: ['bash', 'scripts/test-pg/local-pg-test.sh', '--class', 'CashAccountTests'], timeout_s: 1800, network: false });
  const g = fixture(); const x = sh('setup.sh', ['--task', 'T8', '--origin', g.origin, '--root', g.root, '--allowed', 'tests/ops/*.test.js', '--pg-class', 'A;id', '--no-venv'], { home: g.t });
  assert.equal(x.status, 2); assert.match(x.stderr, /unsafe --pg-class/);
  const h = fixture(); const y = sh('setup.sh', ['--task', 'T7', '--origin', h.origin, '--root', h.root, '--allowed', 'tests/ops/*.test.js', '--pg-class', 'OnlyPg', '--no-venv'], { home: h.t });
  assert.equal(y.status, 0, y.stderr); JSON.parse(fs.readFileSync(path.join(h.root, 'T7/.local-worker/commands.json'), 'utf8'));
});

// ---------- review 2: mandatory scope files, deny list, editable and add-only files ----------
const kitf = (f, task, ext) => path.join(f.root, 'kit', 'tasks', task + '.' + ext);
const addOrigin = (f, rel, content) => { fs.mkdirSync(path.dirname(path.join(f.origin, rel)), { recursive: true }); fs.writeFileSync(path.join(f.origin, rel), content); git(f.origin, 'add', '.'); git(f.origin, 'commit', '-q', '-m', 'add ' + rel); git(f.origin, 'update-ref', 'refs/remotes/origin/main', 'HEAD'); };
test('N-H1: finish refuses a workspace whose .newonly, .deny or .addonly scope file is missing (never a silent skip)', () => {
  for (const ext of ['newonly', 'deny', 'addonly']) {
    const f = fixture(); assert.equal(setup(f).status, 0); const d = path.join(f.root, 'T1'); commit(d, 'tests/ops/a.test.js', 'ok\n');
    assert.equal(sh('finish.sh', ['--dir', d, '--transfer', f.transfer]).status, 0, 'baseline');
    fs.rmSync(kitf(f, 'T1', ext), { force: true }); const r = sh('finish.sh', ['--dir', d, '--transfer', f.transfer + '2']); assert.equal(r.status, 1, ext); assert.match(r.stderr, /scope file missing.*older launcher/, ext);
  }
});
test('finish: the deny list refuses a path claimed by another package; an exact editable file may be modified inside a new-files-only area', () => {
  const f = fixture(); addOrigin(f, 'tests/ops/old.test.js', 'old\n'); addOrigin(f, 'docs/api-contracts/keep.md', 'x\n');
  assert.equal(setup(f, 'T1', ['--newonly', 'tests/ops/*', '--newonly', 'docs/api-contracts/*', '--allowed', 'docs/api-contracts/*', '--editable', 'docs/api-contracts/keep.md']).status, 0); const d = path.join(f.root, 'T1');
  commit(d, 'tests/ops/old.test.js', 'changed\n'); let r = sh('finish.sh', ['--dir', d, '--transfer', f.transfer]); assert.equal(r.status, 1); assert.match(r.stderr, /new-files-only area/);
  git(d, 'reset', '-q', '--hard', 'HEAD~1'); commit(d, 'docs/api-contracts/keep.md', 'edited\n'); commit(d, 'docs/api-contracts/new.md', 'new\n');
  r = sh('finish.sh', ['--dir', d, '--transfer', f.transfer]); assert.equal(r.status, 0, r.stderr);
  const f2 = fixture(); assert.equal(setup(f2).status, 0); fs.writeFileSync(kitf(f2, 'T1', 'deny'), 'tests/ops/x*\n'); const d2 = path.join(f2.root, 'T1'); commit(d2, 'tests/ops/x1.test.js', 'ok\n');
  r = sh('finish.sh', ['--dir', d2, '--transfer', f2.transfer]); assert.equal(r.status, 1); assert.match(r.stderr, /claimed by another package \(deny tests\/ops\/x\*\)/);
});
test('finish: an add-only file (Program.cs) accepts only added Map.../Add... registration lines', () => {
  const mkf = () => { const f = fixture(); addOrigin(f, 'src/Program.cs', 'var app = Build();\napp.MapOld();\n'); assert.equal(setup(f, 'T1', ['--allowed', 'src/Program.cs', '--addonly', 'src/Program.cs']).status, 0); return f; };
  const edit = (f, fn) => { const d = path.join(f.root, 'T1'); const p = path.join(d, 'src/Program.cs'); fs.writeFileSync(p, fn(fs.readFileSync(p, 'utf8'))); git(d, 'add', '.'); git(d, 'commit', '-q', '-m', 'p'); return sh('finish.sh', ['--dir', d, '--transfer', f.transfer]); };
  let f = mkf(); let r = edit(f, (t) => t + 'app.MapReportEndpoints();\nbuilder.Services.AddReportDesigner();\n'); assert.equal(r.status, 0, r.stderr);
  f = mkf(); r = edit(f, (t) => t + 'Console.WriteLine("x");\n'); assert.equal(r.status, 1); assert.match(r.stderr, /not a single Map/);
  f = mkf(); r = edit(f, (t) => t.replace('app.MapOld();', 'app.MapNew();')); assert.equal(r.status, 1); assert.match(r.stderr, /removed or changed/);
  f = mkf(); r = edit(f, (t) => t + Array.from({ length: 13 }, (_, i) => `app.MapN${i}Endpoints();\n`).join('')); assert.equal(r.status, 1); assert.match(r.stderr, /more than 12/);
});

test('R3-M1: the add-only check is strict: multi-statement lines, block comments spanning existing lines, verbatim strings, comments, indentation tricks and fuzz cases are refused; plain registrations pass', () => {
  const mkf = () => { const f = fixture(); addOrigin(f, 'src/Program.cs', 'var app = Build();\napp.UseAuthentication();\napp.UseAuthorization();\napp.MapOld();\n'); assert.equal(setup(f, 'T1', ['--allowed', 'src/Program.cs', '--addonly', 'src/Program.cs']).status, 0); return f; };
  const edit = (f, fn) => { const d = path.join(f.root, 'T1'); const p = path.join(d, 'src/Program.cs'); fs.writeFileSync(p, fn(fs.readFileSync(p, 'utf8'))); git(d, 'add', '.'); git(d, 'commit', '-q', '-m', 'p'); return sh('finish.sh', ['--dir', d, '--transfer', f.transfer]); };
  const insertAfter = (line, add) => (t) => t.replace(line + '\n', line + '\n' + add);
  const bad = [
    ['two statements', (t) => t + 'app.MapX(); System.IO.File.Delete("/x");\n'],
    ['block comment around existing line', insertAfter('app.UseAuthentication();', 'app.MapA(1 /* );\n') ],
    ['verbatim string', (t) => t + 'app.MapB(@"x);\n'],
    ['line comment', (t) => t + 'app.MapC(); // x\n'], ['quote argument', (t) => t + 'app.MapD("x");\n'], ['brace', (t) => t + 'app.MapE(() => { });\n'], ['no call', (t) => t + 'var x = 1;\n'],
    ['unknown receiver', (t) => t + 'evil.MapF();\n'], ['continuation', (t) => t + 'app.MapG(\n'], ['semicolon inside', (t) => t + 'app.MapH(a;b);\n'], ['use middleware', (t) => t + 'app.UseHttpsRedirection();\n'],
    ['changed line', (t) => t.replace('app.MapOld();', 'app.MapNew();')], ['removed line', (t) => t.replace('app.UseAuthorization();\n', '')],
    ['block comment pair', (t) => t.replace('app.UseAuthorization();\n', 'app.MapJ(1 /* );\napp.UseAuthorization();\napp.MapK(*/ 0);\n')],
  ];
  for (const [name, fn] of bad) { const r = edit(mkf(), fn); assert.equal(r.status, 1, name + ': ' + r.stdout); assert.match(r.stderr, /add-only file/, name); }
  const good = edit(mkf(), (t) => t + 'app.MapReportEndpoints();\n  builder.Services.AddReportDesigner(builder.Configuration);\napp.MapGroupX<Foo.Bar>(a, b);\n'); assert.equal(good.status, 0, good.stderr);
  // fuzz: random single added lines built from hostile characters never pass unless they are the plain call form
  const chars = ['app.Map', 'Add', '(', ')', ';', '"', '/', '*', '@', '{', '}', ' ', 'x', '1', '=', '>', '\\'];
  let seed = 7; const rnd = (n) => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed % n; };
  const plain = /^[ \t]*(app|builder\.Services|services)\.(Map|Add)[A-Za-z0-9]*(<[A-Za-z0-9_.]+>)?\(([A-Za-z0-9_., ]*)\);[ \t]*$/; let ran = 0;
  for (let i = 0; i < 24; i++) { let line = ''; const n = 3 + rnd(8); for (let k = 0; k < n; k++) line += chars[rnd(chars.length)]; if (plain.test(line) || !line.trim()) continue; const r = edit(mkf(), (t) => t + line + '\n'); assert.equal(r.status, 1, 'accepted: ' + JSON.stringify(line)); ran++; }
  assert.ok(ran >= 15);
});
