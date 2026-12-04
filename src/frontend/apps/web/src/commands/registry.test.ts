import { describe, expect, it, vi } from "vitest";
import { CommandRegistryError, REASON_MESSAGE_KEYS, createCommandRegistry, evaluateCommand, executeCommand, isAccessGranted, listCommands, type CommandCatalogs } from "./registry";
import type { CommandDefinition } from "./types";
import { makeCtx, makePorts } from "./testKit";

const catalogs: CommandCatalogs = {
  ar: { "cmd.menu.file": "ملف", "cmd.menu.go": "انتقال", "view.menu": "عرض", "a.l": "ألف", "b.l": "باء", "c.l": "جيم", "a.alias": "اسم بديل", "dup.l": "ألف",
    "cmd.reason.not_authorized": "x", "cmd.reason.unknown": "x", "cmd.reason.unavailable": "x", "cmd.reason.context_changed": "x", "cmd.reason.locked": "x", "cmd.reason.guard_pending": "x" },
  en: { "cmd.menu.file": "File", "cmd.menu.go": "Go", "view.menu": "View", "a.l": "Alpha", "b.l": "Beta", "c.l": "Gamma", "a.alias": "First", "dup.l": "alpha ",
    "cmd.reason.not_authorized": "x", "cmd.reason.unknown": "x", "cmd.reason.unavailable": "x", "cmd.reason.context_changed": "x", "cmd.reason.locked": "x", "cmd.reason.guard_pending": "x" },
};
const nav = (over: Partial<CommandDefinition> = {}): CommandDefinition => ({ id: "go.alpha", menu: "go", order: 1, labelKey: "a.l", access: {}, effect: { type: "navigate", path: "/alpha" }, ...over });
const throwsReg = (defs: CommandDefinition[], c: CommandCatalogs = catalogs) => expect(() => createCommandRegistry(defs, c)).toThrow(CommandRegistryError);

describe("registration validation", () => {
  it("accepts a valid set and exposes commands by id", () => {
    const r = createCommandRegistry([nav(), nav({ id: "go.beta", order: 2, labelKey: "b.l", aliasKeys: ["a.alias"] })], catalogs);
    expect(r.commands.map((c) => c.id)).toEqual(["go.alpha", "go.beta"]);
    expect(r.get("go.beta")?.aliasKeys).toEqual(["a.alias"]);
    expect(r.get("nope")).toBeUndefined();
    expect(Object.isFrozen(r.commands)).toBe(true);
  });
  it("rejects malformed ids", () => {
    for (const id of ["", "Go.alpha", "alpha", "go.", ".alpha", "go alpha", "go..a", "1go.a", "go.A"]) throwsReg([nav({ id })]);
  });
  it("rejects a duplicate id, a duplicate order in one menu, and an unknown menu", () => {
    throwsReg([nav(), nav({ order: 2, labelKey: "b.l" })]);
    throwsReg([nav(), nav({ id: "go.beta", labelKey: "b.l" })]);
    throwsReg([nav({ menu: "tools" as never })]);
    throwsReg([nav({ order: -1 })]);
    throwsReg([nav({ order: 1.5 })]);
    expect(() => createCommandRegistry([nav(), nav({ id: "view.beta", menu: "view", labelKey: "b.l", effect: { type: "view", action: "info" } })], catalogs)).not.toThrow();
  });
  it("rejects labels that are missing in either language, empty, or duplicated inside one menu (case/space-insensitive)", () => {
    throwsReg([nav({ labelKey: "missing.key" })]);
    throwsReg([nav({ labelKey: "x.l" })], { ar: { ...catalogs.ar, "x.l": "ألف2" }, en: catalogs.en });
    throwsReg([nav({ labelKey: "x.l" })], { ar: { ...catalogs.ar, "x.l": " " }, en: { ...catalogs.en, "x.l": "X" } });
    throwsReg([nav(), nav({ id: "go.dup", order: 2, labelKey: "dup.l" })]);
    // The same label in another menu is allowed.
    expect(() => createCommandRegistry([nav(), nav({ id: "view.alpha", menu: "view", effect: { type: "view", action: "info" } })], catalogs)).not.toThrow();
  });
  it("rejects missing alias keys, repeated aliases and an alias equal to the label", () => {
    throwsReg([nav({ aliasKeys: ["missing.alias"] })]);
    throwsReg([nav({ aliasKeys: ["a.alias", "a.alias"] })]);
    throwsReg([nav({ aliasKeys: ["a.l"] })]);
  });
  it("requires the menu names and the refusal texts in both languages", () => {
    throwsReg([], { ar: { ...catalogs.ar, "cmd.menu.go": "" }, en: catalogs.en });
    throwsReg([], { ar: catalogs.ar, en: { ...catalogs.en, "cmd.reason.locked": "" } });
  });
  it("accepts only plain navigation paths (no query, fragment, scheme, state or protocol-relative form)", () => {
    for (const path of ["alpha", "/a?company=2", "/a#x", "//evil.example", "https://x.example/a", "/a b", "/a/../b?x", "", "/ä", "/a//b"]) throwsReg([nav({ effect: { type: "navigate", path } })]);
    expect(() => createCommandRegistry([nav({ effect: { type: "navigate", path: "/" } }), nav({ id: "go.b", order: 2, labelKey: "b.l", effect: { type: "navigate", path: "/company/cost-centers" } })], catalogs)).not.toThrow();
  });
  it("rejects every effect that could mutate: only navigate and the closed set of View actions exist", () => {
    for (const type of ["save", "post", "delete", "import", "setCompany", "setPeriod", "approve", "reverse", "undo"]) throwsReg([nav({ effect: { type, path: "/a" } as never })]);
    throwsReg([nav({ id: "view.x", menu: "view", effect: { type: "view", action: "save" as never } })]);
    throwsReg([nav({ effect: undefined as never })]);
  });
  it("rejects malformed access rules and empty capability", () => {
    throwsReg([nav({ access: { permission: " " } })]);
    throwsReg([nav({ access: { anyOf: [] } })]);
    throwsReg([nav({ access: { anyOf: ["a", ""] } })]);
    throwsReg([nav({ access: { anyScope: "" } })]);
    throwsReg([nav({ requiresCapability: "  " })]);
  });
});

describe("registration stores frozen copies", () => {
  it("mutating the original definition, effect, aliases or access afterwards changes nothing", () => {
    const effect = { type: "navigate", path: "/alpha" } as { type: "navigate"; path: string };
    const access = { anyOf: ["p.a"] } as { anyOf: string[] };
    const aliasKeys = ["a.alias"];
    const def = nav({ effect, access, aliasKeys }) as { -readonly [K in keyof CommandDefinition]: CommandDefinition[K] };
    const reg = createCommandRegistry([def], catalogs);
    effect.path = "//evil.example/x?company=2";
    access.anyOf.push("p.free");
    access.anyOf[0] = "p.free";
    aliasKeys.push("missing.alias");
    def.labelKey = "b.l";
    const k = makePorts("now");
    expect(executeCommand(reg, "go.alpha", makeCtx({ perms: ["p.free"] }), k.ports).kind).toBe("refused-permission");
    expect(executeCommand(reg, "go.alpha", makeCtx({ perms: ["p.a"] }), k.ports).kind).toBe("executed");
    expect(k.navigated).toEqual([["/alpha"]]);
    const stored = reg.get("go.alpha")!;
    expect(stored.aliasKeys).toEqual(["a.alias"]);
    expect(stored.labelKey).toBe("a.l");
    expect(Object.isFrozen(stored) && Object.isFrozen(stored.effect) && Object.isFrozen(stored.aliasKeys) && Object.isFrozen(stored.access.anyOf)).toBe(true);
    expect(() => { (stored.effect as { path: string }).path = "/x"; }).toThrow();
  });
});

describe("access gate: exhaustive truth table", () => {
  // Rule with every condition at once; reference answer is written out independently of the implementation.
  const rule = { permission: "p.one", anyOf: ["p.two", "p.three"], anyScope: "p.scope", centralAdmin: true } as const;
  const names = ["p.one", "p.two", "p.three", "p.scope"] as const;
  it("matches the route-table meaning for all 2^4 permission sets x admin flag x company-wide/any-scope", () => {
    let rows = 0;
    for (let mask = 0; mask < 16; mask++) for (const admin of [false, true]) for (const scopeOnly of [false, true]) {
      const held = names.filter((_, i) => mask & (1 << i));
      // scopeOnly: p.scope is held only in a single scope (canAny), the other permissions company-wide.
      const company = scopeOnly ? held.filter((n) => n !== "p.scope") : held;
      const ctx = makeCtx({ perms: company, anyScope: held, admin });
      const has = (n: string) => (held as readonly string[]).includes(n);
      const hasCompanyWide = (n: string) => (company as readonly string[]).includes(n);
      const expected = hasCompanyWide("p.one") && (hasCompanyWide("p.two") || hasCompanyWide("p.three")) && has("p.scope") && admin;
      expect(isAccessGranted(rule, ctx), JSON.stringify({ held, admin, scopeOnly })).toBe(expected);
      rows++;
    }
    expect(rows).toBe(64);
  });
  it("covers each condition alone and the empty rule", () => {
    expect(isAccessGranted({}, makeCtx())).toBe(true);
    expect(isAccessGranted({ permission: "p" }, makeCtx())).toBe(false);
    expect(isAccessGranted({ permission: "p" }, makeCtx({ perms: ["p"] }))).toBe(true);
    expect(isAccessGranted({ permission: "p" }, makeCtx({ anyScope: ["p"] }))).toBe(false);   // a single-branch grant is not company-wide
    expect(isAccessGranted({ anyScope: "p" }, makeCtx({ anyScope: ["p"] }))).toBe(true);
    expect(isAccessGranted({ anyOf: ["a", "b"] }, makeCtx({ perms: ["b"] }))).toBe(true);
    expect(isAccessGranted({ anyOf: ["a", "b"] }, makeCtx({ perms: ["c"] }))).toBe(false);
    expect(isAccessGranted({ centralAdmin: true }, makeCtx())).toBe(false);
    expect(isAccessGranted({ centralAdmin: true }, makeCtx({ admin: true }))).toBe(true);
    expect(isAccessGranted({ centralAdmin: false }, makeCtx())).toBe(true);
  });
});

describe("evaluateCommand and listCommands", () => {
  const reg = createCommandRegistry([
    nav({ id: "go.open", order: 1, labelKey: "a.l" }),
    nav({ id: "go.secret", order: 2, labelKey: "b.l", access: { permission: "p.secret" } }),
    nav({ id: "go.caps", order: 3, labelKey: "c.l", requiresCapability: "cap.x" }),
    nav({ id: "view.pred", menu: "view", order: 1, labelKey: "a.l", effect: { type: "view", action: "info" }, isAvailable: (c) => !c.screen.dirty }),
  ], catalogs);
  const ids = (l: ReturnType<typeof listCommands>) => l.map((x) => x.id);

  it("evaluation table: state per (signed in, locked, permission, capability, predicate)", () => {
    const get = (id: string) => reg.get(id)!;
    const t = (id: string, o: Parameters<typeof makeCtx>[0]) => evaluateCommand(get(id), makeCtx(o));
    expect(t("go.open", {})).toEqual({ state: "available" });
    expect(t("go.open", { signedIn: false })).toEqual({ state: "hidden", reason: "not-authorized" });
    expect(t("go.open", { locked: true })).toEqual({ state: "hidden", reason: "session-locked" });
    expect(t("go.open", { signedIn: false, locked: true })).toEqual({ state: "hidden", reason: "session-locked" });
    expect(t("go.secret", {})).toEqual({ state: "hidden", reason: "not-authorized" });
    expect(t("go.secret", { perms: ["p.secret"] })).toEqual({ state: "available" });
    expect(t("go.caps", {})).toEqual({ state: "unavailable" });
    expect(t("go.caps", { caps: ["cap.x"] })).toEqual({ state: "available" });
    expect(t("go.caps", { caps: ["cap.y"] })).toEqual({ state: "unavailable" });
    expect(t("view.pred", {})).toEqual({ state: "available" });
    expect(t("view.pred", { dirty: true })).toEqual({ state: "unavailable" });
    // Authorization wins over availability: a forbidden command is never reported as merely unavailable.
    expect(evaluateCommand(reg.get("go.secret")!, makeCtx({ caps: ["cap.x"] })).state).toBe("hidden");
  });

  it("lists only authorized commands, in menu order, with the reason for an unavailable one", () => {
    const l = listCommands(reg, makeCtx());
    expect(ids(l)).toEqual(["go.open", "go.caps", "view.pred"]);
    expect(l.find((x) => x.id === "go.caps")).toMatchObject({ available: false, unavailableMessageKey: REASON_MESSAGE_KEYS.unavailable });
    expect(l.find((x) => x.id === "go.open")).toMatchObject({ available: true, unavailableMessageKey: null });
    expect(ids(listCommands(reg, makeCtx({ perms: ["p.secret"], caps: ["cap.x"] })))).toEqual(["go.open", "go.secret", "go.caps", "view.pred"]);
    expect(ids(listCommands(reg, makeCtx(), "view"))).toEqual(["view.pred"]);
  });

  it("does not leak unauthorized names, keys, ids, positions or counts", () => {
    const l = listCommands(reg, makeCtx());
    const dump = JSON.stringify(l);
    expect(dump).not.toContain("go.secret");
    expect(dump).not.toContain("b.l");
    expect(dump).not.toContain("p.secret");
    expect(l.map((x) => x.order)).not.toContain(2);
    // Same listing whether or not the secret command exists in the registry.
    const without = createCommandRegistry([nav({ id: "go.open", order: 1, labelKey: "a.l" }), nav({ id: "go.caps", order: 3, labelKey: "c.l", requiresCapability: "cap.x" }), nav({ id: "view.pred", menu: "view", order: 1, labelKey: "a.l", effect: { type: "view", action: "info" }, isAvailable: (c) => !c.screen.dirty })], catalogs);
    expect(listCommands(without, makeCtx())).toEqual(l);
  });

  it("lists nothing when signed out or locked", () => {
    expect(listCommands(reg, makeCtx({ signedIn: false }))).toEqual([]);
    expect(listCommands(reg, makeCtx({ locked: true, perms: ["p.secret"], caps: ["cap.x"] }))).toEqual([]);
  });
});

describe("executeCommand", () => {
  const reg = createCommandRegistry([
    nav({ id: "go.open", order: 1, labelKey: "a.l", effect: { type: "navigate", path: "/open" } }),
    nav({ id: "go.secret", order: 2, labelKey: "b.l", access: { permission: "p.secret" }, effect: { type: "navigate", path: "/secret" } }),
    nav({ id: "go.caps", order: 3, labelKey: "c.l", requiresCapability: "cap.x", effect: { type: "navigate", path: "/caps" } }),
    nav({ id: "view.info", menu: "view", order: 1, labelKey: "a.l", requiresCapability: "view.info", effect: { type: "view", action: "info" } }),
  ], catalogs);

  it("navigates through the guard and reports executed", () => {
    const k = makePorts("now");
    expect(executeCommand(reg, "go.open", makeCtx(), k.ports)).toEqual({ kind: "executed", id: "go.open" });
    expect(k.navigated).toEqual([["/open"]]);
    expect(k.guardCalls()).toBe(1);
  });

  it("refuses an unauthorized command as refused-permission without asking the guard or navigating", () => {
    const k = makePorts("now");
    const r = executeCommand(reg, "go.secret", makeCtx(), k.ports);
    expect(r).toEqual({ kind: "refused-permission", id: "go.secret", reason: "not-authorized", messageKey: "cmd.reason.not_authorized" });
    expect(k.navigated).toEqual([]);
    expect(k.guardCalls()).toBe(0);
    expect(executeCommand(reg, "go.open", makeCtx({ signedIn: false }), k.ports).kind).toBe("refused-permission");
  });

  it("refuses as stale: unknown id, capability gone, locked, no handler, other company, other shell instance", () => {
    const k = makePorts("now", {});
    const expectStale = (r: ReturnType<typeof executeCommand>, reason: string, key: string) => expect(r).toMatchObject({ kind: "refused-stale", reason, messageKey: key });
    expectStale(executeCommand(reg, "go.gone", makeCtx(), k.ports), "unknown-command", "cmd.reason.unknown");
    expectStale(executeCommand(reg, "go.caps", makeCtx(), k.ports), "unavailable", "cmd.reason.unavailable");
    expectStale(executeCommand(reg, "go.open", makeCtx({ locked: true }), k.ports), "session-locked", "cmd.reason.locked");
    expectStale(executeCommand(reg, "view.info", makeCtx({ caps: ["view.info"] }), k.ports), "no-handler", "cmd.reason.unavailable");
    expectStale(executeCommand(reg, "go.open", makeCtx({ companyId: "c2" }), k.ports, { presentedFor: { companyId: "c1", epoch: 1 } }), "context-changed", "cmd.reason.context_changed");
    expectStale(executeCommand(reg, "go.open", makeCtx({ epoch: 2 }), k.ports, { presentedFor: { companyId: "c1", epoch: 1 } }), "context-changed", "cmd.reason.context_changed");
    expectStale(executeCommand(reg, "go.open", makeCtx({ companyId: null }), k.ports, { presentedFor: { companyId: "c1", epoch: 1 } }), "context-changed", "cmd.reason.context_changed");
    expect(k.navigated).toEqual([]);
    expect(k.guardCalls()).toBe(0);
    // Same company and epoch: runs.
    expect(executeCommand(reg, "go.open", makeCtx(), k.ports, { presentedFor: { companyId: "c1", epoch: 1 } }).kind).toBe("executed");
  });

  it("a permission revoked after the command was presented refuses as refused-permission (not a silent success)", () => {
    const k = makePorts("now");
    expect(executeCommand(reg, "go.secret", makeCtx({ perms: ["p.secret"] }), k.ports).kind).toBe("executed");
    expect(executeCommand(reg, "go.secret", makeCtx({ perms: [] }), k.ports).kind).toBe("refused-permission");
    expect(k.navigated).toEqual([["/secret"]]);
  });

  it("View commands run the existing toggle without the unsaved guard", () => {
    const info = vi.fn();
    const k = makePorts("never", { info });
    expect(executeCommand(reg, "view.info", makeCtx({ caps: ["view.info"], dirty: true }), k.ports)).toEqual({ kind: "executed", id: "view.info" });
    expect(info).toHaveBeenCalledTimes(1);
    expect(k.guardCalls()).toBe(0);
  });

  it("returns refused-guard while the unsaved guard waits, and runs nothing yet", () => {
    const k = makePorts("defer");
    const r = executeCommand(reg, "go.open", makeCtx({ dirty: true }), k.ports);
    expect(r).toEqual({ kind: "refused-guard", id: "go.open", reason: "unsaved-pending", messageKey: "cmd.reason.guard_pending" });
    expect(k.navigated).toEqual([]);
    expect(executeCommand(reg, "go.open", makeCtx({ dirty: true }), makePorts("never").ports).kind).toBe("refused-guard"); // guard never runs it (Stay, or locked)
  });

  it("after Discard the late action is decided again on the CURRENT context (fail closed) and reported", () => {
    // 1. nothing changed: runs once, even if the guard calls twice
    let k = makePorts("defer");
    const done = vi.fn();
    executeCommand(reg, "go.open", makeCtx(), k.ports, { recheck: () => makeCtx(), onDeferred: done });
    k.release(); k.release();
    expect(k.navigated).toEqual([["/open"]]);
    expect(done).toHaveBeenCalledTimes(1);
    expect(done).toHaveBeenCalledWith({ kind: "executed", id: "go.open" });

    // 2. permission revoked, company switched, locked, or epoch changed while the question was open: refuses, never navigates
    const cases: Array<[string, Parameters<typeof makeCtx>[0], string]> = [
      ["secret revoked", { perms: [] }, "refused-permission"],
      ["company switched", { companyId: "c9", perms: ["p.secret"] }, "refused-stale"],
      ["session locked", { locked: true, perms: ["p.secret"] }, "refused-stale"],
      ["new shell epoch", { epoch: 5, perms: ["p.secret"] }, "refused-stale"],
    ];
    for (const [name, later, kind] of cases) {
      k = makePorts("defer");
      const seen = vi.fn();
      const first = executeCommand(reg, "go.secret", makeCtx({ perms: ["p.secret"] }), k.ports, { presentedFor: { companyId: "c1", epoch: 1 }, recheck: () => makeCtx(later), onDeferred: seen });
      expect(first.kind, name).toBe("refused-guard");
      k.release();
      expect(k.navigated, name).toEqual([]);
      expect(seen.mock.calls[0]![0].kind, name).toBe(kind);
    }
  });

  it("a deferred decision WITHOUT recheck fails closed: it never navigates, whatever changed, and reports context-changed when it can", () => {
    // Without recheck the outcome is the same whatever changed meanwhile (the snapshot cannot prove anything).
    for (const name of ["unchanged", "permission revoked", "company switched", "new epoch"]) {
      const k = makePorts("defer");
      const seen = vi.fn();
      const first = executeCommand(reg, "go.secret", makeCtx({ perms: ["p.secret"] }), k.ports, { presentedFor: { companyId: "c1", epoch: 1 }, onDeferred: seen });
      expect(first.kind, name).toBe("refused-guard");
      k.release();
      expect(k.navigated, name).toEqual([]);
      expect(seen).toHaveBeenCalledTimes(1);
      expect(seen.mock.calls[0]![0], name).toMatchObject({ kind: "refused-stale", reason: "context-changed" });
    }
    // No callback at all: still nothing runs and nothing throws.
    const k = makePorts("defer");
    executeCommand(reg, "go.open", makeCtx(), k.ports);
    expect(() => k.release()).not.toThrow();
    expect(k.navigated).toEqual([]);
  });

  it("a deferred decision with recheck but WITHOUT onDeferred cannot run silently: nothing navigates (and the type forbids the combination)", () => {
    const k = makePorts("defer");
    // @ts-expect-error recheck requires onDeferred
    executeCommand(reg, "go.open", makeCtx(), k.ports, { recheck: () => makeCtx() });
    expect(() => k.release()).not.toThrow();
    expect(k.navigated).toEqual([]);
  });

  it("refusal order: locked comes first, before not-signed-in and before another company", () => {
    const k = makePorts("now");
    const presented = { presentedFor: { companyId: "c1", epoch: 1 } };
    expect(executeCommand(reg, "go.open", makeCtx({ locked: true, signedIn: false }), k.ports)).toMatchObject({ kind: "refused-stale", reason: "session-locked" });
    expect(executeCommand(reg, "go.open", makeCtx({ locked: true, companyId: "c2" }), k.ports, presented)).toMatchObject({ kind: "refused-stale", reason: "session-locked" });
    expect(executeCommand(reg, "go.secret", makeCtx({ locked: true }), k.ports)).toMatchObject({ kind: "refused-stale", reason: "session-locked" });
    // Not signed in comes before another company; another company comes before permission and availability.
    expect(executeCommand(reg, "go.open", makeCtx({ signedIn: false, companyId: "c2" }), k.ports, presented).kind).toBe("refused-permission");
    expect(executeCommand(reg, "go.secret", makeCtx({ companyId: "c2" }), k.ports, presented)).toMatchObject({ kind: "refused-stale", reason: "context-changed" });
    expect(executeCommand(reg, "go.caps", makeCtx({ companyId: "c2" }), k.ports, presented)).toMatchObject({ reason: "context-changed" });
    expect(k.navigated).toEqual([]);
  });

  it("a guard that calls its action twice still navigates once", () => {
    const navigate = vi.fn();
    const r = executeCommand(reg, "go.open", makeCtx(), { navigate, guard: (a) => { a(); a(); } });
    expect(r.kind).toBe("executed");
    expect(navigate).toHaveBeenCalledTimes(1);
  });

  it("never throws for an expected refusal, over a grid of ids and contexts", () => {
    const ctxs = [makeCtx(), makeCtx({ signedIn: false }), makeCtx({ locked: true }), makeCtx({ perms: ["p.secret"], caps: ["cap.x", "view.info"] }), makeCtx({ companyId: null, epoch: 0 })];
    for (const id of ["go.open", "go.secret", "go.caps", "view.info", "nope", "", "__proto__", "constructor"]) for (const c of ctxs) for (const mode of ["now", "defer", "never"] as const) {
      expect(() => executeCommand(reg, id, c, makePorts(mode, {}).ports, { presentedFor: { companyId: "zz", epoch: 9 } })).not.toThrow();
      expect(() => executeCommand(reg, id, c, makePorts(mode, { info: () => {} }).ports)).not.toThrow();
    }
  });

  it("fiscal-context safety: navigation passes only the path, and the context is not touched", () => {
    const ctx = makeCtx({ period: "p-2026-03", route: "/accounting/journal", dirty: true });
    const snapshot = JSON.stringify({ ...ctx, screen: { ...ctx.screen, capabilities: [...ctx.screen.capabilities] } });
    const k = makePorts("now");
    executeCommand(reg, "go.open", ctx, k.ports);
    expect(k.navigated).toEqual([["/open"]]);                      // exactly one argument: no company, date, period, revision or scope
    expect(JSON.stringify({ ...ctx, screen: { ...ctx.screen, capabilities: [...ctx.screen.capabilities] } })).toBe(snapshot);
    expect(Object.isFrozen(reg.get("go.open")!.access)).toBe(true);
  });
  it("a throwing recheck is a localized refusal through onDeferred, never an exception, and nothing navigates (R5-2b)", () => {
    const k = makePorts("defer");
    const out: unknown[] = [];
    const first = executeCommand(reg, "go.open", makeCtx(), k.ports, { recheck: () => { throw new Error("boom"); }, onDeferred: (r) => out.push(r) });
    expect(first.kind).toBe("refused-guard");
    expect(() => k.release()).not.toThrow();
    expect(out).toEqual([{ kind: "refused-stale", id: "go.open", reason: "context-changed", messageKey: REASON_MESSAGE_KEYS["context-changed"] }]);
    expect(k.navigated).toEqual([]);
  });

  it("without presentedFor the invocation context is the default: a deferred decision after the company or shell instance changed refuses", () => {
    for (const later of [makeCtx({ companyId: "c2" }), makeCtx({ epoch: 2 })]) {
      const k = makePorts("defer");
      const out: string[] = [];
      executeCommand(reg, "go.open", makeCtx(), k.ports, { recheck: () => later, onDeferred: (r) => out.push(r.kind) });
      k.release();
      expect(out).toEqual(["refused-stale"]);
      expect(k.navigated).toEqual([]);
    }
    const k = makePorts("defer");
    const out: string[] = [];
    executeCommand(reg, "go.open", makeCtx(), k.ports, { recheck: () => makeCtx(), onDeferred: (r) => out.push(r.kind) });
    k.release();
    expect(out).toEqual(["executed"]);
    expect(k.navigated).toEqual([["/open"]]);
  });
});
