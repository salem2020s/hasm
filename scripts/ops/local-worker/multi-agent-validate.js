#!/usr/bin/env node
'use strict';
// Automated validation of the multi-agent core on the machine it runs on (inside HASM-Worker via Test-HasmMultiAgent.ps1, or on Linux/CI).
// Launches 4 harmless dummy agents at the same instant (CPU burn, memory touch, disk write), checks the isolation guarantees and records measured resource use.
// Uses only a throw-away root (default ~/hasm-validate-<pid>); never touches ~/hasm-local, a real workspace, or any process it did not start. No network, no credential.
//   multi-agent-validate.js [--out FILE.json] [--seconds 12] [--mem-mb 256] [--disk-mb 128]
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path'); const cp = require('node:child_process');
const CORE = path.join(__dirname, 'multi-agent.js');
const arg = (n, d) => { const i = process.argv.indexOf(n); return i > 0 ? process.argv[i + 1] : d; };
const SECS = Number(arg('--seconds', 12)), MEM = Number(arg('--mem-mb', 256)), DISK = Number(arg('--disk-mb', 128)), OUT = arg('--out', null);
const ROOT = fs.mkdtempSync(path.join(os.homedir(), 'hasm-validate-'));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const checks = []; const check = (n, ok, detail) => { checks.push({ name: n, pass: !!ok, detail: detail === undefined ? null : detail }); };
const read = (f) => { try { return fs.readFileSync(f, 'utf8'); } catch { return ''; } };
const bootId = () => read('/proc/sys/kernel/random/boot_id').trim();
const memAvail = () => { const m = /MemAvailable:\s+(\d+)/.exec(read('/proc/meminfo')); return m ? Math.round(m[1] / 1024) : null; };
const diskFreeMb = () => { try { const s = fs.statfsSync(ROOT); return Math.round((s.bavail * s.bsize) / 1048576); } catch { return null; } };
const status = () => JSON.parse(cp.spawnSync('node', [CORE, 'status', '--json', '--root', ROOT], { encoding: 'utf8' }).stdout);
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
async function until(fn, ms) { const t = Date.now(); while (!fn()) { if (Date.now() - t > ms) return false; await sleep(100); } return true; }

const dummy = `const fs=require('fs'),p=require('path');const d=process.env.HASM_AGENT_DIR;const buf=Buffer.alloc(${MEM}*1048576,1);let s=0;for(let i=0;i<buf.length;i+=4096)s+=buf[i];
fs.writeFileSync(p.join(d,'tmp','blob'),Buffer.alloc(${DISK}*1048576,2));fs.writeFileSync(p.join(d,'state','hello'),process.env.HASM_AGENT_SLOT);
const end=Date.now()+${SECS}*1000;while(Date.now()<end){for(let i=0;i<1e6;i++)s+=i%7}fs.writeFileSync(p.join(d,'outbox','done'),String(s));setInterval(()=>{},1000)`;
function launch(pkg, allowed, cmd) {
  const p = cp.spawn('node', [CORE, 'start', '--root', ROOT, '--package', pkg, ...allowed.flatMap((a) => ['--allowed', a]), '--', ...cmd], { stdio: ['ignore', 'ignore', 'pipe'] });
  const r = { p, err: '', code: null }; p.stderr.on('data', (d) => { r.err += d; }); p.on('close', (c) => { r.code = c; }); return r;
}
(async () => {
  const t0 = Date.now(); const boot0 = bootId(); const mem0 = memAvail(), disk0 = diskFreeMb(); const samples = [];
  const sampler = setInterval(() => { samples.push({ t: Date.now() - t0, load1: Number(read('/proc/loadavg').split(' ')[0]), memAvailMb: memAvail(), diskFreeMb: diskFreeMb() }); }, 500);
  const sentinel = path.join(ROOT, 'shared-sentinel.txt'); fs.writeFileSync(sentinel, 'untouched');
  const pk = ['VAL-1', 'VAL-2', 'VAL-3', 'VAL-4']; const ag = pk.map((p, i) => launch(p, ['validate/' + i + '/*'], ['node', '-e', dummy]));
  const up = await until(() => { try { const s = status(); return s.active === 4 && s.agents.every((a) => a.childPid); } catch { return false; } }, 20000);
  check('four agents active at the same time', up, up ? status().agents.map((a) => ({ pkg: a.package, slot: a.slot, pgPort: a.pgPort })) : status());
  const s = up ? status() : { agents: [] };
  check('distinct slots 1..4', JSON.stringify(s.agents.map((a) => a.slot).sort()) === '[1,2,3,4]');
  check('distinct PostgreSQL ports in 5441..5444 (never 5432)', new Set(s.agents.map((a) => a.pgPort)).size === 4 && s.agents.every((a) => a.pgPort > 5440 && a.pgPort < 5445));
  const fifth = launch('VAL-5', ['validate/9/*'], ['node', '-e', '0']); await until(() => fifth.code !== null, 10000);
  check('fifth agent refused (exit 3)', fifth.code === 3, fifth.err.trim());
  const dup = launch('VAL-1', ['validate/0/*'], ['node', '-e', '0']); await until(() => dup.code !== null, 10000);
  check('same package twice refused (exit 4)', dup.code === 4);
  const peakRss = {}; const rssTimer = setInterval(() => { for (const a of s.agents) { const m = /VmHWM:\s+(\d+)/.exec(read('/proc/' + a.childPid + '/status')); if (m) peakRss[a.package] = Math.max(peakRss[a.package] || 0, Math.round(m[1] / 1024)); } }, 500);
  // heavy-build mutex: four holders at once must run one after the other
  const log = path.join(ROOT, 'heavy.log'); const job = `const fs=require('fs');fs.appendFileSync(${JSON.stringify(log)},'S\\n');setTimeout(()=>fs.appendFileSync(${JSON.stringify(log)},'E\\n'),400)`;
  await Promise.all([1, 2, 3, 4].map(() => new Promise((res) => cp.spawn('node', [CORE, 'with-lock', '--kind', 'heavy', '--root', ROOT, '--', 'node', '-e', job], { stdio: 'ignore' }).on('close', res))));
  check('heavy-build mutex serializes four holders', read(log).trim().split('\n').join('') === 'SESESESE');
  // crash of one slot: SIGKILL its supervisor; the others must keep running and keep their dirs
  const victim = s.agents.find((a) => a.package === 'VAL-2'); const others = s.agents.filter((a) => a !== victim);
  if (victim) { process.kill(victim.pid, 'SIGKILL'); await sleep(1000); }
  check('crash of slot 2 does not affect slots 1, 3, 4', others.length === 3 && others.every((a) => alive(a.pid) && alive(a.childPid)));
  check('crashed supervisor: its live child still counts as active (orphan, slot kept), others active', up && status().active === 4 && status().agents.find((x) => x.package === 'VAL-2').orphan === true);
  const early = launch('VAL-2', ['validate/1/*'], ['node', '-e', '0']); await until(() => early.code !== null, 10000);
  check('restart refused while the orphan runs (never killed by a start)', early.code === 6 && victim && alive(victim.childPid));
  // wait for the dummies to finish their workload, then verify per-agent files
  await until(() => others.every((a) => fs.existsSync(path.join(ROOT, 'agents', a.package, 'outbox', 'done'))), (SECS + 60) * 1000);
  clearInterval(rssTimer);
  check('every agent wrote only its own state/outbox/tmp', s.agents.every((a) => fs.readFileSync(path.join(ROOT, 'agents', a.package, 'state', 'hello'), 'utf8') === String(a.slot)));
  check('shared sentinel file untouched', read(sentinel) === 'untouched');
  // cleanup: only processes this script started (recorded pids)
  for (const a of s.agents) { if (alive(a.childPid)) process.kill(a.childPid, 'SIGTERM'); }
  if (victim && alive(victim.childPid)) process.kill(victim.childPid, 'SIGTERM');
  await until(() => ag.every((r) => r.code !== null || r.p.pid === (victim && victim.pid)), 15000);
  clearInterval(sampler); await sleep(300);
  check('distro/VM not restarted (boot_id unchanged)', bootId() === boot0);
  const peak = (k, f) => samples.reduce((m, x) => (x[k] === null ? m : f(m, x[k])), (f === Math.max ? 0 : Infinity));
  const report = { schema: 'hasm-multi-agent-validation/1', when: new Date().toISOString(), host: { cpus: os.cpus().length, totalMemMb: Math.round(os.totalmem() / 1048576), platform: os.platform(), wsl: !!process.env.WSL_DISTRO_NAME },
    params: { seconds: SECS, memMbPerAgent: MEM, diskMbPerAgent: DISK }, durationMs: Date.now() - t0,
    measured: { peakLoad1: peak('load1', Math.max), minMemAvailMb: peak('memAvailMb', Math.min), memAvailBeforeMb: mem0, diskFreeBeforeMb: disk0, minDiskFreeMb: peak('diskFreeMb', Math.min), peakChildRssMb: peakRss, samples: samples.length },
    checks, result: checks.every((c) => c.pass) ? 'PASS' : 'FAIL' };
  try { fs.rmSync(ROOT, { recursive: true, force: true }); } catch { /* best effort, own throw-away dir only */ }
  const txt = JSON.stringify(report, null, 1); if (OUT) fs.writeFileSync(OUT, txt); console.log(txt); process.exit(report.result === 'PASS' ? 0 : 1);
})().catch((e) => { console.error(e.stack || e); try { fs.rmSync(ROOT, { recursive: true, force: true }); } catch { /* own dir */ } process.exit(1); });
