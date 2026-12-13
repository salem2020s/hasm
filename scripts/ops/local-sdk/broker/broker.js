'use strict';
// Atomic resource and job admission broker + reservation lifecycle. Every state change happens under the ONE authoritative lock (the OS named mutex
// reached through a LockProvider). The state file is single-writer (compare-and-swap on `epoch`, atomic rename); the fencing token is bumped on every
// crash recovery and on pause/reclaim. The lease journal is observability only.
const fs = require('fs');
const path = require('path');
const L = require('../lib.js');
const { BrokerError, atomicWriteJson, procStart, identityAlive, sleep, iso, procUid, signalIdentity } = require('./util');
const { Journal } = require('./journal');
const { assess } = require('./sampler');

const STATE_SCHEMA = 'hasm-local-sdk-broker-state/1';
const emptyState = () => ({ schema: STATE_SCHEMA, epoch: 0, fencing_token: 1, agents: {}, jobs: {}, heavy_holder: null, reservations: {}, last_recovery: [], admission_paused: false });
const verdictOf = (command, reasons, facts) => L.finish(command, reasons, facts || {});

function defaultKiller(pid, start) {
  // Only a process whose identity (PID + start time) still matches the recorded one is signalled, verified at kill time through a pidfd; never by name.
  if (!identityAlive(pid, start)) return { killed: false, reason: 'identity not alive' };
  if (!signalIdentity(pid, start, 15)) return { killed: false, reason: 'identity changed or gone' };
  const t0 = Date.now();
  while (Date.now() - t0 < 2000 && identityAlive(pid, start)) { const a = new Int32Array(new SharedArrayBuffer(4)); Atomics.wait(a, 0, 0, 50); }
  if (identityAlive(pid, start)) signalIdentity(pid, start, 9);
  return { killed: true };
}

// F-02: the checkpoint facts (commit list, comment list, diff) are DERIVED on the trusted side from the reservation worktree with the verifier's hardened git collector
// (config allow-list, no replace/graft/alternates, neutralised hooks/pager/fsmonitor, bounded output and time). Whatever the worker sends is only a hint and is never used.
function defaultDeriveFacts(d) {
  const { collectSnapshot } = require('./git-collect.js');
  if (typeof d.worktree !== 'string' || !path.isAbsolute(d.worktree) || !fs.existsSync(d.worktree)) return Promise.resolve({ error: `worktree ${String(d.worktree).slice(0, 120)} does not exist: prepare it first (owner step)` });
  // git never runs against the worker-owned repository (review H1): see collectSnapshot. There is no comment channel on the local side: the comment list is derived as empty, never accepted.
  return collectSnapshot(d.worktree, d.base_sha).then((g) => ({ git: g.git, commits: g.commits, comments: [] }), (e) => ({ error: String(e && e.message).slice(0, 200) }));
}

class Broker {
  constructor(config, deps) {
    this.deriveFacts = deps.deriveFacts || defaultDeriveFacts;   // deps are code, never request data; only tests override it
    this.cfg = config;
    this.lock = deps.lock;
    this.sampler = deps.sampler;
    this.now = deps.now || Date.now;
    this.sleep = deps.sleep || sleep;
    this.killer = deps.killer || defaultKiller;
    this.identity = deps.identity || { start: procStart, alive: identityAlive };
    fs.mkdirSync(config.state_dir, { recursive: true, mode: 0o700 });
    this.stateFile = path.join(config.state_dir, 'state.json');
    this.journal = new Journal(path.join(config.state_dir, 'lease-journal.jsonl'));
    this._held = null;
  }

  // ------------------------------------------------------------- state and lock
  _load() {
    if (!fs.existsSync(this.stateFile)) return emptyState();
    let s;
    try { s = JSON.parse(fs.readFileSync(this.stateFile, 'utf8')); } catch (e) { throw new BrokerError(3, 'state file unreadable (fail closed): ' + e.message); }
    if (!s || s.schema !== STATE_SCHEMA || !Number.isInteger(s.epoch) || !Number.isInteger(s.fencing_token)) throw new BrokerError(3, 'state file has the wrong schema (fail closed)');
    return s;
  }
  _save(s) {
    const disk = this._load();
    if (disk.epoch !== s.epoch) throw new BrokerError(3, `state epoch changed under the lock (${disk.epoch} != ${s.epoch}): another writer; refused`);
    s.epoch += 1; s.updated_at = iso(this.now());
    atomicWriteJson(this.stateFile, s);
  }
  readState() { return this._load(); }

  // Runs fn(state) under the authoritative lock. Re-entrant inside a heavy-build session (the same process already holds the mutex).
  async withLock(fn, { timeoutMs, recover = true } = {}) {
    if (this._held) { this._assertHeld(); const s = this._load(); const r = await fn(s); this._assertHeld(); this._save(s); return r; }
    const a = await this.lock.acquire(timeoutMs === undefined ? this.cfg.lock.timeout_ms : timeoutMs, `broker-${process.pid}`);
    if (a.busy) throw new BrokerError(18, 'LOCK_BUSY: the authoritative lock is held by another holder');
    this._held = a.handle;
    try {
      const s = this._load();
      if (recover) this._recover(s);
      this._abandonedMutex(s, a.handle);
      this._assertHeld();
      const r = await fn(s);
      this._assertHeld();                      // review M3: never write state after the helper (and so the mutex) was lost
      this._save(s);
      return r;
    } finally {
      const h = this._held; this._held = null;
      await this.lock.release(h);
    }
  }

  _assertHeld() { if (!this._held || this._held.lost) throw new BrokerError(18, 'LOCK_LOST: the lock helper died, the mutex is no longer held; nothing is written (fail closed)'); }
  // A mutex that the OS reports as ABANDONED was held by a holder that died: a recovery event; the fencing token is bumped whatever the journal says.
  _abandonedMutex(s, handle) {
    // stale_holder_info is only a log hint (the holder-info file is non-authoritative): it never changes the state, the fencing token or the acquire decision.
    if (handle && handle.stale_holder_info === true && handle.abandoned !== true) { try { this.journal.append({ event: 'stale_holder_info_hint', note: 'a leftover holder-info file names a dead pid (hint only)' }); } catch (e) { /* observability only */ } }
    if (!handle || handle.abandoned !== true) return;
    s.fencing_token += 1;
    s.last_recovery = [...(s.last_recovery || []), { kind: 'mutex_abandoned', note: 'the previous holder died while holding the mutex' }];
    this.journal.append({ event: 'mutex_abandoned', fencing_token: s.fencing_token });
    this.journal.append({ event: 'fence_bump', fencing_token: s.fencing_token, reason: 'abandoned_mutex' });
  }
  // ------------------------------------------------------------- crash recovery (the mutex is the truth: we hold it, so no live holder exists)
  _recover(s) {
    const report = [];
    const jr = this.journal.read();
    if (jr.corrupt.length) report.push({ kind: 'journal_corrupt', first_broken_line: jr.corrupt[0], note: 'entries after the first break are untrusted and were not used for cleanup' });
    const open = this.journal.openLeases();
    for (const lease of open) {
      const heavy = lease.kind === 'heavy';
      // heavy lease: we hold the mutex, so its holder is dead whatever the PID says (PIDs of the other OS are not comparable).
      const holderDead = heavy || !this.identity.alive(lease.pid, lease.start);
      if (!holderDead) continue;
      this.journal.append({ event: 'orphan_detected', job_id: lease.job_id, holder_id: lease.holder_id, pid: lease.pid, start: lease.start, kind: lease.kind, fencing_token: s.fencing_token });
      const cleaned = [];
      for (const p of (lease.resources && lease.resources.processes) || []) {
        const r = this.killer(p.pid, p.start);
        cleaned.push({ pid: p.pid, ...r });
      }
      this.journal.append({ event: 'cleanup', job_id: lease.job_id, cleaned, fencing_token: s.fencing_token });
      this.journal.append({ event: 'lease_end', job_id: lease.job_id, reason: 'orphan', fencing_token: s.fencing_token });
      delete s.jobs[lease.job_id];
      if (heavy && s.heavy_holder && s.heavy_holder.job_id === lease.job_id) s.heavy_holder = null;
      report.push({ job_id: lease.job_id, kind: lease.kind, holder_id: lease.holder_id, cleaned });
    }
    // state entries without an open journal lease and a dead identity are dropped too (journal may have been lost).
    for (const [id, j] of Object.entries(s.jobs)) if (!open.find((l) => l.job_id === id) && !this.identity.alive(j.pid, j.start)) { delete s.jobs[id]; report.push({ job_id: id, kind: j.kind, note: 'state-only orphan' }); }
    if (s.heavy_holder && !open.find((l) => l.job_id === s.heavy_holder.job_id)) { report.push({ job_id: s.heavy_holder.job_id, kind: 'heavy', note: 'state-only orphan' }); s.heavy_holder = null; }
    if (report.length) {
      s.fencing_token += 1;
      this.journal.append({ event: 'fence_bump', fencing_token: s.fencing_token, reason: 'recovery' });
      s.last_recovery = report;
    }
    return report;
  }

  _requireEnabled() {
    if (this.cfg.policy.local_workers_enabled !== true) throw new BrokerError(19, 'WORKERS_DISABLED: local_workers_enabled is false; every admission and claim is refused');
  }

  // ------------------------------------------------------------- agents
  _reapAgents(s) {
    const p = this.cfg.policy; const reaped = [];
    const maxAge = p.heartbeat_interval_s * p.stale_heartbeats * 1000;
    for (const [id, a] of Object.entries(s.agents)) {
      const stale = this.now() - a.last_hb > maxAge;
      if (stale || !this.identity.alive(a.pid, a.start)) {
        delete s.agents[id]; reaped.push(id);
        this.journal.append({ event: 'agent_reaped', holder_id: id, reason: stale ? 'stale_heartbeat' : 'identity_dead', fencing_token: s.fencing_token });
        for (const [jid, j] of Object.entries(s.jobs)) if (j.agent_id === id) this._endJob(s, jid, 'agent_reaped');
      }
    }
    return reaped;
  }
  async register(agentId, pid, start) {
    this._requireEnabled();
    if (!/^local-sdk-[0-9]{1,2}$/.test(String(agentId))) throw new BrokerError(17, 'agent id must look like local-sdk-<n>');
    const st = start !== undefined ? String(start) : this.identity.start(pid);
    if (!Number.isInteger(pid) || pid <= 0 || st === null || st === undefined || !this.identity.alive(pid, st)) throw new BrokerError(17, 'agent identity (PID + start time) cannot be established');
    return this.withLock(async (s) => {
      this._reapAgents(s);
      if (s.agents[agentId]) throw new BrokerError(17, `agent ${agentId} is already registered`);
      const n = Object.keys(s.agents).length;
      if (n >= this.cfg.policy.local_agent_limit) throw new BrokerError(17, `AGENT_LIMIT: ${n} of ${this.cfg.policy.local_agent_limit} local agents are active`);
      s.agents[agentId] = { pid, start: String(st), registered_at: iso(this.now()), last_hb: this.now(), hb_seq: 0 };
      this.journal.append({ event: 'agent_register', holder_id: agentId, pid, start: String(st), fencing_token: s.fencing_token });
      return { agent_id: agentId, active_agents: n + 1, limit: this.cfg.policy.local_agent_limit, fencing_token: s.fencing_token };
    });
  }
  async heartbeat(agentId) {
    return this.withLock(async (s) => {
      this._reapAgents(s);
      const a = s.agents[agentId];
      if (!a) throw new BrokerError(17, `AGENT_UNKNOWN: ${agentId} is not registered (never registered or reaped)`);
      a.last_hb = this.now(); a.hb_seq += 1;
      return { agent_id: agentId, hb_seq: a.hb_seq };
    });
  }
  async deregister(agentId) {
    return this.withLock(async (s) => {
      if (!s.agents[agentId]) throw new BrokerError(17, `AGENT_UNKNOWN: ${agentId}`);
      for (const [jid, j] of Object.entries(s.jobs)) if (j.agent_id === agentId) this._endJob(s, jid, 'deregister');
      delete s.agents[agentId];
      this.journal.append({ event: 'agent_deregister', holder_id: agentId, fencing_token: s.fencing_token });
      return { agent_id: agentId };
    });
  }

  // ------------------------------------------------------------- admission
  _pgActive(s) { return Object.values(s.jobs).filter((j) => j.kind === 'pg').reduce((a, j) => a + j.pg_workers, 0); }
  _endJob(s, jid, reason, { killProcesses = false } = {}) {
    const j = s.jobs[jid]; if (!j) return false;
    const cleaned = [];
    if (killProcesses) for (const p of (j.processes || [])) cleaned.push({ pid: p.pid, ...this.killer(p.pid, p.start) });
    this.journal.append({ event: 'lease_end', job_id: jid, reason, cleaned, fencing_token: s.fencing_token });
    delete s.jobs[jid];
    return true;
  }
  // Admit a PostgreSQL job. Sampling happens BEFORE the lock (it takes 30 s); the decision, the counts and the write all happen UNDER the lock.
  async admit({ agent_id, job_id, reservation_id, pg_workers, fencing_token, processes = [] }) {
    this._requireEnabled();
    if (!/^[A-Za-z0-9._-]{1,64}$/.test(String(job_id))) throw new BrokerError(17, 'job_id invalid');
    if (this._load().admission_paused === true) throw new BrokerError(17, 'ADMISSION_PAUSED: admission is paused (running jobs finish, nothing new is admitted)');
    const as = await assess(this.sampler, this.cfg.policy, this.cfg.sampler, { sleepFn: this.sleep, now: this.now });
    const at = this.now();
    return this.withLock(async (s) => {
      this._reapAgents(s);
      if (s.admission_paused === true) throw new BrokerError(17, 'ADMISSION_PAUSED: admission is paused');
      const a = s.agents[agent_id];
      if (!a) throw new BrokerError(17, `AGENT_UNKNOWN: ${agent_id} is not registered`);
      const r = s.reservations[reservation_id];
      if (!r || r.status !== 'IN_PROGRESS') throw new BrokerError(17, 'reservation is not IN_PROGRESS');
      if (r.rsv.worker_id !== agent_id) throw new BrokerError(17, 'reservation belongs to another worker');
      if (fencing_token !== r.token) throw new BrokerError(14, `STALE_WORKER: token ${fencing_token} != live ${r.token}`);
      const want = pg_workers === undefined ? this.cfg.policy.pg_workers_default : pg_workers;
      if (!Number.isInteger(want) || want < 1) throw new BrokerError(17, 'pg_workers must be a positive integer');
      if (want > r.rsv.resources.pg_workers) throw new BrokerError(17, `RESOURCE_EXCEEDED: ${want} pg workers > reserved ${r.rsv.resources.pg_workers}`);
      if (s.jobs[job_id]) throw new BrokerError(17, 'job_id already admitted');
      const used = this._pgActive(s);
      if (used + want > this.cfg.policy.pg_workers_max) throw new BrokerError(17, `PG_WORKERS_MAX: ${used}+${want} > ${this.cfg.policy.pg_workers_max}`);
      const mine = Object.values(s.jobs).filter((j) => j.reservation_id === reservation_id && j.kind === 'pg').reduce((x, j) => x + j.pg_workers, 0);
      if (mine + want > r.rsv.resources.pg_workers) throw new BrokerError(17, 'RESOURCE_EXCEEDED: reservation pg worker share used up');
      if (s.heavy_holder) throw new BrokerError(17, 'a heavy build holds the slot');
      if (!as.admit) throw new BrokerError(17, `ADMISSION_DENIED: ${as.reasons.join(',')}${as.stop ? ' (stop-admitting)' : ''}`, { reasons: as.reasons, stop: as.stop });
      if (at < this.now() - this.cfg.sampler.max_age_s * 1000 - this.cfg.sampler.interval_s * this.cfg.sampler.samples * 1000) throw new BrokerError(17, 'ADMISSION_DENIED: samples too old');
      // review L6: a caller-supplied process list is accepted only for live processes (PID + start time) owned by the same uid as the registered agent
      const agentUid = procUid(a.pid);
      if (!Array.isArray(processes) || processes.length > 64 || processes.some((p) => !p || !Number.isInteger(p.pid) || p.pid <= 1 || procUid(p.pid) === null || procUid(p.pid) !== agentUid || !this.identity.alive(p.pid, p.start))) throw new BrokerError(17, 'processes must be live processes owned by the registering agent (at most 64)');
      const job = { job_id, kind: 'pg', agent_id, reservation_id, pg_workers: want, pid: a.pid, start: a.start, processes: processes.map((p) => ({ pid: p.pid, start: String(p.start) })), admitted_at: iso(this.now()), fencing_token: s.fencing_token };
      s.jobs[job_id] = job;
      this.journal.append({ event: 'lease_start', kind: 'pg', job_id, holder_id: agent_id, pid: a.pid, start: a.start, resources: { pg_workers: want, processes }, reservation_id, fencing_token: s.fencing_token });
      return { admitted: true, job_id, pg_workers: want, active_pg_workers: used + want, fencing_token: s.fencing_token, samples: as.samples.length };
    });
  }
  async recordProcesses(job_id, processes) {
    return this.withLock(async (s) => {
      const j = s.jobs[job_id]; if (!j) throw new BrokerError(17, 'unknown job');
      const agentUid = procUid(j.pid);
      if (!Array.isArray(processes) || processes.length > 64 || processes.some((p) => !p || !Number.isInteger(p.pid) || p.pid <= 1 || procUid(p.pid) === null || procUid(p.pid) !== agentUid || !this.identity.alive(p.pid, p.start))) throw new BrokerError(17, 'processes must be live processes owned by the registering agent (at most 64)');
      j.processes = processes.map((p) => ({ pid: p.pid, start: String(p.start) }));
      this.journal.append({ event: 'lease_update', job_id, resources: { pg_workers: j.pg_workers, processes }, fencing_token: s.fencing_token });
      return { job_id };
    });
  }
  async release(job_id) {
    return this.withLock(async (s) => {
      if (!this._endJob(s, job_id, 'released')) throw new BrokerError(17, 'unknown job');
      return { released: job_id, active_pg_workers: this._pgActive(s) };
    });
  }
  // Heavy build: the slot IS the mutex. The mutex is held for the whole build (auto-released if this process dies); no other admission is possible meanwhile.
  async runHeavy({ agent_id, reservation_id, fencing_token, job_id }, fn) {
    this._requireEnabled();
    if (this._held) throw new BrokerError(17, 'a heavy session is already open in this broker');
    const a = await this.lock.acquire(this.cfg.lock.heavy_timeout_ms, `heavy-${process.pid}`);
    if (a.busy) throw new BrokerError(18, 'LOCK_BUSY: the heavy-build slot is taken');
    this._held = a.handle;
    let result; let watcher = null;
    try {
      const s = this._load();
      this._recover(s);
      this._abandonedMutex(s, a.handle);
      this._assertHeld();
      this._reapAgents(s);
      const ag = s.agents[agent_id]; const r = s.reservations[reservation_id];
      if (!ag) throw new BrokerError(17, `AGENT_UNKNOWN: ${agent_id}`);
      if (!r || r.status !== 'IN_PROGRESS') throw new BrokerError(17, 'reservation is not IN_PROGRESS');
      if (r.rsv.worker_id !== agent_id) throw new BrokerError(17, 'reservation belongs to another worker');
      if (fencing_token !== r.token) throw new BrokerError(14, 'STALE_WORKER');
      if (r.rsv.resources.heavy_build_slot !== true) throw new BrokerError(17, 'RESOURCE_EXCEEDED: heavy build slot not reserved');
      s.heavy_holder = { job_id, agent_id, reservation_id, pid: process.pid, start: this.identity.start(process.pid), since: iso(this.now()) };
      this.journal.append({ event: 'lease_start', kind: 'heavy', job_id, holder_id: agent_id, pid: process.pid, start: s.heavy_holder.start, resources: { heavy_build_slot: true }, reservation_id, fencing_token: s.fencing_token });
      this._save(s);
      // review M3: a lost helper (= lost mutex) aborts the build through the AbortSignal and the slot is reported lost; nothing is written without the lock
      const ac = new AbortController(); const h = a.handle;
      watcher = setInterval(() => { if (h.lost && !ac.signal.aborted) ac.abort(); }, 100);
      let lostDuring = false; let fnErr = null;
      try { result = await fn({ signal: ac.signal }); } catch (e) { fnErr = e; } finally { lostDuring = h.lost === true; }
      if (lostDuring) throw new BrokerError(18, 'LOCK_LOST: the mutex was lost during the heavy build; the build was aborted and the slot is released (the next acquirer recovers the orphan lease)');
      const s2 = this._load(); s2.heavy_holder = null;
      this.journal.append({ event: 'lease_end', job_id, reason: fnErr ? 'build_failed' : 'released', fencing_token: s2.fencing_token });
      this._assertHeld();
      this._save(s2);
      if (fnErr) throw fnErr;
    } finally {
      if (watcher) clearInterval(watcher);
      const h = this._held; this._held = null;
      await this.lock.release(h);
    }
    return result;
  }

  // ------------------------------------------------------------- reservation lifecycle (verifier library)
  _derived(r, over = {}) { return { ...r.rsv, status: r.status, fencing_token: r.token, ...over }; }
  _activeList(s, except) { return Object.values(s.reservations).filter((x) => x.rsv.reservation_id !== except).map((x) => ({ reservation_id: x.rsv.reservation_id, branch: x.rsv.branch, allowed_files: x.rsv.allowed_files, status: x.status })); }

  async reserve({ text, facts = {}, authoring = false }) {
    const now = this.now();
    let rsv; try { rsv = L.parseJsonText(text, 'reservation'); } catch (e) { return verdictOf('reserve', [L.R('INPUT_INVALID', e.message)]); }
    const reasons = L.validateReservation(rsv, now);
    if (reasons.some((x) => x.code === 'SCHEMA_INVALID')) return verdictOf('reserve', reasons);
    if (rsv.status !== 'RESERVED') reasons.push(L.R('STATUS_NOT_ACTIVE', 'a new reservation must have status RESERVED'));
    if (!authoring) {
      reasons.push(...L.checkAttestation(rsv, Buffer.from(text, 'utf8'), facts, facts.expected_cloud_login));
      reasons.push(...L.enforcementFacts(facts, facts.expected_cloud_login).reasons);
    }
    reasons.push(...L.checkLock(rsv, facts.lock));
    if (reasons.length) return verdictOf('reserve', reasons);
    return this.withLock(async (s) => {
      if (s.reservations[rsv.reservation_id]) return verdictOf('reserve', [L.R('DOUBLE_CLAIM', 'reservation already stored')]);
      const ov = this._activeList(s).filter((o) => !['DONE', 'AVAILABLE', 'REVIEW_REQUIRED'].includes(o.status));
      for (const o of ov) if (o.branch.toLowerCase() === rsv.branch.toLowerCase()) return verdictOf('reserve', [L.R('RESERVATION_OVERLAP', `branch held by ${o.reservation_id}`)]);
      s.reservations[rsv.reservation_id] = { rsv, raw_sha256: L.sha256(Buffer.from(text, 'utf8')), attested: !authoring, status: 'RESERVED', token: rsv.fencing_token, claims: [], history: [{ at: iso(now), event: 'reserve' }] };
      this.journal.append({ event: 'reservation_reserve', reservation_id: rsv.reservation_id, fencing_token: rsv.fencing_token });
      return verdictOf('reserve', [], { reservation_id: rsv.reservation_id, token: rsv.fencing_token, attested: !authoring });
    });
  }
  async claim({ reservation_id, claim, facts = {} }) {
    this._requireEnabled();
    return this.withLock(async (s) => {
      const r = s.reservations[reservation_id];
      if (!r) return verdictOf('claim', [L.R('MISSING_FACTS', 'unknown reservation')]);
      if (!r.attested) return verdictOf('claim', [L.R('ATTESTATION_MISSING', 'reservation was stored unattested (authoring)')]);
      const now = this.now();
      const resumed = r.status === 'PAUSED';
      if (!['RESERVED', 'PAUSED'].includes(r.status)) return verdictOf('claim', [L.R(r.status === 'IN_PROGRESS' ? 'DOUBLE_CLAIM' : 'STATUS_NOT_ACTIVE', `status ${r.status}`)]);
      const over = { status: 'RESERVED' };
      if (resumed) over.claim_deadline = r.resume_deadline;
      const d = this._derived(r, over);
      const f = { ...facts, existing_claims: [...r.claims.filter((c) => c.fencing_token === r.token), ...((facts.existing_claims) || [])], active_reservations: [...this._activeList(s, reservation_id), ...((facts.active_reservations) || [])] };
      const reasons = [...L.checkClaim(d, claim, f, now), ...L.checkLock(d, facts.lock)];
      if (L.ts(r.rsv.expires_at) < now) reasons.push(L.R('EXPIRED', 'reservation expired'));
      if (reasons.length) return verdictOf('claim', reasons);
      r.status = 'IN_PROGRESS'; r.claims.push({ reservation_id, fencing_token: claim.fencing_token, at: iso(now) });
      r.history.push({ at: iso(now), event: resumed ? 'resume' : 'claim', token: r.token });
      this.journal.append({ event: 'reservation_claim', reservation_id, fencing_token: r.token, resumed });
      return verdictOf('claim', [], { reservation_id, status: r.status, token: r.token });
    });
  }
  async checkpoint({ reservation_id, checkpoint, remote_head, facts: hint = {} }) {
    // derived BEFORE taking the global lock (git runs outside the critical section); the reservation's worktree and base are immutable
    const r0 = this.readState().reservations[reservation_id];
    const derived = r0 ? await this.deriveFacts(this._derived(r0), hint) : null;
    return this.withLock(async (s) => {
      const r = s.reservations[reservation_id];
      if (!r) return verdictOf('checkpoint', [L.R('MISSING_FACTS', 'unknown reservation')]);
      const now = this.now(); const d = this._derived(r);
      const reasons = [...L.activeStatus(d, ['IN_PROGRESS'])];
      if (!derived || derived.error) reasons.push(L.R('MISSING_FACTS', `checkpoint facts cannot be derived from the worktree: ${derived ? derived.error : 'unknown reservation'}`));
      else {
        reasons.push(...L.checkFence(d, { commits: derived.commits, comments: derived.comments, git: derived.git }, r.token));
        if (checkpoint && derived.git && checkpoint.head !== derived.git.head_sha) reasons.push(L.R('HEAD_MISMATCH', 'checkpoint head differs from the HEAD the broker read from the worktree'));
      }
      const pgActive = Object.values(s.jobs).filter((j) => j.reservation_id === reservation_id && j.kind === 'pg').reduce((x, j) => x + j.pg_workers, 0);
      const rm = { worker_id: d.worker_id, pg_workers_active: pgActive, heavy_build_lock_holder: s.heavy_holder ? s.heavy_holder.agent_id : null };
      reasons.push(...L.checkCheckpoint(d, checkpoint, remote_head, now, { previous_time: r.last_checkpoint && r.last_checkpoint.time, previous_cost: r.last_checkpoint && r.last_checkpoint.cost, resource_manager: rm }));
      if (reasons.length) return verdictOf('checkpoint', reasons);
      r.last_checkpoint = checkpoint; r.last_checkpoint_at = iso(now);
      this.journal.append({ event: 'reservation_checkpoint', reservation_id, head: checkpoint.head, fencing_token: r.token });
      return verdictOf('checkpoint', [], { reservation_id, head: checkpoint.head });
    });
  }
  _releaseReservation(s, rid, reason, kill) {
    for (const [jid, j] of Object.entries(s.jobs)) if (j.reservation_id === rid) this._endJob(s, jid, reason, { killProcesses: kill });
  }
  async pause({ reservation_id }) {
    return this.withLock(async (s) => {
      const r = s.reservations[reservation_id];
      if (!r || r.status !== 'IN_PROGRESS') return verdictOf('pause', [L.R('STATUS_NOT_ACTIVE', 'reservation is not IN_PROGRESS')]);
      this._releaseReservation(s, reservation_id, 'paused', true);
      r.status = 'PAUSED'; r.token += 1;
      r.resume_deadline = iso(Math.min(this.now() + this.cfg.policy.resume_claim_window_min * 60000, L.ts(r.rsv.expires_at) - 1000));
      r.history.push({ at: iso(this.now()), event: 'pause', token: r.token });
      this.journal.append({ event: 'reservation_pause', reservation_id, fencing_token: r.token });
      return verdictOf('pause', [], { reservation_id, status: 'PAUSED', token: r.token });
    });
  }
  async reclaim({ reservation_id, reclaim, lock }) {
    return this.withLock(async (s) => {
      const r = s.reservations[reservation_id];
      if (!r) return verdictOf('reclaim', [L.R('MISSING_FACTS', 'unknown reservation')]);
      if (!['IN_PROGRESS', 'PAUSED', 'STALE'].includes(r.status)) return verdictOf('reclaim', [L.R('RECLAIM_NOT_ALLOWED', `status ${r.status}`)]);
      // journal evidence: live pg processes of this reservation and an open heavy lease are merged into the supplied facts.
      const live = [];
      for (const j of Object.values(s.jobs)) if (j.reservation_id === reservation_id) { live.push(j.pid); for (const p of j.processes || []) if (this.identity.alive(p.pid, p.start)) live.push(p.pid); }
      const heavy = s.heavy_holder && s.heavy_holder.reservation_id === reservation_id;
      const f = reclaim && typeof reclaim === 'object' ? { ...reclaim } : reclaim;
      if (f && Array.isArray(f.active_run_isolated_pids)) { f.active_run_isolated_pids = [...new Set([...f.active_run_isolated_pids, ...live])]; f.lock_files_free = f.lock_files_free === true && !heavy; }
      const reasons = L.checkReclaim(this._derived(r), f, this.now(), lock);
      if (reasons.length) return verdictOf('reclaim', reasons);
      this._releaseReservation(s, reservation_id, 'reclaimed', true);
      r.status = 'AVAILABLE'; r.token += 1;
      r.history.push({ at: iso(this.now()), event: 'reclaim', token: r.token });
      this.journal.append({ event: 'reservation_reclaim', reservation_id, fencing_token: r.token, evidence: { live_pids: live, heavy } });
      return verdictOf('reclaim', [], { reservation_id, status: 'AVAILABLE', token: r.token });
    });
  }
  async complete({ reservation_id, head, fencing_token }) {
    return this.withLock(async (s) => {
      const r = s.reservations[reservation_id];
      if (!r) return verdictOf('complete', [L.R('MISSING_FACTS', 'unknown reservation')]);
      const reasons = [...L.activeStatus(this._derived(r), ['IN_PROGRESS'])];
      if (fencing_token !== r.token) reasons.push(L.R('STALE_WORKER', `token ${fencing_token} != live ${r.token}`));
      if (!/^[0-9a-f]{40}$/.test(String(head))) reasons.push(L.R('CHECKPOINT_INVALID', 'head not 40 hex'));
      if (r.last_checkpoint && r.last_checkpoint.head !== head) reasons.push(L.R('HEAD_MISMATCH', 'completion head differs from the last checkpoint'));
      if (reasons.length) return verdictOf('complete', reasons);
      this._releaseReservation(s, reservation_id, 'complete', true);
      r.status = 'REVIEW_REQUIRED'; r.completed_head = head;
      r.history.push({ at: iso(this.now()), event: 'complete', head });
      this.journal.append({ event: 'reservation_complete', reservation_id, head, fencing_token: r.token });
      return verdictOf('complete', [], { reservation_id, status: 'REVIEW_REQUIRED', head });
    });
  }
  // Marks IN_PROGRESS reservations STALE once the last checkpoint (or claim) is older than stale_after_min.
  async sweep() {
    return this.withLock(async (s) => {
      const out = []; this._reapAgents(s);
      for (const r of Object.values(s.reservations)) {
        if (r.status !== 'IN_PROGRESS') continue;
        const last = r.last_checkpoint ? L.ts(r.last_checkpoint.time) : L.ts(r.history[r.history.length - 1].at);
        if (this.now() - last > r.rsv.stale_after_min * 60000) { r.status = 'STALE'; out.push(r.rsv.reservation_id); this.journal.append({ event: 'reservation_stale', reservation_id: r.rsv.reservation_id, fencing_token: r.token }); }
      }
      return { stale: out };
    });
  }
  // Stop/resume ADMITTING (pause never touches running jobs). Idempotent.
  async setAdmissionPaused(on) {
    return this.withLock(async (s) => {
      const was = s.admission_paused === true; s.admission_paused = on === true;
      if (was !== s.admission_paused) this.journal.append({ event: on ? 'admission_pause' : 'admission_resume', fencing_token: s.fencing_token });
      return { admission_paused: s.admission_paused, changed: was !== s.admission_paused, running_jobs: Object.keys(s.jobs).length };
    });
  }
  // Cost REPORTING only (no cap anywhere): cumulative values as supplied by the agent SDK, never decreasing, recorded for the checkpoint facts.
  async recordCost(reservation_id, tokens, cost_usd) {
    return this.withLock(async (s) => {
      const r = s.reservations[reservation_id]; if (!r) throw new BrokerError(17, 'RESERVATION_UNKNOWN');
      const prev = r.cost || { tokens: 0, usd: 0 };
      r.cost = { tokens: Math.max(prev.tokens, tokens), usd: Math.max(prev.usd, cost_usd), at: iso(this.now()) };
      return { reservation_id, cost: r.cost };
    });
  }
  // Graceful shutdown: pause admission, wait (up to waitMs) for running pg jobs and the heavy slot to end by themselves, then deregister idle agents. NEVER kills a running
  // job or test. Idempotent: running it again just reports the current state.
  async shutdown({ waitMs = 0, pollMs = 500 } = {}) {
    await this.setAdmissionPaused(true);
    const t0 = this.now(); let st;
    for (;;) {
      st = this._load();
      if (!Object.keys(st.jobs).length && !st.heavy_holder) break;
      if (this.now() - t0 >= waitMs) break;
      await this.sleep(pollMs);
    }
    const busy = Object.keys(st.jobs).length > 0 || !!st.heavy_holder;
    if (busy) return { shutdown: false, pending_jobs: Object.keys(st.jobs), heavy_holder: !!st.heavy_holder, note: 'running jobs are never killed; run shutdown again after they end' };
    const gone = await this.withLock(async (s) => { const ids = Object.keys(s.agents); for (const id of ids) { delete s.agents[id]; this.journal.append({ event: 'agent_deregister', holder_id: id, reason: 'shutdown', fencing_token: s.fencing_token }); } this.journal.append({ event: 'shutdown', fencing_token: s.fencing_token }); return ids; });
    return { shutdown: true, deregistered: gone, pending_jobs: [] };
  }
  async status() {
    const s = this._load();
    return { epoch: s.epoch, fencing_token: s.fencing_token, workers_enabled: this.cfg.policy.local_workers_enabled, admission_paused: s.admission_paused === true, agent_limit: this.cfg.policy.local_agent_limit, agent_details: s.agents, agents: Object.keys(s.agents), jobs: Object.keys(s.jobs), pg_workers_active: this._pgActive(s), heavy_holder: s.heavy_holder, reservations: Object.fromEntries(Object.entries(s.reservations).map(([k, v]) => [k, { status: v.status, token: v.token, worker_id: v.rsv.worker_id, branch: v.rsv.branch, worktree: v.rsv.worktree, task_id: v.rsv.task_id, expires_at: v.rsv.expires_at, head: v.last_checkpoint ? v.last_checkpoint.head : null, last_checkpoint_at: v.last_checkpoint_at || null, cost: v.cost || null }])), last_recovery: s.last_recovery };
  }
}
module.exports = { Broker, emptyState, STATE_SCHEMA };
