'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { execFileSync } = require('node:child_process');
const { run, globToRegex } = require('../pre-assignment-audit.js');

const G = (cwd, ...a) => execFileSync('git', ['-c', 'user.email=t@t', '-c', 'user.name=t', ...a], { cwd, encoding: 'utf8' });
function w(repo, f, c) { fs.mkdirSync(path.dirname(path.join(repo, f)), { recursive: true }); fs.writeFileSync(path.join(repo, f), c); }
function capture(argv) { let s = ''; const r = run(argv, { write: (x) => { s += x; } }); return { r, s }; }

function fixture() {
  const repo = fs.mkdtempSync(path.join(os.tmpdir(), 'paa-'));
  G(repo, 'init', '-q', '-b', 'main');
  w(repo, 'src/backend/Hasm.Infrastructure/Eng.cs', 'class WidgetEngine {}\nclass HalfDone {}\n');
  w(repo, 'src/backend/Hasm.Api/Wired.cs', 'app.MapGet("/api/v1/wired", x);\nclass WiredThing {}\n');
  w(repo, 'tests/WiredTests.cs', 'class WiredTests {}\n');
  G(repo, 'add', '-A'); G(repo, 'commit', '-q', '-m', 'base');
  G(repo, 'update-ref', 'refs/remotes/origin/main', 'HEAD');
  G(repo, 'checkout', '-q', '-b', 'feat');
  w(repo, 'src/backend/Hasm.Infrastructure/Reporting/Designer/Runner.cs', 'class DesignRunner {}\n');
  G(repo, 'add', '-A'); G(repo, 'commit', '-q', '-m', 'wip');
  G(repo, 'update-ref', 'refs/remotes/origin/claude/feat', 'HEAD');
  G(repo, 'checkout', '-q', 'main');
  return repo;
}
const spec = (repo, slices) => { const f = path.join(repo, '..', path.basename(repo) + '.json'); fs.writeFileSync(f, JSON.stringify({ package: 'T', slices })); return f; };

test('classification candidates and overlap', () => {
  const repo = fixture();
  const f = spec(repo, [
    { id: 'A', symbols: ['NoSuchClass'] },
    { id: 'B', symbols: ['WidgetEngine'], endpoints: ['/api/v1/widget'] },
    { id: 'C', symbols: ['WidgetEngine', 'Missing2'] },
    { id: 'D', symbols: ['WiredThing'], endpoints: ['/api/v1/wired'], tests: ['WiredTests'] },
    { id: 'E', symbols: ['DesignRunner'] },
    { id: 'F', paths: ['src/backend/Hasm.Infrastructure/Reporting/Designer/*'] },
  ]);
  const { r, s } = capture(['--slices', f, '--repo', repo]);
  const c = Object.fromEntries(r.results.map((x) => [x.id, x.candidate]));
  assert.strictEqual(c.A, 'NOT IMPLEMENTED');
  assert.strictEqual(c.B, 'IMPLEMENTED BUT UNWIRED'); // engine present, endpoint missing
  assert.strictEqual(c.C, 'PARTIALLY IMPLEMENTED');
  assert.strictEqual(c.D, 'COMPLETE');
  assert.strictEqual(c.E, 'IN PROGRESS');
  assert.strictEqual(c.F, 'IN PROGRESS');
  assert.match(s, /claude\/feat/);
  assert.ok(r.results.find((x) => x.id === 'D').terms[0].main[0].commit.length >= 7);
});

test('unwired: engine on main, no Api reference, endpoint terms satisfied only by engine', () => {
  const repo = fixture();
  const f = spec(repo, [{ id: 'U', symbols: ['WidgetEngine'], requireApi: true }]);
  const { r } = capture(['--slices', f, '--repo', repo]);
  assert.strictEqual(r.results[0].candidate, 'IMPLEMENTED BUT UNWIRED');
});

test('inactive: wired symbol listed as flagged', () => {
  const repo = fixture();
  const f = spec(repo, [{ id: 'I', symbols: ['WiredThing'], flags: ['WiredThing'] }]);
  const { r } = capture(['--slices', f, '--repo', repo]);
  assert.strictEqual(r.results[0].candidate, 'IMPLEMENTED BUT INACTIVE');
});

test('pr heads: offline json, unfetched head flagged, deterministic and read-only', () => {
  const repo = fixture();
  const head = G(repo, 'rev-parse', 'refs/remotes/origin/claude/feat').trim();
  const prs = path.join(repo, '..', path.basename(repo) + '.prs.json');
  fs.writeFileSync(prs, JSON.stringify([{ number: 7, head: { ref: 'x', sha: head } }, { number: 8, head: { ref: 'y', sha: 'f'.repeat(40) } }]));
  const f = spec(repo, [{ id: 'E', symbols: ['DesignRunner'] }]);
  const before = G(repo, 'for-each-ref');
  const a = capture(['--slices', f, '--repo', repo, '--prs-json', prs]).s;
  const b = capture(['--slices', f, '--repo', repo, '--prs-json', prs]).s;
  assert.strictEqual(a, b);
  assert.match(a, /PR#7/);
  assert.match(a, /PR#8 \(y\): head not fetched locally: NOT CHECKED/);
  assert.strictEqual(G(repo, 'for-each-ref'), before);
});

test('glob', () => {
  assert.ok(globToRegex('a/*.cs').test('a/b.cs'));
  assert.ok(!globToRegex('a/*.cs').test('a/b/c.cs'));
  assert.ok(globToRegex('a/**').test('a/b/c.cs'));
});
