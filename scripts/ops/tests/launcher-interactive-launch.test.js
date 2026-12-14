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
test('first-message file: removed first, created exclusively, written before the console install, all inside the launch block', () => {
  const launch = code.slice(code.indexOf('if ($Launch) {'), code.indexOf('# ---------- setup mode'));
  const rm = launch.indexOf("'set -e; rm -f -- ' + $fmFile");
  const noclobber = launch.indexOf('; set -C; echo ');
  const install = launch.indexOf('\n  Install-Console\n');
  const exec = launch.indexOf('& wsl.exe -d $Worker --cd $ws --exec $py $console');
  assert.ok(rm > 0, 'rm of the first-message variable');
  assert.ok(noclobber > rm, 'exclusive create (set -C) after the rm');
  assert.ok(install > noclobber, 'console install after the first-message write');
  assert.ok(exec > install, 'console starts after the install');
  assert.ok(launch.indexOf('  Verify-Isolation\n') < rm, 'after the idle check and isolation verification');
});
test('the console is installed from the pinned broker worktree and checked by hash before launch', () => {
  assert.ok(/function Install-Console/.test(code) && /Get-FileHash -LiteralPath \$src/.test(code));
});
