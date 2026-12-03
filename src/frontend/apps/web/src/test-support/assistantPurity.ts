/**
 * Import-purity scanner of the assistance module (UI slice 7a-1, D-369). Used by the automated test `purity.test.ts` (this repository has no ESLint, so the rule is a test that fails the build).
 * The assistance module (`src/learning/**`, which includes the engine, the tours and the lesson content) may READ and highlight but never WRITE: it must not import the API client, any
 * business screen or form controller, or any module that submits; it must not call network or form-submission primitives. Test and fixture files are excluded by the caller.
 */
export interface Violation { file: string; line: number; rule: string; text: string }

/** Import specifiers an assistance file must never reference (after stripping quotes). Type-only imports are NOT exempt: a mutation client's types have no business here either. */
const FORBIDDEN_SPECIFIER: readonly { rule: string; test: (s: string) => boolean }[] = [
  { rule: "api-client", test: (s) => s === "@hasm/api-client" || s.startsWith("@hasm/api-client/") },
  { rule: "api-module", test: (s) => /(^|\/)(api|apiClient|client|http)(\.tsx?)?$/.test(s) },
  { rule: "business-screen", test: (s) => /^(\.\.\/)+(screens|pages|forms|journal|Journal|accounts|Accounts|ledger|inventory|commercial|stock|cash)[A-Za-z]*(\/|$)/.test(s) || /^\.\.\/(Journal|ChartOfAccounts|Accounts|CommercialDocuments|StockDocuments|LedgerReports|Cash[A-Za-z]*|Inventory[A-Za-z]*)(\.tsx?)?$/.test(s) },
  { rule: "auth-session-mutation", test: (s) => /(^|\/)(unsaved|session|useApi)(\.tsx?)?$/.test(s) && s.startsWith("..") },
];
/** Calls that submit or send (matched on code with strings and comments blanked). */
const FORBIDDEN_CALL: readonly { rule: string; re: RegExp }[] = [
  { rule: "network", re: /\b(fetch|XMLHttpRequest|WebSocket|EventSource)\s*\(/ },
  { rule: "beacon", re: /\bsendBeacon\s*\(/ },
  { rule: "form-submit", re: /\.(submit|requestSubmit)\s*\(/ },
  { rule: "api-write", re: /\b(api|client)\s*\.\s*(post|put|patch|delete|create|update|save|submit|approve|post[A-Z]\w*|remove)\w*\s*\(/ },
];

/** Replaces comments and string/template contents with spaces, keeping line structure, so only code is matched. Import specifiers are read separately from the original text. */
export function blank(src: string): string {
  let out = "", i = 0;
  const n = src.length;
  while (i < n) {
    const c = src[i] as string, d = src[i + 1];
    if (c === "/" && d === "/") { while (i < n && src[i] !== "\n") { out += " "; i++; } }
    else if (c === "/" && d === "*") { while (i < n && !(src[i] === "*" && src[i + 1] === "/")) { out += src[i] === "\n" ? "\n" : " "; i++; } out += "  "; i += 2; }
    else if (c === "\"" || c === "'" || c === "`") {
      const q = c; out += q; i++;
      while (i < n && src[i] !== q) { if (src[i] === "\\") { out += "  "; i += 2; continue; } out += src[i] === "\n" ? "\n" : " "; i++; }
      out += q; i++;
    } else { out += c; i++; }
  }
  return out;
}

const SPECIFIER_RES = [
  /\bimport\s+(?:type\s+)?(?:[\w*${},\s]+?\s+from\s+)?["']([^"']+)["']/g,
  /\bexport\s+(?:type\s+)?(?:\*|\{[^}]*\})\s*(?:as\s+\w+\s*)?from\s+["']([^"']+)["']/g,
  /\bimport\s*\(\s*["']([^"']+)["']\s*\)/g,
  /\brequire\s*\(\s*["']([^"']+)["']\s*\)/g,
];

export function scanSource(file: string, src: string): Violation[] {
  const out: Violation[] = [];
  const lineOf = (idx: number) => src.slice(0, idx).split("\n").length;
  const noComments = src.replace(/\/\*[\s\S]*?\*\//g, (m) => m.replace(/[^\n]/g, " ")).replace(/(^|[^:"'`])\/\/[^\n]*/g, (m, p) => p + " ".repeat(m.length - p.length));
  for (const re of SPECIFIER_RES) {
    re.lastIndex = 0;
    for (let m = re.exec(noComments); m; m = re.exec(noComments)) {
      const spec = m[1] as string;
      for (const f of FORBIDDEN_SPECIFIER) if (f.test(spec)) out.push({ file, line: lineOf(m.index), rule: f.rule, text: m[0] });
    }
  }
  const code = blank(src);
  for (const f of FORBIDDEN_CALL) {
    const re = new RegExp(f.re.source, "g");
    for (let m = re.exec(code); m; m = re.exec(code)) out.push({ file, line: lineOf(m.index), rule: f.rule, text: m[0] });
  }
  return out;
}
