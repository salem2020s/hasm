'use strict';
// Small shared helpers of the Local SDK broker. Node built-ins only.
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

class BrokerError extends Error {
  constructor(code, message, extra) { super(message); this.name = 'BrokerError'; this.code = code; this.extra = extra || {}; }
}
// CLI exit codes of the broker (verifier codes 10-17 are passed through for lifecycle verdicts).
const EXIT = { OK: 0, USAGE: 2, INPUT: 3, POLICY: 17, LOCK_BUSY: 18, DISABLED: 19 };

const sha256 = (b) => crypto.createHash('sha256').update(b).digest('hex');
const sha256File = (f) => sha256(fs.readFileSync(f));

function fsyncDir(dir) {
  let fd;
  try { fd = fs.openSync(dir, 'r'); fs.fsyncSync(fd); } catch (e) { /* directory fsync is best effort on exotic filesystems */ } finally { if (fd !== undefined) fs.closeSync(fd); }
}
// Atomic replace: write a temp file in the same directory, fsync, rename, fsync the directory.
function atomicWriteJson(file, obj, mode = 0o600) {
  const dir = path.dirname(file);
  const tmp = path.join(dir, `.${path.basename(file)}.tmp.${process.pid}.${crypto.randomBytes(4).toString('hex')}`);
  const fd = fs.openSync(tmp, 'wx', mode);
  try { fs.writeSync(fd, JSON.stringify(obj, null, 1) + '\n'); fs.fsyncSync(fd); } finally { fs.closeSync(fd); }
  try { fs.renameSync(tmp, file); } catch (e) { fs.rmSync(tmp, { force: true }); throw e; }
  fsyncDir(dir);
}
// Append one line and fsync (the file is never rewritten).
function appendLineSync(file, line) {
  const existed = fs.existsSync(file);
  const fd = fs.openSync(file, 'a', 0o600);
  try { fs.writeSync(fd, line + '\n'); fs.fsyncSync(fd); } finally { fs.closeSync(fd); }
  if (!existed) fsyncDir(path.dirname(file));
}
// Linux process identity: /proc/<pid>/stat field 22 (start time in clock ticks since boot) plus the state field.
function procInfo(pid) {
  if (!Number.isInteger(pid) || pid <= 0) return null;
  let s;
  try { s = fs.readFileSync(`/proc/${pid}/stat`, 'utf8'); } catch (e) { return null; }
  const i = s.lastIndexOf(')');
  if (i < 0) return null;
  const f = s.slice(i + 2).split(' ');
  return { state: f[0], start: f[19] };
}
const procStart = (pid) => { const p = procInfo(pid); return p ? p.start : null; };
// Alive means: a process with this PID exists, is not a zombie, and has the SAME start time (PID reuse is not the same process).
function identityAlive(pid, start) {
  const p = procInfo(pid);
  return !!p && p.state !== 'Z' && p.state !== 'X' && String(p.start) === String(start);
}
const procUid = (pid) => { try { return fs.statSync(`/proc/${pid}`).uid; } catch (e) { return null; } };
// Signals a process only after re-verifying PID + start time AT KILL TIME through a pidfd (review L6): the pidfd pins the process, the start time is read after it
// was opened, the signal goes through the pidfd, so a reused PID can never be hit. Falls back to check-then-kill when python3 (3.9+) is unavailable.
const PIDFD_PY = 'import os,signal,sys\npid=int(sys.argv[1]);start=sys.argv[2];sig=int(sys.argv[3])\ntry:\n fd=os.pidfd_open(pid)\nexcept OSError:\n print("gone");sys.exit(0)\ns=open("/proc/%d/stat"%pid).read();f=s[s.rindex(")")+2:].split(" ")\nif f[19]!=start or f[0] in "ZX":\n print("identity");sys.exit(0)\nsignal.pidfd_send_signal(fd,sig);print("sent")';
function signalIdentity(pid, start, sig) {
  const { spawnSync } = require('child_process');
  const py = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x));
  if (py) { const r = spawnSync(py, ['-I', '-c', PIDFD_PY, String(pid), String(start), String(sig)], { encoding: 'utf8' }); if (r.status === 0) return r.stdout.trim() === 'sent'; }
  if (!identityAlive(pid, start)) return false;
  try { process.kill(pid, sig); return true; } catch (e) { return false; }
}
// An INSTALLED release (…/opt/hasm-sdk/releases/<hash>/scripts/ops/local-sdk/…) ignores HASM_SDK_ENV=test from the inherited environment (review NEW-L5; WSLENV can carry
// it into `wsl.exe -u root`): its effective environment is production, so root-ownership checks, the production mutex and the fixed config path always apply.
const INSTALLED_RE = /\/opt\/hasm-sdk\/releases\/[0-9a-f]{16}\/scripts\/ops\/local-sdk(\/|$)/;
const isInstalledRelease = (dir) => INSTALLED_RE.test(String(dir));
const effectiveEnv = (env, dir) => (isInstalledRelease(dir) ? { ...env, HASM_SDK_ENV: 'production' } : env);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const iso = (ms) => new Date(ms).toISOString().slice(0, 19) + 'Z';

// Every component of the (real) path must be a non-symlink, root-owned, not group/other writable directory (the leaf may be a file). Refusal = exit 17.
function assertRootOwnedPath(p, opts = {}) {
  const refuse = (m) => new BrokerError(17, m);
  if (typeof p !== 'string' || !path.isAbsolute(p)) throw refuse(`not an absolute path: ${p}`);
  let real;
  try { real = fs.realpathSync(p); } catch (e) { throw refuse(`path ${p} is not usable (${e.code})`); }
  if (real !== path.resolve(p)) throw refuse(`path ${p} resolves elsewhere (${real}): symlink in the path`);
  const chk = (q) => {
    const st = fs.lstatSync(q);
    if (st.isSymbolicLink()) throw refuse(`${q} is a symbolic link`);
    const relaxed = Number.isInteger(opts.allowUid) && opts.allowFrom && (q === opts.allowFrom || q.startsWith(`${opts.allowFrom}/`)) && st.uid === opts.allowUid;   // the broker's own state directory may belong to the unprivileged broker user
    if (st.uid !== 0 && !relaxed) throw refuse(`${q} is not root-owned (uid ${st.uid})`);
    if (st.mode & 0o022) throw refuse(`${q} is group/other writable`);
  };
  chk('/');
  let cur = '/';
  for (const part of real.split('/').filter(Boolean)) { cur = path.join(cur, part); chk(cur); }
  return real;
}

module.exports = { isInstalledRelease, effectiveEnv, procUid, signalIdentity, assertRootOwnedPath, BrokerError, EXIT, sha256, sha256File, fsyncDir, atomicWriteJson, appendLineSync, procInfo, procStart, identityAlive, sleep, iso };
