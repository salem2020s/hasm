import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it, vi } from "vitest";
import { catalog } from "../messages";
import { readRoutes } from "../screenHarness";
import { COMMAND_MENUS, isAccessGranted, MENU_LABEL_KEYS, REASON_MESSAGE_KEYS, commandContextFromAuth, createCommandRegistry, executeCommand, listCommands, NAVIGATION_COMMANDS, PILOT_COMMANDS } from "./index";
import { makeCtx, makePorts } from "./testKit";

const registry = createCommandRegistry(PILOT_COMMANDS, catalog);
const routes = readRoutes();
const appSource = readFileSync(join(__dirname, "..", "App.tsx"), "utf8");
/** The real gate of App.tsx (the expression between `: ` and ` ? <Banner kind="error" testId="forbidden">`), pinned and executed, not retyped. */
const PINNED_GATE = '(def.permission && !auth.can(def.permission)) || (def.anyOf && !def.anyOf.some((p) => auth.can(p))) || (def.anyScope && !auth.canAny(def.anyScope)) || (def.centralAdmin && !auth.user?.isIdentityAdministrator)';
// The gate is followed either by the plain forbidden banner or, for a document opened through a Notification Center link (NC-S5), by the neutral unavailable page of that link first.
const gateLine = /^\s*: (\(def\.permission.*?) \? (?:\(linked \? <LinkedDocumentUnavailable base=\{linked\.base\} \/> : )?<Banner kind="error" testId="forbidden">/m.exec(appSource)?.[1];
const appGate = new Function("def", "auth", `return !!(${gateLine});`) as (def: object, auth: object) => boolean;
const ARABIC = /[؀-ۿ]/;

describe("route gate pinned", () => {
  it("App.tsx still contains exactly the pinned gate expression (a change fails here and forces a review of the registry gate)", () => {
    expect(gateLine).toBe(PINNED_GATE);
  });
  it("registry gate equals the real App.tsx gate for all combinations of every condition including centralAdmin", () => {
    const perms = ["p.one", "p.two", "p.three", "p.scope"];
    let rows = 0;
    for (const rule of [{ permission: "p.one" }, { anyOf: ["p.two", "p.three"] }, { anyScope: "p.scope" }, { centralAdmin: true }, { permission: "p.one", anyOf: ["p.two", "p.three"], anyScope: "p.scope", centralAdmin: true }, {}])
      for (let m = 0; m < 16; m++) for (let s = 0; s < 16; s++) for (const admin of [false, true]) {
        const company = perms.filter((_, i) => m & (1 << i));
        const scoped = [...company, ...perms.filter((_, i) => s & (1 << i))];
        const ctx = makeCtx({ perms: company, anyScope: scoped, admin });
        const forbidden = appGate(rule, { can: ctx.permissions.can, canAny: ctx.permissions.canAny, user: { isIdentityAdministrator: admin } });
        expect(isAccessGranted(rule, ctx), JSON.stringify({ rule, company, scoped, admin })).toBe(!forbidden);
        rows++;
      }
    expect(rows).toBe(6 * 16 * 16 * 2);
  });
});

describe("pilot set", () => {
  it("registers (ids, labels, aliases, catalog keys all validate) with the expected ids", () => {
    expect(registry.commands.map((c) => c.id)).toEqual(["go.dashboard", "go.journal", "go.accounts", "go.items", "go.reports", "view.calculator", "view.info", "view.learning", "view.status", "view.preferences", ...NAVIGATION_COMMANDS.map((c) => c.id)]);
  });

  it("is read-only by construction: navigation paths are existing routes, other effects are existing View actions", () => {
    const known = new Set(["/", ...routes.map((r) => r.path)]);
    for (const c of registry.commands) {
      if (c.effect.type === "navigate") expect(known.has(c.effect.path), c.id).toBe(true);
      else expect(["calculator", "info", "learning", "status", "preferences"]).toContain(c.effect.action);
    }
  });

  it("access rule of every navigation command equals its row of the route table, and the label equals the sidebar label", () => {
    for (const c of registry.commands.filter((x) => x.effect.type === "navigate")) {
      const path = (c.effect as { path: string }).path;
      if (path === "/") { expect(c.access).toEqual({}); continue; }
      const row = routes.find((r) => r.path === path)!;
      expect(row, c.id).toBeDefined();
      expect({ permission: c.access.permission, anyOf: c.access.anyOf, anyScope: c.access.anyScope, centralAdmin: c.access.centralAdmin }, c.id)
        .toEqual({ permission: row.permission, anyOf: row.anyOf, anyScope: row.anyScope, centralAdmin: row.centralAdmin });
      expect(appSource, `${c.id} sidebar label`).toContain(`id: "${path}", label: t("${c.labelKey}")`);
    }
    expect(appSource).toContain('{ id: "/", label: t("nav.home"');
  });

  it("registry gate agrees with the App.tsx route gate for every permission set of the pilot routes (exhaustive)", () => {
    const navs = registry.commands.filter((c) => c.effect.type === "navigate" && c.effect.path !== "/" && !NAVIGATION_COMMANDS.some((n) => n.id === c.id));   // the four pilot routes; the R5-3c commands are covered one by one below
    const perms = [...new Set(navs.flatMap((c) => [c.access.permission, c.access.anyScope, ...(c.access.anyOf ?? [])]).filter((p): p is string => !!p))];
    expect(perms.length).toBe(4);
    let rows = 0;
    for (let m = 0; m < 1 << perms.length; m++) for (let s = 0; s < 1 << perms.length; s++) {
      const company = perms.filter((_, i) => m & (1 << i));
      const scoped = [...company, ...perms.filter((_, i) => s & (1 << i))];      // company-wide grants are also held "in any scope"
      const ctx = makeCtx({ perms: company, anyScope: scoped });
      const shown = new Set(listCommands(registry, ctx, "go").map((l) => l.id));
      for (const c of navs) {
        const path = (c.effect as { path: string }).path;
        const def = routes.find((r) => r.path === path)!;
        const forbidden = appGate(def, { can: ctx.permissions.can, canAny: ctx.permissions.canAny, user: { isIdentityAdministrator: false } });
        expect(shown.has(c.id), `${c.id} ${company} / ${scoped}`).toBe(!forbidden);
        const r = executeCommand(registry, c.id, ctx, makePorts("now").ports);
        expect(r.kind, c.id).toBe(forbidden ? "refused-permission" : "executed");
        rows++;
      }
    }
    expect(rows).toBe(256 * 4);
  });

  it("every R5-3c navigation command is offered only with its own permission (alone), absent without it, and runs navigation only", () => {
    const admin = (c: (typeof NAVIGATION_COMMANDS)[number]) => c.access.centralAdmin === true;
    for (const c of NAVIGATION_COMMANDS) {
      const need = c.access.permission ?? c.access.anyScope ?? c.access.anyOf?.[0];
      const withIt = makeCtx({ perms: need && !c.access.anyScope ? [need] : [], anyScope: need ? [need] : [], admin: admin(c) });
      expect(listCommands(registry, withIt, "go").some((l) => l.id === c.id && l.available), `${c.id} offered`).toBe(true);
      const r = makePorts("now");
      expect(executeCommand(registry, c.id, withIt, r.ports).kind, c.id).toBe("executed");
      expect(r.navigated, c.id).toEqual([[(c.effect as { path: string }).path]]);
      const without = makeCtx({});
      expect(listCommands(registry, without, "go").some((l) => l.id === c.id), `${c.id} absent without permission`).toBe(false);
      expect(executeCommand(registry, c.id, without, makePorts("now").ports).kind, c.id).toBe("refused-permission");
    }
    expect(NAVIGATION_COMMANDS.length).toBe(35);                 // every sidebar leaf except the five Go-menu routes and Imports; a new sidebar screen adds a row here on purpose
  });

  it("the dashboard is always available to a signed-in session; View commands need their capability, never a company permission", () => {
    const l = listCommands(registry, makeCtx());
    expect(l.filter((x) => x.menu === "go").map((x) => x.id)).toEqual(["go.dashboard"]);
    expect(l.filter((x) => x.menu === "view").every((x) => !x.available)).toBe(true);
    const all = listCommands(registry, makeCtx({ caps: ["view.calculator", "view.info", "view.learning", "view.status", "view.preferences"] }), "view");
    expect(all.map((x) => [x.id, x.available])).toEqual([["view.calculator", true], ["view.info", true], ["view.learning", true], ["view.status", true], ["view.preferences", true]]);
  });

  it("runs the five View commands through the matching handler only", () => {
    const calls: string[] = [];
    const view = { calculator: () => calls.push("calculator"), info: () => calls.push("info"), learning: () => calls.push("learning"), status: () => calls.push("status"), preferences: () => calls.push("preferences") };
    const ctx = makeCtx({ caps: ["view.calculator", "view.info", "view.learning", "view.status", "view.preferences"] });
    for (const id of ["view.calculator", "view.info", "view.learning", "view.status", "view.preferences"]) {
      const before = calls.length;
      expect(executeCommand(registry, id, ctx, makePorts("never", view).ports).kind).toBe("executed");
      expect(calls.length).toBe(before + 1);
      expect(calls[calls.length - 1]).toBe(id.slice(5));
    }
  });
});

describe("message catalog: Arabic RTL and English LTR parity", () => {
  const keys = [...new Set([
    ...registry.commands.flatMap((c) => [c.labelKey, ...(c.aliasKeys ?? [])]),
    ...COMMAND_MENUS.map((m) => MENU_LABEL_KEYS[m]),
    ...Object.values(REASON_MESSAGE_KEYS),
  ])];

  it("every key exists, is non-empty and differs from the key, in both languages", () => {
    expect(keys.length).toBeGreaterThanOrEqual(17);
    for (const k of keys) for (const lang of ["ar", "en"] as const) {
      const v = catalog[lang][k];
      expect(v?.trim(), `${lang} ${k}`).toBeTruthy();
      expect(v, `${lang} ${k}`).not.toBe(k);
    }
  });

  it("Arabic text is Arabic script and English text has no Arabic letters (no mixed-up languages)", () => {
    for (const k of keys) {
      expect(ARABIC.test(catalog.ar[k]!), `ar ${k}`).toBe(true);
      expect(ARABIC.test(catalog.en[k]!), `en ${k}`).toBe(false);
    }
  });

  it("the new strings carry no placeholders and the two languages end the same way (sentence punctuation parity)", () => {
    for (const k of Object.values(REASON_MESSAGE_KEYS)) {
      expect(catalog.ar[k]).not.toMatch(/[{}]/);
      expect(catalog.en[k]).not.toMatch(/[{}]/);
      expect(catalog.ar[k]!.endsWith("."), k).toBe(catalog.en[k]!.endsWith("."));
    }
  });

  it("labels are unique per menu in each language (also enforced at registration)", () => {
    for (const lang of ["ar", "en"] as const) for (const menu of COMMAND_MENUS) {
      const labels = registry.commands.filter((c) => c.menu === menu).map((c) => catalog[lang][c.labelKey]!.trim().toLowerCase());
      expect(new Set(labels).size).toBe(labels.length);
    }
  });

  it("no refusal text names a command or a company (nothing to leak)", () => {
    for (const k of Object.values(REASON_MESSAGE_KEYS)) for (const c of registry.commands) for (const lang of ["ar", "en"] as const) expect(catalog[lang][k]).not.toContain(catalog[lang][c.labelKey]!);
  });
});

describe("commandContextFromAuth", () => {
  const auth = (over: Partial<Parameters<typeof commandContextFromAuth>[0]> = {}) => ({
    phase: "ready", user: { isIdentityAdministrator: false }, companyId: "c1", locked: false, shellEpoch: 3,
    can: (p: string) => p === "a", canAny: (p: string) => p === "a" || p === "b", ...over,
  });
  it("reads the existing session and permission state", () => {
    const c = commandContextFromAuth(auth(), { route: "/x", capabilities: ["k"], dirty: true, fiscalPeriodId: "fp" });
    expect(c.session).toEqual({ signedIn: true, locked: false, isIdentityAdministrator: false, epoch: 3 });
    expect(c.company).toEqual({ id: "c1", fiscalPeriodId: "fp" });
    expect(c.screen.route).toBe("/x"); expect(c.screen.dirty).toBe(true); expect(c.screen.capabilities.has("k")).toBe(true);
    expect([c.permissions.can("a"), c.permissions.can("b"), c.permissions.canAny("b")]).toEqual([true, false, true]);
  });
  it("is not signed in before the ready phase or without a user, and reflects the lock and administrator flag", () => {
    for (const phase of ["loading", "unreachable", "anonymous", "mfa", "needCompany", "needEnrolment"]) expect(commandContextFromAuth(auth({ phase }), { route: "/" }).session.signedIn, phase).toBe(false);
    expect(commandContextFromAuth(auth({ user: null }), { route: "/" }).session.signedIn).toBe(false);
    expect(commandContextFromAuth(auth({ locked: true }), { route: "/" }).session.locked).toBe(true);
    expect(commandContextFromAuth(auth({ user: { isIdentityAdministrator: true } }), { route: "/" }).session.isIdentityAdministrator).toBe(true);
    expect(commandContextFromAuth(auth({ companyId: null }), { route: "/" }).company).toEqual({ id: null, fiscalPeriodId: null });
  });
  it("end to end: a locked or signed-out shell refuses every pilot command", () => {
    const spy = vi.fn();
    for (const a of [auth({ locked: true }), auth({ phase: "anonymous" })]) for (const c of registry.commands) {
      const r = executeCommand(registry, c.id, commandContextFromAuth(a, { route: "/", capabilities: ["view.info"] }), { navigate: spy, guard: (f) => f(), view: { info: spy } });
      expect(r.kind).not.toBe("executed");
    }
    expect(spy).not.toHaveBeenCalled();
  });
});
