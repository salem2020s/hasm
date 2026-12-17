// @vitest-environment jsdom
// Q-L11 production wiring (Q-L14): the operate adapters over the REAL authenticated client (`createApiClient(...).ops`), with a fake fetch. Web (cookie) and Desktop
// (bearer) must behave identically apart from the credential.
import { describe, expect, it, vi } from "vitest";
import { ApiError, createApiClient, type ClientKind } from "../../index";
import { createBankReconciliationAdapter, createOpsTransport, createPrintTemplateAdapter, createRecurringAdapter, OPS_ROUTE_PREFIXES, type OpsSource } from "../index";

const G = "11111111-2222-3333-4444-555555555555";
const json = (body: unknown, init: ResponseInit = {}) => new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" }, ...init });
interface Sent { url: string; method: string; headers: Record<string, string>; credentials: RequestCredentials | undefined; body: unknown }

function harness(kind: ClientKind, answer: () => Response = () => json({ ok: true })) {
  const sent: Sent[] = [];
  const fetchMock = vi.fn().mockImplementation(async (url: string, init: RequestInit) => {
    sent.push({ url, method: init.method ?? "GET", headers: { ...(init.headers as Record<string, string>) }, credentials: init.credentials, body: typeof init.body === "string" ? JSON.parse(init.body) : init.body });
    if (url.endsWith("/api/v1/auth/login")) return json({ user: { id: "u", login: "l", displayName: "d", isIdentityAdministrator: false }, token: "opaque-token" });
    return answer();
  });
  const client = createApiClient("https://x", fetchMock as unknown as typeof fetch, { client: kind, onUnauthenticated: vi.fn() });
  return { client, sent, fetchMock, transport: createOpsTransport(client) };
}
const code = async (p: Promise<unknown>) => { try { await p; } catch (e) { return e instanceof ApiError ? `${e.status} ${e.code}` : `other ${String(e)}`; } return "resolved"; };

describe.each(["web", "desktop"] as ClientKind[])("Q-L11 operate adapters over the authenticated %s client", (kind) => {
  it("sends a revisioned POST with If-Match, the anti-CSRF header and the transport credential", async () => {
    const h = harness(kind);
    await h.client.login("l", "p");
    await createPrintTemplateAdapter(h.transport).retire(G, 3);
    const r = h.sent.at(-1)!;
    expect(r.url).toBe(`https://x/api/v1/company/print/templates/${G}/retire`);
    expect(r.method).toBe("POST");
    expect(r.headers["If-Match"]).toBe('"3"');
    expect(r.headers["X-Hasm-Request"]).toBe("1");
    expect(r.credentials).toBe(kind === "web" ? "include" : "omit");
    expect(r.headers["Authorization"]).toBe(kind === "web" ? undefined : "Bearer opaque-token");
  });

  it("serialises the JSON body and leaves body-less routes without one", async () => {
    const h = harness(kind);
    await createBankReconciliationAdapter(h.transport).openSession(G);
    const open = h.sent.at(-1)!;
    expect(open.url).toBe(`https://x/api/v1/company/bank-reconciliation/accounts/${G}/sessions`);
    expect(open.body).toBeUndefined();
    expect(open.headers["Content-Type"]).toBeUndefined();
    await createPrintTemplateAdapter(h.transport).check(G, { blocks: [] });
    const check = h.sent.at(-1)!;
    expect(check.headers["Content-Type"]).toBe("application/json");
    expect(check.body).toEqual({ body: { blocks: [] } });
  });

  it("passes the server's refusal through unchanged (status and code)", async () => {
    const h = harness(kind, () => json({ error: "recurring_retry_not_available" }, { status: 501 }));
    const rec = createRecurringAdapter(h.transport) as unknown as Record<string, unknown>;
    expect(rec["retryRun"]).toBeUndefined();                                                  // the 501 retry route is not exposed (Cloud Q-L11 review M)
    const t = createOpsTransport(h.client);
    expect(await code(t.request({ method: "GET", path: "/api/v1/company/recurring/templates" }))).toBe("501 recurring_retry_not_available");
  });
});

describe("Q-L11 production OpsTransport route guard", () => {
  const ok = { ops: vi.fn(async () => ({ ok: true })) };
  const t = createOpsTransport(ok as unknown as OpsSource);
  it("accepts exactly the three operate route families", async () => {
    for (const p of OPS_ROUTE_PREFIXES) await expect(t.request({ method: "GET", path: `${p}/${G}` })).resolves.toEqual({ ok: true });
    expect(ok.ops).toHaveBeenCalledTimes(3);
  });
  it("refuses every other path, traversal and method with 400 path_not_allowed before any call", async () => {
    ok.ops.mockClear();
    for (const path of ["/api/v1/company/journal", "/api/v1/company/recurringX", "/api/v1/company/recurring/../journal", "/api/v1/company/recurring/%2e%2e/x", "/api/v1/admin/users", "https://evil/api/v1/company/recurring", "/api/v1/company/recurring/a b", "/api/v1/company/recurring\\x", "/api/v1/company/recurring#x"])
      expect(await code(t.request({ method: "GET", path })), path).toBe("400 path_not_allowed");
    expect(await code(t.request({ method: "DELETE" as "GET", path: OPS_ROUTE_PREFIXES[0] }))).toBe("400 path_not_allowed");
    expect(ok.ops).not.toHaveBeenCalled();
  });
  it("the shared client's own ops method refuses non-company paths and other methods", async () => {
    const h = harness("web");
    expect(await code(h.client.ops({ method: "GET", path: "/api/v1/admin/users" }))).toBe("400 path_not_allowed");
    expect(await code(h.client.ops({ method: "DELETE" as "GET", path: "/api/v1/company/recurring" }))).toBe("400 path_not_allowed");
    expect(h.fetchMock).not.toHaveBeenCalled();
  });
});
