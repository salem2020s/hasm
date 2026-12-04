// Reads the `on:` triggers of a workflow file without a YAML library (none is a dependency of this repository) and FAILS CLOSED on any form it cannot read exactly.
// Shared by ci-guard.js (concurrency rule for workflows that run on push) and verify-head.js (--main-push expects a run for every push workflow).
// Result: { push: boolean, unsure: string|null, inline: string, block: string[] }
//   push    true when the workflow may run on push (or when that cannot be excluded, then `unsure` says why)
//   inline  the text after `push:` on the same line (a flow map or scalar), block: the trimmed lines of the nested `push:` block
// Recognised: `on:`, `"on":`, `'on':` at column 0; a block map with ANY consistent child indentation (2, 4, ...); list items `- push`; flow lists and maps; a scalar `on: push`.
// Not readable (unsure): an `on` key that is not at column 0, a `push` key written with other quoting or an anchor/alias/tag, a document without a readable `on` key.
"use strict";
const ANCHOR = /(?:^|[\s\[,:{-])[&*][A-Za-z_]|(?:^|\s)![A-Za-z!<]/;   // YAML anchor, alias or tag
const strip = l => l.replace(/(^|\s)#.*$/, "");
function triggersOf(text) {
  const lines = String(text).replace(/\r\n/g, "\n").split("\n").map(strip);
  const jobsAt = lines.findIndex(l => /^["']?jobs["']?[ \t]*:/.test(l));
  const top = jobsAt < 0 ? lines : lines.slice(0, jobsAt);
  const at = top.findIndex(l => /^(?:"on"|'on'|on)[ \t]*:/.test(l));
  if (at < 0) {
    if (top.some(l => /^[ \t]+(?:"on"|'on'|on)[ \t]*:/.test(l))) return { push: true, unsure: "the `on` key is not at column 0", inline: "", block: [] };
    return { push: false, unsure: null, inline: "", block: [] };
  }
  if (top.filter(l => /^(?:"on"|'on'|on)[ \t]*:/.test(l)).length > 1) return { push: true, unsure: "more than one `on` key", inline: "", block: [] };
  const rest = top[at].replace(/^(?:"on"|'on'|on)[ \t]*:/, "").trim();
  if (rest) {
    if (ANCHOR.test(rest)) return { push: true, unsure: "anchor, alias or tag in the `on` value", inline: "", block: [] };
    return /\bpush\b/.test(rest) ? { push: true, unsure: "flow-style or scalar push trigger", inline: "", block: [] } : { push: false, unsure: null, inline: "", block: [] };
  }
  const kids = []; for (const l of top.slice(at + 1)) { if (l.trim() && !/^[ \t]/.test(l)) break; if (l.trim()) kids.push(l); }
  if (!kids.length) return { push: true, unsure: "empty `on` block", inline: "", block: [] };
  if (kids.some(l => /^\t/.test(l) || ANCHOR.test(l.replace(/\$\{\{[^}]*\}\}/g, "")))) return { push: true, unsure: "tab, anchor, alias or tag in the `on` block", inline: "", block: [] };
  const ind = Math.min(...kids.map(l => l.search(/\S/)));
  let push = false, unsure = null, inline = "", block = [];
  for (let i = 0; i < kids.length; i++) {
    const l = kids[i]; if (l.search(/\S/) !== ind) continue;
    const t = l.trim();
    const item = /^-[ \t]+(.*)$/.exec(t);
    if (item) { if (/^["']?push["']?$/.test(item[1].trim()) || /\bpush\b/.test(item[1])) { push = true; unsure = "list-style push trigger"; } continue; }
    const k = /^(["']?)([A-Za-z_][A-Za-z0-9_-]*)\1[ \t]*:(.*)$/.exec(t);
    if (!k) { push = true; unsure = "an `on` entry that cannot be read"; continue; }
    if (k[2] !== "push") continue;
    push = true; inline = k[3].trim();
    for (const b of kids.slice(i + 1)) { if (b.search(/\S/) <= ind) break; block.push(b.trim()); }
  }
  return { push, unsure, inline, block };
}
module.exports = { triggersOf };
