'use strict';
// Test-harness helpers shared by the broker tests (NOT used by the production broker). Windows compatibility:
//  - git config isolation uses real EMPTY files in a per-run temp dir: Git for Windows rejects os.devNull ('//./nul') as a config file;
//  - bash is located deterministically (Git for Windows), never the WSL launcher in System32; its absence is a loud failure;
//  - symlink creation is reported (needs Developer Mode or elevation on Windows), never silently skipped.
const fs = require('fs'), os = require('os'), path = require('path');
const { spawnSync } = require('child_process');

// Creates <tmp>/hasm-gitcfg-XXXX/{global,system}.gitconfig (empty). env = overrides for a child environment. apply()/restore() set/undo them on process.env.
// git reads config from these too (count/key/value triples, the legacy PARAMETERS string): they would bypass the empty files
const INJECT = /^GIT_CONFIG_(COUNT|PARAMETERS|KEY_\d+|VALUE_\d+)$/i;
function makeGitIsolation() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-gitcfg-'));
  const g = path.join(dir, 'global.gitconfig'), s = path.join(dir, 'system.gitconfig');
  fs.writeFileSync(g, ''); fs.writeFileSync(s, '');
  const env = { GIT_CONFIG_GLOBAL: g, GIT_CONFIG_SYSTEM: s, GIT_CONFIG_NOSYSTEM: '1' };
  let saved = null, done = false;
  const iso = {
    dir, global: g, system: s, env,
    // apply(): the three config variables are set AND every git-config injection variable of the ambient environment is removed (restored by restore())
    apply() {
      if (saved) return iso; saved = {};
      for (const k of Object.keys(process.env)) if (INJECT.test(k)) { saved[k] = process.env[k]; delete process.env[k]; }
      for (const k of Object.keys(env)) { saved[k] = process.env[k]; process.env[k] = env[k]; }
      return iso;
    },
    restore() { if (!saved) return; for (const k of Object.keys(saved)) { if (saved[k] === undefined) delete process.env[k]; else process.env[k] = saved[k]; } saved = null; },
    cleanup() { if (done) return; done = true; iso.restore(); try { fs.rmSync(dir, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 }); } catch (_) {} }
  };
  process.on('exit', iso.cleanup);   // runs on normal end, assertion failure and process.exit; tests also call cleanup() explicitly
  return iso;
}

// POSIX: 'bash' from PATH. Windows: Git for Windows bash derived from `git --exec-path` (<root>/mingw64/libexec/git-core) or the standard install dirs; throws when absent.
function findBash() {
  if (process.platform !== 'win32') return 'bash';
  const cands = [];
  const r = spawnSync('git', ['--exec-path'], { encoding: 'utf8' });
  if (r.status === 0 && r.stdout) { let p = r.stdout.trim().replace(/\//g, path.sep); for (let i = 0; i < 5; i++) { cands.push(path.join(p, 'bin', 'bash.exe')); p = path.dirname(p); } }
  for (const b of [process.env.ProgramFiles, process.env['ProgramFiles(x86)'], process.env.LOCALAPPDATA && path.join(process.env.LOCALAPPDATA, 'Programs')]) if (b) cands.push(path.join(b, 'Git', 'bin', 'bash.exe'));
  for (const c of cands) if (fs.existsSync(c) && !/system32/i.test(c)) return c;
  throw new Error('Git for Windows bash.exe not found (looked at: ' + cands.join('; ') + '). Install Git for Windows; the WSL bash in System32 is deliberately not used.');
}
// Git bash accepts C:/x/y but not C:\x\y inside scripts; forward slashes are valid for every consumer in the tests.
const toBashPath = p => process.platform === 'win32' ? p.replace(/\\/g, '/') : p;

// Create a symlink or fail with an actionable message (Windows: Developer Mode or an elevated shell). Never skips.
function symlinkOrFail(target, linkPath) {
  try { fs.symlinkSync(target, linkPath); } catch (e) {
    if (e.code === 'EPERM' || e.code === 'EACCES') throw new Error('cannot create a symlink (' + e.code + '): on Windows enable Developer Mode or run elevated; this test must not be skipped');
    throw e;
  }
}
module.exports = { makeGitIsolation, findBash, toBashPath, symlinkOrFail };
