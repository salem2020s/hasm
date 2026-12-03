import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { scanSource } from "./test-support/assistantPurity";

/**
 * UI slice 7a-1 import-purity rule (the repository has no ESLint, so the rule is an automated test that fails the build): the assistance module (`src/learning/**` and its tour/lesson/engine
 * files) imports NO mutation client and calls no network or submit primitive. It may read, explain and highlight; it can never save, submit or post a business document.
 */
const SRC = join(process.cwd(), "src");   // vitest runs from apps/web
const ROOT = join(SRC, "learning");
const isTest = (f: string) => /\.test\.tsx?$/.test(f);

function walk(dir: string): string[] {
  return readdirSync(dir).flatMap((n) => { const p = join(dir, n); return statSync(p).isDirectory() ? walk(p) : /\.tsx?$/.test(n) && !isTest(n) ? [p] : []; });
}

describe("assistance module import purity (slice 7a-1)", () => {
  const files = walk(ROOT);
  it("scans the real module (engine, session, host, tours, lessons)", () => {
    const rel = files.map((f) => relative(ROOT, f).replace(/\\/g, "/"));
    for (const must of ["assistant/events.ts", "assistant/procedure.ts", "assistant/session.ts", "assistant/GuidedHost.tsx", "AssistancePanel.tsx", "tours/journal.ts"]) expect(rel).toContain(must);
  });
  it("no file imports a mutation client, a business screen or a submit primitive", () => {
    const violations = files.flatMap((f) => scanSource(relative(SRC, f), readFileSync(f, "utf8")));
    expect(violations).toEqual([]);
  });
  it("business screens may import ONLY the event bus module of the assistant", () => {
    // Producers (journal controller, slice 7b) publish through ./learning/assistant/events; the engine, session and procedures stay behind the lazy chunk.
    const bad: string[] = [];
    for (const f of walk(SRC)) {
      const rel = relative(SRC, f).replace(/\\/g, "/");
      if (rel.startsWith("learning/") || isTest(rel) || rel.startsWith("test-support/") || rel.startsWith("fixtures/")) continue;
      const src = readFileSync(f, "utf8");
      for (const m of src.matchAll(/(?:from|import\()\s*["']([^"']*learning\/assistant\/[^"']*)["']/g)) if (!/learning\/assistant\/events$/.test(m[1] as string)) bad.push(`${rel}: ${m[1]}`);
    }
    expect(bad).toEqual([]);
  });
});

describe("the scanner itself fails under mutation (it is not vacuous)", () => {
  const bad = (src: string) => scanSource("x.ts", src).map((v) => v.rule);
  it("flags the API client in every import form", () => {
    expect(bad('import { ApiClient } from "@hasm/api-client";')).toContain("api-client");
    expect(bad('import type { Journal } from "@hasm/api-client";')).toContain("api-client");
    expect(bad('export { x } from "@hasm/api-client";')).toContain("api-client");
    expect(bad('const m = await import("@hasm/api-client");')).toContain("api-client");
    expect(bad('const m = require("@hasm/api-client/dist");')).toContain("api-client");
    expect(bad('import * as a from "../api";')).toContain("api-module");
  });
  it("flags business screens and submit/network calls", () => {
    expect(bad('import { Journal } from "../Journal";')).toContain("business-screen");
    expect(bad("form.requestSubmit();")).toContain("form-submit");
    expect(bad("form.submit();")).toContain("form-submit");
    expect(bad("await fetch('/api/v1/x', { method: 'POST' });")).toContain("network");
    expect(bad("navigator.sendBeacon('/x');")).toContain("beacon");
    expect(bad("await api.postJournal(x);")).toContain("api-write");
    expect(bad("await client.update(x);")).toContain("api-write");
  });
  it("ignores comments and strings, accepts harmless imports", () => {
    expect(bad('// import { ApiClient } from "@hasm/api-client";\nconst a = 1;')).toEqual([]);
    expect(bad('/* fetch("/x") */ const t = "fetch(\'x\') and form.submit()";')).toEqual([]);
    expect(bad('import { useI18n } from "@hasm/ui";\nimport { x } from "./events";\nimport { useAuth } from "../auth";')).toEqual([]);
  });
});
