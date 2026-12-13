'use strict';
// Regression coverage for the repository LF policy (.gitattributes): the script and SQL types that run in WSL/Linux or are hash-pinned must resolve to eol=lf,
// and no tracked blob of those types may contain a carriage return.
const test = require('node:test');
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const path = require('node:path');
const root = path.resolve(__dirname, '..', '..', '..');
const git = (args, opts = {}) => execFileSync('git', args, { cwd: root, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024, ...opts });
const TYPES = ['js', 'cjs', 'mjs', 'py', 'sh', 'sql', 'sha256'];

test('every policy type resolves to text eol=lf', () => {
  for (const ext of TYPES) {
    const out = git(['check-attr', 'text', 'eol', '--', `x/sample.${ext}`]);
    assert.match(out, /: text: set/, `${ext}: text must be set\n${out}`);
    assert.match(out, /: eol: lf/, `${ext}: eol must be lf\n${out}`);
  }
});

function crlfEntries(cwd, types) {
  const out = execFileSync('git', ['ls-files', '--eol', '--', ...types.map((e) => `*.${e}`)], { cwd, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024 });
  const bad = [];
  for (const line of out.split('\n').filter(Boolean)) {
    const m = /^i\/(\S+)\s+w\/(\S+)\s+attr\/.*?\t(.*)$/.exec(line);
    if (m && /crlf|mixed/.test(m[1])) bad.push(m[3]);
  }
  return bad;
}

test('no tracked file of a policy type has CR (crlf or mixed) in the index', () => {
  const files = git(['ls-files', '--', ...TYPES.map((e) => `*.${e}`)]).split('\n').filter(Boolean);
  assert.ok(files.length > 100, 'expected the policy types to be tracked');
  assert.deepEqual(crlfEntries(root, TYPES), []);
});

test('negative control: the scanner reports a CRLF and a mixed blob committed to a scratch repository', () => {
  const fs = require('node:fs'); const os = require('node:os');
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'eol-neg-'));
  try {
    const g = (a) => execFileSync('git', a, { cwd: d, encoding: 'utf8' });
    g(['init', '-q']); g(['config', 'user.email', 'x@example.invalid']); g(['config', 'user.name', 'x']); g(['config', 'core.autocrlf', 'false']);
    fs.writeFileSync(path.join(d, 'crlf.js'), 'a\r\nb\r\n'); fs.writeFileSync(path.join(d, 'mixed.py'), 'a\r\nb\n'); fs.writeFileSync(path.join(d, 'ok.sql'), 'a\nb\n');
    g(['add', '.']); g(['commit', '-q', '-m', 'x']);
    assert.deepEqual(crlfEntries(d, TYPES).sort(), ['crlf.js', 'mixed.py']);
  } finally { fs.rmSync(d, { recursive: true, force: true }); }
});
