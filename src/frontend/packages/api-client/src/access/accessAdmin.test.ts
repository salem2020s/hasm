/// <reference types="node" />
import { readFileSync } from "node:fs";
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../index";
import { OpsBuildError } from "../lw/ops/transport";
import { createAccessAdminAdapter } from "./accessAdmin";
import { encodeAccessQuery, isAllowedAccessPath, sendAccess, type AccessRequest, type AccessTransport } from "./transport";

const G = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;
const fake = (impl: (r: AccessRequest) => unknown = () => ({})) => {
  const request = vi.fn(async (r: AccessRequest) => impl(r));
  return { request, t: { request } as unknown as AccessTransport };
};
const code = async (p: Promise<unknown>) => { try { await p; } catch (e) { return e instanceof ApiError ? `${e.status} ${e.code}` : e instanceof OpsBuildError ? `build ${e.reason} ${e.field}` : `other ${String(e)}`; } return "resolved"; };

describe("the 13 functions issue exactly one request with the documented method and path", () => {
  it("covers GET, POST, PUT and DELETE", async () => {
    const { request, t } = fake();
    const a = createAccessAdminAdapter(t);
    await a.getAccessMe(); await a.listRoles(); await a.listPermissionCatalog();
    await a.createRole({ name: "N", permissions: ["a.b.view"] });
    await a.setRolePermissions(G(1), { permissions: ["a.b.view"] });
    await a.deactivateRole(G(1));
    await a.listMembers();
    await a.grantMembership({ login: "u" });
    await a.revokeMembership(G(2));
    await a.listAssignments();
    await a.assignRole({ userId: G(2), roleId: G(1), scope: "company" });
    await a.revokeAssignment(G(3));
    await a.listAccessAudit();
    expect(request).toHaveBeenCalledTimes(13);
    expect(request.mock.calls.map(([r]) => `${r.method} ${r.path}`)).toEqual([
      "GET /api/v1/access/me", "GET /api/v1/access/roles", "GET /api/v1/access/permissions", "POST /api/v1/access/roles",
      `PUT /api/v1/access/roles/${G(1)}/permissions`, `POST /api/v1/access/roles/${G(1)}/deactivate`, "GET /api/v1/access/members", "POST /api/v1/access/members",
      `DELETE /api/v1/access/members/${G(2)}`, "GET /api/v1/access/assignments", "POST /api/v1/access/assignments", `DELETE /api/v1/access/assignments/${G(3)}`, "GET /api/v1/access/audit",
    ]);
  });
  it("sends approvalRequestId in the body for create, replace, grant and assign, and as a query parameter for the two DELETEs; never an If-Match", async () => {
    const { request, t } = fake();
    const a = createAccessAdminAdapter(t);
    const ap = { approvalRequestId: G(9) };
    await a.createRole({ name: "N", permissions: [], ...ap });
    await a.setRolePermissions(G(1), { permissions: [], ...ap });
    await a.grantMembership({ login: "u", ...ap });
    await a.assignRole({ userId: G(2), roleId: G(1), scope: "branch", scopeId: G(4), ...ap });
    await a.revokeMembership(G(2), ap);
    await a.revokeAssignment(G(3), ap);
    const calls = request.mock.calls.map(([r]) => r);
    for (const r of calls.slice(0, 4)) expect((r.body as Record<string, unknown>).approvalRequestId).toBe(G(9));
    for (const r of calls.slice(4)) { expect(r.query).toEqual({ approvalRequestId: G(9) }); expect(r.body).toBeUndefined(); }
    expect(JSON.stringify(calls)).not.toMatch(/ifMatch|If-Match/i);
  });
  it("omits approvalRequestId and undefined query values when not given; DELETE and GET carry no body", async () => {
    const { request, t } = fake();
    const a = createAccessAdminAdapter(t);
    await a.createRole({ name: "N", permissions: ["x.y.view"] });
    await a.revokeMembership(G(2));
    await a.listAssignments();
    const [c, d, l] = request.mock.calls.map(([r]) => r);
    expect("approvalRequestId" in (c!.body as object)).toBe(false);
    expect(encodeAccessQuery(d!.query)).toBe("");
    expect(encodeAccessQuery(l!.query)).toBe("");
    expect(d!.body).toBeUndefined();
  });
  it("passes scope values, before and limit unchanged; the four scope strings are the lower-case server names", async () => {
    const { request, t } = fake();
    const a = createAccessAdminAdapter(t);
    for (const scope of ["company", "branch", "warehouse", "costcenter"] as const) await a.assignRole({ userId: G(2), roleId: G(1), scope, scopeId: scope === "company" ? null : G(5) });
    await a.listAccessAudit({ limit: 200, before: 77 });
    await a.listAssignments(G(2));
    const calls = request.mock.calls.map(([r]) => r);
    expect(calls.slice(0, 4).map((r) => (r.body as { scope: string }).scope)).toEqual(["company", "branch", "warehouse", "costcenter"]);
    expect(calls[4]!.query).toEqual({ limit: 200, before: 77 });
    expect(encodeAccessQuery(calls[4]!.query)).toBe("?before=77&limit=200");
    expect(calls[5]!.query).toEqual({ userId: G(2) });
  });
});

describe("build guards (nothing is sent)", () => {
  it("refuses non-GUID ids, a bad approval id, an unknown scope, a negative or fractional cursor", async () => {
    const { request, t } = fake();
    const a = createAccessAdminAdapter(t);
    expect(await code(a.setRolePermissions("not-a-guid", { permissions: [] }))).toBe("build invalid_guid roleId");
    expect(await code(a.deactivateRole(`${G(1)}/../x`))).toBe("build invalid_guid roleId");
    expect(await code(a.revokeMembership("%2e%2e"))).toBe("build invalid_guid userId");
    expect(await code(a.revokeAssignment(`${G(1)}?x=1`))).toBe("build invalid_guid assignmentId");
    expect(await code(a.listAssignments("nope"))).toBe("build invalid_guid userId");
    expect(await code(a.createRole({ name: "N", permissions: [], approvalRequestId: "abc" }))).toBe("build invalid_guid approvalRequestId");
    expect(await code(a.revokeMembership(G(2), { approvalRequestId: "x?y" }))).toBe("build invalid_guid approvalRequestId");
    expect(await code(a.assignRole({ userId: G(2), roleId: G(1), scope: "tenant" as never }))).toBe("build invalid_field scope");
    expect(await code(a.assignRole({ userId: G(2), roleId: G(1), scope: "branch", scopeId: "x" }))).toBe("build invalid_guid scopeId");
    expect(await code(a.listAccessAudit({ before: -1 }))).toBe("build invalid_field before");
    expect(await code(a.listAccessAudit({ limit: 1.5 }))).toBe("build invalid_field limit");
    expect(await code(a.createRole({ name: "N", permissions: [1 as never] }))).toBe("build invalid_field permissions");
    expect(request).not.toHaveBeenCalled();
  });
  it("an aborted signal sends nothing", async () => {
    const { request, t } = fake();
    const ac = new AbortController(); ac.abort();
    await expect(createAccessAdminAdapter(t).listRoles({ signal: ac.signal })).rejects.toBeDefined();
    expect(request).not.toHaveBeenCalled();
  });
  it("an ApiError of the transport reaches the caller unchanged", async () => {
    const { t } = fake(() => { throw new ApiError(403, "cannot_modify_self"); });
    expect(await code(createAccessAdminAdapter(t).revokeMembership(G(2)))).toBe("403 cannot_modify_self");
  });
});

describe("the path guard (one negative test per class; shape rules are the ones of the ops transport)", () => {
  const refused = async (path: string) => { const { request, t } = fake(); const r = await code(sendAccess(t, { method: "GET", path })); expect(request, path).not.toHaveBeenCalled(); return r; };
  it("accepts the contract paths", () => {
    for (const p of ["/api/v1/access/me", `/api/v1/access/roles/${G(1)}/permissions`]) expect(isAllowedAccessPath(p), p).toBe(true);
  });
  it("refuses a path outside /api/v1/access/", async () => {
    for (const p of ["/api/v1/company/journal", "/api/v1/access", "/api/v1/access/", "/api/v1/accessX/roles", "https://evil/api/v1/access/me", "api/v1/access/me", ""]) expect(await refused(p), p).toBe("400 path_not_allowed");
  });
  it("refuses a literal dot segment", async () => { for (const p of ["/api/v1/access/../company/x", "/api/v1/access/./roles"]) expect(await refused(p), p).toBe("400 path_not_allowed"); });
  it("refuses %2e%2e in any case mix", async () => {
    for (const p of ["/api/v1/access/%2e%2e/x", "/api/v1/access/%2E%2E/x", "/api/v1/access/%2e%2E/x", "/api/v1/access/%2E%2e/x", "/api/v1/access/%2e/x"]) expect(await refused(p), p).toBe("400 path_not_allowed");
  });
  it("refuses the mixed dot forms .%2e and %2e.", async () => {
    for (const p of ["/api/v1/access/.%2e/x", "/api/v1/access/%2e./x", "/api/v1/access/.%2E/x", "/api/v1/access/%2E./x"]) expect(await refused(p), p).toBe("400 path_not_allowed");
  });
  it("refuses a question mark in the path (the query travels separately)", async () => { for (const p of ["/api/v1/access/roles?x=1", "/api/v1/access/me?"]) expect(await refused(p), p).toBe("400 path_not_allowed"); });
  it("refuses a fragment", async () => { expect(await refused("/api/v1/access/roles#x")).toBe("400 path_not_allowed"); });
  it("refuses encoded separators in any case", async () => { for (const p of ["/api/v1/access/roles%2fx", "/api/v1/access/roles%2Fx", "/api/v1/access/roles%5cx", "/api/v1/access/roles%5Cx"]) expect(await refused(p), p).toBe("400 path_not_allowed"); });
  it("refuses a backslash and whitespace", async () => { for (const p of ["/api/v1/access/roles\\x", "/api/v1/access/roles x", "/api/v1/access/roles\tx", "/api/v1/access/roles\nx"]) expect(await refused(p), p).toBe("400 path_not_allowed"); });
  it("refuses an unknown method and a body on GET or DELETE", async () => {
    const { request, t } = fake();
    expect(await code(sendAccess(t, { method: "PATCH" as "GET", path: "/api/v1/access/me" }))).toBe("400 path_not_allowed");
    expect(await code(sendAccess(t, { method: "GET", path: "/api/v1/access/me", body: {} }))).toBe("400 path_not_allowed");
    expect(await code(sendAccess(t, { method: "DELETE", path: `/api/v1/access/members/${G(1)}`, body: {} }))).toBe("400 path_not_allowed");
    expect(request).not.toHaveBeenCalled();
  });
});

describe("source hygiene (grep test)", () => {
  it("the new files contain no fetch, XMLHttpRequest, X-Hasm-Request, Authorization or If-Match", () => {
    for (const f of ["accessAdmin.ts", "transport.ts"]) {
      const src = readFileSync(new URL(`./${f}`, import.meta.url), "utf8").split("\n").filter((l: string) => !l.trim().startsWith("*") && !l.trim().startsWith("//")).join("\n");
      expect(src, f).not.toMatch(/fetch\(|XMLHttpRequest|X-Hasm-Request|Authorization|If-Match|ifMatch/);
    }
  });
});
