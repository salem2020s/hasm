#!/usr/bin/env node
'use strict';
// Cloud-lead helper: mints the LS-001 reservation from docs/local-sdk/ls-001/LS-001.reservation.json at ISSUE time and validates it with the verifier CLI.
//   node scripts/ops/local-sdk/task/issue-ls001.js --base-sha <40 hex> --issued-at <YYYY-MM-DDTHH:MM:SSZ> --cloud-session <lead session id> --lock-seq <n> --out <file>
//        [--suffix <4 hex>] [--template <file>] [--claim-hours 24] [--expiry-hours 48]
// Fills ONLY the values that exist at issue time: reservation id (= issued_at + suffix), issued_by (cloud-lead:<session>), lock_seq (the `seq` of LOCK.json on the lock branch),
// issued_at, claim_deadline (issued + claim hours), expires_at (issued + expiry hours). base_sha is NOT a parameter of the reservation: it is pinned in the reviewed template, and
// --base-sha must equal it (changing the code under test is a reviewed commit, never an issue-time choice). Writes the reservation (refuses to overwrite) and next to it
// <out>.attestation.txt (the facts command and the coordination-branch steps). No network, no git, no push. Exit 0 ok, 2 usage, 10 refused by the verifier.
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { spawnSync } = require('child_process');

const REPO = path.resolve(__dirname, '..', '..', '..', '..');
const DEFAULT_TEMPLATE = path.join(REPO, 'docs', 'local-sdk', 'ls-001', 'LS-001.reservation.json');
const VERIFY = path.join(REPO, 'scripts', 'ops', 'local-sdk-verify.js');
const VALUE = ['base-sha', 'issued-at', 'cloud-session', 'lock-seq', 'out', 'suffix', 'template', 'claim-hours', 'expiry-hours'];

class UsageError extends Error {}
function parse(argv) {
  const a = {};
  for (let i = 0; i < argv.length; i += 2) {
    const k = String(argv[i]).replace(/^--/, '');
    if (!String(argv[i]).startsWith('--') || !VALUE.includes(k)) throw new UsageError(`unknown argument ${JSON.stringify(String(argv[i]).slice(0, 40))}`);
    if (k in a) throw new UsageError(`--${k} given more than once`);
    if (i + 1 >= argv.length || String(argv[i + 1]).startsWith('--')) throw new UsageError(`--${k} needs a value`);
    a[k] = String(argv[i + 1]);
  }
  for (const k of ['base-sha', 'issued-at', 'cloud-session', 'lock-seq', 'out']) if (a[k] === undefined) throw new UsageError(`--${k} is required`);
  if (!/^[0-9a-f]{40}$/.test(a['base-sha'])) throw new UsageError('--base-sha must be 40 lowercase hex');
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/.test(a['issued-at']) || Number.isNaN(Date.parse(a['issued-at'])) || new Date(a['issued-at']).toISOString().replace('.000Z', 'Z') !== a['issued-at']) throw new UsageError('--issued-at must be a real UTC time YYYY-MM-DDTHH:MM:SSZ');
  if (!/^[A-Za-z0-9_-]{1,100}$/.test(a['cloud-session'])) throw new UsageError('--cloud-session must be the lead session id (letters, digits, _ and -)');
  if (!/^[1-9][0-9]{0,8}$/.test(a['lock-seq'])) throw new UsageError('--lock-seq must be a positive integer (the seq of LOCK.json on the lock branch)');
  if (a.suffix !== undefined && !/^[0-9a-f]{4}$/.test(a.suffix)) throw new UsageError('--suffix must be 4 lowercase hex');
  for (const k of ['claim-hours', 'expiry-hours']) if (a[k] !== undefined && !/^[1-9][0-9]{0,2}$/.test(a[k])) throw new UsageError(`--${k} must be a positive integer`);
  return a;
}
const iso = (ms) => new Date(ms).toISOString().replace(/\.\d{3}Z$/, 'Z');

function issue(a) {
  const tpl = fs.readFileSync(a.template || DEFAULT_TEMPLATE, 'utf8');
  const pinned = (/"base_sha":\s*"([0-9a-f]{40})"/.exec(tpl) || [])[1];
  if (!pinned) throw new UsageError('the template does not pin a 40-hex base_sha');
  if (pinned !== a['base-sha']) throw new UsageError(`--base-sha ${a['base-sha']} differs from the base_sha pinned in the reviewed template (${pinned}); change the template in a reviewed commit`);
  const t0 = Date.parse(a['issued-at']); const claimH = Number(a['claim-hours'] || 24); const expH = Number(a['expiry-hours'] || 48);
  if (!(claimH < expH)) throw new UsageError('--claim-hours must be smaller than --expiry-hours');
  const suffix = a.suffix || crypto.randomBytes(2).toString('hex');
  const subs = { '@ISSUED_AT_COMPACT@': a['issued-at'].replace(/[-:]/g, ''), '@4HEX@': suffix, '@CLOUD_SESSION@': a['cloud-session'], '@ISSUED_AT@': a['issued-at'], '@CLAIM_DEADLINE@': iso(t0 + claimH * 3600e3), '@EXPIRES_AT@': iso(t0 + expH * 3600e3) };
  let text = tpl.replace('"@LOCK_SEQ@"', a['lock-seq']);
  for (const [k, v] of Object.entries(subs)) text = text.split(k).join(v);
  if (/@[A-Z0-9_]+@/.test(text)) throw new UsageError(`unfilled placeholder left: ${/@[A-Z0-9_]+@/.exec(text)[0]}`);
  const rsv = JSON.parse(text);
  const out = path.resolve(a.out);
  fs.writeFileSync(out, text, { flag: 'wx', mode: 0o644 });
  // the verifier itself decides (schema + semantics) at the issue time; a refused file is removed again
  const v = spawnSync(process.execPath, [VERIFY, 'validate', '--reservation', out, '--authoring', '--now', a['issued-at']], { encoding: 'utf8' });
  let verdict = null; try { verdict = JSON.parse(v.stdout.trim().split('\n').pop()); } catch (e) { verdict = null; }
  if (v.status !== 0) { fs.rmSync(out, { force: true }); const e = new Error(`the verifier refused the minted reservation (exit ${v.status}): ${verdict ? JSON.stringify(verdict.reasons) : v.stderr.slice(0, 300)}`); e.exit = 10; throw e; }
  const sha = crypto.createHash('sha256').update(fs.readFileSync(out)).digest('hex');
  const id = rsv.reservation_id; const facts = `${out.replace(/\.json$/, '')}.facts.json`;
  const att = [
    `LS-001 reservation ${id} (minted ${a['issued-at']}; verifier validate --authoring: ${verdict.verdict})`,
    `file: ${out}`, `sha256: ${sha}`, `base_sha (code under test): ${rsv.base_sha}`, `claim_deadline: ${rsv.claim_deadline}`, `expires_at: ${rsv.expires_at}`, `expected_tests: ${rsv.expected_tests.join(', ')}`,
    '', 'Cloud lead, in a throwaway clone (never a development worktree; first time: git switch --orphan local-sdk-coordination && git rm -rf --quiet . ):',
    `  mkdir -p docs/local-sdk/reservations && cp ${out} docs/local-sdk/reservations/${id}.json && git -c core.autocrlf=false add docs/local-sdk/reservations/${id}.json && git commit -m "reservation ${id}" && git push origin local-sdk-coordination`,
    `  sha256sum docs/local-sdk/reservations/${id}.json   # must print ${sha}`,
    `  node docs/local-sdk/make-facts.js --reservation ${out} --cloud-login <cloud login> --commit-sha <git rev-parse HEAD of that commit> --lock-owner ${a['cloud-session']} --lock-seq ${a['lock-seq']} --out ${facts}`,
    `Owner: fetch, place ${path.basename(facts)} as /var/lib/hasm-sdk/state/inbox/${id}.facts.json, reserve, start (docs/LOCAL-SDK-LS001-RUNBOOK.md).`,
  ].join('\n') + '\n';
  fs.writeFileSync(`${out}.attestation.txt`, att, { flag: 'wx', mode: 0o644 });
  return { schema: 'hasm-local-sdk-issue/1', ok: true, reservation_id: id, file: out, sha256: sha, base_sha: rsv.base_sha, issued_at: rsv.issued_at, claim_deadline: rsv.claim_deadline, expires_at: rsv.expires_at, attestation: `${out}.attestation.txt` };
}

function main(argv = process.argv.slice(2)) {
  try { process.stdout.write(JSON.stringify(issue(parse(argv))) + '\n'); return 0; }
  catch (e) { process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-issue/1', ok: false, error: e.message }) + '\n'); return e instanceof UsageError ? 2 : (e.exit || 3); }
}
if (require.main === module) process.exitCode = main();
module.exports = { parse, issue, main, DEFAULT_TEMPLATE };
