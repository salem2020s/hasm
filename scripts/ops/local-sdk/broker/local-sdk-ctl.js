#!/usr/bin/env node
'use strict';
// local-sdk-ctl: the ROOT-side operations tool of the installed release (the PowerShell entry points call it with `wsl.exe -u root --exec node ...`, argv arrays, no shell).
//   activate --confirm-activation [--summary <validation.json>]   sets local_workers_enabled=true ONLY after the last validation summary shows every non-activation gate PASS
//   deactivate                                                    sets it back to false (idempotent)
//   rollback [--timestamp <t>]                                    deactivates, restores broker.json from /var/backups/hasm-sdk/<t> (latest when omitted)
//   pin-adapters                                                  re-pins the adapter sha256 values in the config from the installed release manifest
//   prefetch --base-sha <sha> --repo <root-owned clone>           fills the root-owned NuGet cache of a pinned base (the only network step; trusted base code)
//   serve                                                         runs the unprivileged admission listener (as the broker user) and the pg queue drain; foreground; SIGTERM = graceful stop
// Every command prints ONE JSON line and exits 0, 17 (refused) or 3 (error). The config is the installed root-owned file; --config is accepted only with HASM_SDK_ENV=test.
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { spawn } = require('child_process');
const { BrokerError, assertRootOwnedPath, atomicWriteJson, sha256, fsyncDir } = require('./util');
const { Journal } = require('./journal');

const REL = /^(.*)\/opt\/hasm-sdk\/releases\/([0-9a-f]{16})\/scripts\/ops\/local-sdk\/broker$/.exec(__dirname);
const PREFIX = REL ? (REL[1] || '') : null;
const parse = (argv) => { const a = { _: [] }; for (let i = 0; i < argv.length; i++) { const t = argv[i]; if (t.startsWith('--')) { const n = argv[i + 1]; if (n === undefined || n.startsWith('--')) a[t.slice(2)] = true; else { a[t.slice(2)] = n; i++; } } else a._.push(t); } return a; };
const MAX_AGE_MS = 24 * 3600 * 1000;
const NON_ACTIVATION_REQUIRED = ['verifier_tests', 'broker_tests', 'install_tests', 'boundary_tests', 'admission_tests', 'kit_tests', 'console_tests', 'e2e_dry_run', 'mutation_spot_checks', 'kit_install', 'kit_policy', 'kit_lock_conformance', 'kit_sampler_conformance',
  'windows_adapter_hashes', 'windows_adapter_acl', 'boundary_selfcheck', 'wsl_interop_containment'];

function paths(a, env) {
  const test = env.HASM_SDK_ENV === 'test';
  const config = test && a.config ? a.config : (PREFIX === null ? null : `${PREFIX}/etc/hasm-sdk/broker.json`);
  if (!config) throw new BrokerError(17, 'CONFIG_REFUSED: not an installed release (no installed config path)');
  if (a.config && !test) throw new BrokerError(17, 'CONFIG_REFUSED: --config is not accepted in production');
  return { config, backups: test && a.backups ? a.backups : `${PREFIX}/var/backups/hasm-sdk`, root: PREFIX };
}
function readCfg(file, env) { if (env.HASM_SDK_ENV !== 'test') assertRootOwnedPath(file); return JSON.parse(fs.readFileSync(file, 'utf8')); }
function writeCfg(file, obj) { const st = fs.statSync(file); atomicWriteJson(file, obj, 0o644); fs.chownSync(file, st.uid, st.gid); }
function backup(p, file, tag) { fs.mkdirSync(path.join(p.backups, tag), { recursive: true, mode: 0o755 }); fs.copyFileSync(file, path.join(p.backups, tag, 'broker.json')); return path.join(p.backups, tag, 'broker.json'); }
const stamp = () => new Date().toISOString().replace(/[-:]/g, '').replace(/\.\d+/, '');
function journal(cfg, event) {
  const dir = cfg.state_dir; const jf = path.join(dir, 'lease-journal.jsonl'); const owner = fs.statSync(dir);
  const existed = fs.existsSync(jf); new Journal(jf).append(event);
  if (!existed || fs.statSync(jf).uid !== owner.uid) fs.chownSync(jf, owner.uid, owner.gid);     // the unprivileged broker keeps appending to its own journal
}
// Validate (the root-side driver) stores the summary at the FIXED path and records its sha256 and release in the journal. Activate trusts nothing else (review NEW-M5).
function storeSummary(summary, outFile, cfg) {
  const text = JSON.stringify(summary); const dir = path.dirname(outFile); fs.mkdirSync(dir, { recursive: true, mode: 0o755 });
  const h = crypto.createHash('sha256').update(text).digest('hex');
  const tmp = `${outFile}.tmp.${process.pid}`; fs.writeFileSync(tmp, text, { mode: 0o644, flag: 'w' }); fs.renameSync(tmp, outFile);
  // review NEW2-L3: the trusted record of the summary hash is a ROOT-OWNED file next to the summary (the broker uid cannot write it); the journal entry is observability only
  const rt = `${outFile}.record.json`; const rtmp = `${rt}.tmp.${process.pid}`; fs.writeFileSync(rtmp, JSON.stringify({ schema: 'hasm-local-sdk-summary-record/1', summary_sha256: h, release: summary.release, at: new Date().toISOString() }), { mode: 0o644 }); fs.renameSync(rtmp, rt);
  try { journal(cfg, { event: 'validation_summary', summary_sha256: h, release: summary.release, overall: summary.overall, file: outFile }); } catch (e) { /* observability only */ }
  return outFile;
}
function verifySummaryFile(file, cfg, release, env) {
  const why = []; const test = env.HASM_SDK_ENV === 'test';
  const plain = (f, label) => { let st; try { st = fs.lstatSync(f); } catch (e) { why.push(`no ${label} at ${f}`); return false; } if (!st.isFile()) why.push(`the ${label} is not a regular file`); if (st.uid !== 0 && !test) why.push(`the ${label} is not root-owned`); if (st.mode & 0o022) why.push(`the ${label} is group/other writable`); if (!test) { try { assertRootOwnedPath(f); } catch (e) { why.push(e.message); } } return true; };
  if (!plain(file, 'validation summary')) return why;
  const rec = `${file}.record.json`; const haveRec = plain(rec, 'summary record');
  let text; try { text = fs.readFileSync(file, 'utf8'); } catch (e) { return why; } const h = crypto.createHash('sha256').update(text).digest('hex');
  let r = null; try { r = JSON.parse(fs.readFileSync(rec, 'utf8')); } catch (e) { why.push('the summary record is not JSON'); }
  if (!haveRec) return why;
  if (haveRec && r && (r.schema !== 'hasm-local-sdk-summary-record/1' || r.summary_sha256 !== h)) why.push('the summary was not recorded by Validate (its sha256 differs from the root-owned record)');
  let sum; try { sum = JSON.parse(text); } catch (e) { return [...why, 'the summary is not JSON']; }
  if (haveRec && r && r.release !== sum.release) why.push('the summary record names another release');
  if (!release || sum.release !== release) why.push(`the summary is not bound to the current release (${sum.release} != ${release})`);
  if (Array.isArray(sum.test_facts) && sum.test_facts.length && !test) why.push('the summary contains test facts (never accepted in production)');
  return [...why, ...checkSummary(sum, Date.now())];
}
function checkSummary(sum, now) {
  const why = [];
  if (!sum || sum.schema !== 'hasm-local-sdk-validation/1') return ['not a validation summary (schema)'];
  if (sum.profile !== 'windows-wsl-kit') why.push('the summary is not of the windows-wsl-kit profile');
  if (sum.overall !== 'PASS') why.push(`overall is ${sum.overall}`);
  for (const g of NON_ACTIVATION_REQUIRED) { const x = sum.gates && sum.gates[g]; if (!x || x.status !== 'PASS') why.push(`gate ${g} is ${x ? x.status : 'absent'}, not PASS`); }
  const t = Date.parse(sum.generated_at); if (Number.isNaN(t) || now - t > MAX_AGE_MS || t - now > 300000) why.push('the summary is older than 24 hours or dated in the future');
  if (sum.local_workers_enabled_at_validation === true) why.push('the summary was produced with workers already enabled');
  return why;
}
async function run(argv, env = process.env) {
  const a = parse(argv); const cmd = a._[0]; const p = paths(a, env); const now = Date.now();
  switch (cmd) {
    case 'activate': {
      if (a['confirm-activation'] !== true) throw new BrokerError(17, 'ACTIVATION_REFUSED: pass --confirm-activation (PowerShell: -ConfirmActivation); nothing was changed');
      const cfg = readCfg(p.config, env); if (cfg.policy.local_workers_enabled === true) return { out: { activated: true, changed: false, note: 'already enabled' } };
      if (a.summary !== undefined && env.HASM_SDK_ENV !== 'test') throw new BrokerError(17, 'ACTIVATION_REFUSED: --summary is not accepted in production; only the summary stored by Validate at the fixed path is read');
      const sf = a.summary || `${PREFIX}/var/lib/hasm-sdk/validation-summary.json`;
      let release = a.release && env.HASM_SDK_ENV === 'test' ? a.release : null; if (!release && PREFIX !== null) { try { release = path.basename(fs.readlinkSync(`${PREFIX}/opt/hasm-sdk/current`)); } catch (e) { release = null; } }
      const why = verifySummaryFile(sf, cfg, release, env); if (why.length) throw new BrokerError(17, `ACTIVATION_REFUSED: ${why.join('; ')}`, { reasons: why });
      let sum = JSON.parse(fs.readFileSync(sf, 'utf8'));
      const b = backup(p, p.config, `${stamp()}-pre-activation`);
      cfg.policy.local_workers_enabled = true; writeCfg(p.config, cfg);
      journal(cfg, { event: 'activation', summary_sha256: sha256(fs.readFileSync(sf, 'utf8')), workers_enabled: true, backup: b });
      return { out: { activated: true, changed: true, backup: b } };
    }
    case 'deactivate': {
      const cfg = readCfg(p.config, env); if (cfg.policy.local_workers_enabled !== true) return { out: { activated: false, changed: false } };
      const b = backup(p, p.config, `${stamp()}-pre-deactivation`); cfg.policy.local_workers_enabled = false; writeCfg(p.config, cfg);
      journal(cfg, { event: 'deactivation', backup: b }); return { out: { activated: false, changed: true, backup: b } };
    }
    case 'rollback': {
      const have = fs.existsSync(p.backups) ? fs.readdirSync(p.backups).filter((n) => /^\d{8}T\d{6}Z/.test(n) && fs.existsSync(path.join(p.backups, n, 'broker.json'))).sort() : [];
      const t = a.timestamp && a.timestamp !== true ? a.timestamp : have[have.length - 1];
      if (!t || !/^[0-9TZa-z-]{1,60}$/.test(t) || !have.includes(t)) throw new BrokerError(17, `ROLLBACK_REFUSED: no such backup (${have.join(', ') || 'none'})`);
      const cur = readCfg(p.config, env); const pre = backup(p, p.config, `${stamp()}-pre-rollback`);
      const old = JSON.parse(fs.readFileSync(path.join(p.backups, t, 'broker.json'), 'utf8')); old.policy = { ...(old.policy || {}), local_workers_enabled: false };   // a rollback never leaves workers enabled
      writeCfg(p.config, old); try { journal(cur, { event: 'rollback', restored: t, backup: pre, workers_enabled: false }); } catch (e) { /* journal is observability only */ }
      return { out: { rolled_back: true, restored: t, pre_rollback_backup: pre, workers_enabled: false } };
    }
    case 'pin-adapters': {
      const cfg = readCfg(p.config, env); const mf = JSON.parse(fs.readFileSync(`${PREFIX}/opt/hasm-sdk/current/adapters.manifest.json`, 'utf8')); const changed = [];
      for (const [k, n] of [['lock', 'hasm-mutex-adapter.ps1'], ['sampler', 'hasm-sampler-adapter.ps1']]) {
        const want = mf.files[n]; const file = `${PREFIX}/opt/hasm-sdk/current/scripts/ops/local-sdk/install/adapters/${n}`;
        if (!cfg[k].adapter || cfg[k].adapter.sha256 !== want || cfg[k].adapter.file !== file) { cfg[k].adapter = { file, sha256: want }; changed.push(k); }
      }
      if (changed.length) { backup(p, p.config, `${stamp()}-pre-pin`); writeCfg(p.config, cfg); }
      return { out: { pinned: changed } };
    }
    case 'prefetch': {   // human step: the ONLY network step, trusted base code only (see boundary.js prefetch)
      const B = require('../pg-boundary/boundary'); const cf = `${PREFIX}/etc/hasm-sdk/pg-boundary.json`;
      const r = B.prefetch({ cfg: B.loadBoundaryConfig(cf, env), repo: String(a.repo), baseSha: String(a['base-sha']), env }); return { out: { prefetched: true, ...r } };
    }
    case 'serve': return { serve: true, p };
    default: throw new BrokerError(2, 'usage: local-sdk-ctl activate --confirm-activation | deactivate | rollback [--timestamp t] | pin-adapters | serve');
  }
}
function serve(p, env) {
  const cfg = readCfg(p.config, env); const owner = fs.statSync(cfg.state_dir);
  const front = spawn('/usr/bin/setpriv', [`--reuid=${owner.uid}`, `--regid=${owner.gid}`, `--groups=${owner.gid}`, '--', '/usr/bin/env', `HASM_SDK_ENV=${env.HASM_SDK_ENV || 'production'}`, `HASM_NODE=${process.execPath}`, 'python3', path.join(__dirname, 'admission-front.py'), '--config', p.config], { stdio: 'inherit' });
  const bcfg = `${p.root}/etc/hasm-sdk/pg-boundary.json`; let stopping = false;
  const drain = () => { if (stopping || !fs.existsSync(bcfg)) return; const dargv = require('../pg-boundary/sandbox').closeFdsArgv([process.execPath, path.join(__dirname, '..', 'pg-boundary', 'drain.js')]); const r = require('child_process').spawnSync(dargv[0], dargv.slice(1), { encoding: 'utf8', env: { PATH: '/usr/bin:/bin', HASM_SDK_ENV: env.HASM_SDK_ENV || 'production' } }); if (r.status !== 0 && r.stderr) process.stderr.write(`drain: ${r.stderr.slice(0, 300)}\n`); };
  const t = setInterval(drain, 3000);
  const stop = () => { if (stopping) return; stopping = true; clearInterval(t); front.kill('SIGTERM'); };   // running jobs/tests are never touched: only the listener stops
  process.on('SIGTERM', stop); process.on('SIGINT', stop); front.on('exit', () => { clearInterval(t); process.exit(0); });
  process.stdout.write(JSON.stringify({ serving: true, socket: cfg.admission.socket_path, front_pid: front.pid }) + '\n');
}
async function main(argv, env = require('./util').effectiveEnv(process.env, __dirname)) {
  try { const r = await run(argv, env); if (r.serve) { serve(r.p, env); return null; } process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-result/1', ...r.out }) + '\n'); return 0; }
  catch (e) { const code = e instanceof BrokerError ? e.code : 3; process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-result/1', error: e.message, code, ...(e.extra || {}) }) + '\n'); return code === 2 ? 2 : code === 17 ? 17 : 3; }
}
if (require.main === module) main(process.argv.slice(2)).then((c) => { if (c !== null) process.exitCode = c; });
module.exports = { run, main, checkSummary, storeSummary, verifySummaryFile, NON_ACTIVATION_REQUIRED };
