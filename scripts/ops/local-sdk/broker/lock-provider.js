'use strict';
// LockProvider: the SINGLE authoritative lock domain is an OS named mutex (Windows Global\<name>), reached through a helper process.
// Contract: acquire(timeoutMs) -> {handle} | {busy:true}; release(handle); probe() -> {state:'free'|'busy'}; holderInfo() -> {authoritative:false,...}.
// The helper process HOLDS the mutex for as long as it lives, so holder death (or broker death: the stdin pipe closes) auto-releases it.
// JSON line protocol v1 (one JSON object per line, UTF-8, max 4096 bytes per line):
//   -> {"v":1,"op":"acquire","name":"Global\\X","timeout_ms":N,"holder":"<id>"}   <- {"v":1,"status":"acquired","owner_pid":N} | {"v":1,"status":"busy"} | {"v":1,"status":"error","error":"..."}
//   -> {"v":1,"op":"release"}   (after acquire)                                  <- {"v":1,"status":"released"}  then the helper exits 0
//   -> {"v":1,"op":"probe","name":"Global\\X"}                                    <- {"v":1,"status":"free"|"busy"}  then exit 0 (never leaves the mutex held)
//   -> {"v":1,"op":"info","name":"Global\\X"}                                     <- {"v":1,"status":"info","info":{...}|null} | {"v":1,"status":"unsupported"}
// stdin EOF while holding = release and exit. Anything else (bad JSON, wrong v, unknown status, oversized line, early exit) = error, fail closed.
const { spawn } = require('child_process');
const { BrokerError } = require('./util');
const { DEFAULT_MUTEX } = require('./config');
const { adapterCommand } = require('./adapter');

const MAX_LINE = 4096;
const HOLD_STATES = new Set(['acquired', 'busy', 'error', 'released', 'free', 'info', 'unsupported']);

function parseLine(line) {
  if (Buffer.byteLength(line) > MAX_LINE) throw new BrokerError(3, 'helper line too long');
  let o;
  try { o = JSON.parse(line); } catch (e) { throw new BrokerError(3, 'helper sent invalid JSON'); }
  if (!o || typeof o !== 'object' || Array.isArray(o) || o.v !== 1 || typeof o.status !== 'string' || !HOLD_STATES.has(o.status)) throw new BrokerError(3, 'helper response violates protocol v1');
  return o;
}

// Talks to one helper child. next(timeout) resolves with the next response line.
class Conn {
  constructor(argv, env) {
    this.child = spawn(argv[0], argv.slice(1), { stdio: ['pipe', 'pipe', 'pipe'], env: env || process.env, windowsHide: true });
    this.buf = ''; this.queue = []; this.waiters = []; this.exited = null; this.err = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', (d) => { this.buf += d; if (this.buf.length > MAX_LINE * 4 && !this.buf.includes('\n')) { this.push({ error: 'helper output too long' }); this.kill(); } let i; while ((i = this.buf.indexOf('\n')) >= 0) { const l = this.buf.slice(0, i).replace(/\r$/, ''); this.buf = this.buf.slice(i + 1); if (l.trim()) this.push({ line: l }); } });
    this.child.stderr.on('data', (d) => { this.err = (this.err + d).slice(-500); });
    this.child.on('error', (e) => { this.exited = { code: -1, error: e.message }; this.push({ error: `cannot start helper: ${e.message}` }); });
    this.child.on('close', (code, sig) => { this.exited = { code, sig }; this.push({ closed: true }); });
    this.child.stdin.on('error', () => {});
  }
  push(m) { const w = this.waiters.shift(); if (w) w(m); else this.queue.push(m); }
  next(timeoutMs) {
    if (this.queue.length) return Promise.resolve(this.queue.shift());
    return new Promise((res) => {
      const t = setTimeout(() => { const i = this.waiters.indexOf(f); if (i >= 0) this.waiters.splice(i, 1); res({ timeout: true }); }, timeoutMs);
      const f = (m) => { clearTimeout(t); res(m); };
      this.waiters.push(f);
    });
  }
  send(o) { this.child.stdin.write(JSON.stringify(o) + '\n'); }
  kill() { try { this.child.kill('SIGKILL'); } catch (e) { /* gone */ } }
  waitClosed(ms) { if (this.exited) return Promise.resolve(true); return new Promise((r) => { const t = setTimeout(() => r(false), ms); this.child.once('close', () => { clearTimeout(t); r(true); }); }); }
}

class LockProvider {
  async acquire() { throw new Error('not implemented'); }
  async release() { throw new Error('not implemented'); }
  async probe() { throw new Error('not implemented'); }
  async holderInfo() { return { authoritative: false, info: null }; }
}

class CommandLockProvider extends LockProvider {
  constructor({ command, name, env, graceMs = 5000 }) { super(); this.command = command; this.name = name; this.env = env; this.graceMs = graceMs; }
  async _one(req, waitMs) {
    const c = new Conn(typeof this.command === 'function' ? this.command() : this.command, this.env);   // re-verified before every spawn when a factory (adapter) is used
    c.send(req);
    const m = await c.next(waitMs);
    return { c, m };
  }
  async acquire(timeoutMs, holder = 'broker') {
    const { c, m } = await this._one({ v: 1, op: 'acquire', name: this.name, timeout_ms: timeoutMs, holder }, timeoutMs + this.graceMs);
    const fail = async (msg) => { c.kill(); await c.waitClosed(2000); throw new BrokerError(3, msg); };
    if (m.timeout) return fail('lock helper did not answer in time');
    if (m.error) return fail(m.error);
    if (m.closed) return fail(`lock helper exited before answering (code ${c.exited && c.exited.code}) ${c.err}`);
    let r; try { r = parseLine(m.line); } catch (e) { return fail(e.message); }
    if (r.status === 'busy') { c.send({ v: 1, op: 'release' }); c.kill(); await c.waitClosed(2000); return { busy: true }; }
    if (r.status === 'error') return fail(`lock helper error: ${String(r.error).slice(0, 200)}`);
    if (r.status !== 'acquired') return fail(`unexpected helper status ${r.status}`);
    const handle = { conn: c, lost: false, owner_pid: r.owner_pid, abandoned: r.abandoned === true, stale_holder_info: r.stale_holder_info === true };   // stale_holder_info: non-authoritative hint (a leftover holder-info file names a dead pid), log only
    c.child.once('close', () => { handle.lost = true; });
    return { handle };
  }
  async release(handle) {
    if (!handle || !handle.conn) throw new BrokerError(3, 'release of an unknown handle');
    const c = handle.conn;
    if (handle.lost) { return { released: false, lost: true }; }
    c.send({ v: 1, op: 'release' });
    const m = await c.next(this.graceMs);
    let ok = false;
    if (m.line) { try { ok = parseLine(m.line).status === 'released'; } catch (e) { ok = false; } }
    if (!(await c.waitClosed(2000))) c.kill();
    await c.waitClosed(2000);
    handle.lost = true;
    return { released: ok };
  }
  async probe() {
    const { c, m } = await this._one({ v: 1, op: 'probe', name: this.name }, this.graceMs);
    try {
      if (!m.line) throw new BrokerError(3, 'probe: no answer from the helper');
      const r = parseLine(m.line);
      if (r.status !== 'free' && r.status !== 'busy') throw new BrokerError(3, 'probe: unexpected status');
      return { state: r.status };
    } finally { c.kill(); await c.waitClosed(2000); }
  }
  async holderInfo() {
    const { c, m } = await this._one({ v: 1, op: 'info', name: this.name }, this.graceMs);
    try {
      if (!m.line) return { authoritative: false, info: null, note: 'no answer' };
      const r = parseLine(m.line);
      return { authoritative: false, info: r.status === 'info' ? r.info : null };
    } catch (e) { return { authoritative: false, info: null, note: e.message }; } finally { c.kill(); await c.waitClosed(2000); }
  }
}

// Linux TEST provider only: a flock(1) child holds the lock; it speaks the same lifecycle (death or stdin close releases).
class TestFlockProvider extends LockProvider {
  constructor({ path: p }) { super(); this.path = p; }
  async acquire(timeoutMs) {
    const secs = Math.max(0, timeoutMs) / 1000;
    const args = secs === 0 ? ['-n'] : ['-w', String(secs)];
    const child = spawn('/usr/bin/flock', ['-x', ...args, this.path, '/bin/sh', '-c', 'echo LOCKED; read x'], { stdio: ['pipe', 'pipe', 'ignore'] });
    child.stdin.on('error', () => {});
    return new Promise((resolve) => {
      let out = ''; let done = false;
      child.stdout.on('data', (d) => { out += d; if (!done && out.includes('LOCKED')) { done = true; const h = { child, lost: false }; child.once('close', () => { h.lost = true; }); resolve({ handle: h }); } });
      child.on('close', () => { if (!done) { done = true; resolve({ busy: true }); } });
    });
  }
  async release(handle) {
    if (handle.lost) return { released: false, lost: true };
    const closed = new Promise((r) => handle.child.once('close', r));
    handle.child.stdin.end('\n');
    await closed; handle.lost = true;
    return { released: true };
  }
  async probe() {
    const r = await this.acquire(0);
    if (r.busy) return { state: 'busy' };
    await this.release(r.handle);
    return { state: 'free' };
  }
}

function createLockProvider(cfg, env = process.env) {
  const l = cfg.lock;
  const refuse = (m) => new BrokerError(17, m);
  if (/probe/i.test(String(l.name))) throw refuse('the Probe mutex is a dry-run probe, never a lock: refused');
  if (l.provider === 'test-flock') {
    // two independent conditions: the environment AND the explicit root-owned config flag (review L7); both are refused on every non-test path.
    if (env.HASM_SDK_ENV !== 'test') throw refuse('the test-flock lock provider is refused unless HASM_SDK_ENV=test (it is never allowed in production)');
    if (cfg.test_mode !== true) throw refuse('the test-flock lock provider needs the root-owned config flag test_mode: true');
    return new TestFlockProvider({ path: l.flock_path });
  }
  if (l.provider === 'command') {
    // production (and unset) environment: exactly ONE authoritative mutex name
    if (env.HASM_SDK_ENV !== 'test' && l.name !== DEFAULT_MUTEX) throw refuse(`production requires the mutex ${DEFAULT_MUTEX}`);
    if (env.HASM_SDK_ENV !== 'test' && !l.adapter) throw refuse('production requires lock.adapter (hash-verified release copy); an arbitrary lock.command is refused');
    return new CommandLockProvider({ command: l.adapter ? () => adapterCommand(l.adapter, env) : l.command, name: l.name, env: { PATH: process.env.PATH, HASM_SDK_ENV: env.HASM_SDK_ENV } });
  }
  throw new BrokerError(3, `unknown lock provider ${l.provider}`);
}
module.exports = { LockProvider, CommandLockProvider, TestFlockProvider, createLockProvider, parseLine, Conn, MAX_LINE };
