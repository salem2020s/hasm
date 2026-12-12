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
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const iso = (ms) => new Date(ms).toISOString().slice(0, 19) + 'Z';

module.exports = { BrokerError, EXIT, sha256, sha256File, fsyncDir, atomicWriteJson, appendLineSync, procInfo, procStart, identityAlive, sleep, iso };
