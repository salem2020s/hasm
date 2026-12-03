/**
 * Import-purity checker of the assistance module (UI slice 7a-1, D-370; hardened after review 427-1). Used by `learningAssistantPurity.test.ts` (the repository has no ESLint, so the rule is an
 * automated test that fails the build). The assistance module (`src/learning/**`: engine, tours, lesson content, panel) may READ and highlight but never WRITE.
 *
 * Rules (ALLOWLIST, not a deny list):
 * 1. Every import specifier must be on the allowlist: bare `react` and `@hasm/ui`; a relative path that resolves INSIDE `learning/`; or one of the documented BOUNDARY modules below, and
 *    only the named members listed (`import *`, a default import or an unlisted member fails). `learning/assistant/**` is stricter: only `react` and relative paths inside `learning/assistant/`.
 * 2. `import(...)` and `require(...)` must take a plain string literal (a template, concatenation or variable fails: it could name anything).
 * 3. The transitive graph is walked: every relative import is resolved (extension, `index`, barrels, `export ... from`); a module outside `learning/` is reachable only through a boundary entry.
 * 4. No network, form-submission or dynamic-code identifier appears in code, even aliased or unused (`fetch`, `XMLHttpRequest`, `WebSocket`, `EventSource`, `sendBeacon`, `eval`, `Function(`,
 *    `.submit`, `.requestSubmit`); no `api`/`client` identifier (the auth hook exposes the API client as `api`: a learning file must never touch it); no string-keyed access to a write verb
 *    (`x["post"]`) and no `window[`/`globalThis[`/`self[` computed access.
 * 5. The session is reached only through `useReadOnlyAuth` (can, canAny, identity, companyId); `useAuth`, `AuthContext`, `attachUnsaved`, `discardLocked` and reflection over objects
 *    (`Object.values/entries/keys/getOwn*`, `Reflect`, `Proxy`, `.prototype`) are banned in learning code.
 * 6. Guidance may not press, type into or dispatch on a host control: `.click()`, `dispatchEvent`, `new *Event`, `createEvent`, `execCommand`, and assignments to `.value/.checked/.innerHTML/...`
 *    are banned. ALLOWED DOM API (explicit list): `document.querySelector(All)`, `closest`, `getAttribute`/`setAttribute`/`removeAttribute` of `data-assist-*` marks, `focus`, `scrollIntoView`,
 *    `classList` and `addEventListener`/`removeEventListener` for OBSERVING (focusin, resize).
 * HONEST LIMIT: a static scanner cannot be complete against deliberate obfuscation (for example a computed member key built at run time, or code loaded from a boundary module). Defense in depth:
 * (a) the allowlist keeps every reachable module small and named; (b) `readOnlyAuth` removes the dangerous objects from reach; (c) a runtime test (`assistantNoInteraction.test.tsx`) runs a full
 * procedure and fails if any click, submit or input event reaches a host control; (d) the highlight layer only sets a `data-assist-target` mark (the later overlay must be `pointer-events: none`
 * and never forward events); (e) the code review rule: any change under `src/learning/**` is reviewed against this list.
 */
export interface Violation { file: string; line: number; rule: string; text: string }

/** Documented boundary modules outside `learning/` (path relative to src, no extension) and the members a learning file may import from them. Read-only consumption only. */
export const BOUNDARY: Readonly<Record<string, readonly string[]>> = {
  readOnlyAuth: ["useReadOnlyAuth"],   // `src/readOnlyAuth.ts`: can, canAny, user id + display name, companyId. The full `useAuth` (api client, attachUnsaved, discardLocked, session functions) is NOT reachable
  router: ["navigate", "useRoute"],   // page navigation and the current path (no business mutation)
};
export const BARE_ALLOWED: readonly string[] = ["react", "@hasm/ui"];

const posixDir = (p: string) => (p.includes("/") ? p.slice(0, p.lastIndexOf("/")) : "");
export function normalize(p: string): string {
  const out: string[] = [];
  for (const seg of p.split("/")) { if (seg === "" || seg === ".") continue; if (seg === "..") out.pop(); else out.push(seg); }
  return out.join("/");
}

/** Comments replaced by spaces (strings and templates kept verbatim), line structure kept. */
export function stripComments(src: string): string {
  let out = "", i = 0;
  const n = src.length;
  while (i < n) {
    const c = src[i] as string, d = src[i + 1];
    if (c === "/" && d === "/") { while (i < n && src[i] !== "\n") { out += " "; i++; } }
    else if (c === "/" && d === "*") { while (i < n && !(src[i] === "*" && src[i + 1] === "/")) { out += src[i] === "\n" ? "\n" : " "; i++; } out += "  "; i += 2; }
    else if (c === "\"" || c === "'" || c === "`") {
      const q = c; out += c; i++;
      while (i < n && src[i] !== q) { if (src[i] === "\\") { out += src[i] as string + (src[i + 1] ?? ""); i += 2; continue; } out += src[i]; i++; }
      out += q; i++;
    } else { out += c; i++; }
  }
  return out;
}
/** Strings and templates blanked too: only code remains. */
export function blank(src: string): string {
  const s = stripComments(src);
  let out = "", i = 0;
  while (i < s.length) {
    const c = s[i] as string;
    if (c === "\"" || c === "'" || c === "`") {
      const q = c; out += q; i++;
      while (i < s.length && s[i] !== q) { if (s[i] === "\\") { out += "  "; i += 2; continue; } out += s[i] === "\n" ? "\n" : " "; i++; }
      out += q; i++;
    } else { out += c; i++; }
  }
  return out;
}

interface Import { spec: string; names: string[] | "star" | "default" | "side-effect"; index: number }
function staticImports(code: string): Import[] {
  const out: Import[] = [];
  const re = /\b(import|export)\s+(type\s+)?(?:([\w*${},\s]+?)\s+from\s+)?["']([^"'\n]+)["']/g;
  for (let m = re.exec(code); m; m = re.exec(code)) {
    const kw = m[1], clause = (m[3] ?? "").trim(), spec = m[4] as string;
    if (kw === "export" && !m[3]) continue;     // `export "x"` is not valid; a bare string after export is not a re-export
    let names: Import["names"];
    if (!clause) names = "side-effect";
    else if (clause.includes("*")) names = "star";
    else if (!clause.includes("{")) names = "default";
    else {
      const inner = /\{([^}]*)\}/.exec(clause)?.[1] ?? "";
      names = inner.split(",").map((x) => x.trim().replace(/^type\s+/, "").split(/\s+as\s+/)[0] as string).filter(Boolean);
      if (/^[\w$]+\s*,/.test(clause)) names.push("default");
    }
    out.push({ spec, names, index: m.index });
  }
  return out;
}

const IDENT_RULES: readonly { rule: string; re: RegExp }[] = [
  { rule: "network", re: /\b(fetch|XMLHttpRequest|WebSocket|EventSource|sendBeacon)\b/ },
  { rule: "dynamic-code", re: /\beval\b|\bFunction\s*\(|\bnew\s+Function\b/ },
  { rule: "form-submit", re: /\.\s*(submit|requestSubmit)\b/ },
  { rule: "api-identifier", re: /\b(api|client|apiClient)\b/ },
  { rule: "full-auth", re: /\b(useAuth|AuthContext|AuthProvider|attachUnsaved|discardLocked|adoptEnrolledSession)\b/ },
  // Reflection over objects (could walk any object, including a hook value, to its API client or safeguards).
  { rule: "reflection", re: /\bReflect\b|\bProxy\b|\bObject\s*\.\s*(values|entries|keys|getOwn\w+|getPrototypeOf|setPrototypeOf|defineProperty|defineProperties)\b|\.prototype\b|\b__proto__\b|\bconstructor\s*\[/ },
  // Pressing, typing or dispatching on a host control (review 427-2 M6): guidance may only focus, scroll and mark.
  { rule: "synthetic-input", re: /\.\s*click\s*\(|\bdispatchEvent\b|\bcreateEvent\b|\binitEvent\b|\bexecCommand\b|\bnew\s+\w*Event\b|\.\s*(setRangeText|stepUp|stepDown|showPicker|insertAdjacentHTML)\s*\(|\bdocument\s*\.\s*write\b/ },
  { rule: "value-write", re: /\.\s*(value|checked|selected|innerHTML|outerHTML|textContent|innerText|files|selectedIndex)\s*=(?!=)/ },
  { rule: "global-computed", re: /\b(window|globalThis|self|document)\s*\[/ },
];
const WRITE_KEY = /\[\s*(["'`])\s*(post|put|patch|delete|create|update|save|submit|requestSubmit|approve|remove|api|client|click|dispatchEvent)\w*\s*\1\s*\]/i;

export interface Files { [path: string]: string }

/** Resolves a relative specifier from `from` to an existing file of `files`, or returns the extension-less target path when none exists. */
export function resolveRelative(from: string, spec: string, files: Files): { path: string; exists: boolean } {
  const base = normalize(`${posixDir(from)}/${spec}`);
  for (const cand of [base, `${base}.ts`, `${base}.tsx`, `${base}/index.ts`, `${base}/index.tsx`]) if (cand in files) return { path: cand, exists: true };
  return { path: base, exists: false };
}

/**
 * Checks every file below `learning/` (the caller passes the non-test source files, paths relative to src, posix). Boundary modules (outside learning/) are not walked: they are the documented,
 * member-restricted allowlist above.
 */
export function scanProject(files: Files, learningDir = "learning"): Violation[] {
  const out: Violation[] = [];
  const assistantDir = `${learningDir}/assistant`;
  const inside = (p: string, dir: string) => p === dir || p.startsWith(`${dir}/`);
  const seen = new Set<string>();
  const queue = Object.keys(files).filter((f) => inside(f, learningDir));
  while (queue.length) {
    const file = queue.shift() as string;
    if (seen.has(file)) continue;
    seen.add(file);
    const src = files[file] as string;
    const text = stripComments(src);
    const code = blank(src);
    const lineOf = (idx: number) => text.slice(0, idx).split("\n").length;
    const add = (rule: string, index: number, t: string) => out.push({ file, line: lineOf(index), rule, text: t });
    const strict = inside(file, assistantDir);

    for (const imp of staticImports(text)) {
      const { spec } = imp;
      if (!spec.startsWith(".")) {
        const ok = strict ? spec === "react" : BARE_ALLOWED.includes(spec);
        if (!ok) add("import-not-allowed", imp.index, spec);
        continue;
      }
      const r = resolveRelative(file, spec, files);
      if (inside(r.path, learningDir)) {
        if (strict && !inside(r.path, assistantDir)) add("import-not-allowed", imp.index, spec);
        if (r.exists) { if (!seen.has(r.path)) queue.push(r.path); } else add("unresolved-import", imp.index, spec);
        continue;
      }
      const allowed = BOUNDARY[r.path];
      if (strict || !allowed) { add("import-not-allowed", imp.index, spec); continue; }
      if (!Array.isArray(imp.names) || imp.names.some((n) => !allowed.includes(n))) add("boundary-member", imp.index, `${spec}: ${Array.isArray(imp.names) ? imp.names.join(",") : imp.names}`);
    }
    const dyn = /\b(import|require)\s*\(/g;
    for (let m = dyn.exec(text); m; m = dyn.exec(text)) {
      const arg = text.slice(m.index + m[0].length - 1);
      const mm = /^\(\s*(["'])([^"'\\\n`]*)\1\s*\)/.exec(arg);
      if (!mm) { add("dynamic-import-argument", m.index, m[0]); continue; }
      const spec = mm[2] as string;
      if (!spec.startsWith(".")) { if (!(strict ? spec === "react" : BARE_ALLOWED.includes(spec))) add("import-not-allowed", m.index, spec); continue; }
      const r = resolveRelative(file, spec, files);
      if (inside(r.path, learningDir)) { if (strict && !inside(r.path, assistantDir)) add("import-not-allowed", m.index, spec); if (r.exists) { if (!seen.has(r.path)) queue.push(r.path); } else add("unresolved-import", m.index, spec); }
      else add("import-not-allowed", m.index, spec);   // a dynamic import of a boundary module is not needed and not allowed
    }
    for (const rule of IDENT_RULES) {
      const re = new RegExp(rule.re.source, "g");
      for (let m = re.exec(code); m; m = re.exec(code)) add(rule.rule, m.index, m[0]);
    }
    const wk = new RegExp(WRITE_KEY.source, "gi");
    for (let m = wk.exec(text); m; m = wk.exec(text)) add("string-keyed-write", m.index, m[0]);
  }
  return out;
}

/** Single-file convenience used by the scanner self-tests (the file is placed in `learning/` of a one-file project). */
export function scanSource(file: string, src: string, extra: Files = {}): Violation[] {
  return scanProject({ ...extra, [file]: src });
}
