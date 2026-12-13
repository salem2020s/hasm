#!/usr/bin/env node
'use strict';
// Mechanical proof of a "merge-only refresh": a PR branch was updated from its prior approved head to a new head by merging main and nothing else.
// Usage: node scripts/ops/merge-only-check.js --prior <sha> --new <sha> [--main <ref=origin/main>] [--old-main <sha>] [--repo <dir>]
// PASS (exit 0) only when ALL hold:
//   P  `new` is a merge commit whose parents are exactly [prior, M] and M is reachable from --main (M is the "new main").
//   D  `git diff prior..new` equals `git diff oldmain..M` byte for byte (full-index, binary): the merge brought in exactly main's own change and no hand edit.
//   S  the PR's own diff is unchanged: `git diff oldmain...prior` equals `git diff M...new`.
// oldmain defaults to merge-base(prior, M). Conservative: when both sides touched the same file the equality may fail and the result is FAIL (inspect by hand).
// Read-only (local git only, no network). Exit 1 = FAIL, 2 = usage or git error. Evidence is the sha256 of each compared diff.
const { spawnSync } = require('child_process');
const crypto = require('crypto');
const SHA = /^[0-9a-f]{40}$/;
function git(repo, args) {
  const r = spawnSync('git', ['-C', repo, ...args], { encoding: 'buffer', maxBuffer: 512 * 1024 * 1024 });
  if (r.status !== 0) { const e = new Error(`git ${args.join(' ')}: ${String(r.stderr).trim()}`); e.git = true; throw e; }
  return r.stdout;
}
const text = (repo, args) => git(repo, args).toString('utf8').trim();
const h = (buf) => crypto.createHash('sha256').update(buf).digest('hex');
function check({ repo, prior, newHead, main = 'origin/main', oldMain }) {
  const ev = {}; const reasons = [];
  const res = (name) => text(repo, ['rev-parse', '--verify', '--quiet', `${name}^{commit}`]);
  prior = res(prior); newHead = res(newHead);
  const parents = text(repo, ['rev-list', '--parents', '-n', '1', newHead]).split(' ').slice(1);
  ev.parents = parents;
  if (parents.length !== 2) reasons.push(`P: new head has ${parents.length} parents, expected exactly 2`);
  else if (parents[0] !== prior) reasons.push(`P: first parent ${parents[0]} is not the prior head ${prior}`);
  if (parents.length !== 2 || parents[0] !== prior) return { verdict: 'FAIL', reasons, evidence: ev };
  const M = parents[1]; ev.new_main = M;
  const mainTip = res(main); ev.main_tip = mainTip;
  const anc = spawnSync('git', ['-C', repo, 'merge-base', '--is-ancestor', M, mainTip]);
  if (anc.status !== 0) reasons.push(`P: second parent ${M} is not reachable from ${main}`);
  const old = oldMain ? res(oldMain) : text(repo, ['merge-base', prior, M]);
  ev.old_main = old;
  if (old === M) reasons.push('D: old main equals new main (nothing was merged)');
  const dflags = ['diff', '--full-index', '--binary', '--no-ext-diff', '--no-renames'];
  const a = git(repo, [...dflags, `${prior}..${newHead}`]); const b = git(repo, [...dflags, `${old}..${M}`]);
  ev.diff_prior_new_sha256 = h(a); ev.diff_oldmain_newmain_sha256 = h(b);
  if (!a.equals(b)) reasons.push('D: diff prior..new differs from diff oldmain..newmain (hand edit or conflict resolution in the merge)');
  const c = git(repo, [...dflags, `${old}...${prior}`]); const d = git(repo, [...dflags, `${M}...${newHead}`]);
  ev.pr_diff_before_sha256 = h(c); ev.pr_diff_after_sha256 = h(d);
  if (!c.equals(d)) reasons.push("S: the PR's own diff against main changed");
  return { verdict: reasons.length ? 'FAIL' : 'PASS', reasons, evidence: ev };
}
function main(argv) {
  const o = { repo: process.cwd(), main: 'origin/main' }; const known = { '--prior': 'prior', '--new': 'newHead', '--main': 'main', '--old-main': 'oldMain', '--repo': 'repo' };
  for (let i = 0; i < argv.length; i += 2) { if (!known[argv[i]] || argv[i + 1] === undefined) { console.error(`usage: merge-only-check.js --prior <sha> --new <sha> [--main <ref>] [--old-main <sha>] [--repo <dir>] (bad: ${argv[i]})`); return 2; } o[known[argv[i]]] = argv[i + 1]; }
  if (!o.prior || !o.newHead) { console.error('--prior and --new are required'); return 2; }
  for (const k of ['prior', 'newHead']) if (!SHA.test(o[k])) { console.error(`${k} must be a full 40-hex sha`); return 2; }
  let r; try { r = check(o); } catch (e) { console.error(JSON.stringify({ verdict: 'ERROR', error: e.message })); return 2; }
  console.log(JSON.stringify(r)); console.log(`${r.verdict} merge-only refresh ${o.prior.slice(0, 12)} -> ${o.newHead.slice(0, 12)}${r.reasons.length ? ': ' + r.reasons.join('; ') : ''}`);
  return r.verdict === 'PASS' ? 0 : 1;
}
if (require.main === module) process.exit(main(process.argv.slice(2)));
module.exports = { check, main };
