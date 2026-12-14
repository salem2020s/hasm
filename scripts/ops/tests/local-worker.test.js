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
  // direct push (owner 2026-12-14): plain origin (push URL = fetch URL, no pushurl override) and a repo-local store helper on the owner-created file; setup never writes it
  assert.equal(git(d, 'remote', 'get-url', '--push', 'origin'), f.origin);
  assert.equal(spawnSync('git', ['config', '--get', 'remote.origin.pushurl'], { cwd: d, encoding: 'utf8' }).status, 1);
  assert.equal(git(d, 'config', '--get', 'credential.helper'), `store --file ${f.root}/.git-credentials`);
  assert.deepEqual(execFileSync('git', ['config', '--get-all', 'credential.helper'], { cwd: d, encoding: 'utf8' }).split('\n').slice(0, -1), ['', `store --file ${f.root}/.git-credentials`], 'review H1: empty helper resets the inherited list, then the store helper');
  assert.ok(!fs.existsSync(path.join(f.root, '.git-credentials')), 'setup never creates the token file');
  assert.match(r.stderr, /\.git-credentials is missing/);
  assert.equal(git(d, 'config', '--get', 'core.hooksPath'), '/dev/null');
  assert.equal(git(d, 'config', '--get', 'user.email'), 'claude-local@hasm.invalid');
  assert.equal(git(d, 'rev-parse', '--abbrev-ref', 'HEAD'), 'local/T1');
  assert.deepEqual(fs.readFileSync(path.join(d, '.local-worker/allowed-paths.txt'), 'utf8').trim().split('\n'), ['tests/ops/*.test.js', 'docs/evidence/t1/*']);
  assert.ok(!fs.existsSync(path.join(d, '.claude')), 'no Claude Code CLI settings: the SDK console guard replaces them');
  assert.deepEqual(JSON.parse(fs.readFileSync(path.join(d, '.local-worker/commands.json'), 'utf8')).commands, [{ id: 'test-1', kind: 'node-test', argv: ['node', '--test', 'tests/ops/a.test.js'], timeout_s: 600, network: false }]);
  assert.equal(fs.readFileSync(path.join(d, '.local-worker/FINISH'), 'utf8').trim(), path.join(f.root, 'kit/finish.sh'));
  assert.equal(fs.readFileSync(path.join(f.root, 'kit/tasks/T1.allowed'), 'utf8'), fs.readFileSync(path.join(d, '.local-worker/allowed-paths.txt'), 'utf8'), 'review M2: kit copy outside the clone');
  assert.equal(fs.readFileSync(path.join(f.root, 'kit/tasks/T1.base'), 'utf8'), fs.readFileSync(path.join(d, '.local-worker/BASE_SHA'), 'utf8'));
  assert.match(fs.readFileSync(path.join(KIT, 'setup.sh'), 'utf8'), /'claude-agent-sdk==\d+\.\d+\.\d+' 'prompt_toolkit==\d+\.\d+\.\d+'/, 'review L3: pinned versions');
  for (const k of ['finish.sh', 'hasm_console_v07.py']) assert.ok(fs.existsSync(path.join(f.root, 'kit', k)), k);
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
