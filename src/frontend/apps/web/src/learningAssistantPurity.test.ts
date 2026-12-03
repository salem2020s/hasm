import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { scanProject, type Files } from "./test-support/assistantPurity";

/**
 * UI slice 7a-1 import-purity rule (the repository has no ESLint, so the rule is an automated test that fails the build): the assistance module (`src/learning/**`) uses an import ALLOWLIST,
 * accepts only literal dynamic imports, walks the transitive graph and bans network/submit/api identifiers. It may read, explain and highlight; it can never save, submit or post a document.
 * Rules and the documented residual limit: `test-support/assistantPurity.ts`.
 */
const SRC = join(process.cwd(), "src");   // vitest runs from apps/web
const isTest = (f: string) => /\.test\.tsx?$/.test(f);

function walk(dir: string): string[] {
  return readdirSync(dir).flatMap((n) => { const p = join(dir, n); return statSync(p).isDirectory() ? walk(p) : /\.tsx?$/.test(n) && !isTest(n) ? [p] : []; });
}
const rel = (f: string) => relative(SRC, f).replace(/\\/g, "/");

describe("assistance module import purity (slice 7a-1)", () => {
  const files: Files = Object.fromEntries(walk(join(SRC, "learning")).map((f) => [rel(f), readFileSync(f, "utf8")]));
  it("scans the real module (engine, session, host, tours, lessons)", () => {
    for (const must of ["learning/assistant/events.ts", "learning/assistant/procedure.ts", "learning/assistant/session.ts", "learning/assistant/GuidedHost.tsx", "learning/AssistancePanel.tsx", "learning/tours/journal.ts"]) expect(Object.keys(files)).toContain(must);
  });
  it("the real module passes every rule (allowlist, literal dynamic imports, transitive graph, banned identifiers)", () => {
    expect(scanProject(files)).toEqual([]);
  });
  it("business screens may import ONLY the event bus module of the assistant", () => {
    const bad: string[] = [];
    for (const f of walk(SRC)) {
      const r = rel(f);
      if (r.startsWith("learning/") || r.startsWith("test-support/") || r.startsWith("fixtures/")) continue;
      const src = readFileSync(f, "utf8");
      for (const m of src.matchAll(/(?:from|import\()\s*["']([^"']*learning\/assistant\/[^"']*)["']/g)) if (!/learning\/assistant\/events$/.test(m[1] as string)) bad.push(`${r}: ${m[1]}`);
    }
    expect(bad).toEqual([]);
  });
});

/** Each review-427 bypass, and the original forms, must FAIL the scan (the scanner is not vacuous). */
describe("the scanner fails under mutation", () => {
  const rules = (src: string, extra: Files = {}, file = "learning/x.ts") => scanProject({ ...extra, [file]: src }).map((v) => v.rule);
  const strictRules = (src: string, extra: Files = {}) => rules(src, extra, "learning/assistant/x.ts");

  it("bypass 1: template-literal dynamic import", () => { expect(rules("const m = await import(`@hasm/api-${'client'}`);")).toContain("dynamic-import-argument"); });
  it("bypass 2: concatenated and variable dynamic imports and require", () => {
    expect(rules('const m = await import("@hasm/api-" + "client");')).toContain("dynamic-import-argument");
    expect(rules("const n = 'x'; await import(n);")).toContain("dynamic-import-argument");
    expect(rules("const r = require(name);")).toContain("dynamic-import-argument");
  });
  it("bypass 3: a module OUTSIDE learning/ that imports the client, reached by a relative import", () => {
    expect(rules('import { call } from "../helper";', { "helper.ts": 'import { ApiClient } from "@hasm/api-client"; export const call = 1;' })).toContain("import-not-allowed");
    expect(rules('export * from "../helper";', { "helper.ts": "export const call = 1;" })).toContain("import-not-allowed");
  });
  it("bypass 4: a screen that is not on any name list", () => {
    expect(rules('import { Anything } from "../Invoices";')).toContain("import-not-allowed");
    expect(rules('import { Anything } from "../screens/Whatever";')).toContain("import-not-allowed");
    expect(rules('import { x } from "some-npm-package";')).toContain("import-not-allowed");
  });
  it("bypass 5: string-keyed write access", () => {
    expect(rules('const r = await auth["api"]["post"]("/x");')).toContain("string-keyed-write");
    expect(rules("x['update'](1);")).toContain("string-keyed-write");
  });
  it("bypass 6: aliased or indirect fetch", () => {
    expect(rules("const f = fetch; f('/x');")).toContain("network");
    expect(rules("window.fetch('/x');")).toContain("network");
    expect(rules("const g = globalThis; g['fe' + 'tch']('/x'); globalThis['fetch']('/x');")).toContain("global-computed");
    expect(rules("new XMLHttpRequest();")).toContain("network");
    expect(rules("eval('1');")).toContain("dynamic-code");
  });
  it("bypass 7: the full auth hook, its api, attachUnsaved(null), discardLocked() and unlisted members", () => {
    expect(rules('import { useAuth } from "../auth";')).toContain("import-not-allowed");
    expect(rules('import { useReadOnlyAuth } from "../readOnlyAuth";\nconst { api } = useReadOnlyAuth();')).toContain("api-identifier");
    expect(rules('import { useReadOnlyAuth } from "../readOnlyAuth";')).toEqual([]);
    expect(rules('import { AuthProvider } from "../auth";')).toContain("import-not-allowed");
    expect(rules('import { useReadOnlyAuth, other } from "../readOnlyAuth";')).toContain("boundary-member");
    expect(rules('import * as a from "../readOnlyAuth";')).toContain("boundary-member");
    expect(rules("useAuth().attachUnsaved(null);")).toContain("full-auth");
    expect(rules("auth.attachUnsaved(null);")).toContain("full-auth");
    expect(rules("await auth.discardLocked();")).toContain("full-auth");
  });
  it("bypass 7b: reflection over an object to reach hidden members", () => {
    for (const s of ["Object.values(auth).find((v) => v && v.get);", "Object.entries(auth);", "Object.keys(auth);", "Object.getOwnPropertyNames(auth);", "Reflect.get(auth, k);", "Reflect.ownKeys(auth);", "new Proxy(a, {});", "a.constructor['x'];", "Foo.prototype.click.call(b);"])
      expect(rules(s), s).toContain("reflection");
  });
  it("M6: pressing, typing or dispatching on host controls fails", () => {
    for (const s of ["btn.click();", "el?.click ();", "el.dispatchEvent(e);", "new MouseEvent('click');", "new KeyboardEvent('keydown');", "new Event('submit');", "new CustomEvent('x');", "document.createEvent('x');", "document.execCommand('insertText');", "HTMLElement.prototype.click.call(b);", "f.requestSubmit();", "f.submit();", "b['click']();", "el['dispatchEvent'](e);"])
      expect(rules(s), s).not.toEqual([]);
    for (const s of ["input.value = 'x';", "box.checked = true;", "el.innerHTML = 'x';", "el.textContent = 'x';"]) expect(rules(s), s).toContain("value-write");
  });
  it("M6: the explicit allowed DOM API passes (focus, scroll, marks, observation, comparison)", () => {
    expect(rules("el.focus(); el.scrollIntoView(); el.setAttribute('data-assist-target', ''); el.removeAttribute('data-assist-target'); el.classList.add('x'); document.addEventListener('focusin', h); if (a.value === b) {}")).toEqual([]);
  });
  it("bypass 8: a barrel re-export that reaches a forbidden module is followed", () => {
    const files: Files = { "learning/barrel.ts": 'export * from "./deep";', "learning/deep.ts": 'import { ApiClient } from "@hasm/api-client"; export const a = 1;' };
    expect(scanProject({ ...files, "learning/x.ts": 'export * from "./barrel";' }).map((v) => v.rule)).toContain("import-not-allowed");
  });
  it("the original forms still fail", () => {
    for (const s of ['import { ApiClient } from "@hasm/api-client";', 'import type { Journal } from "@hasm/api-client";', 'export { x } from "@hasm/api-client";', 'const m = await import("@hasm/api-client");', 'const m = require("@hasm/api-client/dist");'])
      expect(rules(s)).toContain("import-not-allowed");
    expect(rules("form.requestSubmit();")).toContain("form-submit");
    expect(rules("form.submit();")).toContain("form-submit");
    expect(rules("navigator.sendBeacon('/x');")).toContain("network");
  });
  it("the assistant folder is stricter: only react and its own files", () => {
    expect(strictRules('import { useI18n } from "@hasm/ui";')).toContain("import-not-allowed");
    expect(strictRules('import { useReadOnlyAuth } from "../../readOnlyAuth";')).toContain("import-not-allowed");
    expect(strictRules('import { x } from "../types";', { "learning/types.ts": "export const x = 1;" })).toContain("import-not-allowed");
    expect(strictRules('import { useState } from "react";\nimport { y } from "./y";', { "learning/assistant/y.ts": "export const y = 1;" })).toEqual([]);
  });
  it("unresolvable relative imports fail, literal ones and harmless code pass; comments and strings are ignored", () => {
    expect(rules('import { z } from "./missing";')).toContain("unresolved-import");
    expect(rules('const m = await import("./ok");', { "learning/ok.ts": "export const q = 1;" })).toEqual([]);
    expect(rules('// import { ApiClient } from "@hasm/api-client";\nconst a = 1;')).toEqual([]);
    expect(rules('/* fetch("/x") */ const t = "fetch(\'x\') and form.submit() and api";')).toEqual([]);
    expect(rules('import { useI18n } from "@hasm/ui";\nimport { useReadOnlyAuth } from "../readOnlyAuth";\nimport { navigate, useRoute } from "../router";')).toEqual([]);
  });
});
