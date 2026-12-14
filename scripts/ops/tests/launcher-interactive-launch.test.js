'use strict';
// The launcher must never pipe the first assignment into the console (the console would see a pipe/EOF: "[Input closed ...]").
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const root = path.resolve(__dirname, '..', '..', '..');
const tpl = fs.readFileSync(path.join(root, 'scripts/ops/local-worker/Setup-HasmWorker.template.ps1'), 'utf8');
const code = tpl.split('\n').filter(l => !/^\s*#/.test(l)).join('\n');   // comments may describe the old shape

test('launch mode starts the console without a pipe and with the initial-prompt file', () => {
  const launch = code.slice(code.indexOf('if ($Launch) {'), code.indexOf('# ---------- setup mode'));
  assert.ok(/--initial-prompt-file/.test(launch), 'initial prompt file flag');
  assert.ok(!/\(printf/.test(launch) && !/;\s*cat\)/.test(launch), 'no printf/cat injection');
  assert.ok(!/base64 -d \| bash'\)\s*$/m.test(launch.split('& wsl.exe').slice(1).join('')), 'console is not started through bash reading its script from stdin');
  assert.ok(/& wsl\.exe -d \$Worker --cd \$ws --exec \$py \$console/.test(launch), 'direct --exec of python with inherited stdin');
  assert.ok(/--autocontinue unlimited/.test(launch), 'unlimited auto-continue preserved');
  assert.ok(/-Resume|\$Resume/.test(launch), 'resume switch');
});
test('the console is installed from the pinned broker worktree and checked by hash before launch', () => {
  assert.ok(/function Install-Console/.test(code) && /Get-FileHash -LiteralPath \$src/.test(code));
  assert.ok(code.indexOf('  Install-Console\n') > code.indexOf('  Verify-Isolation\n') && code.indexOf('rm -f -- ') > 0 && code.indexOf('rm -f -- ') < code.indexOf('  Install-Console\n'), 'install after the idle check and isolation verification');
});
