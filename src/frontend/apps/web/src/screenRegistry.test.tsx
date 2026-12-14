import { describe, expect, it } from "vitest";
import { catalog } from "./messages";
import { createCommandRegistry, isAccessGranted, NAVIGATION_COMMANDS, PILOT_COMMANDS, FILE_COMMANDS, SCREEN_COMMANDS } from "./commands";
import { makeCtx } from "./commands/testKit";
import { REGISTERED_SCREENS, registeredCommands, registeredLauncherMap, registeredMenuItems, registeredRoutes, screenAllowed, ScreenRegistrationError, validateScreens, type RegisteredScreen } from "./screenRegistry";
import { ROUTES } from "./App";

const cat: { ar: Record<string, string>; en: Record<string, string> } = { ar: { ...catalog.ar, "t.sample": "شاشة تجريبية" }, en: { ...catalog.en, "t.sample": "Sample screen" } };
const sample = (over: Partial<RegisteredScreen> = {}): RegisteredScreen => ({
  path: "/accounting/sample-report", access: { anyScope: "company.sample.view" }, width: "operational", element: null, labelKey: "t.sample", menu: "accounting",
  commandOrder: 1000, launcher: { reportId: "sample-report" }, ...over,
});
const existing = new Set(ROUTES.map((r) => r.path));
const probe = (perms: string[], scoped: string[] = perms, admin = false) => ({ can: (p: string) => perms.includes(p), canAny: (p: string) => scoped.includes(p), user: { isIdentityAdministrator: admin } });

describe("screen registry (SP-3)", () => {
  it("is valid as shipped and adds nothing to the route table", () => {
    expect(() => validateScreens(REGISTERED_SCREENS, new Set(), catalog)).not.toThrow();
    expect(registeredRoutes()).toEqual(REGISTERED_SCREENS.map((s) => expect.objectContaining({ path: s.path })));
  });

  it("derives the route, with width and the single access rule, for a sample entry", () => {
    expect(registeredRoutes([sample()])).toEqual([{ path: "/accounting/sample-report", element: null, width: "operational", anyScope: "company.sample.view" }]);
    expect(registeredRoutes([sample({ access: { centralAdmin: true }, width: undefined })])[0]).toEqual({ path: "/accounting/sample-report", element: null, centralAdmin: true });
  });

  it("menu entries follow the route gate exactly, per group, with the translated label in both languages", () => {
    const s = sample();
    expect(registeredMenuItems("accounting", probe([], ["company.sample.view"]), (k) => cat.en[k]!, [s])).toEqual([{ id: s.path, label: "Sample screen" }]);
    expect(registeredMenuItems("accounting", probe([], ["company.sample.view"]), (k) => cat.ar[k]!, [s])[0]?.label).toBe("شاشة تجريبية");
    expect(registeredMenuItems("accounting", probe([]), (k) => k, [s])).toEqual([]);
    expect(registeredMenuItems("company", probe([], ["company.sample.view"]), (k) => k, [s])).toEqual([]);
    for (const rule of [{ permission: "p" }, { anyOf: ["p", "q"] }, { anyScope: "p" }, { centralAdmin: true }]) for (const perms of [[], ["p"], ["q"]]) for (const admin of [false, true]) {
      const auth = probe(perms, perms, admin);
      expect(screenAllowed(rule, auth)).toBe(isAccessGranted(rule, makeCtx({ perms, anyScope: perms, admin })));
    }
  });

  it("command and launcher derivations register through the real command registry (labels in both catalogs, no clash)", () => {
    const registry = createCommandRegistry([...PILOT_COMMANDS, ...FILE_COMMANDS, ...SCREEN_COMMANDS, ...registeredCommands([sample()])], cat);
    expect(registry.get("go.accounting-sample-report")?.effect).toEqual({ type: "navigate", path: "/accounting/sample-report" });
    expect(registeredLauncherMap([sample()])).toEqual({ "sample-report": "/accounting/sample-report" });
    expect(NAVIGATION_COMMANDS.every((c) => c.order < 1000)).toBe(true);
  });

  it("rejects bad registrations", () => {
    const fails = (s: RegisteredScreen[], re: RegExp) => expect(() => validateScreens(s, existing, cat)).toThrow(re);
    fails([sample({ path: "/accounting/journal" })], /already registered/);
    fails([sample(), sample()], /already registered/);
    fails([sample({ path: "/elsewhere/x" })], /plain route/);
    fails([sample({ path: "/accounting/a?x=1" })], /plain route/);
    fails([sample({ access: {} })], /exactly one access rule/);
    fails([sample({ access: { permission: "a", anyScope: "b" } })], /exactly one access rule/);
    fails([sample({ commandOrder: 10 })], /commandOrder/);
    fails([sample(), sample({ path: "/accounting/other" })], /commandOrder is already used/);
    fails([sample({ labelKey: "no.such.key" })], /missing in ar/);
    fails([sample(), sample({ path: "/accounting/other", commandOrder: 1001 })], /launcher/);
    expect(ScreenRegistrationError.name).toBe("ScreenRegistrationError");
  });
});
