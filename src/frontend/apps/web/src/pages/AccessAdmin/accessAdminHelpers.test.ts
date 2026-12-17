import { describe, expect, it } from "vitest";
import type { AccessAuditEntry } from "../../../../../packages/api-client/src/access/accessAdmin";
import {
  AUDIT_PAGE_MAX, UNLABELLED_GROUP, applyAuditPage, checkLabelCompleteness, diffPermissions, groupCatalog, holdsRole, initialAuditPaging, isApprovalIdShape, nextAuditQuery,
  resolveAuditLabels, resolveLabel, resolveLabels, roleNames, saveDecision, searchMatrix, tabsForGrants, userNames, type CatalogGroup,
} from "./accessAdminHelpers";

const res = (key: string, actions = ["view"]) => ({ key, scope: "company", actions });
const entry = (id: number, over: Partial<AccessAuditEntry> = {}): AccessAuditEntry => ({ id, occurredAtUtc: "2026-01-01T00:00:00Z", actorUserId: null, targetUserId: null, roleId: null, event: "RoleCreated", detail: null, ...over });

describe("diffPermissions and saveDecision (D-4)", () => {
  it("is the symmetric difference, order-insensitive, sorted and distinct", () => {
    expect(diffPermissions(["b", "a", "c"], ["c", "d", "a", "d"])).toEqual({ added: ["d"], removed: ["b"] });
    expect(diffPermissions(["a", "b"], ["b", "a"])).toEqual({ added: [], removed: [] });
    expect(diffPermissions([], [])).toEqual({ added: [], removed: [] });
  });
  it("sends only for equal sets (any order) and reports what changed otherwise", () => {
    expect(saveDecision(["a", "b"], ["b", "a"])).toEqual({ kind: "send" });
    expect(saveDecision(["a"], ["a", "x"])).toEqual({ kind: "changed", added: ["x"], removed: [] });
    expect(saveDecision(["a", "z"], ["a"])).toEqual({ kind: "changed", added: [], removed: ["z"] });
    expect(saveDecision([], ["a"]).kind).toBe("changed");
  });
});

describe("groupCatalog and searchMatrix (D-10)", () => {
  const rs = [res("company.stockdocs"), res("company.parties"), res("access.roles"), res("brand.new")];
  const groupOf = (k: string) => (k.startsWith("company.stock") ? "stock" : k.startsWith("company.parties") ? "parties" : k.startsWith("access.") ? "access" : null);
  it("orders known groups by groupOrder, then first appearance, and puts unlabelled resources into the LAST group", () => {
    const g = groupCatalog(rs, groupOf, ["access", "stock"]);
    expect(g.map((x) => x.id)).toEqual(["access", "stock", "parties", UNLABELLED_GROUP]);
    expect(g.at(-1)!.resources.map((r) => r.key)).toEqual(["brand.new"]);
    expect(groupCatalog(rs, groupOf).map((x) => x.id)).toEqual(["stock", "parties", "access", UNLABELLED_GROUP]);
  });
  it("a resource is never lost or duplicated", () => {
    expect(groupCatalog(rs, groupOf).flatMap((g) => g.resources.map((r) => r.key)).sort()).toEqual(rs.map((r) => r.key).sort());
    expect(groupCatalog([], groupOf)).toEqual([]);
  });
  const labels: Record<string, { ar: string; en: string }> = {
    "company.stockdocs": { ar: "مستندات حركة المخزون", en: "Stock documents" }, "company.parties": { ar: "الأطراف", en: "Parties" }, "access.roles": { ar: "الأدوار", en: "Roles" },
  };
  const groups: CatalogGroup[] = groupCatalog(rs, groupOf);
  const keys = (q: string) => searchMatrix(groups, q, (k) => labels[k]).flatMap((g) => g.resources.map((r) => r.key));
  it("finds by AR label, EN label and code, and returns no other resource", () => {
    expect(keys("المخزون")).toEqual(["company.stockdocs"]);
    expect(keys("stock doc")).toEqual(["company.stockdocs"]);
    expect(keys("STOCK DOC")).toEqual(["company.stockdocs"]);
    expect(keys("company.parties")).toEqual(["company.parties"]);
    expect(keys("الأدوار")).toEqual(["access.roles"]);
    expect(keys("zzz")).toEqual([]);
  });
  it("an empty query keeps all groups; empty groups are dropped on a match; an unlabelled resource is still found by code", () => {
    expect(searchMatrix(groups, "  ", (k) => labels[k])).toHaveLength(groups.length);
    expect(searchMatrix(groups, "roles", (k) => labels[k]).map((g) => g.id)).toEqual(["access"]);
    expect(keys("brand")).toEqual(["brand.new"]);
  });
});

describe("checkLabelCompleteness (D-10)", () => {
  const fixture = { resources: ["a.b", "c.d"], actions: ["view", "create"] };
  const ok = { resources: { "a.b": { ar: "أ", en: "A" }, "c.d": { ar: "ج", en: "C" } }, actions: { view: "عرض", create: "إنشاء" } };
  it("passes for identical key sets", () => expect(checkLabelCompleteness(fixture, ok).ok).toBe(true));
  it("fails when ONE label is removed", () => {
    const r = checkLabelCompleteness(fixture, { ...ok, resources: { "a.b": ok.resources["a.b"] } });
    expect(r).toMatchObject({ ok: false, missingResources: ["c.d"] });
    expect(checkLabelCompleteness(fixture, { ...ok, actions: { view: "عرض" } })).toMatchObject({ ok: false, missingActions: ["create"] });
  });
  it("fails on an extra label and on an empty text", () => {
    expect(checkLabelCompleteness(fixture, { ...ok, actions: { ...ok.actions, zap: "x" } })).toMatchObject({ ok: false, extraActions: ["zap"] });
    expect(checkLabelCompleteness(fixture, { ...ok, resources: { ...ok.resources, "e.f": { ar: "x", en: "y" } } })).toMatchObject({ ok: false, extraResources: ["e.f"] });
    expect(checkLabelCompleteness(fixture, { ...ok, resources: { ...ok.resources, "c.d": { ar: "", en: "C" } } })).toMatchObject({ ok: false, missingResources: ["c.d"] });
    expect(checkLabelCompleteness(fixture, { ...ok, actions: { view: " ", create: "x" } }).missingActions).toEqual(["view"]);
  });
});

describe("label resolution (D-8): an unknown id never shows as an id", () => {
  const users = userNames([{ userId: "u1", displayName: "Amal" }]);
  const roles = roleNames([{ id: "r1", name: "Auditor" }]);
  it("names a known id, marks an unknown one, and a null id means offline (actor) or none (target, role)", () => {
    expect(resolveLabel("u1", users, "none")).toEqual({ kind: "name", text: "Amal" });
    expect(resolveLabel("u-gone", users, "none")).toEqual({ kind: "unknown" });
    expect(resolveLabel(null, users, "offline")).toEqual({ kind: "offline" });
    expect(resolveLabel(undefined, users, "none")).toEqual({ kind: "none" });
    expect(resolveLabel("u1", new Map([["u1", "  "]]), "none")).toEqual({ kind: "unknown" });
  });
  it("resolves audit entries per field and never leaks the id text", () => {
    const out = resolveAuditLabels([entry(5, { actorUserId: null, targetUserId: "ghost", roleId: "r1" }), entry(4, { actorUserId: "u1", targetUserId: null, roleId: "r-gone" })], { users, roles });
    expect(out[0]).toMatchObject({ actor: { kind: "offline" }, target: { kind: "unknown" }, role: { kind: "name", text: "Auditor" } });
    expect(out[1]).toMatchObject({ actor: { kind: "name", text: "Amal" }, target: { kind: "none" }, role: { kind: "unknown" } });
    expect(JSON.stringify(out.map((o) => [o.actor, o.target, o.role]))).not.toMatch(/ghost|r-gone/);
  });
  it("resolveLabels covers each distinct non-null id once", () => {
    const m = resolveLabels(["u1", "u1", null, "x", undefined], users);
    expect([...m.keys()]).toEqual(["u1", "x"]);
    expect(m.get("x")).toEqual({ kind: "unknown" });
  });
});

describe("audit paging (before cursor, stop on a short page)", () => {
  it("clamps the limit and asks for the first page without a cursor", () => {
    expect(initialAuditPaging(1000).limit).toBe(AUDIT_PAGE_MAX);
    expect(initialAuditPaging(0).limit).toBe(1);
    expect(initialAuditPaging(2.5).limit).toBe(100);
    expect(nextAuditQuery(initialAuditPaging(3))).toEqual({ limit: 3 });
  });
  it("follows the smallest id as the cursor and stops on a page shorter than the limit", () => {
    let s = applyAuditPage(initialAuditPaging(3), [entry(30), entry(29), entry(28)]);
    expect(s).toMatchObject({ before: 28, done: false });
    expect(nextAuditQuery(s)).toEqual({ limit: 3, before: 28 });
    s = applyAuditPage(s, [entry(27), entry(26)]);
    expect(s).toMatchObject({ before: 26, done: true });
    expect(nextAuditQuery(s)).toBeNull();
    expect(s.entries.map((e) => e.id)).toEqual([30, 29, 28, 27, 26]);
  });
  it("an empty first page ends the paging; a repeated page adds nothing and ends it", () => {
    expect(applyAuditPage(initialAuditPaging(3), [])).toMatchObject({ done: true, before: null, entries: [] });
    const s1 = applyAuditPage(initialAuditPaging(2), [entry(2), entry(1)]);
    const s2 = applyAuditPage(s1, [entry(2), entry(1)]);
    expect(s2.entries).toHaveLength(2);
    expect(s2.done).toBe(true);
  });
});

describe("tabsForGrants and holdsRole (D-2, D-11)", () => {
  const g = (roleId: string, scope: string, permissions: string[]) => ({ roleId, scope, scopeId: scope === "company" ? null : "b1", permissions });
  it("no grant means no tab; exactly the held view codes, in the fixed order", () => {
    expect(tabsForGrants([])).toEqual([]);
    expect(tabsForGrants([g("r", "company", ["access.audit.view", "access.roles.view"])])).toEqual(["roles", "audit"]);
    expect(tabsForGrants([g("r", "company", ["access.members.view"]), g("s", "company", ["access.assignments.view"])])).toEqual(["members", "assignments"]);
  });
  it("a code held only at branch scope, or a non-view code, gives no tab", () => {
    expect(tabsForGrants([g("r", "branch", ["access.roles.view"])])).toEqual([]);
    expect(tabsForGrants([g("r", "company", ["access.roles.create", "access.mfapolicy.view"])])).toEqual([]);
  });
  it("holdsRole matches on roleId only", () => {
    const grants = [g("r1", "company", ["access.roles.view"])];
    expect(holdsRole(grants, "r1")).toBe(true);
    expect(holdsRole(grants, "access.roles.view")).toBe(false);
    expect(holdsRole([], "r1")).toBe(false);
  });
});

describe("isApprovalIdShape", () => {
  it("accepts empty (optional) and GUID shape in any case, refuses everything else", () => {
    for (const ok of ["", "00000000-0000-4000-8000-000000000001", "ABCDEF00-0000-4000-8000-00000000000A"]) expect(isApprovalIdShape(ok), ok).toBe(true);
    for (const bad of [" ", "abc", "00000000-0000-4000-8000-00000000000", "00000000-0000-4000-8000-0000000000012", "00000000-0000-4000-8000-00000000000g", "{00000000-0000-4000-8000-000000000001}", "00000000-0000-0000-0000-000000000000", " 00000000-0000-4000-8000-000000000001"]) expect(isApprovalIdShape(bad), bad).toBe(false);
  });
});
