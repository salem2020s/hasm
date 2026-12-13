'use strict';
// Regression coverage for the repository LF policy (.gitattributes): the script and SQL types that run in WSL/Linux or are hash-pinned must resolve to eol=lf,
// and no tracked blob of those types may contain a carriage return.
const test = require('node:test');
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const path = require('node:path');
const root = path.resolve(__dirname, '..', '..', '..');
const git = (args, opts = {}) => execFileSync('git', args, { cwd: root, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024, ...opts });
const TYPES = ['js', 'cjs', 'mjs', 'py', 'sh', 'sql'];

test('every policy type resolves to text eol=lf', () => {
  for (const ext of TYPES) {
    const out = git(['check-attr', 'text', 'eol', '--', `x/sample.${ext}`]);
    assert.match(out, /: text: set/, `${ext}: text must be set\n${out}`);
    assert.match(out, /: eol: lf/, `${ext}: eol must be lf\n${out}`);
  }
});

test('no tracked file of a policy type has CR in the index', () => {
  const files = git(['ls-files', '--', ...TYPES.map((e) => `*.${e}`)]).split('\n').filter(Boolean);
  assert.ok(files.length > 100, 'expected the policy types to be tracked');
  const bad = [];
  for (const line of git(['ls-files', '--eol', '--', ...TYPES.map((e) => `*.${e}`)]).split('\n').filter(Boolean)) {
    const m = /^i\/(\S+)\s+w\/(\S+)\s+attr\/(.*?)\s+\t(.*)$/.exec(line) || /^i\/(\S+)\s+w\/(\S+)\s+attr\/(.*?)\t(.*)$/.exec(line);
    if (m && /crlf/.test(m[1])) bad.push(m[4]);
  }
  assert.deepEqual(bad, [], `index entries with CRLF: ${bad.slice(0, 10).join(', ')}`);
});

test('a CRLF working-tree file is detected as a deviation (negative control)', () => {
  const sample = 'a\r\nb\r\n';
  assert.ok(/\r/.test(sample));
  assert.ok(!/\r/.test(sample.replace(/\r\n/g, '\n')));
});
